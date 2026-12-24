# Business API error codes

Every business error response of the API (customers, products, invoices, credit and debit notes, delivery notes,
quotes, payments and allocations, receivables, current account, auxiliary tables, stock and branches) carries, next to
the Spanish `error` text it has always had, a stable `code` and, when the text holds values, `parameters`.
Status codes, field names and Spanish texts are unchanged: the change is purely additive.

```json
{ "error": "Customer 7 no encontrado", "code": "customers.not_found_by_id", "parameters": ["7"] }
```

- `code`: stable identifier (`area.snake_case`). Codes never change once released. Constants live in
  `SPC.Shared/Errors/BusinessErrorCodes.cs`; domain and application code raises them with
  `BusinessRuleException`, `BusinessNotFoundException` or `BusinessArgumentException` (`SPC.Shared/Errors`), which keep the
  Spanish message and derive from the exception types the API always threw.
- `parameters`: positional values of the text (`{0}`, `{1}`), as strings and culture independent. Amounts are decimals
  with two places (`"1234.50"`); the Web formats them with the user's language. Omitted when the text has no values.
- A list of errors (payment allocation rules) also has `errors` (Spanish texts, as before), `codes` and
  `errorParameters`, parallel to `errors`. With one error `code`/`parameters` are that error's; with several, `code` is
  `payments.allocation_invalid` and `error` joins the texts with `; `.
- Any other exception without a code is answered with `business.unexpected` and its message untouched. The generic
  500 handler of `SPC.API/Security/ApiHardening.cs` answers `{"error":"An unexpected error occurred.","code":"business.unexpected"}`
  (the same status and `error` text as before, plus the code).
- The current account guardrails keep the codes they always had (`INVALID_RANGE` in the rejected range response's `code`,
  `LARGE_RESULT` in `warningCode`).

The Web translates by code from `SPC.Web/Resources/BusinessErrorsResource.resx` (Spanish) and `.en.resx` (English), keyed
`ApiError_<code with dots as underscores>`, and shows the API text when the code is missing or unknown. A unit test fails
if a constant has no text in both files. The Spanish texts below are the Web's; where the API text was English or mixed
("Invoice not found") the Web shows Spanish.

The auth and users codes (`auth.*`) are listed in [security.md](security.md#error-codes-apiauth-apiusers).

## Customers

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `customers.not_found` | Cliente no encontrado | - |
| `customers.search_term_required` | Debe proporcionar un nombre para buscar | - |
| `customers.not_found_by_id` | Cliente {0} no encontrado | `{0}` customer id |

## Products

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `products.not_found` | Producto no encontrado | - |
| `products.search_term_required` | Debe proporcionar una descripción | - |
| `products.not_found_by_id` | Producto {0} no encontrado | `{0}` product id |

## Branches

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `branches.not_found_by_id` | Sucursal {0} no encontrada | `{0}` branch id |

## Invoices

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `invoices.not_found` | Factura no encontrada | - |
| `invoices.not_found_or_already_voided` | Factura no encontrada o ya anulada | - |
| `invoices.search_term_required` | Debe proporcionar un término de búsqueda | - |
| `invoices.print_requires_cae` | No se puede imprimir la factura: no tiene CAE. | - |

## Credit notes

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `credit_notes.not_found` | Nota de crédito no encontrada | - |
| `credit_notes.not_found_or_already_voided` | Nota de crédito no encontrada o ya anulada | - |
| `credit_notes.search_term_required` | Debe proporcionar un término de búsqueda | - |
| `credit_notes.invoice_not_found` | Factura {0} no encontrada | `{0}` invoice id |
| `credit_notes.invoice_other_customer` | La factura no pertenece al cliente especificado | - |
| `credit_notes.print_requires_cae` | No se puede imprimir la nota de crédito: no tiene CAE. | - |

## Debit notes

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `debit_notes.not_found` | Nota de débito no encontrada | - |
| `debit_notes.not_found_or_already_voided` | Nota de débito no encontrada o ya anulada | - |
| `debit_notes.search_term_required` | Debe proporcionar un término de búsqueda | - |
| `debit_notes.print_requires_cae` | No se puede imprimir la nota de débito: no tiene CAE. | - |

## Quotes

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `quotes.not_found` | Presupuesto no encontrado | - |
| `quotes.not_found_or_already_voided` | Presupuesto no encontrado o ya anulado | - |
| `quotes.search_term_required` | Debe proporcionar un término de búsqueda | - |
| `quotes.total_not_positive` | El total del presupuesto debe ser mayor a cero | - |

## Delivery notes

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `delivery_notes.search_range_invalid` | La fecha desde no puede ser posterior a la fecha hasta | - |
| `delivery_notes.branch_required` | La sucursal es obligatoria | - |
| `delivery_notes.branch_not_found` | La sucursal no existe o está inactiva | - |
| `delivery_notes.source_invoice_not_found` | La factura de origen no existe | - |
| `delivery_notes.source_invoice_voided` | No se puede crear un remito desde una factura anulada | - |
| `delivery_notes.lines_copied_from_invoice` | Las líneas se copian íntegramente desde la factura | - |
| `delivery_notes.source_invoice_without_lines` | La factura no tiene líneas para copiar | - |
| `delivery_notes.customer_not_found` | El cliente no existe o está inactivo | - |
| `delivery_notes.sales_rep_not_found` | El vendedor no existe o está inactivo | - |
| `delivery_notes.invalid_products_or_quantities` | Hay productos inválidos o cantidades no positivas | - |
| `delivery_notes.lines_required` | El remito debe incluir al menos una línea | - |
| `delivery_notes.sales_rep_required_for_stock` | Se requiere vendedor para ajustar stock | - |
| `delivery_notes.sales_rep_without_warehouse` | El vendedor no tiene depósito activo asociado | - |
| `delivery_notes.stock_missing` | No existe stock para producto {0} en depósito {1} | `{0}` product id; `{1}` warehouse id |
| `delivery_notes.number_not_positive` | El número de remito debe ser positivo | - |
| `delivery_notes.number_conflict` | El número de remito ya existe para la sucursal seleccionada | - |
| `delivery_notes.number_or_key_in_use` | El número de remito o la clave de idempotencia ya fue utilizado | - |
| `delivery_notes.idempotency_conflict` | Idempotency-Key ya fue usado con una solicitud diferente | - |
| `delivery_notes.idempotency_key_invalid` | Idempotency-Key es requerido y admite hasta 128 caracteres | - |
| `delivery_notes.header_required` | Sucursal, cliente y fecha son obligatorios | - |
| `delivery_notes.quantities_not_positive` | Las cantidades deben ser positivas | - |

## Payments and payment allocations

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `payments.not_found` | Pago no encontrado | - |
| `payments.idempotency_key_required` | Idempotency-Key es requerido | - |
| `payments.idempotency_key_invalid` | Idempotency-Key es requerido y no puede superar 128 caracteres | - |
| `payments.idempotency_conflict` | Idempotency-Key ya fue usado con una solicitud diferente | - |
| `payments.customer_id_required` | customerId es requerido | - |
| `payments.customer_not_found` | Cliente {0} no encontrado o inactivo | `{0}` customer id |
| `payments.branch_not_found` | Sucursal {0} no encontrada o inactiva | `{0}` branch id |
| `payments.applies_to_invalid` | AppliesTo debe ser Billing o Budget | - |
| `payments.dual_line_disabled` | La Línea 2 requiere la capacidad DualLineCurrentAccount habilitada | - |
| `payments.methods_invalid` | Una o más formas de pago no son válidas o están inactivas | - |
| `payments.methods_required` | El pago debe incluir al menos una forma de pago | - |
| `payments.amounts_not_positive` | Todos los importes deben ser positivos | - |
| `payments.total_not_positive` | El total del pago debe ser positivo | - |
| `payments.date_required` | La fecha de pago es requerida | - |
| `payments.not_retrievable` | No se pudo recuperar el pago creado | - |
| `payments.receipt_format_invalid` | format debe ser Official o X | - |
| `payments.search_page_invalid` | La página debe ser al menos 1 | - |
| `payments.search_page_size_invalid` | El tamaño de página debe ser al menos 1 | - |
| `payments.search_page_out_of_range` | La página está fuera del rango admitido | - |
| `payments.search_date_range_invalid` | La fecha desde no puede ser posterior a la fecha hasta | - |
| `payments.search_status_invalid` | El estado debe ser All, Active o Voided | - |
| `payments.search_applies_to_invalid` | AppliesTo debe ser Billing o Budget | - |
| `payments.allocation_invalid` | La imputación no es válida | - |
| `payments.allocation_required` | Debe indicar al menos una imputación | - |
| `payments.allocation_payment_voided` | El pago está anulado | - |
| `payments.allocation_not_found` | Imputación no encontrada | - |
| `payments.allocation_already_reversed` | La imputación ya está revertida | - |
| `payments.allocation_reason_required` | El motivo es requerido | - |
| `payments.allocation_reason_too_long` | El motivo no puede superar {0} caracteres | `{0}` maximum length |
| `payments.allocation_kind_invalid` | Tipo de comprobante no válido: {0} | `{0}` the document kind sent |
| `payments.allocation_billing_line_targets` | Un pago de Línea 1 solo puede imputarse a Facturas y ND | - |
| `payments.allocation_budget_line_targets` | Un pago de Línea 2 solo puede imputarse a Presupuestos y NDI | - |
| `payments.allocation_document_not_found` | Comprobante no encontrado | - |
| `payments.allocation_document_other_customer` | El comprobante no pertenece al cliente del pago | - |
| `payments.allocation_document_voided` | El comprobante está anulado | - |
| `payments.allocation_document_repeated` | El comprobante está repetido en la imputación | - |
| `payments.allocation_amount_invalid` | Cada importe imputado debe ser positivo y tener como máximo 2 decimales | - |
| `payments.allocation_exceeds_balance` | El importe imputado ({0}) supera el saldo pendiente del comprobante ({1}) | `{0}` allocated amount (decimal, 2 places); `{1}` document outstanding balance (decimal, 2 places) |
| `payments.allocation_exceeds_payment` | La suma imputada ({0}) supera el saldo a cuenta del pago ({1}) | `{0}` allocated total (decimal, 2 places); `{1}` payment unallocated balance (decimal, 2 places) |
| `payments.document_has_active_allocations` | No se puede anular: el comprobante tiene pagos imputados. Desimpute los pagos primero. | - |

## Receivables

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `receivables.kind_invalid` | Tipo de comprobante no válido: {0} | `{0}` the document kind sent |
| `receivables.not_found` | Comprobante no encontrado | - |

## Current account

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `current_account.customer_not_found` | Cliente no encontrado | - |
| `current_account.line_invalid` | El filtro 'line' debe ser 1 (Billing) o 2 (Budget) | - |
| `current_account.initial_balance_not_allowed` | El cliente {0} ya tiene movimientos. No se puede establecer el saldo inicial. | `{0}` customer id |
| `INVALID_RANGE` | La fecha hasta debe ser mayor o igual a la fecha desde | - |
| `LARGE_RESULT` | La búsqueda devuelve {0} movimientos y puede demorar o generar un historial muy extenso. | `{0}` not sent: the number of movements is the response's `totalCount` |

## Stock

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `stock.search_term_required` | Debe proporcionar un término de búsqueda | - |

## Generic

| Code | Meaning (Spanish text) | Parameters |
| --- | --- | --- |
| `business.unexpected` | No se pudo completar la operación. Intente nuevamente. | - |

