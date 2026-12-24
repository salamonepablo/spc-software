# December 2026 — SPC 2.0

## Security Baseline T10 — SQLite documentation — 2026-12-21

- **Scope and files:** Clarify historical versus observed database configuration in `docs/adr/004-database-strategy.md` and `docs/deployment-security.md`; update `context/current_session.md` and this log. ADR-004 remains accepted historically, not formally replaced. The API configures SQL Server for both contexts but still references EF Core SQLite.
- **Temporary experiment:** In a scratch copy of commit `25b03af`, removing only the SQLite provider reference built and the NuGet audit reported no vulnerable packages. One isolated full-suite run had 912 passed, 2 LocalDB startup failures and 5 skipped; the same two tests passed separately on that one-line candidate after explicit authorization for temporary LocalDB databases. This was not a single all-green full suite; skipped tests did not pass. No original project code was changed.
- **Uncertainties:** Production and external users, the documented developer workflow, complete dependency reachability and a compatible patched native bundle remain unverified. An unrelated older LocalDB test database was preserved. The first restore printed a development-certificate initialization message; whether it changed the certificate store is unknown, and later runs disabled certificate generation.
- **Review and follow-up:** Security native review remains blocked by provider preparation failure, not approved; T8 runtime checks remain open. An initial Engram full rewrite was denied; a targeted update to observation 469 succeeded, while the full task mirror remains pending. No provider removal or release is claimed.
- **Validation:** Documentation-only change; source test-first and test suite are not applicable. See the task handoff for the documentation whitespace check and factual readback.

## Security Baseline T9 — 2026-12-19 (review blocked)

- **Scope:** Update security-sensitive dependencies with clear fixed versions: Identity.EntityFrameworkCore 10.0.16, Microsoft.OpenApi 2.7.5 and System.Security.Cryptography.Pkcs 9.0.21.
- **Files:** `SPC.API/SPC.API.csproj`, `docs/deployment-security.md`, `odd/tasks/security-baseline.md`.
- **Architectural impact:** No application behavior or SQL schema was intentionally changed; EF Core resolved to 10.0.16 while direct provider references remain 10.0.3. Test real deployment compatibility before release.
- **Validation:** Baseline audit listed multiple advisories; final audit retained SQLite only. Focused tests 80/80; full Release suite 914 passed, 5 skipped, 0 failed; independent focused tests 72/72 and build passed. The independent offline baseline could not restore Identity 10.0.3 and therefore did not independently verify its advisory comparison.
- **Review:** Native START failed with `candidate-owner-preparation-failed`; no lineage or mutation, automatic retry false. T9 remains open pending review; do not claim approval.
- **SQLite follow-up:** API config uses SQL Server and a bounded search found no `UseSqlite`, but EF Core SQLite is referenced; actual deployment use, complete dependency reachability and a compatible patched native bundle remain unverified. No removal or upgrade attempted.
- **Commit:** `0cca51d`; no push or merge. T7 review and T8 runtime checks remain pending.

## Security Baseline T7 — 2026-12-19 (review blocked)

- **Scope:** API CORS, trusted proxy forwarding, HTTPS/HSTS and generic errors; Web security headers, sensitive-response caching, proxy trust and configurable Data Protection key storage; production security documentation.
- **Files:** `SPC.API/Program.cs`, `SPC.API/Security/ApiHardening.cs`, API appsettings, `SPC.Web/Program.cs`, `SPC.Web/Security/Web*Extensions.cs`, `SPC.Web/Security/WebResponseHardening.cs`, `SPC.Tests/Integration/{ApiHardeningTests,WebHardeningTests}.cs`, `docs/{deployment-security,web-hardening}.md`, and `odd/tasks/security-baseline.md`.
- **Architectural impact:** API and Web request pipelines enforce security configuration; no domain or persistence migration changed. Production startup still applies migrations and therefore needs suitable DDL permissions; the deployment guide records this limitation.
- **Tests:** API RED 18 failures then GREEN 29/29; Web RED 6 failures then GREEN 8/8. Full Release suite on LocalDB: 914 passed, 5 skipped, 0 failed. Release solution build passed with existing warnings, including NuGet vulnerability advisories. Earlier suite attempts failed from an alternate output path and SQL localhost IPv6 connectivity.
- **Independent verification:** S7 reported met; an advisory remains for forwarded headers accepted with null peer IP when Web trusted proxies are configured. Real browser circuit/QR/CSP checks and restricted SQL cold-start remain unverified.
- **Review:** Native START failed for API and Web with `candidate-owner-preparation-failed`; provider unavailable, no lineage created, no mutation, no automatic retry. T7 remains open; no native review approval is claimed.
- **Commits:** `ddf3120` (API), `fbc1273` (Web), on `feature/security-baseline`; no push or merge.
- **Follow-ups:** Resolve provider preparation failure before applicable native review; complete T8 runtime checks. Preserve unrelated untracked files.

### 2026-12-23 — Security Baseline T8 (verification and fixes)

- **Scope:** Independent security verify of S1–S10, runtime check on Docker `SPC TEST` with a restricted SQL login and the Gentle Shell browser, and four security fixes selected by the user.
- **Files changed:** `SPC.Web/Security/{WebLoginService,WebSecurityEndpoints,WebResponseHardening,WebSecurityExtensions,CspNonce}.cs`, `SPC.Web/Components/{App,Layout/MainLayout,Layout/NavMenu,Pages/Account/ChangePassword}.razor`, `SPC.Web/wwwroot/js/nav-menu.js`, `SPC.API/Services/Security/{RefreshTokenStore,AuthService}.cs`, `SPC.Tests/Infrastructure/SPCWebApplicationFactory.cs`, new tests `WebLogoutTests`, `WebContentSecurityPolicyTests`, `RefreshTokenRotationConcurrencyTests`, `LoginEnumerationTests`, updated `AuthEndpointsTests`; `docs/security.md` (accepted risks).
- **Architectural impact:** No contract or schema change. CSP nonce stored per request in `HttpContext.Items`; refresh claim is a conditional update in a transaction; test Identity store moved from EF InMemory to SQLite in-memory.
- **Tests added/updated:** RED/GREEN per fix; full suite 932 passed / 5 skipped / 0 failed.
- **Validation:** Restricted-login cold start OK; browser checks (circuit, PDF proxy, 401 redirect, QR, CSP without violations, 404 nonce, logout revocation) OK; independent verify approved T8a/T8c/T8d and the T8b follow-up fix.
- **Commits:** `701aca0`, `2685976`, `80acb13`, `5907fc4`, `cba42c3` on `feature/security-baseline`; not pushed.
- **Follow-ups:** T7/T9 native review still blocked by the provider; Ventas may create vendedores (scope decision); Customers page English labels; per-object runtime grants; real SQL Server concurrency test for refresh rotation. Test data in `SPC TEST`: user `consulta.t8`, login `spc_runtime_t8`.

### 2026-12-23 — Security follow-ups T11/T12

- **Scope:** Real SQL Server regression test for refresh-token rotation; per-object runtime grants for the serving API.
- **Files changed:** `SPC.Tests/Integration/RefreshTokenRotationSqlServerTests.cs`, `scripts/sql/runtime-grants.sql`, `docs/deployment-security.md`, `docs/backlog.md`.
- **Architectural impact:** No application code change. Deployment guidance now ships a grants script; the runtime role holds object-level permissions only.
- **Tests added/updated:** One SQL Server integration test (skipped without `SPC_REMITO_TEST_CONNECTION`), RED proven with the claim predicate removed.
- **Validation:** Suite 939/0 with SQL Server; restricted-login cold start and authenticated flow on SPC TEST; native review approved with three advisories.
- **Commits:** `aee567b`, `f683474`, plus this log commit; pushed to `main`.
- **Follow-ups:** See `docs/backlog.md` (grants script hardening, scratch database cleanup on init failure, runtime proof of the remaining write grants, multi-language UI).

### 2026-12-23/24 — Multi-language UI (T1-T6) and password field usability

- **Scope:** Spanish (Argentina) default and English UI, per-user language, header selector, base and business screens, password field show/hide, strength and match feedback.
- **Files changed:** see `odd/tasks/i18n.md` (Log L6-L15); main areas `SPC.Web/Localization`, `SPC.Web/Resources/*.resx`, `SPC.Web/Components/**`, `SPC.Web/wwwroot/js/password-fields.js`, `SPC.Shared/Security/{SupportedLanguages,AuthErrorCodes}.cs`, Identity migration `AddUserPreferredLanguage`.
- **Architectural impact:** request localization with stored preference → culture cookie → Accept-Language → es-AR; per-group resource classes; additive `code` on auth/users API errors; printed documents stay Spanish.
- **Tests added/updated:** localization, resource parity, password fields, API error codes; suite 1169 passed / 6 skipped / 0 failed.
- **Validation:** native reviews approved for T1, T2, T3 (advisories folded into later tasks); browser checks for T1-T3 and T2b done; T4-T6 browser check pending.
- **Follow-ups:** T7, T8, T9 in the tracker; Gentle Shell Agents panel bug reported on issue #1446 (comment added).

### 2026-12-24 — Multi-language UI completed (T7, T7b, T8, T9)

- **Scope:** payments, current account, stock and users screens; business API error codes translated by the Web; printed documents pinned to es-AR; review follow-ups and README "Languages".
- **Architectural impact:** coded business exceptions in `SPC.Shared/Errors` (framework-free, subclass existing exceptions); additive `code`/`parameters` on business error responses and the 500 handler; per-group resources for every screen group.
- **Tests:** suite 1312 passed / 6 skipped / 0 failed.
- **Validation:** native reviews per commit (the full range exceeded the review context budget, so commits were split); browser verification of every screen in es-AR and en-US.
- **Follow-ups:** see `docs/backlog.md` (D2 document type descriptions, AuthService logger, customer field messages, Home accent, flaky LocalDB test).

### 2026-12-24 — Polish, gap analysis and document printing

- **Scope:** post-i18n polish (document type names by code, field messages, accents, logger, LocalDB test), legacy VB6 gap analysis (`docs/gap-analysis-vb6.md`), printing of invoices A/B, credit and debit notes and quotes, recovery of customer VAT condition and invoice sale condition in SPC TEST.
- **Dependencies:** QRCoder 1.8.1 (MIT) added to SPC.API in its own reviewed commit; no vulnerable packages reported.
- **Data:** SPC TEST backfill with backup table `dbo.Backup_20261224_TaxSalesCondition` (NULLs only, transactional).
- **Tests:** suite 1523 passed / 6 skipped / 0 failed.
- **Validation:** native reviews approved; browser/runtime checks with sample PDFs compared with the legacy.
- **Follow-ups:** see `docs/backlog.md` (accountant questions before ARCA, SPC.Migration build, printing edge cases); next feature: stock movements and consignments.
