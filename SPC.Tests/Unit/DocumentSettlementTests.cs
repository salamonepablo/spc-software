using FluentAssertions;
using SPC.Shared.Models;
using SPC.Shared.Settlement;

namespace SPC.Tests.Unit;

public class DocumentSettlementTests
{
    [Fact]
    public void Calculate_NewDocumentWithoutAllocations_IsPendingForItsNetTotal()
    {
        var result = DocumentSettlement.Calculate(total: 1000m, linkedCreditNotes: 0m, activeAllocations: 0m, isHistorical: false);

        result.NetTotal.Should().Be(1000m);
        result.Allocated.Should().Be(0m);
        result.Outstanding.Should().Be(1000m);
        result.Status.Should().Be(DocumentSettlementStatus.Pending);
    }

    [Fact]
    public void Calculate_LinkedCreditNotesAndAllocationsReduceOutstanding_IsPartial()
    {
        var result = DocumentSettlement.Calculate(total: 1000m, linkedCreditNotes: 200m, activeAllocations: 300m, isHistorical: false);

        result.NetTotal.Should().Be(800m);
        result.Outstanding.Should().Be(500m);
        result.Status.Should().Be(DocumentSettlementStatus.Partial);
    }

    [Fact]
    public void Calculate_AllocationsCoverNetTotal_IsPaid()
    {
        var result = DocumentSettlement.Calculate(total: 1000m, linkedCreditNotes: 200m, activeAllocations: 800m, isHistorical: false);

        result.Outstanding.Should().Be(0m);
        result.Status.Should().Be(DocumentSettlementStatus.Paid);
    }

    [Fact]
    public void Calculate_CreditNotesCoverWholeTotal_IsPaidWithZeroNetTotal()
    {
        var result = DocumentSettlement.Calculate(total: 1000m, linkedCreditNotes: 1200m, activeAllocations: 0m, isHistorical: false);

        result.NetTotal.Should().Be(0m);
        result.Outstanding.Should().Be(0m);
        result.Status.Should().Be(DocumentSettlementStatus.Paid);
    }

    [Fact]
    public void Calculate_HistoricalDocumentWithoutAllocations_IsUnknown()
    {
        var result = DocumentSettlement.Calculate(total: 1000m, linkedCreditNotes: 0m, activeAllocations: 0m, isHistorical: true);

        result.Outstanding.Should().Be(1000m);
        result.Status.Should().Be(DocumentSettlementStatus.Unknown);
    }

    [Fact]
    public void Calculate_HistoricalDocumentManuallyAllocated_FollowsNormalStatuses()
    {
        DocumentSettlement.Calculate(1000m, 0m, 400m, isHistorical: true).Status
            .Should().Be(DocumentSettlementStatus.Partial);
        DocumentSettlement.Calculate(1000m, 0m, 1000m, isHistorical: true).Status
            .Should().Be(DocumentSettlementStatus.Paid);
    }

    [Theory]
    [InlineData(AccountLineType.Billing, AllocatableDocumentKind.Invoice, true)]
    [InlineData(AccountLineType.Billing, AllocatableDocumentKind.DebitNote, true)]
    [InlineData(AccountLineType.Billing, AllocatableDocumentKind.Quote, false)]
    [InlineData(AccountLineType.Billing, AllocatableDocumentKind.InternalDebitNote, false)]
    [InlineData(AccountLineType.Budget, AllocatableDocumentKind.Quote, true)]
    [InlineData(AccountLineType.Budget, AllocatableDocumentKind.InternalDebitNote, true)]
    [InlineData(AccountLineType.Budget, AllocatableDocumentKind.Invoice, false)]
    [InlineData(AccountLineType.Budget, AllocatableDocumentKind.DebitNote, false)]
    public void CanAllocate_OnlyMatchingLineDocuments(AccountLineType line, AllocatableDocumentKind kind, bool expected)
    {
        DocumentSettlement.CanAllocate(line, kind).Should().Be(expected);
    }

    [Fact]
    public void ValidateAllocations_WithinPaymentAndDocumentBalances_HasNoErrors()
    {
        var errors = DocumentSettlement.ValidateAllocations(
            paymentTotal: 1000m,
            alreadyAllocated: 100m,
            requested: new[] { new AllocationCandidate(400m, 400m), new AllocationCandidate(500m, 900m) });

        errors.Should().BeEmpty();
    }

    [Fact]
    public void ValidateAllocations_SumExceedsUnallocatedPayment_IsRejected()
    {
        var errors = DocumentSettlement.ValidateAllocations(
            paymentTotal: 1000m,
            alreadyAllocated: 200m,
            requested: new[] { new AllocationCandidate(500m, 900m), new AllocationCandidate(301m, 900m) });

        errors.Should().ContainSingle().Which.Should().Be("La suma imputada (801.00) supera el saldo a cuenta del pago (800.00)");
    }

    [Fact]
    public void ValidateAllocations_AmountExceedsDocumentOutstanding_IsRejected()
    {
        var errors = DocumentSettlement.ValidateAllocations(
            paymentTotal: 1000m,
            alreadyAllocated: 0m,
            requested: new[] { new AllocationCandidate(300.01m, 300m) });

        errors.Should().ContainSingle().Which.Should().Be("El importe imputado (300.01) supera el saldo pendiente del comprobante (300.00)");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.001)]
    public void ValidateAllocations_NonPositiveOrMoreThanTwoDecimals_IsRejected(decimal amount)
    {
        var errors = DocumentSettlement.ValidateAllocations(
            paymentTotal: 1000m,
            alreadyAllocated: 0m,
            requested: new[] { new AllocationCandidate(amount, 900m) });

        errors.Should().Contain("Cada importe imputado debe ser positivo y tener como máximo 2 decimales");
    }

    [Fact]
    public void ValidateAllocationsDetailed_ReturnsCodesAndParameters_WithTheSameTextsAsValidateAllocations()
    {
        var candidates = new[] { new AllocationCandidate(120m, 100m), new AllocationCandidate(100m, 100m) };

        var detailed = DocumentSettlement.ValidateAllocationsDetailed(100m, 0m, candidates);

        detailed.Select(error => error.Code).Should().Equal(
            SPC.Shared.Errors.BusinessErrorCodes.AllocationExceedsBalance, SPC.Shared.Errors.BusinessErrorCodes.AllocationExceedsPayment);
        detailed[0].Parameters.Should().Equal("120.00", "100.00");
        detailed[1].Parameters.Should().Equal("220.00", "100.00");
        DocumentSettlement.ValidateAllocations(100m, 0m, candidates).Should().Equal(detailed.Select(error => error.Message));
    }

    [Fact]
    public void ValidateAllocationsDetailed_NonPositiveAmount_HasItsOwnCodeAndNoParameters()
    {
        var detailed = DocumentSettlement.ValidateAllocationsDetailed(100m, 0m, [new AllocationCandidate(0m, 100m)]);

        detailed.Should().ContainSingle().Which.Code.Should().Be(SPC.Shared.Errors.BusinessErrorCodes.AllocationAmountInvalid);
        detailed[0].Parameters.Should().BeEmpty();
        detailed[0].Message.Should().Be("Cada importe imputado debe ser positivo y tener como máximo 2 decimales");
    }
}
