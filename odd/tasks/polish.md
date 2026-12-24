# Polish after multi-language

Close the small open items left in `docs/backlog.md` after the i18n feature, then compare SPC 2.0 with the legacy VB6 system.
Started 2026-12-24. Read until `## Log`; `L1` is the original request.

## Specs

- S1 — Document type names shown in English mode: "En inglés, los nombres de comprobante que manda el sistema por detrás siguen en castellano: \"Factura A 0002-…\", \"Presupuesto 142303\", \"PG Pago\"." They must follow the user's language like the rest of the screen (the printed documents stay in Spanish).
- S2 — Customer form: "En el alta de clientes, el código postal y el límite de crédito se marcan en rojo cuando están mal, pero sin explicar por qué." Every invalid field shows its message in the user's language.
- S3 — "El título de inicio dice \"Sistema de Gestion\", sin tilde."
- S4 — "Una prueba automática falla de vez en cuando por la base local de pruebas." (`DocumentTypeMigrationValidationTests`, LocalDB).
- S5 — Review follow-ups from `odd/tasks/i18n.md` L21: the `AuthService` logger is required and the unmapped-Identity Warning is tested at the change-password and user-management call sites; the `Validation_MaxLength|{1}` convention is documented on the DTOs.
- S6 — After the polish: compare with the VB program to decide which missing functionality comes next.

## Tasks

- [x] T1 — S1: stable document type code in the API responses that carry document descriptions (receivables, allocations, payment detail, current account movements) and Web translation by code with fallback. Route: worker. Suite 1358/6/0. Commit: a0207df
- [x] T2 — S2, S3, S4, S5: customer field messages, Home accents, flaky LocalDB test, AuthService logger and call-site tests, DTO convention comment (comment moved to T4). Route: worker. Suite 1358/6/0. Commit: see git log (T2)
- [x] T4 — S1: T1 review follow-ups (L3): single source for document parts and descriptions, remove or complete `DocumentTypeCodes.For`, consistent empty marker, doc comment listing all codes, keep the API tooltip on current account badges; `Validation_MaxLength|{1}` comment on the DTOs; "Versión" accent on Home. Route: worker. Suite 1373/6/0. Commit: see git log (T4)
- [x] T3 — S6: functional gap analysis against the legacy VB6 system. Route: explore (read-only). Result in `docs/gap-analysis-vb6.md`. Commit: see git log (T3)

## Log

- L1 (user, 2026-12-24): "Dejemos todo fino, y cuando terminemos vemos comparado con el programa vb con que funcionalidad seguimos que nos esté faltando."
- L2 (T1 evidence, 2026-12-24): receivable and allocation responses add `DocumentTypeCode`, `DocumentLetter`, `PointOfSale`, `Number`; current account already had `DocumentTypeShortCode`, translated by `Movement_*`; Web `DocumentTypeTexts` with fallback. Browser check pending.
- L3 (native review, 2026-12-24): T1 approved (lineage `review-86000c064425d04a`) with advisories R2-001..R2-006 (unused codes and `DocumentTypeCodes.For`, duplicated dispatch with `ReceivableDocumentFormat`, invoice/debit note letter asymmetry, incomplete doc comment, null vs empty code) and R3-tooltip-overridden (current account badge title replaces the API tooltip). Opened T4.
- L4 (T3 evidence, 2026-12-24): gap analysis saved in `docs/gap-analysis-vb6.md`. Top gaps: ARCA/CAE electronic invoicing, printing invoices/notes/quotes, stock movements and consignments, suppliers/purchases/payment orders, sales VAT book and IIBB perceptions export. Next feature to be chosen by the user.
- L5 (T2 evidence, 2026-12-24): customer form messages for every validated field (and supplier code on products); Home "Sistema de Gestión"; `AuthService` logger required with call-site tests for change password and reset password; flaky test failure was `Cannot release the application lock ... '__EFMigrationsLock' because it is not currently held` (suspected dropped connection losing EF's session lock; not proven), mitigated with a non-parallel collection, fresh database per attempt and up to 3 retries only for that lock or connection errors (asserts unchanged). RED observed only for the Home accents.
- L6 (user, 2026-12-24): next feature after polish: "Imprimir facturas, notas y presupuestos".
- L7 (user, 2026-12-24): feature order after polish: "2, 3, 4, 1 en ese orden" = printing invoices/notes/quotes, then stock movements and consignments, then suppliers/purchases/payment orders, then ARCA electronic invoicing (CAE).
- L8 (T4 evidence, 2026-12-24): `ReceivableDocumentParts.Description()` is the single source of the Spanish description; `DocumentTypeCodes.For` removed; null as the only absence marker; `DocumentTypeTexts.MovementTooltip` keeps descriptive API tooltips and translates plain names; DTO `{1}` comments; "Versión"; non-UTF-8 test literal fixed (only one in SPC.Tests). Parent removed the now-unused description methods from `ReceivableDocumentFormat` (only `TryParseKind` stays). Edge case: an invoice with empty `InvoiceType` now reads "Factura 0001-…" without a double space.
- L9 (native reviews, 2026-12-24): T2 range approved (lineage `review-1a1ce445ce3d52ae`, advisory R3-mojibake-inlinedata fixed in T4); T4 approved (`review-b009793c870df7fc`) with minor advisories recorded in docs/backlog.md. Feature closed and merged into main.
