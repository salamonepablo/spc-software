# Security Baseline — SPC 2.0

Add authentication, authorization, auditing and hardening to SPC 2.0 before production. Today the API has no authentication, CORS allows any origin, the browser calls the API directly for PDFs, and no action records who performed it.
Branch `feature/security-baseline` stacked on `feature/document-printing` (`0524f83`) so the receipt PDF is protected too. Read until `## Log`; the Log holds the user's verbatim decisions.

## Specs

- **S1 — Why now.** User: "en cuánto a la seguridad que estamos teniendo en cuenta? no avanzamos mucho sin pensar en ello?, vamos a querer subir a producción y tenemos que tocar todo el sistema." and "Si, sin dudas después va a ser peor."
- **S2 — Login with own users.** User: "Hoy el vb6 no tiene login, yo lo haría con windows pero no se si tienen usr y pwd, pero sería lo mejor un oauth con el logueo de windows serio. No se vos que opinás. Pero dudo que tengan (Active Directory), si no vamos usr. Pwd fuerte y la posibilidad de 2 FA pero que no se lo pida cada vez que entren, no se, les quiero dar seguridad pero no complicarles la vida." Microsoft 365: "No / no sé". Users are ASP.NET Core Identity accounts stored by the API; no self-registration (only Admin creates users). Strong password: minimum 12 characters with upper, lower and digit; lockout after 5 failed attempts for 15 minutes. The design must allow adding an external OpenID Connect provider (Microsoft Entra ID) later without reworking users.
- **S3 — Optional 2FA.** User: "Opcional para todos". Any user may enable TOTP (authenticator app, QR code) and receives recovery codes; once enabled, login asks for the code unless the device is remembered: "que no se lo pida cada vez que entren" → "recordar este equipo" for 30 days. Admin can reset a user's 2FA.
- **S4 — Roles.** User: "Admin / Ventas / Consulta". Consulta: read-only (all GET). Ventas: Consulta plus creating, voiding and allocating documents, payments, delivery notes, customers, products and stock movements. Admin: everything plus user management. Every API endpoint requires an authenticated user by default (fallback policy); write endpoints require Ventas or Admin; user management requires Admin. Unauthenticated → 401, insufficient role → 403, with no data change.
- **S5 — Sessions.** Web login on server-rendered pages (cookie, HttpOnly, Secure, SameSite=Lax, antiforgery); the Web calls the API with a short-lived bearer access token (15 minutes) renewed with a rotating refresh token; idle Web session ends after 8 hours; logout revokes the refresh token. The browser never calls the API directly: PDF links go through Web endpoints that require the same session.
- **S6 — Audit.** Creating, voiding, allocating and reversing records store the acting user (id and user name) and UTC timestamp: payments, payment allocations, invoices, credit notes, debit notes, quotes and delivery notes. Existing rows keep null (unknown, legacy).
- **S7 — Hardening.** CORS limited to configured Web origins; API HTTPS redirection and HSTS outside Development; generic error responses (no stack traces) outside Development; rate limit on login; security headers on the Web; Swagger only in Development; secrets only from environment/user-secrets; documented least-privilege SQL login (no `sa`) for production.
- **S8 — First admin.** On first start with no users, an Admin is created from configuration/environment (user name + initial password) and must change the password on first login; the bootstrap does nothing once any user exists.

## Tasks

- [ ] T1 — S2, S4, S8: Identity persistence (separate `IdentityDbContext`, schema `auth`, own migrations), `ApplicationUser` (optional `SalesRepId`, `MustChangePassword`), roles seed, password/lockout policy, first-admin bootstrap. Route: gentle-ai-worker. Commit: —
- [ ] T2 — S2, S3, S5, S7: API auth endpoints (login, 2FA verify, recovery code, refresh, logout, change password, 2FA enroll/disable), JWT access + rotating refresh tokens, remembered-device token, login rate limit. Route: gentle-ai-worker. Commit: —
- [ ] T3 — S4: authorization policies, fallback policy, per-endpoint role requirements, test auth handler in `SPCWebApplicationFactory`, 401/403 matrix tests. Route: gentle-ai-worker. Commit: —
- [ ] T4 — S3, S4: Admin user management API (create, disable, reset password, set role, reset 2FA). Route: gentle-ai-worker. Commit: —
- [ ] T5 — S3, S4, S5: Web login/2FA/logout/change-password/2FA setup pages, token forwarding handler, PDF proxy endpoints, authorized routes, role-based UI, users admin page. Route: gentle-ai-worker. Commit: —
- [ ] T6 — S6: audit columns and capture in command services, migration. Route: gentle-ai-worker. Commit: —
- [ ] T7 — S7: hardening (CORS, HTTPS/HSTS, error handling, headers, SQL least-privilege doc). Route: gentle-ai-worker. Commit: —
- [ ] T8 — All: independent verify (high risk: security), runtime check on SPC TEST with ego, docs, session logs. Route: gentle-ai-verify + inline. Commit: —

## Log

- L1 (2026-11-04, user): "en cuánto a la seguridad que estamos teniendo en cuenta? no avanzamos mucho sin pensar en ello?, vamos a querer subir a producción y tenemos que tocar todo el sistema."
- L2 (user): "2 -  Hoy el vb6 no tiene login, yo lo haría con windows pero no se si tienen usr y pwd, pero sería lo mejor un oauth con el logueo de windows serio. No se vos que opinás. Pero dudo que tengan (Active Directory), si no vamos usr. Pwd fuerte y la posibilidad de 2 FA pero que no se lo pida cada vez que entren, no se, les quiero dar seguridad pero no complicarles la vida.  1 -  Si, sin dudas después va a ser peor."
- L3 (user answers): Microsoft 365 "No / no sé"; 2FA "Opcional para todos"; roles "Admin / Ventas / Consulta".
- L4 (parent design): Identity owned by the API (Clean Architecture: data owner), Web acts as BFF with cookie session and server-side bearer tokens; parameters chosen by the parent (12-char password, lockout 5/15 min, access token 15 min, idle 8 h, remembered device 30 days) are adjustable via configuration.
- L5 (exploration): Web is Blazor Server interactive per page (no static SSR page yet); `ApiService` typed HttpClient to `ApiSettings:BaseUrl`; browser calls API directly only for PDF links (`ApiService.cs:455-472`, `Remitos/Detail.razor:14`, `Payments/Detail.razor:24-25`); API CORS `AllowAnyOrigin` (`Program.cs:70-74`), no HTTPS redirect; 12 endpoint files, `AuxiliaryTablesEndpoints` maps routes without a group, `SucursalesEndpoints` unused; `SPCDbContext : DbContext` with `Migrate()` at startup except environment "Testing"; tests share `SPC.Tests/Infrastructure/SPCWebApplicationFactory.cs` (16 integration classes); `SalesRep` is the only user-like entity.
