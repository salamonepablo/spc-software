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

- [ ] T1 — S1: stable document type code in the API responses that carry document descriptions (receivables, allocations, payment detail, current account movements) and Web translation by code with fallback. Route: worker. Commit: —
- [ ] T2 — S2, S3, S4, S5: customer field messages, Home accents, flaky LocalDB test, AuthService logger and call-site tests, DTO convention comment. Route: worker. Commit: —
- [ ] T3 — S6: functional gap analysis against the legacy VB6 system. Route: explore (read-only). Commit: —

## Log

- L1 (user, 2026-12-24): "Dejemos todo fino, y cuando terminemos vemos comparado con el programa vb con que funcionalidad seguimos que nos esté faltando."
