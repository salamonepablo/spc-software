namespace SPC.Shared.Errors;

/// <summary>
/// Stable machine codes of the business API errors (customers, products, invoices, credit and debit notes, delivery
/// notes, quotes, payments, receivables, current account, auxiliary tables, stock and branches). The API keeps its
/// Spanish <c>error</c> text for backward compatibility and adds one of these as <c>code</c> (plus <c>parameters</c>
/// when the text holds values, and <c>codes</c>/<c>errorParameters</c> parallel to <c>errors</c>), so clients can
/// translate by code. Codes never change once released; the Web maps each one to a <c>BusinessErrorsResource</c> key
/// and the auth and users codes live in <c>SPC.Shared.Security.AuthErrorCodes</c>. See docs/api-errors.md.
/// </summary>
public static class BusinessErrorCodes
{
    /// <summary>Any business error without a more specific code.</summary>
    public const string Unexpected = "business.unexpected";

    // Customers.
    public const string CustomerNotFound = "customers.not_found";
    public const string CustomerSearchTermRequired = "customers.search_term_required";
    public const string CustomerNotFoundById = "customers.not_found_by_id";

    // Products.
    public const string ProductNotFound = "products.not_found";
    public const string ProductSearchTermRequired = "products.search_term_required";
    public const string ProductNotFoundById = "products.not_found_by_id";

    // Branches.
    public const string BranchNotFoundById = "branches.not_found_by_id";

    // Invoices.
    public const string InvoiceNotFound = "invoices.not_found";
    public const string InvoiceNotFoundOrAlreadyVoided = "invoices.not_found_or_already_voided";
    public const string InvoiceSearchTermRequired = "invoices.search_term_required";
    public const string InvoicePrintRequiresCae = "invoices.print_requires_cae";

    // Credit notes.
    public const string CreditNoteNotFound = "credit_notes.not_found";
    public const string CreditNoteNotFoundOrAlreadyVoided = "credit_notes.not_found_or_already_voided";
    public const string CreditNoteSearchTermRequired = "credit_notes.search_term_required";
    public const string CreditNoteInvoiceNotFound = "credit_notes.invoice_not_found";
    public const string CreditNoteInvoiceOtherCustomer = "credit_notes.invoice_other_customer";
    public const string CreditNotePrintRequiresCae = "credit_notes.print_requires_cae";

    // Debit notes.
    public const string DebitNoteNotFound = "debit_notes.not_found";
    public const string DebitNoteNotFoundOrAlreadyVoided = "debit_notes.not_found_or_already_voided";
    public const string DebitNoteSearchTermRequired = "debit_notes.search_term_required";
    public const string DebitNotePrintRequiresCae = "debit_notes.print_requires_cae";

    // Quotes.
    public const string QuoteNotFound = "quotes.not_found";
    public const string QuoteNotFoundOrAlreadyVoided = "quotes.not_found_or_already_voided";
    public const string QuoteSearchTermRequired = "quotes.search_term_required";
    public const string QuoteTotalNotPositive = "quotes.total_not_positive";

    // Delivery notes.
    public const string DeliveryNoteSearchRangeInvalid = "delivery_notes.search_range_invalid";
    public const string DeliveryNoteBranchRequired = "delivery_notes.branch_required";
    public const string DeliveryNoteBranchNotFound = "delivery_notes.branch_not_found";
    public const string DeliveryNoteSourceInvoiceNotFound = "delivery_notes.source_invoice_not_found";
    public const string DeliveryNoteSourceInvoiceVoided = "delivery_notes.source_invoice_voided";
    public const string DeliveryNoteLinesCopiedFromInvoice = "delivery_notes.lines_copied_from_invoice";
    public const string DeliveryNoteSourceInvoiceWithoutLines = "delivery_notes.source_invoice_without_lines";
    public const string DeliveryNoteCustomerNotFound = "delivery_notes.customer_not_found";
    public const string DeliveryNoteSalesRepNotFound = "delivery_notes.sales_rep_not_found";
    public const string DeliveryNoteInvalidProductsOrQuantities = "delivery_notes.invalid_products_or_quantities";
    public const string DeliveryNoteLinesRequired = "delivery_notes.lines_required";
    public const string DeliveryNoteSalesRepRequiredForStock = "delivery_notes.sales_rep_required_for_stock";
    public const string DeliveryNoteSalesRepWithoutWarehouse = "delivery_notes.sales_rep_without_warehouse";
    public const string DeliveryNoteStockMissing = "delivery_notes.stock_missing";
    public const string DeliveryNoteNumberNotPositive = "delivery_notes.number_not_positive";
    public const string DeliveryNoteNumberConflict = "delivery_notes.number_conflict";
    public const string DeliveryNoteNumberOrKeyInUse = "delivery_notes.number_or_key_in_use";
    public const string DeliveryNoteIdempotencyConflict = "delivery_notes.idempotency_conflict";
    public const string DeliveryNoteIdempotencyKeyInvalid = "delivery_notes.idempotency_key_invalid";
    public const string DeliveryNoteHeaderRequired = "delivery_notes.header_required";
    public const string DeliveryNoteQuantitiesNotPositive = "delivery_notes.quantities_not_positive";

    // Payments.
    public const string PaymentNotFound = "payments.not_found";
    public const string PaymentIdempotencyKeyRequired = "payments.idempotency_key_required";
    public const string PaymentIdempotencyKeyInvalid = "payments.idempotency_key_invalid";
    public const string PaymentIdempotencyConflict = "payments.idempotency_conflict";
    public const string PaymentCustomerIdRequired = "payments.customer_id_required";
    public const string PaymentCustomerNotFound = "payments.customer_not_found";
    public const string PaymentBranchNotFound = "payments.branch_not_found";
    public const string PaymentAppliesToInvalid = "payments.applies_to_invalid";
    public const string PaymentDualLineDisabled = "payments.dual_line_disabled";
    public const string PaymentMethodsInvalid = "payments.methods_invalid";
    public const string PaymentMethodsRequired = "payments.methods_required";
    public const string PaymentAmountsNotPositive = "payments.amounts_not_positive";
    public const string PaymentTotalNotPositive = "payments.total_not_positive";
    public const string PaymentDateRequired = "payments.date_required";
    public const string PaymentNotRetrievable = "payments.not_retrievable";
    public const string PaymentReceiptFormatInvalid = "payments.receipt_format_invalid";
    public const string PaymentSearchPageInvalid = "payments.search_page_invalid";
    public const string PaymentSearchPageSizeInvalid = "payments.search_page_size_invalid";
    public const string PaymentSearchPageOutOfRange = "payments.search_page_out_of_range";
    public const string PaymentSearchDateRangeInvalid = "payments.search_date_range_invalid";
    public const string PaymentSearchStatusInvalid = "payments.search_status_invalid";
    public const string PaymentSearchAppliesToInvalid = "payments.search_applies_to_invalid";

    // Payment allocations.
    public const string AllocationInvalid = "payments.allocation_invalid";
    public const string AllocationRequired = "payments.allocation_required";
    public const string AllocationPaymentVoided = "payments.allocation_payment_voided";
    public const string AllocationNotFound = "payments.allocation_not_found";
    public const string AllocationAlreadyReversed = "payments.allocation_already_reversed";
    public const string AllocationReasonRequired = "payments.allocation_reason_required";
    public const string AllocationReasonTooLong = "payments.allocation_reason_too_long";
    public const string AllocationKindInvalid = "payments.allocation_kind_invalid";
    public const string AllocationBillingLineTargets = "payments.allocation_billing_line_targets";
    public const string AllocationBudgetLineTargets = "payments.allocation_budget_line_targets";
    public const string AllocationDocumentNotFound = "payments.allocation_document_not_found";
    public const string AllocationDocumentOtherCustomer = "payments.allocation_document_other_customer";
    public const string AllocationDocumentVoided = "payments.allocation_document_voided";
    public const string AllocationDocumentRepeated = "payments.allocation_document_repeated";
    public const string AllocationAmountInvalid = "payments.allocation_amount_invalid";
    public const string AllocationExceedsBalance = "payments.allocation_exceeds_balance";
    public const string AllocationExceedsPayment = "payments.allocation_exceeds_payment";
    public const string DocumentHasActiveAllocations = "payments.document_has_active_allocations";

    // Receivables.
    public const string ReceivableKindInvalid = "receivables.kind_invalid";
    public const string ReceivableNotFound = "receivables.not_found";

    // Current account (the two guardrail codes are the ones the API always sent as <c>code</c>/<c>WarningCode</c>).
    public const string CurrentAccountCustomerNotFound = "current_account.customer_not_found";
    public const string CurrentAccountLineInvalid = "current_account.line_invalid";
    public const string CurrentAccountInitialBalanceNotAllowed = "current_account.initial_balance_not_allowed";
    public const string CurrentAccountInvalidRange = "INVALID_RANGE";
    public const string CurrentAccountLargeResult = "LARGE_RESULT";

    // Stock.
    public const string StockSearchTermRequired = "stock.search_term_required";
}
