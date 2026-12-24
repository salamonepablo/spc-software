# Current Session Context

**Last Updated:** 2026-12-24
**Branch:** feature/security-baseline
**Version:** 1.0.0
**Latest feature:** Security baseline T8 verified on SPC TEST (browser + restricted SQL login) with four security fixes; T7/T9 native review still blocked by provider preparation failure. See `odd/tasks/security-baseline.md` and `context/session_2026-12.md`.

## Document printing — 2026-12-24 (done, merged to main)

- Tracker `odd/tasks/document-printing.md`: invoice A/B, credit and debit notes (A4, ORIGINAL + DUPLICADO, CAE, AFIP QR via QRCoder 1.8.1, no printing without CAE) and quote (legacy template); print buttons and `/print/*` proxy routes. Invoice A prints `IncludedVAT` when `VATAmount` is 0 (migrated data); Ley 27.618 legend for Monotributo customers. Suite 1523 passed / 6 skipped / 0 failed; native reviews approved.
- SPC TEST backfill: customer VAT condition and invoice sale condition recovered from the legacy CSVs (backup `dbo.Backup_20261224_TaxSalesCondition`, script `scripts/sql/data-fixes/2026-12-24-backfill-tax-and-sales-condition.sql`).
- SPC 2.0 has no ARCA connection; nothing was ever sent to ARCA. Point of sale printed: the branch's (2/5), unlike the legacy's 4 — confirm with the accountant before ARCA (see docs/backlog.md).
- Next in the agreed order (`docs/gap-analysis-vb6.md`): stock movements and consignments.

## Post-i18n polish and gap analysis — 2026-12-24 (done, merged to main)

- Tracker `odd/tasks/polish.md`: document type names translated by code (English mode no longer shows "Factura", "Presupuesto", "PG Pago"), customer/product field messages, Home accents, AuthService logger required, LocalDB migration test stabilized, single source for document descriptions. Suite 1373 passed / 6 skipped / 0 failed; native reviews approved.
- `docs/gap-analysis-vb6.md`: legacy VB6 vs SPC 2.0. Agreed order: 1) printing invoices, notes and quotes; 2) stock movements and consignments; 3) suppliers, purchases and payment orders; 4) ARCA electronic invoicing.

## Multi-language UI (i18n) — 2026-12-23/24 (done, merged to main)

- Tracker `odd/tasks/i18n.md` (S1-S7, T1-T9 all done). Spanish (Argentina) default and English, per-user language with top-right selector, every screen translated, auth/users and business API errors carry stable codes translated by the Web (`docs/api-errors.md`), printed documents pinned to Spanish/es-AR (legal reasons in L5), password fields with eye/strength/match.
- Suite 1312 passed / 6 skipped / 0 failed. Native reviews approved per commit (L19, L21); browser verification in both languages (L16, L22).
- Open items in `docs/backlog.md`: D2 document type descriptions from the API stay Spanish in English mode; AuthService logger required + call-site tests; customer form messages for postal code/credit limit; Home title accent; flaky `DocumentTypeMigrationValidationTests` on LocalDB cold start.
- Local run: `dotnet user-secrets --id SPC.API` holds the restricted connection string and JWT key; `docker start sql-spc`, then `dotnet run` in SPC.API and SPC.Web.

## Security follow-ups T11/T12 — 2026-12-23

- T11 `aee567b`: SQL Server integration test for concurrent refresh rotation (scratch database per run, 20 iterations, proven RED without the claim predicate). Suite 939/0 with `SPC_REMITO_TEST_CONNECTION`, 933 passed / 6 skipped without it.
- T12 `f683474`: `scripts/sql/runtime-grants.sql` with object-level grants for `spc_runtime_role`; applied on SPC TEST; cold start and an authenticated Ventas flow (read, customer create/update/soft-delete, 2FA setup, refresh, logout) without SQL permission errors. `spc_runtime_t8` password was reset (not stored in the repo).
- Native review approved (lineage `review-2dd876ce4a506be3`); its three advisories fixed in T13 `1587e07` (atomic, pre-validated grants script that strips broad permissions; scratch database cleanup on init failure) and the follow-up advisory in `d615a57` (DBA deny entries kept); both approved. Remaining runtime proof: invoice/payment/delivery-note/stock writes under the restricted login.

## Security Baseline T8 — verification and fixes — 2026-12-23

- Runtime on Docker `SPC TEST` (server `09b5ac392dbd`): restricted login `spc_runtime_t8` (schema-level CRUD on `dbo`/`auth`, no DDL, not sysadmin) cold-started the API with migrations current; roles seeded; bootstrap admin `pablo` created (forced password change verified). Browser checks in Gentle Shell: circuit data, PDF proxy, mid-circuit 401 redirect, `/account` QR, users page; API script: 401/403 matrix, refresh rotation/reuse, 2FA and remembered device. Evidence in `odd/tasks/security-baseline.md` L25.
- Fixes (test-first, one commit each): `701aca0` logout revokes the API session even when the request is aborted; `2685976` + `cba42c3` nonce-based CSP without inline scripts, single CSP header, nonce kept across re-executed error pages, NavMenu inline handlers moved to `wwwroot/js/nav-menu.js`; `80acb13` atomic refresh-token claim (conditional update, no migration; test Identity store now SQLite in-memory); `5907fc4` generic login failure for unknown/locked/wrong password (lockout message no longer shown at login).
- Independent verify: T8a/T8c/T8d met; T8b defects found and fixed in `cba42c3`. Full suite 932 passed / 5 skipped / 0 failed. Browser re-check: no CSP violations, nav works, 404 page nonce matches header, logout revokes the refresh token on first click.
- Accepted risks recorded in `docs/security.md` (Web roles in cookie, Web forwarded-headers guard, 15-minute access token, last-admin race). Creating vendedores is now Admin only (user decision). Multi-language (es-AR, en) recorded in `docs/backlog.md`. Follow-ups: Customers page English labels (part of i18n), per-object runtime grants instead of schema-level, real SQL Server concurrency test for refresh rotation. Test data left in SPC TEST: user `consulta.t8` (2FA on), login `spc_runtime_t8`.

## Security Baseline T10 — SQLite documentation — 2026-12-21

- ADR-004 retains its historical SQLite development decision with a dated note: the API currently configures SQL Server for both contexts but still references SQLite. Production/external use and the documented developer workflow remain unverified.
- In a temporary copy of `25b03af`, removing only the SQLite provider reference built and the NuGet audit found no vulnerable packages. One full run reported 912 passed, 2 LocalDB startup failures and 5 skipped; those two tests passed separately on the same one-line candidate. This was not an all-green full suite. No original project code was changed.
- Security native review remains blocked and unverified; T8 runtime checks remain open. See `context/session_2026-12.md` for experiment limitations. Documentation-only update: no source test-first step or test suite applies.

## Current Feature — Security Baseline T7 — 2026-12-19

- API hardening commit `ddf3120`; Web hardening commit `fbc1273`. The branch is stacked on document printing; neither T7 commit was pushed or merged.
- Release build passed; full suite on LocalDB: 914 passed, 5 skipped, 0 failed. Independent verifier reported S7 met, with a new advisory: Web trusts forwarded headers for a null peer IP when trusted proxies are configured (for example a Unix socket or named pipe).
- Native review START failed separately for each commit with `candidate-owner-preparation-failed`; no lineage was created and no mutation occurred. Automatic retry is not authorized by the returned blocker. T7 is not closed.
- T8 remains: real browser interactive circuit/QR/CSP/PDF checks, real SQL migration and restricted-principal cold-start verification. NuGet reported existing moderate/high vulnerability advisories. Development now requires a JWT key from environment or user-secrets.
- T9 security package update committed as `0cca51d`. Release suite: 914 passed, 5 skipped, 0 failed; independent verification passed with an offline baseline Identity-version caveat. The native review hit the same provider failure without creating a lineage. SQLitePCLRaw advisory remains unresolved: SQL Server is configured, but SQLite removal or an alternative bundle requires further compatibility and deployment checks.
- Payment allocations T6 was completed and merged on 2026-11-04; the following section is historical and its pending state is superseded by `context/session_2026-11.md`.

## Current Feature — Payment Allocations — 2026-11-03 (code complete; runtime pending)

- **Scope:** Allocate customer payments to receivable documents (imputación). L1 payments → Invoices and Debit Notes; L2 → Quotes and Internal Debit Notes; optional, partial, multi-document, remainder stays on account, later allocation, manual reversal with reason (never deleted), payment void reverses allocations, voiding an allocated Invoice/ND/Quote is blocked. Pre-existing documents marked historical ("Sin determinar") until manually allocated. Tracker: `odd/tasks/payment-allocations.md` (S1-S10, user decisions verbatim in Log).
- **Routing:** ODD large task; T1 inline, T2-T5 delegated to `gentle-ai-worker` (context backstop) by reference to the tracker; parent re-ran builds/suite before each commit.
- **Files:** `SPC.Shared/Models/PaymentAllocation.cs`, `SPC.Shared/Settlement/DocumentSettlement.cs`, `IsHistoricalSettlement` on Invoice/DebitNote/Quote/InternalDebitNote, `SPCDbContext`, migration `20261103201024_AddPaymentAllocations`; API `ReceivableDocumentQueryService`, `PaymentAllocationService`, `AllocatedDocumentGuard`, `PaymentCommandService`/`PaymentQueryService`, `PaymentsEndpoints`, new `ReceivablesEndpoints`, void endpoints for invoices/debit notes/quotes; Web `Components/Payments/AllocationPicker*`, `DocumentBalanceBlock`, payment create/detail, invoice/quote/debit-note views, `ApiService`.
- **Architecture:** Settlement rules are pure domain code in `SPC.Shared` (no framework deps); API services orchestrate persistence; allocations never post current-account movements (single aggregate payment movement unchanged). Contract additions only; existing payment fingerprints unchanged when no allocations.
- **TDD:** RED/GREEN per task (T1 20 unit, T2 16, T3 11, T4 9, T5 17 tests). Full suite 445 passed/5 skipped/0 failed (baseline 372/5/0). Web Release build 0 errors (pre-existing CS8601 only). `dotnet-ef` 10.0.3 installed globally with user approval; no pending model changes.
- **Commits (branch `feature/payment-allocations`, not pushed):** `27968cb` T1, `0860da3` T2, `da59609` T3, `7896614` T4, `7476f50` T5.
- **Incident:** a chained `git stash push`/`pop` applied the old PR3 `stash@{0}` partially; verified byte-identical against the stash and reverted; `stash@{0}` intact.
- **Pending (T6):** Docker Desktop was not running, so the migration was not applied and no runtime/UI check ran against `SPC TEST`. Needs: start Docker, verify `SPC TEST` identity, backup, apply migration, SQL Server translation of settlement queries, worker UI checklist (tracker L12), RDD review for high-risk items (migration marks existing rows; voiding rules), then merge decision.
- **Follow-ups:** concurrency between document-void guard and allocation (InMemory cannot prove); credit note created after allocation can over-settle an invoice (outstanding clamps at 0); Remitos "Registrar pago" link does not preselect a document; importer does not set `IsHistoricalSettlement` for future imports.

## Current Feature — Sidebar Menu Tree (2026-10-20)

- Sales section of `NavMenu` now renders from `SPC.Web/Navigation/SidebarMenu.cs`: Clientes, Productos, Facturas, Remitos, Presupuestos and Pagos are collapsible `<details>` branches with a "Nuevo…" child (existing create routes); Cuenta Corriente stays a plain link. Branches auto-expand server-side when the current route matches their prefixes, including Spanish compatibility routes. Layout remains static SSR; no JS added.
- Fixed unstyled UI after the WSL→Windows move: stale `obj/*/scopedcss/*.rz.scp.css` carried old CSS scope ids; deleting `obj/.../scopedcss` and rebuilding resolved it. Removed stray untracked `SPC.API/bin\Debug/` WSL artifact.
- TDD: `SPC.Tests/Unit/SidebarMenuTests.cs` (20 cases) RED on missing type, GREEN after implementation. Full suite via `--artifacts-path` (running Web locks `bin/`): 371 passed, 5 SQL-skipped, 1 failure in `DeliveryNoteCreateRetryTests` caused only by the alternate output path. Browser-verified on a 5099 preview with ego-browser: expansion per route, active links, chevron toggle, parent navigation.
- Follow-ups: optionally highlight only the child link on child pages; restart Web 5065 to load the new menu.

## Current Feature — Registered Payments Search (2026-10-08)

- Implemented SQL-backed paginated payment search at `/payments`, retaining `/pagos`, existing detail/receipt/void routes, and Nuevo pago. Filters: exact receipt number, PaymentDate range, status, existing customer/branch selectors, and L1/Billing or L2/Budget. API-local `DateTime.Today` supplies the last-30-calendar-date default only when both dates are absent; final date uses `< next day`; inverted ranges rejected. Page size defaults 25/caps 100, returns total, and sorts PaymentDate DESC then Id DESC.
- Search responses preserve `Id`, `BranchId`, `PaymentNumber`; branch context disambiguates duplicate receipt numbers; void continues by ID. Search and print are read-only. URL carries filters/page back from detail. User's requested timezone was clarified as the API process-local timezone; API/Web/runtime timezone configuration was not changed.
- Initial runtime-blocked checkpoint is superseded: before startup, verified `sql-spc`, server `09b5ac392dbd`, SQL `16.0.4265.3`, loopback 1433, exact `SPC TEST`, ONLINE/READ_WRITE, seven matching migrations/no pending. Startup used private explicit process environment only, not a launcher, LocalDB, production, VB6, or Windows. Initial preflight shell-quoting/sql_variant-cast issues were harness corrections, not source/DB bugs.
- Runtime fixes: initial SSR canonical-URL 302 loop (RED 4 failures, GREEN 26 passes with redirect guard); stale `Navigation.Uri` page-2 detail return to page 1 (RED 3 failures, GREEN 29 passes with applied-search snapshot). Final independent focused tests 29/29; API Release 0 errors/2 existing NU1903 warnings; Web Release 0 errors/0 warnings; existing CS8601 appeared during tests. Tracked/all new-file whitespace checks passed. No Remitos, importer, or full-suite rerun; prior baseline failures remain separate.
- Independent verifier/review found no severe confirmed blocker; earlier scoped findings were addressed. RDD off. Native ASSESS failed with invalid logical path due to protected `SPC.API/bin\\Debug/`; do not claim native approval.
- API default page 1/size 25 showed eight rows initially/nine finally; window `2026-09-09..2026-10-08` follows API-local `Europe/Madrid` (+02), as the user chose the current API process timezone, not an Argentina-zone policy change. Broad `2020-01-01..2026-10-08` total 23,649; pages 1/2 each 25 ordered rows, no overlap. Filters/status/lines, empty/invalid-range 400/recovery/Clear, and page-2 detail/Volver preserving filters/page succeeded.
- Duplicate 6985: ID 5967/branch 1/customer 217/Active and ID 44290/branch 2/customer 2369/Voided each opened the correct detail/PDF. Historical records unchanged. Search/nav/printing kept Payments 44,293/Movements 89,275 unchanged. Each print button invoked stubbed `window.print` once; PDFs used `page.pdf`, not native dialog/physical-printer proof.
- New marked TEST fixture only: ID 44294/branch 1/number 199025199030/customer 217/Billing amount 1; create HTTP 201, UI `POST /44294/anular` HTTP 200 with marked reason. Notes `SPC PAYMENT SEARCH TEST 20261008`; unique key `spc-payment-search-20261008-bd2365aa-2460-437e-852f-d95acb16c21b`. SQL confirmed one Billing -1 movement and one +1 reversal; Billing `288320.54 -> 288319.54 -> 288320.54`, Budget `-288320` unchanged. Final Payments 44,294/Movements 89,277. Retain voided TEST fixture, no cleanup/historical void.
- Evidence folder `/tmp/evidence/spc-payments-search-20261008/` contains initial/broad/duplicate/empty/invalid/Clear screenshots, branch-specific detail PNGs/PDFs, fixture create/detail/void/final screenshots, `api-acceptance.json`, `payment-write-effects.json`, `payment-after-void-api.json`; full manifest in `odd/tasks/payment-search.md`.
- Left live: API `http://localhost:5233` (dotnet-run parent PID 28259), Web `http://localhost:5065/payments` (parent PID 33150), headed browser `spc-payment-search` PID 30481 on Pagos cleared filters/page 1. Final API search and Web payments HTTP checks both 200; tab list verified. These are observed closure states, not fresh checks in this docs-only update.
- Tracker: `odd/tasks/payment-search.md`, P4/P5 now done. Four protected paths `.playwright-cli/`, `SPC.API/bin\\Debug/`, `context/SPC_SCOPE_AND_CONTINUITY.md`, `odd/tasks/payment-circuit-local-commit.md` remain byte-identical to `/home/pablo/spc-backups/payment-search-20261008T094948Z`. Runtime-fix backups: `/home/pablo/spc-backups/payment-search-20261008T130422Z` (redirect), `/home/pablo/spc-backups/payment-search-20261008T131314Z` (return).
- Global Codex startup/profile was configured separately; the SPC payment-search feature changes no model settings. This supersedes the initial model-control limitation statement.
- User follow-up: open 5065 `/payments` via Pagos (nine default rows), broaden to `2020-01-01..2026-10-08`, page 2/detail/Volver. Search 6985 from `1980-01-01..2026-10-08` (ID 5967 predates 2020), filter branches/different customers, and manually print. Search voided TEST number 199025199030. User visual acceptance/native physical printing remain pending; never void historical records or commit/push before acceptance. This update changes documentation only; no app tests/builds, DB/browser/process actions.

## Latest closure — Remitos R5 (2026-10-02)

- Verified explicit local SQL Server `SPC TEST` identity (`09b5ac392dbd`, loopback 1433, ONLINE/read-write; seven migrations). SQL idempotency, conflict isolation, concurrent numbering, injected rollback, and UI stock-on evidence are recorded in `odd/tasks/remitos-comunes.md`.
- Headed UI validated saved list/detail, 3-copy PDF, stock adjustment, and the existing linked-note Payments handoff (no amount and no save). API 5233 and Web 5065 were left running. Existing invoice immutability/no-double-decrement evidence remains; no new linked note or payment was created.
- First SQL test run: 4 passed/1 failed due to harness losing password from opened `ConnectionString`; reused original options, corrected isolated rollback test passed 1/1. Concurrent attempt rejected with zero effects; automatic retry is not guaranteed.
- Verification: focused 27 passed/5 SQL-skipped; full suite 333 passed/5 skipped/2 known LocalDB/WSL failures; incremental API build 0 errors/2 NU1903 warnings; Web build 0 errors/0 warnings; `git diff --check` passed. Importer baseline (203 clean vs 199 working errors) not rerun/repaired.
- Publication: feature commit `b0e17b8da79916882bee9cdd51e402febac67fca` is on `main`; fetched `main` and `origin/main` aligned 0/0. `feature/remitos-comunes` and `reconcile-l2-preflight` were confirmed ancestors of `main` with zero exclusive commits and safely deleted. No new branches were created. This is a documentation-only publication record; no future documentation commit is claimed.
- No application changes. Preserved untracked `.playwright-cli/`, `SPC.API/bin\\Debug/`, `context/SPC_SCOPE_AND_CONTINUITY.md`, and `odd/tasks/payment-circuit-local-commit.md`. Recovery backup `/home/pablo/spc-backups/spc-remitos-handoff-20261002T214610` remained byte-identical for prior files. Test records retained; no cleanup. API 5233, Web 5065, and headed browser remain open.
- Follow-ups: pre-existing LocalDB/WSL failures and importer baseline are not new blockers. Next client requests are analysis-only, no implementation; plan only a small handoff analysis, with no proposed feature artifacts.

---


---

## Current Feature — Common Delivery Notes (2026-09-28)

### Scope and constraints
Implemented R1–R4 of the common Remitos MVP: safe status semantics, atomic creation from standalone and L1 invoice flows, no-tracking consultation, three-copy PDF, Web entry/detail/list, and a Payments handoff. Temporary remitos and consignments remain excluded. No production or VB6 edits, commit, or push. Preserved unrelated working-tree changes; only the newly authorized `odd/tasks/remitos-comunes.md` was added/updated under `odd/`.

### Files changed by feature area
- API: forward migration `SPC.API/Migrations/20260928120000_CorrectDeliveryNoteStatusColumnNames.cs`; delivery-note command/query/PDF/font services, endpoints, contracts, DI/package configuration; additive `BranchId` in invoice response/projection.
- Importer: `SPC.Migration/DeliveryNoteImportMapper.cs` and `ImportFromCsv.cs` status mapping.
- PDF assets: embedded Carlito regular/bold font and SIL OFL license under `SPC.API/Assets/Fonts/`.
- Web: `IApiService`/`ApiService`, delivery-note DTOs, `NavMenu.razor`, invoice entry action, and Remitos Index/Create/Detail pages.
- Tests: status semantics/import mapping, command/idempotency/stock, query/PDF, invoice BranchId mapping, and absolute API PDF URL coverage. Detailed task record: `odd/tasks/remitos-comunes.md`.

### Architectural impact
Branch-scoped numbering and idempotent, transactional delivery-note persistence. Invoice-linked notes copy saved invoice lines and do not adjust stock a second time. PDF output reads persisted data only; its font is embedded for Linux portability. Existing Payments is reused via query parameters and is not auto-submitted. The invoice API contract gains `BranchId` additively.

### Validation
- Focused R1–R4 unit tests passed 24/24 in the independent final run.
- API Release build: 0 errors, 28 warnings. Web Release build: 0 errors, 1 warning. `git diff --check` passed.
- Existing NU1903 advisories remain (`Microsoft.OpenApi` 2.4.1 / GHSA-v5pm-xwqc-g5wc; `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 / GHSA-2m69-gcr7-jv3q). PDFsharp CS0618 and existing `Payments/Create.razor` CS8601 warnings remain.
- `SPC.Migration` is an existing/baseline build failure: clean HEAD archive had 203 errors, working tree had 199; no broad repair attempted.

### R5 — Local TEST integration (historical checkpoint, superseded by 2026-10-02 closure)
- Verified WSL2 Ubuntu Docker Desktop integration: Docker client/server 29.7.2; `sql-spc` publishes only `127.0.0.1:1433`, volume `spc-sql-data`. Read-only SQL identity check confirmed server `09b5ac392dbd`, database `SPC TEST`, ONLINE/read-write. No Desktop UI change or reinstall was needed. The safe launcher is process-level explicit configuration; `scripts/run-api-local.sh` hardcodes `Database=SPC` and was not used.
- Reviewed the five applied migration IDs and schema preconditions before any migration. API startup on explicit TEST config applied only `20260928120000_CorrectDeliveryNoteStatusColumnNames` and `20260928130000_AddDeliveryNoteIdempotencyAndBranchSequence`; post-start history has seven IDs and expected sequence/idempotency columns/index. API returned HTTP 200.
- Web runs on 5065, API on 5233, API `BaseUrl` points to localhost:5233. Headed Playwright session `spc-remitos` remains open on Remito detail ID 9651; another tab remains open on standalone Remito PDF ID 9650.
- UI created TEST-only marked standalone Remito ID 9650/number 296012 with stock adjustment off and linked Remito ID 9651/number 26445114 from L1 invoice A 0002-00010490. Changed Remito branch to 5 from invoice branch number 2; proposal refreshed. List search/detail confirmed both records. Reopened invoice modal showed original invoice number/branch/lines/total unchanged.
- Standalone saved-data PDF opened and downloaded through visible UI. Chromium showed 3 pages: ORIGINAL, DUPLICADO, TRIPLICADO. Download: `/tmp/spc-remitos-playwright/remito-296012.pdf`; third-copy screenshot: `/tmp/spc-remitos-playwright/remito-9650-third-page.png`.
- Read-only SQL before/after linked note confirmed product code 75 remained 100.00 in warehouse 1 and product code 110 had no stock row; no double decrement. Payments handoff displayed original invoice customer, internal `branchId=1` (invoice branch number 2), `appliesTo=Billing`, invoice/remito reference, no amount query parameter; form amount remained 0 and no payment was submitted.
- No production/VB6 touched, no Payments created, no source/test changes, no test/build suite rerun, no commit/push. Only observed browser console error was a nonblocking `favicon.ico` 404. No test record cleanup performed.

### Historical R5 checkpoint — remaining checks at 2026-09-28 (superseded)
- SQL Server-backed concurrent branch-number conflict, idempotent retry, and failed-transaction rollback remain unverified; no SQL test harness was run.
- Standalone stock-adjustment-on runtime behavior intentionally not exercised to avoid modifying stock in the TEST copy; only opt-out path was verified.
- `SPC.Migration` baseline failure is unchanged (clean HEAD 203 errors; working tree 199); no evidence showed it was needed for R5, and no repair was attempted.
- API/Web and headed browser are intentionally left running per request.

## Session Summary (2026-09)

Completed local L2 closure for current-account quote movements.

### Completed
- Cause confirmed: six PR movements lacked L2 values; three zero-total candidates were excluded.
- Direct local correction covered six movements across three customers.
- Synthetic 28-scenario validation and direct local discovery, preflight, apply, and validation passed.
- User visually accepted all six quotes in Current Account.
- `sql-spc` now uses a durable local volume with loopback access; rollback remains retained.
- PR2 generic package closure commits were published; paused PR3 work was preserved outside the committed closure.

### Validation
- Synthetic 28-scenario validation passed.
- Direct local discovery, preflight, apply, and post-apply validation passed.
- User visual acceptance confirmed six Current Account quotes.

### Next / Follow-up
- R4-001 remains a separate production follow-up and does not block this local closure.

### Payments Circuit
- UI L1 #6986 and L2 #6987 were exercised in disposable SPC TEST; #6987 was voided with one reversal and account balances restored. Receipt print/reprint was tested.
- Existing `VoidPayment_IsIdempotent_WhenAlreadyVoided` passed 1/1. Earlier full suite: 316 passed; 2 LocalDB failures under WSL.
- Current Web build passed with existing CS8601 warning at `SPC.Web/Components/Pages/Payments/Create.razor:92`.
- No push; local commit is next.

---

## Tooling Update (2026-09-10)

### Completed
- Restored the stable Pi tooling baseline from backup `/home/pablo/pi-tooling-backups/20260909T205201Z`.
- Confirmed Pi was already updated to `0.85.1`.
- Updated private Pi packages: `gentle-pi` `0.14.0` -> `2.5.0` and `gentle-engram` `0.1.10` -> `0.1.12`.
- Confirmed the bundled package-local `gentle-ai` binary at version `2.7.0` and its installer integrity metadata.
- Removed the retired `pi-subagents-j0k3r` package with `pi remove npm:pi-subagents-j0k3r` to resolve the Gentle Agents startup notice.
- Preserved the global `~/.pi/agent/subagents.json` model-profile customizations unchanged.

### Validation
- `pi list` resolves both updated private packages.
- `pi --version` and global npm inventory report `0.85.1`.
- `gentle-ai --version` reports `2.7.0`.
- The installer-script notice remains informational; the package-local binary was installed successfully, so no script approval is required.
- `pi list` now reports only `gentle-pi`, `gentle-engram`, and `pi-web-access`; no legacy package registration remains and `subagents.json` is valid JSON with its original hash.

### Follow-up
- Restart Pi before using the new extensions in an interactive session; the current process cannot reload them safely.

---

## Session Summary (2026-06-16)

Inspected failed `/sdd-init` state and restored the valid OpenSpec config baseline.

### Completed
- Confirmed the failed `/sdd-init` overwrote `openspec/config.yaml` with an incorrect Node.js/TypeScript/Python profile and disabled strict TDD.
- Restored `openspec/config.yaml` from `openspec/OLD/config_20260616.yaml`, which correctly identifies the repository as .NET 10 / C# with xUnit tests.
- Verified no Node.js/Python project markers exist at repository depth checked (`package.json`, `pyproject.toml`, etc. absent).
- Confirmed repository test baseline remains green: 306/306 passing.

### Current Working Tree Notes
- `openspec/config.yaml` is restored to match the tracked baseline.
- Removed the untracked `openspec/OLD/` backup directory after user approval.

---

## Previous Session Summary (2026-06-02)

Completed **OpenSpec context reset / SDD init baseline**.

### Completed
- Removed the existing incorrect OpenSpec baseline that identified the repo as Node.js/TypeScript/Python.
- Recreated OpenSpec context for the actual project stack: .NET 10, C#, ASP.NET Core Minimal APIs, Blazor Server, EF Core, SQLite, xUnit, FluentAssertions.
- Captured user-confirmed SDD session defaults:
  - Execution mode: interactive
  - Artifact store: openspec
  - PR strategy: single-pr-default
  - Review budget: 400 changed lines
- Enabled strict TDD expectations for medium/high-impact code changes.
- Added project-level OpenSpec context in `openspec/project.md`.
- Confirmed Engram CLI availability and existing `spc-software` memory database.
- Saved current Pi/Gentleman handoff and OpenSpec reset summaries to Engram.
- Exported project memories to `.engram/` via `engram sync --project spc-software`.
- Ran test suite successfully: 298/298 passing.
- Configured Pi Engram MCP integration through `gentle-engram` and `pi-mcp-adapter`.
- Fixed current account navigation metadata regression and reran full test suite: 299/299 passing.
- Updated current account document opening UX so movement document links open in a new browser tab, preserving the current account origin page.
- Optimized quote navigation from current account: quote movements now open `/quotes/{quoteNumber}` directly, with a direct quote-by-number API endpoint and numeric search optimization.
- Extended direct official-document navigation to invoices, credit notes, and debit notes using document type, point of sale, document number, and customer filters where available.
- Improved invoice detail tax breakdown display and current account range guardrail feedback in Web UI.
- Removed current account maximum date-span rejection: users can request full customer history; large result sets are returned fully with a warning.
- Fixed NC/ND fallback detail routes for historical movements that have type + number but no point-of-sale in the current account description.
- Added tax breakdown footer to credit note and debit note detail tables.

### Files Changed
- `openspec/config.yaml`
- `openspec/project.md`
- `.engram/manifest.json`
- `.engram/chunks/090e382d.jsonl.gz`
- `.engram/chunks/9ec0d509.jsonl.gz`
- `.engram/chunks/1d4f0a2d.jsonl.gz`
- `SPC.API/Endpoints/CurrentAccountEndpoints.cs`
- `SPC.Tests/Integration/CurrentAccountEndpointsTests.cs`
- `SPC.Web/Components/Pages/CuentaCorriente/Index.razor`
- `SPC.Tests/Unit/CurrentAccountSearchFlowComponentLogicTests.cs`
- `SPC.API/Endpoints/PresupuestosEndpoints.cs`
- `SPC.API/Endpoints/FacturasEndpoints.cs`
- `SPC.API/Endpoints/NotasCreditoEndpoints.cs`
- `SPC.API/Endpoints/NotasDebitoEndpoints.cs`
- `SPC.API/Services/IQuoteQueryService.cs`
- `SPC.API/Services/QuoteQueryService.cs`
- `SPC.API/Services/IInvoiceQueryService.cs`
- `SPC.API/Services/InvoiceQueryService.cs`
- `SPC.API/Services/ICreditNoteQueryService.cs`
- `SPC.API/Services/CreditNoteQueryService.cs`
- `SPC.API/Services/IDebitNoteQueryService.cs`
- `SPC.API/Services/DebitNoteQueryService.cs`
- `SPC.API/Services/OfficialDocumentSearchParser.cs`
- `SPC.Tests/Integration/PresupuestosEndpointsTests.cs`
- `SPC.Tests/Integration/FacturasEndpointsTests.cs`
- `SPC.Tests/Integration/NotasCreditoEndpointsTests.cs`
- `SPC.Tests/Integration/NotasDebitoEndpointsTests.cs`
- `SPC.Web/Components/Pages/Presupuestos/Index.razor`
- `SPC.Web/Components/Pages/Facturas/Index.razor`
- `SPC.Web/Components/Pages/CuentaCorriente/Index.razor`
- `SPC.API/Services/CurrentAccountService.cs`
- `SPC.API/Services/CurrentAccount/CurrentAccountGuardrailOptions.cs`
- `SPC.API/appsettings.json`
- `SPC.Web/Components/Pages/CreditNotes/Detail.razor`
- `SPC.Web/Components/Pages/DebitNotes/Detail.razor`
- `SPC.Tests/Unit/CurrentAccountServiceTests.cs`
- `SPC.Web/Components/Pages/CreditNotes/Detail.razor`
- `SPC.Web/Components/Pages/DebitNotes/Detail.razor`
- `SPC.Web/Services/ApiService.cs`
- `SPC.Web/Services/IApiService.cs`
- `context/current_session.md`
- `context/session_2026-06.md`

### Architectural Impact
- Process/artifact-only change; no runtime code behavior changed.
- Clean Architecture guidance is now reflected in OpenSpec context.

### Validation
- Confirmed OpenSpec now contains the recreated config and project context files.
- `engram stats` found existing memory database at `C:\Users\Pablo\.engram/engram.db` with project `spc-software`.
- `engram sync --project spc-software` created `.engram/chunks/090e382d.jsonl.gz`, `.engram/chunks/9ec0d509.jsonl.gz`, and `.engram/manifest.json`.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after OpenSpec reset: 298/298 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after current account fix: 299/299 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after new-tab UX change: 300/300 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after quote direct navigation optimization: 301/301 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after official-document navigation expansion: 305/305 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after invoice tax display / range guardrail UI adjustment: 305/305 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after removing max date-span rejection: 306/306 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after NC/ND fallback route fix: 306/306 tests.
- `dotnet test SPC.Tests/SPC.Tests.csproj -c Release` passed after NC/ND tax breakdown display: 306/306 tests.
- Current working branch verified as `main`.

### Current Account Navigation Fix
- Fixed pending issue from 2026-03-31: navigation metadata now uses the resolved document type short code instead of the original `DocumentType` enum.
- Historical movements stored as `DocumentType.Other` but inferred as `FA`, `FB`, `NCA`, `NCB`, `NDA`, `NDB`, `PR`, or `PG` now expose openable navigation metadata.
- Added regression integration test for a legacy imported invoice movement.
- TDD evidence:
  - RED: `GetCurrentAccountMovements_UsesResolvedDocumentType_ForNavigationMetadata` failed because navigation was `initial-balance`.
  - GREEN: endpoint passes `resolvedType.ShortCode` into navigation metadata mapping.
  - VERIFY: full suite passed, 299/299 tests.

### Current Account New-Tab Navigation UX
- Changed current account movement document opening from internal `NavigationManager.NavigateTo` navigation to native links with `target="_blank"` and `rel="noopener noreferrer"`.
- This keeps the current account page open so users can continue browsing other source documents without losing filters/data context.
- TDD evidence:
  - RED: `OpenDocument_OpensTargetRouteInNewBrowserTab` initially captured the new-tab requirement before implementation.
  - GREEN/REFACTOR: replaced JS/navigation handling with native anchor links for immediate browser-managed tab opening.
  - VERIFY: full suite passed, 301/301 tests.

### Quote Direct Navigation and Search Optimization
- Investigated user-provided video/server log: quote navigation was slow because `/quotes?search=<number>` loaded the quote list and triggered `/api/quotes/buscar`, which sometimes took 18-30 seconds and returned 500.
- Current account quote metadata now routes to `/quotes/{quoteNumber}` instead of `/quotes?search={quoteNumber}`.
- Added `GET /api/quotes/by-number/{quoteNumber}` and Web `GetQuoteByNumberAsync` for direct quote detail loading.
- Added `/quotes/{QuoteNumber:long}` page route that loads the quote detail directly and skips list summary/search startup work.
- Optimized numeric quote search to match `QuoteNumber` only, avoiding expensive customer `Contains` predicates for numeric document searches.
- TDD evidence:
  - RED: Added integration coverage for quote-by-number detail retrieval and numeric exact quote search.
  - GREEN: Implemented API/service/Web route changes and current account route mapping.
  - VERIFY: focused impacted tests passed 20/20; full suite passed 301/301 tests.

### Official Document Direct Navigation Expansion
- Factura, NC, and ND movement routes now use official document identity when available: type `A/B`, point of sale, document number, and `customerId`.
- Current account descriptions like `Factura A 0002-00009866`, `Nota de Crédito A 0002-00008001`, and `Nota de Débito B 0003-00008101` are parsed to build direct routes.
- Added direct invoice API lookup: `/api/invoices/by-document/{invoiceType}/{invoiceNumber}?pointOfSale=...&customerId=...`.
- Extended NC/ND number endpoints and Web detail pages to accept `voucherType` and `pointOfSale` filters.
- Official formatted searches such as `A 0002-00009866`, `NC A 0002-00000001`, and `ND A 0002-00000001` now resolve by exact document identity instead of broad customer `Contains` searches.
- TDD evidence:
  - RED: Added/updated integration tests for official invoice lookup/search, NC/ND official search/filtering, and current account direct routes.
  - GREEN: Implemented parser, query filters, direct routes, and Web API/page wiring.
  - VERIFY: focused impacted tests passed 17/17; full suite passed 305/305 tests.

### Invoice Detail Tax Breakdown and Current Account Range Feedback
- Invoice detail modal now displays IVA discriminado, IVA incluido, and Percepción IIBB rows when present, before the total.
- No retention amount exists in current invoice DTO/model; only available invoice tax breakdown fields are VAT, included VAT, and IIBB perception.
- Web API service now handles current account `400 BadRequest` guardrail responses as expected warnings instead of logging them as failed fetch exceptions.
- Current account page displays a warning when the selected date range is rejected by guardrails.
- Validation: full suite passed, 305/305 tests.

### Current Account Full-History Range Policy
- Removed `MaxRangeDays` rejection from current account range searches.
- `MaxRows` now acts as a large-result warning threshold, not as a truncation/rejection limit.
- When a search exceeds the configured threshold, API returns all movements with `GuardrailMode = "warning"`, `WarningCode = "LARGE_RESULT"`, and a message indicating the result may be slow/large.
- UI shows the warning but still renders the full unpaginated history for scrolling.
- Validation: focused current-account tests passed 55/55; full suite passed 306/306 tests.

### NC/ND Fallback Route Fix
- User screenshot showed `/credit-notes/A/529?customerId=1370` rendering Blazor `Not Found`.
- Cause: current account fallback route can include voucher type and document number without point-of-sale, but NC/ND detail pages only accepted number-only or type + point-of-sale + number.
- Added NC/ND routes for type + number fallback:
  - `/credit-notes/{VoucherType}/{CreditNoteNumber:long}`
  - `/debit-notes/{VoucherType}/{DebitNoteNumber:long}`
- Validation: focused NC/ND/current-account tests passed 17/17; full suite passed 306/306 tests.

### NC/ND Tax Breakdown Display
- Credit note and debit note detail tables now show footer rows for subtotal, IVA, Percepción IIBB, discount, and total when those values are present.
- This matches invoice detail behavior and explains why line subtotals differ from the final document total.
- Validation: focused NC/ND endpoint tests passed 16/16; full suite passed 306/306 tests.

### Known Issues / Follow-ups
- No known current account navigation metadata issue remains from the 2026-03-31 pending item.

---

## Previous Session (2026-03-31)

Completed **document-type-inference-fix** - Fixed inference logic for historical current account movements with DocumentType=Other.

### Completed
- Enhanced `DocumentTypeResolver.InferFromDescription()` with precedence-based pattern matching.
- Changed from "exactly 1 match" to prioritized type resolution: Factura > NC > ND > Presupuesto > Pago.
- Added robust pattern detection for abbreviations (`nc `, `nd `, `fact`, etc.).
- Added comprehensive unit tests for inference scenarios including ambiguity and subcodes A/B.
- 298 tests passing (+25 new), build clean (0 errors, 0 warnings).

### Key Paths
- API: `SPC.API/`
- Web: `SPC.Web/`
- Tests: `SPC.Tests/`
- Models: `SPC.Shared/Models/`

### Commands
```bash
dotnet build SPC.slnx -c Release
dotnet test SPC.Tests/SPC.Tests.csproj -c Release
```


## Scope split and continuation — 2026-10-02

This is the active SPC 2.0 checkout: /home/pablo/Programmes/spc-software, feature/remitos-comunes, HEAD 2e3833b. Legacy VB6/Access reference and maintenance live under C:\Trabajos Activos (SPC-Core, SPC-Minimal, SPC-Retail). Keep Legacy session logs separate. Generate/review .NET Pi prompts here, under context/Prompts when saved. Read context/SPC_SCOPE_AND_CONTINUITY.md for the full inventory.

Engram #323 confirms the last recorded TEST warehouse finding. User-provided Pi handoff reports a later temporary association of warehouse 1 to Gabriel Peralta (salesperson 3) and 50 fictitious units of product code 110. These later values were not measured today; stock adjustment from the UI remains pending. Verify explicit SPC TEST identity and current quantities before resuming R5. Retry/idempotency, concurrency/duplicate and rollback validation remain open. No source/data changes, builds/tests, commit or push in this organization task.

Historical organization checkpoint (2026-10-02, superseded by the R5 closure above): user clarified all new .NET work with Pi must ultimately be on main. At that checkpoint, no branch switch/commit/merge/push had occurred and R5 evidence was still pending. Latest authorized scope now permits Remitos-only explicit-path commit, safe main integration/publication, and safe deletion of merged local branches; parent owns those actions.

## Payment allocations — 2026-11-04

Branch `feature/payment-allocations` (not pushed). Migration applied to `SPC TEST`; API verified on SQL Server (tracker `odd/tasks/payment-allocations.md` L15). Pending: user's manual UI check, then merge/push decision.
