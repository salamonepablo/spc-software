using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Shared.Security;
using SPC.Shared.Errors;

namespace SPC.API.Services;

public class PaymentCommandService : IPaymentCommandService
{
    private readonly SPCDbContext _db;
    private readonly IPaymentQueryService _queryService;
    private readonly ICurrentAccountService _currentAccountService;
    private readonly IPaymentAllocationService _allocationService;
    private readonly ICurrentUser _currentUser;

    private const string PaymentVoidReversalReason = "Anulación del pago";
    private const int MaxReversalReasonLength = 200;

    public PaymentCommandService(
        SPCDbContext db,
        IPaymentQueryService queryService,
        ICurrentAccountService currentAccountService,
        IPaymentAllocationService allocationService,
        ICurrentUser? currentUser = null)
    {
        _db = db;
        _queryService = queryService;
        _currentAccountService = currentAccountService;
        _allocationService = allocationService;
        _currentUser = currentUser ?? AnonymousCurrentUser.Instance;
    }

    public async Task<PaymentCreationResult> CreateAsync(CreatePaymentRequest request, string idempotencyKey)
    {
        ValidateRequest(request, idempotencyKey);
        var fingerprint = CreateFingerprint(request);

        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var existing = await _db.Payments
            .Where(payment => payment.BranchId == request.BranchId && payment.IdempotencyKey == idempotencyKey)
            .Select(payment => new { payment.Id, payment.RequestFingerprint })
            .SingleOrDefaultAsync();

        if (existing != null)
        {
            if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                throw new PaymentIdempotencyConflictException();

            return new PaymentCreationResult(await GetCreatedPaymentAsync(existing.Id), true);
        }

        var customerExists = await _db.Customers.AnyAsync(customer => customer.Id == request.CustomerId && customer.IsActive);
        if (!customerExists)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentCustomerNotFound, $"Customer {request.CustomerId} no encontrado o inactivo", request.CustomerId);

        var branchExists = await _db.Branches.AnyAsync(branch => branch.Id == request.BranchId && branch.IsActive);
        if (!branchExists)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentBranchNotFound, $"Sucursal {request.BranchId} no encontrada o inactiva", request.BranchId);

        var appliesTo = ParseAppliesTo(request.AppliesTo);
        if (appliesTo == AccountLineType.Budget && !_currentAccountService.IsDualLineEnabled())
            throw new BusinessRuleException(BusinessErrorCodes.PaymentDualLineDisabled, "La Línea 2 requiere la capacidad DualLineCurrentAccount habilitada");

        var methodIds = request.Details.Select(detail => detail.PaymentMethodId).Distinct().ToList();
        var validMethodCount = await _db.PaymentMethods
            .CountAsync(method => methodIds.Contains(method.Id) && method.IsActive);
        if (validMethodCount != methodIds.Count)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentMethodsInvalid, "Una o más formas de pago no son válidas o están inactivas");

        var total = request.Details.Sum(detail => detail.Amount);
        var allocations = await _allocationService.PrepareAsync(
            new PaymentAllocationContext(request.CustomerId, appliesTo, total, 0m, request.PaymentDate.Date),
            request.Allocations ?? new List<CreatePaymentAllocationRequest>());

        var auditedAtUtc = DateTime.UtcNow;
        foreach (var allocation in allocations)
            allocation.StampAllocated(_currentUser, auditedAtUtc);

        var payment = new Payment
        {
            BranchId = request.BranchId,
            PaymentNumber = await AllocatePaymentNumberAsync(request.BranchId),
            PaymentDate = request.PaymentDate.Date,
            CustomerId = request.CustomerId,
            TotalAmount = total,
            AppliesTo = appliesTo,
            AppliesToDescription = NormalizeOptional(request.Notes),
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = fingerprint,
            Details = request.Details.Select((detail, index) => new PaymentDetail
            {
                LineNumber = index + 1,
                PaymentMethodId = detail.PaymentMethodId,
                Amount = detail.Amount,
                Notes = NormalizeOptional(detail.Notes)
            }).ToList(),
            Allocations = allocations.ToList()
        };
        payment.StampCreated(_currentUser, auditedAtUtc);

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        await _currentAccountService.RecordMovementAsync(
            request.CustomerId,
            DocumentType.Payment,
            payment.PaymentNumber,
            appliesTo == AccountLineType.Billing ? -total : 0,
            appliesTo == AccountLineType.Budget ? -total : 0,
            $"Pago {payment.PaymentNumber}",
            payment.PaymentDate);

        if (transaction != null)
            await transaction.CommitAsync();
        return new PaymentCreationResult(await GetCreatedPaymentAsync(payment.Id), false);
    }

    public async Task<PaymentDetailResponse> VoidAsync(int paymentId, string? reason, string idempotencyKey)
        {
            await using var transaction = _db.Database.IsRelational()
                ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                : null;

            var payment = await _db.Payments
                .Include(item => item.Details)
                .Include(item => item.Allocations)
                .SingleOrDefaultAsync(item => item.Id == paymentId)
                ?? throw new BusinessNotFoundException(BusinessErrorCodes.PaymentNotFound, "Pago no encontrado");

            if (payment.IsVoided)
                return await GetCreatedPaymentAsync(payment.Id);

            payment.IsVoided = true;
            payment.AppliesToDescription = AppendVoidReason(payment.AppliesToDescription, reason);
            var voidedAtUtc = DateTime.UtcNow;
            payment.StampVoided(_currentUser, voidedAtUtc);

            var reversedAt = DateTime.Now;
            foreach (var allocation in payment.Allocations.Where(allocation => !allocation.IsReversed))
            {
                Reverse(allocation, PaymentVoidReversalReason, reversedAt);
                allocation.StampReversed(_currentUser, voidedAtUtc);
            }

            await _currentAccountService.RecordMovementAsync(
                payment.CustomerId,
                payment.AppliesTo == AccountLineType.Billing ? DocumentType.PaymentVoidBilling : DocumentType.PaymentVoidBudget,
                payment.PaymentNumber,
                payment.AppliesTo == AccountLineType.Billing ? payment.TotalAmount : 0,
                payment.AppliesTo == AccountLineType.Budget ? payment.TotalAmount : 0,
                $"Anulación Pago {payment.PaymentNumber}",
                payment.PaymentDate);

            await _db.SaveChangesAsync();
            if (transaction != null)
                await transaction.CommitAsync();

            return await GetCreatedPaymentAsync(payment.Id);
        }

    public async Task<PaymentDetailResponse> AllocateAsync(int paymentId, AllocatePaymentRequest request)
    {
        if (request.Allocations is not { Count: > 0 })
            throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationRequired, "Debe indicar al menos una imputación");

        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var payment = await _db.Payments
            .Include(item => item.Allocations)
            .SingleOrDefaultAsync(item => item.Id == paymentId)
            ?? throw new BusinessNotFoundException(BusinessErrorCodes.PaymentNotFound, "Pago no encontrado");

        if (payment.IsVoided)
            throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationPaymentVoided, "El pago está anulado");

        var alreadyAllocated = payment.Allocations.Where(allocation => !allocation.IsReversed).Sum(allocation => allocation.Amount);
        var allocations = await _allocationService.PrepareAsync(
            new PaymentAllocationContext(payment.CustomerId, payment.AppliesTo, payment.TotalAmount, alreadyAllocated, DateTime.Today),
            request.Allocations);

        var allocatedAtUtc = DateTime.UtcNow;
        foreach (var allocation in allocations)
        {
            allocation.StampAllocated(_currentUser, allocatedAtUtc);
            payment.Allocations.Add(allocation);
        }

        await _db.SaveChangesAsync();
        if (transaction != null)
            await transaction.CommitAsync();

        return await GetCreatedPaymentAsync(payment.Id);
    }

    public async Task<PaymentDetailResponse> ReverseAllocationAsync(int paymentId, int allocationId, string? reason)
    {
        var normalizedReason = NormalizeOptional(reason)
            ?? throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationReasonRequired, "El motivo es requerido");
        if (normalizedReason.Length > MaxReversalReasonLength)
            throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationReasonTooLong, $"El motivo no puede superar {MaxReversalReasonLength} caracteres", MaxReversalReasonLength);

        var allocation = await _db.PaymentAllocations
            .SingleOrDefaultAsync(item => item.Id == allocationId && item.PaymentId == paymentId)
            ?? throw new BusinessNotFoundException(BusinessErrorCodes.AllocationNotFound, "Imputación no encontrada");

        if (allocation.IsReversed)
            throw new PaymentAllocationValidationException(BusinessErrorCodes.AllocationAlreadyReversed, "La imputación ya está revertida");

        Reverse(allocation, normalizedReason, DateTime.Now);
        allocation.StampReversed(_currentUser, DateTime.UtcNow);
        await _db.SaveChangesAsync();

        return await GetCreatedPaymentAsync(paymentId);
    }

    private static void Reverse(PaymentAllocation allocation, string reason, DateTime reversedAt)
    {
        allocation.IsReversed = true;
        allocation.ReversedAt = reversedAt;
        allocation.ReversalReason = reason;
    }

        private async Task<long> AllocatePaymentNumberAsync(int branchId)
    {
        if (!_db.Database.IsRelational())
        {
            var sequence = await _db.BranchPaymentSequences.SingleOrDefaultAsync(item => item.BranchId == branchId);
            if (sequence == null)
            {
                sequence = new BranchPaymentSequence { BranchId = branchId, NextPaymentNumber = 1 };
                _db.BranchPaymentSequences.Add(sequence);
            }

            var number = sequence.NextPaymentNumber;
            sequence.NextPaymentNumber++;
            return number;
        }

        await _db.Database.ExecuteSqlInterpolatedAsync($"""
            IF NOT EXISTS (SELECT 1 FROM dbo.BranchPaymentSequences WITH (UPDLOCK, HOLDLOCK) WHERE BranchId = {branchId})
                INSERT INTO dbo.BranchPaymentSequences (BranchId, NextPaymentNumber) VALUES ({branchId}, 1)
            """);

        await using var command = _db.Database.GetDbConnection().CreateCommand();
        command.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            UPDATE dbo.BranchPaymentSequences
            SET NextPaymentNumber = NextPaymentNumber + 1
            OUTPUT INSERTED.NextPaymentNumber - 1
            WHERE BranchId = @branchId
            """;
        var branchIdParameter = command.CreateParameter();
        branchIdParameter.ParameterName = "@branchId";
        branchIdParameter.Value = branchId;
        command.Parameters.Add(branchIdParameter);

        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    private async Task<PaymentDetailResponse> GetCreatedPaymentAsync(int paymentId)
    {
        return await _queryService.GetByIdAsync(paymentId)
            ?? throw new BusinessRuleException(BusinessErrorCodes.PaymentNotRetrievable, "No se pudo recuperar el pago creado");
    }

    private static void ValidateRequest(CreatePaymentRequest request, string idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentIdempotencyKeyInvalid, "Idempotency-Key es requerido y no puede superar 128 caracteres");
        if (request.Details.Count == 0)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentMethodsRequired, "El pago debe incluir al menos una forma de pago");
        if (request.Details.Any(detail => detail.Amount <= 0))
            throw new BusinessRuleException(BusinessErrorCodes.PaymentAmountsNotPositive, "Todos los importes deben ser positivos");
        if (request.Details.Sum(detail => detail.Amount) <= 0)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentTotalNotPositive, "El total del pago debe ser positivo");
        if (request.PaymentDate == default)
            throw new BusinessRuleException(BusinessErrorCodes.PaymentDateRequired, "La fecha de pago es requerida");
    }

    private static AccountLineType ParseAppliesTo(string appliesTo)
    {
        if (string.Equals(appliesTo, "Billing", StringComparison.OrdinalIgnoreCase))
            return AccountLineType.Billing;
        if (string.Equals(appliesTo, "Budget", StringComparison.OrdinalIgnoreCase))
            return AccountLineType.Budget;

        throw new BusinessRuleException(BusinessErrorCodes.PaymentAppliesToInvalid, "AppliesTo debe ser Billing o Budget");
    }

    private static string CreateFingerprint(CreatePaymentRequest request)
    {
        var details = request.Details
            .Select(detail => $"{detail.PaymentMethodId}|{detail.Amount.ToString("0.00", CultureInfo.InvariantCulture)}|{NormalizeOptional(detail.Notes) ?? ""}")
            .OrderBy(detail => detail, StringComparer.Ordinal);
        var canonical = string.Join("\n", new[]
        {
            request.CustomerId.ToString(CultureInfo.InvariantCulture),
            request.BranchId.ToString(CultureInfo.InvariantCulture),
            request.PaymentDate.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            request.AppliesTo.Trim().ToUpperInvariant(),
            NormalizeOptional(request.Notes) ?? "",
            string.Join("\n", details)
        });

        // Allocation section is appended only when present so fingerprints of payments without allocations stay unchanged.
        if (request.Allocations is { Count: > 0 })
        {
            var allocations = request.Allocations
                .Select(allocation => $"{allocation.DocumentKind.Trim().ToUpperInvariant()}|{allocation.DocumentId.ToString(CultureInfo.InvariantCulture)}|{allocation.Amount.ToString("0.00########", CultureInfo.InvariantCulture)}")
                .OrderBy(allocation => allocation, StringComparer.Ordinal);
            canonical += "\nallocations\n" + string.Join("\n", allocations);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string? AppendVoidReason(string? description, string? reason)
        {
            var normalizedReason = NormalizeOptional(reason);
            if (normalizedReason == null)
                return description;

            var value = string.IsNullOrWhiteSpace(description)
                ? $"Anulación: {normalizedReason}"
                : $"{description} | Anulación: {normalizedReason}";
            return value.Length <= 200 ? value : value[..200];
        }
}

public sealed class PaymentIdempotencyConflictException : BusinessRuleException
{
    public PaymentIdempotencyConflictException()
        : base(BusinessErrorCodes.PaymentIdempotencyConflict, "Idempotency-Key ya fue usado con una solicitud diferente")
    {
    }
}
