# Payment Allocations — SPC 2.0

Allocate customer payments to receivable documents (imputación de pagos a comprobantes) in SPC 2.0: L1 payments to Invoices and Debit Notes, L2 payments to Quotes and Internal Debit Notes.
Branch `feature/payment-allocations` from `main` `984a208`. Read until `## Log`; the Log holds the user's verbatim decisions.

## Specs

- **S1 — Allocatable documents.** User: "L1 a Facturas y ND, L2 a Presupuestos y NDI". A `Billing` (L1) payment may be allocated only to Invoices and Debit Notes; a `Budget` (L2) payment only to Quotes and Internal Debit Notes. The document must belong to the payment's customer, must not be voided, and the line must match; anything else is rejected with a validation error and no changes.
- **S2 — Allocation is optional; ledger unchanged.** User: "pueden que un pago no cancele ninguna factura que también lo permita y afecta solamente a la cuenta corriente del cliente, ya sea L1 o L2 según corresponda". Creating a payment with zero allocations keeps today's behavior. Allocating (at creation or later) never posts a current-account movement: the payment's existing single aggregate movement on its line remains the only ledger effect.
- **S3 — Partial, multi-document, remainder on account.** User: "Parcial, multi-factura, con saldo a cuenta (Recomendado)" — "Un pago puede cubrir varias facturas, cada una parcial o total; lo que sobra queda como 'a cuenta' y se puede imputar después." Each allocation amount is > 0 with 2 decimals; the sum of a payment's active allocations is ≤ the payment total; each allocation is ≤ the document's outstanding balance at that moment. Unallocated amount = payment total − active allocations. Rejected requests leave payments, allocations and movements unchanged.
- **S4 — Later allocation.** The unallocated remainder of an active (non-voided) payment can be allocated later to eligible documents under the same S1/S3 rules, with no ledger movement (S2).
- **S5 — Document outstanding balance and status.** User: "Saldo factura = Total − NC vinculadas activas − imputaciones activas." (NC linkage applies to Invoices; Debit Notes, Quotes and Internal Debit Notes: Total − active allocations.) Status: Pending (no active allocation, balance = net total), Partial (0 < balance < net total), Paid (balance = 0). Historical documents — user: "\"Sin determinar\" (Recomendado)" — "Quedan como 'histórica sin imputar': no aparecen como pendientes ni pagadas hasta que alguien les impute algo a mano. No se inventa nada." Documents existing before this feature are marked historical/unknown; while they have no active allocation their status is Unknown and they are excluded from pending lists unless explicitly requested; once manually allocated they follow the normal statuses.
- **S6 — Branches.** User: "Sí, cualquier sucursal del cliente" — "La cuenta corriente es por cliente; la sucursal del pago no restringe la imputación."
- **S7 — Voiding a payment.** Voiding a payment reverses all of its active allocations atomically with the existing compensating movement; allocations are marked reversed, never deleted.
- **S8 — Voiding an allocated document.** User: "Bloquear (Recomendado)" — "No deja anular hasta que se desimputen los pagos; es explícito y evita sorpresas." Voiding an Invoice, Debit Note, Quote or Internal Debit Note that has active allocations is rejected with a clear error and no changes.
- **S9 — Manual reversal.** User: "Sí, con motivo y sin borrar (Recomendado)" — "Se marca la imputación como revertida, con su motivo y fecha; queda la trazabilidad y el importe vuelve a 'a cuenta'." Reason is required; reversing an already reversed allocation is rejected.
- **S10 — Web.** Payment creation lets the user pick the customer's eligible documents for the chosen line with an amount per document and shows the remainder on account; the invoice "Registrar pago" preload can preselect its document. Payment detail lists allocations (active/reversed with reason) and the unallocated amount, and allows allocating the remainder and reversing an allocation. Document detail shows its outstanding balance/status.

## Tasks

- [ ] T1 — S1, S3, S5: `PaymentAllocation` entity, historical-settlement marker on the four documents, EF config + migration (existing rows marked historical), pure settlement calculator with unit tests. Route: inline. Commit: —
- [ ] T2 — S1-S6: API create-with-allocations, pending/eligible documents query with balances and statuses. Route: inline. Commit: —
- [ ] T3 — S4, S7, S9: later allocation endpoint, manual reversal endpoint, payment void reverses allocations. Route: inline. Commit: —
- [ ] T4 — S8: block voiding allocated Invoices, Debit Notes, Quotes and Internal Debit Notes. Route: inline. Commit: —
- [ ] T5 — S10: Web payment create/detail allocations UI, invoice preload, document balance display. Route: inline. Commit: —
- [ ] T6 — All: builds, full suite, runtime check against verified SQL Server `SPC TEST`, session logs, review per RDD. Route: inline + verify if high risk. Commit: —

## Log

- L1 (2026-11-03, user): "hola buenas noches, donde habíamos dejado el proyecto?, quiero seguir avanzando si se puede" → chose "Imputación de pagos a facturas (recomendado)".
- L2 (user answers, round 1): Comprobantes: "La opción 2 L1 a Facturas y ND, L2 a Presupuestos y NDI y pueden que un pago no cancele ninguna factura que también lo permita y afecta solamente a la cuenta corriente del cliente, ya sea L1 o L2 según corresponda". Forma: "Parcial, multi-factura, con saldo a cuenta (Recomendado)". Histórico: "\"Sin determinar\" (Recomendado)". Sucursales: "Sí, cualquier sucursal del cliente".
- L3 (user answers, round 2): Anular factura: "Bloquear (Recomendado)". Desimputar: "Sí, con motivo y sin borrar (Recomendado)". NC vinculada: "Sí, automáticamente (Recomendado)".
- L4 (exploration): No allocation data exists in the legacy Access export; Payment has no document link; current-account movements store no document id. Integration tests use EF InMemory (no relational transaction/concurrency coverage).
- L5 (risk): Migration adds tables/columns and marks existing documents historical (item 1, reversible via down migration); voiding rules change for existing commands (item 3, requested). Concurrent over-allocation needs a serializable transaction (item 4), not provable on InMemory.
