using Microsoft.EntityFrameworkCore;
using SPC.API.Contracts.Payments;
using SPC.API.Data;
using SPC.Shared.Models;
using SPC.Shared.Errors;
using SPC.Shared.Settlement;

namespace SPC.API.Services;

public class PaymentQueryService : IPaymentQueryService
{
    private readonly SPCDbContext _db;

    public PaymentQueryService(SPCDbContext db) => _db = db;

    public async Task<PaymentDetailResponse?> GetByPaymentNumberAsync(long paymentNumber, int? customerId = null, int? branchId = null)
    {
        var query = DetailQuery().Where(payment => payment.PaymentNumber == paymentNumber);
        if (customerId.HasValue)
            query = query.Where(payment => payment.CustomerId == customerId.Value);
        if (branchId.HasValue)
            query = query.Where(payment => payment.BranchId == branchId.Value);

        var payments = await query.Take(2).ToListAsync();
        return payments.Count == 1 ? MapToDetail(payments[0]) : null;
    }

    public async Task<PaymentDetailResponse?> GetByIdAsync(int id)
    {
        var payment = await DetailQuery().SingleOrDefaultAsync(item => item.Id == id);
        return payment == null ? null : MapToDetail(payment);
    }

    public async Task<PaymentSearchResponse> SearchAsync(PaymentSearchRequest request)
    {
        const int maximumPageSize = 100;
        var requestedPage = request.Page ?? 1;
        var requestedPageSize = request.PageSize ?? 25;
        if (requestedPage < 1)
            throw new BusinessArgumentException(BusinessErrorCodes.PaymentSearchPageInvalid, "Page must be at least 1.");
        if (requestedPageSize < 1)
            throw new BusinessArgumentException(BusinessErrorCodes.PaymentSearchPageSizeInvalid, "PageSize must be at least 1.");
        if (requestedPage > int.MaxValue / Math.Min(requestedPageSize, maximumPageSize))
            throw new BusinessArgumentException(BusinessErrorCodes.PaymentSearchPageOutOfRange, "Page is outside the supported range.");
        var dateFrom = request.DateFrom?.Date;
        var dateTo = request.DateTo?.Date;
        if (!dateFrom.HasValue && !dateTo.HasValue)
        {
            dateFrom = DateTime.Today.AddDays(-29);
            dateTo = DateTime.Today;
        }
        if (dateFrom.HasValue && dateTo.HasValue && dateFrom.Value > dateTo.Value)
            throw new BusinessArgumentException(BusinessErrorCodes.PaymentSearchDateRangeInvalid, "DateFrom cannot be later than DateTo.");

        var status = request.Status?.Trim() ?? "All";
        if (!status.Equals("All", StringComparison.OrdinalIgnoreCase) &&
            !status.Equals("Active", StringComparison.OrdinalIgnoreCase) &&
            !status.Equals("Voided", StringComparison.OrdinalIgnoreCase))
            throw new BusinessArgumentException(BusinessErrorCodes.PaymentSearchStatusInvalid, "Status must be All, Active, or Voided.");

        var appliesTo = request.AppliesTo?.Trim();
        if (!string.IsNullOrEmpty(appliesTo) &&
            !appliesTo.Equals("Billing", StringComparison.OrdinalIgnoreCase) &&
            !appliesTo.Equals("Budget", StringComparison.OrdinalIgnoreCase))
            throw new BusinessArgumentException(BusinessErrorCodes.PaymentSearchAppliesToInvalid, "AppliesTo must be Billing or Budget.");

        IQueryable<Payment> query = _db.Payments.AsNoTracking();
        if (dateFrom.HasValue)
            query = query.Where(payment => payment.PaymentDate >= dateFrom.Value);
        if (dateTo.HasValue)
        {
            DateTime upperBound;
            try { upperBound = dateTo.Value.AddDays(1); }
            catch (ArgumentOutOfRangeException) { throw new ArgumentException("DateTo is outside the supported range."); }
            query = query.Where(payment => payment.PaymentDate < upperBound);
        }
        if (status.Equals("Active", StringComparison.OrdinalIgnoreCase)) query = query.Where(payment => !payment.IsVoided);
        if (status.Equals("Voided", StringComparison.OrdinalIgnoreCase)) query = query.Where(payment => payment.IsVoided);
        if (request.CustomerId.HasValue) query = query.Where(payment => payment.CustomerId == request.CustomerId.Value);
        if (request.BranchId.HasValue) query = query.Where(payment => payment.BranchId == request.BranchId.Value);
        if (request.PaymentNumber.HasValue) query = query.Where(payment => payment.PaymentNumber == request.PaymentNumber.Value);
        if (appliesTo?.Equals("Billing", StringComparison.OrdinalIgnoreCase) == true) query = query.Where(payment => payment.AppliesTo == AccountLineType.Billing);
        if (appliesTo?.Equals("Budget", StringComparison.OrdinalIgnoreCase) == true) query = query.Where(payment => payment.AppliesTo == AccountLineType.Budget);

        var totalCount = await query.CountAsync();
        var pageSize = Math.Min(requestedPageSize, maximumPageSize);
        var items = await query.OrderByDescending(payment => payment.PaymentDate).ThenByDescending(payment => payment.Id)
            .Skip((requestedPage - 1) * pageSize).Take(pageSize)
            .Select(payment => new PaymentSearchItemResponse
            {
                Id = payment.Id,
                BranchId = payment.BranchId,
                BranchName = payment.Branch == null ? "" : payment.Branch.Name,
                PaymentNumber = payment.PaymentNumber,
                PaymentDate = payment.PaymentDate,
                CustomerId = payment.CustomerId,
                CustomerName = payment.Customer == null ? "" : payment.Customer.CompanyName,
                TotalAmount = payment.TotalAmount,
                AppliesTo = payment.AppliesTo == AccountLineType.Billing ? "Billing" : "Budget",
                IsVoided = payment.IsVoided
            }).ToListAsync();

        return new PaymentSearchResponse { Items = items, TotalCount = totalCount, Page = requestedPage, PageSize = pageSize, DateFrom = dateFrom, DateTo = dateTo };
    }

    private IQueryable<Payment> DetailQuery() => _db.Payments
        .Include(payment => payment.Customer)
        .Include(payment => payment.Branch)
        .Include(payment => payment.Details)
            .ThenInclude(detail => detail.PaymentMethod)
        .Include(payment => payment.Allocations).ThenInclude(allocation => allocation.Invoice)
        .Include(payment => payment.Allocations).ThenInclude(allocation => allocation.DebitNote)
        .Include(payment => payment.Allocations).ThenInclude(allocation => allocation.Quote)
        .Include(payment => payment.Allocations).ThenInclude(allocation => allocation.InternalDebitNote)
        .AsSplitQuery();

    private static PaymentDetailResponse MapToDetail(Payment payment)
    {
        var allocatedAmount = payment.Allocations.Where(allocation => !allocation.IsReversed).Sum(allocation => allocation.Amount);
        var response = MapHeaderAndDetails(payment);
        response.Allocations = payment.Allocations.OrderBy(allocation => allocation.Id).Select(allocation => ToAllocationResponse(allocation)).ToList();
        response.AllocatedAmount = allocatedAmount;
        response.UnallocatedAmount = payment.IsVoided ? 0m : payment.TotalAmount - allocatedAmount;
        return response;
    }

    private static PaymentAllocationResponse ToAllocationResponse(PaymentAllocation allocation)
    {
        var parts = ReceivableDocumentParts.For(allocation);
        return new PaymentAllocationResponse
        {
            Id = allocation.Id,
            DocumentKind = allocation.DocumentKind.ToString(),
            DocumentId = allocation.DocumentId,
            DocumentDescription = ReceivableDocumentFormat.For(allocation),
            DocumentTypeCode = parts?.TypeCode ?? "",
            DocumentLetter = parts?.Letter,
            PointOfSale = parts?.PointOfSale,
            Number = parts?.Number ?? 0,
            Amount = allocation.Amount,
            AllocatedAt = allocation.AllocatedAt,
            IsReversed = allocation.IsReversed,
            ReversedAt = allocation.ReversedAt,
            ReversalReason = allocation.ReversalReason
        };
    }

    private static PaymentDetailResponse MapHeaderAndDetails(Payment payment) => new()
    {
        Id = payment.Id,
        BranchId = payment.BranchId,
        BranchName = payment.Branch?.Name ?? "",
        PaymentNumber = payment.PaymentNumber,
        PaymentDate = payment.PaymentDate,
        CustomerId = payment.CustomerId,
        CustomerName = payment.Customer?.CompanyName ?? "",
        CustomerCUIT = payment.Customer?.CUIT,
        TotalAmount = payment.TotalAmount,
        AppliesTo = payment.AppliesTo == AccountLineType.Billing ? "Billing" : "Budget",
        IsVoided = payment.IsVoided,
        AppliesToDescription = payment.AppliesToDescription,
        Details = payment.Details.OrderBy(detail => detail.LineNumber).Select(detail => new PaymentMethodLineResponse
        {
            Id = detail.Id,
            LineNumber = detail.LineNumber,
            PaymentMethodId = detail.PaymentMethodId,
            PaymentMethodCode = detail.PaymentMethod?.Code ?? "",
            PaymentMethodDescription = detail.PaymentMethod?.Description ?? "",
            Amount = detail.Amount,
            Notes = detail.Notes
        }).ToList()
    };
}
