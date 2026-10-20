# Registered Payment Search — SPC 2.0

## Objective
Add a paginated, SQL-filtered search/listing for existing payments in SPC 2.0, preserving existing create, detail, receipt printing, and void circuits. No invoice allocation, due dates, or dashboard.

## Decisions and boundaries
- Work on existing `main`; do not create a branch or commit/push. Leave changes available for the user's visual review.
- Receipt number is optional and exact; it is not a unique identity across branches. Every result retains `Id`, `BranchId`, and `PaymentNumber`; detail, print, and void must bind to the correct payment.
- Date filters use `PaymentDate`; both chosen dates are inclusive, implemented with an exclusive next-day upper bound so stored time components on the final day are included. Reject inverted ranges.
- Status options: All (default), Active, Voided; status visible in every row.
- Customer and branch are optional existing catalog selectors. Line is All, L1/Billing, L2/Budget, reusing existing UI nomenclature.
- Entry defaults to the most recent 30 calendar dates including today, using the API process-local date (`DateTime.Today`). Runtime timezone configuration is outside this feature; do not modify it.
- Initial page size 25; SQL ordering `PaymentDate DESC, Id DESC`; validate page and cap page size server-side. Filter/search/clear reset to page 1. Clear restores defaults.
- Preserve filters/page through detail using the project's normal URL/navigation state mechanism.
- Keep protected unrelated paths out of edits and commits: `.playwright-cli/`, `SPC.API/bin\Debug/`, `context/SPC_SCOPE_AND_CONTINUITY.md`, `odd/tasks/payment-circuit-local-commit.md`.
- Before source work, preserved the pre-existing untracked work in `/home/pablo/spc-backups/payment-search-20261008T094948Z`.

## Work units
- [x] P1 — Extend payment query service and add a validated, SQL-translated paginated endpoint/contract; tests cover filters, inclusive date bounds, invalid range/status/page constraints, total and stable order.
- [x] P2 — Add Web API integration and payment search page with selectors, API-owned defaults, controls, results, loading/error/empty/retry states, and identity-preserving detail links.
- [x] P3 — Preserve detail context and void-by-Id for duplicate receipt numbers across branches; add regression coverage. Browser confirmation of two real receipt printouts remains in P4.
- [x] P4 — API/Web Release builds, final focused tests 29/29, and whitespace checks passed; TEST identity/migrations verified before startup. Real API/UI search, duplicate receipts, and marked TEST payment reversal verified; no historical payment voided. Native print dialog/physical printing remain manual follow-ups.
- [x] P5 — Scoped independent verifier/review reported no severe confirmed blocker; visual evidence captured and application left open for user review. Context/tracker updated; no commit/push. Native ASSESS failed on a protected logical path, so no native-review approval is claimed. User visual acceptance remains pending.

## Acceptance / validation
- Tests cover each individual and combined filter; final-day timestamps; inverted range; all status choices; page bounds/count; deterministic descending date/ID ordering.
- Two payments sharing a receipt number in different branches open and print the corresponding payment. Void action retains ID identity. Search/navigation/printing create no payments or movements.
- Build affected API/Web projects; run relevant tests; `git diff --check`.
- Real API and screen checks only against explicitly verified SQL Server `SPC TEST` after identity is verified and before starting services or writing. No production, LocalDB, or unsafe launcher. Use a clearly identified disposable test payment and verify reversal; never void historical payments.
- Distinguish fresh failures from documented LocalDB/WSL and importer baseline problems. Independent review bounded to this feature. Record actual visual and runtime evidence, not assumptions.

## Progress
- Preflight confirmed branch `main`, `HEAD=main=origin/main=14f482cfc4d767ca66e83c29df912832eb5e1c24`, no divergence, and no tracked edits. Four existing untracked paths are preserved unchanged.
- Engram/context review completed. Prior implementation evidence says payment numbers are branch-scoped; API detail returns full `Id`, `BranchId`, `PaymentNumber`; void uses `Id`.
- API process-local date chosen after user clarification. No API timezone or model default settings are changed by this feature.
- Backup made before source edits at `/home/pablo/spc-backups/payment-search-20261008T094948Z`.
- API/Web implementation completed. Search filters are translated to EF/SQL, count is computed before paging, default status is All, default window is supplied by API process-local date only when both date bounds are absent, upper date is exclusive next-day, page size defaults to 25 and caps at 100, and ordering is stable by date then ID descending.
- Web page is `/payments` (legacy `/pagos` retained), reached through visible Pagos navigation; Nuevo pago remains available. Filters use the existing catalogs and L1/Billing, L2/Budget labels. Search/clear and filter changes reset page 1; detail return URL is same-origin relative and preserves filters/page. Result identity includes Id, BranchId and PaymentNumber; detail context resolves branch-scoped duplicate numbers; void continues by payment Id; print remains read-only.
- TDD evidence: initial endpoint test failed 404 (RED); API+Web change GREEN; later focused tests cover individual/combined filters, inclusive final-day timestamp, invalid range/status/page, default dates, page-size cap/order, duplicate branch detail, void identity, and return URL. Current verification reported 22/22 focused Payments tests, API Release build 0 errors/2 existing NU1903 warnings, Web Release build 0 errors/0 warnings, `git diff --check` clean.
- Independent bounded review found and prompted fixes for Web-vs-API timezone default, absolute return URL, missing filter page reset, missing catalog/search retry states; all were addressed in code/tests. No full browser printing scenario was executed.
- Historical initial checkpoint (superseded by closure below): runtime verification stopped safely when Docker/TEST identity could not be verified; no services or DB changes occurred at that checkpoint. Previous Remitos failures remain separate historical baseline evidence.
- Global Codex startup/profile was configured separately from the SPC feature. This payment-search feature changes no model settings; the earlier statement about unavailable runtime model control is superseded.
- Resume preflight (2026-10-08): Docker now available; read-only identity confirmed `sql-spc`, loopback `127.0.0.1:1433`, server/machine `09b5ac392dbd`, SQL16.0.4265.3, exact database `SPC TEST`, ONLINE/READ_WRITE. Seven applied migrations match current migration source set; no pending migration observed. No current API/Web listeners. Startup remains guarded by a fresh identity/migration recheck; stop on drift rather than apply migrations. User explicitly renewed authorization to continue remaining TEST validation; no production/LocalDB/unsafe launcher.

## Closure evidence — 2026-10-08
- P4/P5 completed using the supplied runtime and independent verification evidence; user acceptance and manual physical printing are still pending. `main` HEAD and `origin/main` remain `14f482cfc4d767ca66e83c29df912832eb5e1c24`; no staged changes, commits, or push. All four pre-existing protected paths remained byte-identical to `/home/pablo/spc-backups/payment-search-20261008T094948Z`. Runtime-fix backups: `/home/pablo/spc-backups/payment-search-20261008T130422Z` (redirect) and `/home/pablo/spc-backups/payment-search-20261008T131314Z` (return navigation).
- Before startup, verified `sql-spc`, server `09b5ac392dbd`, SQL `16.0.4265.3`, loopback 1433, exact `SPC TEST`, ONLINE/READ_WRITE; seven migrations matched source, none pending. Only explicit private process environment was used: no launcher, LocalDB, production, VB6, or Windows changes. Initial harness shell-quoting/sql_variant-cast errors were corrected in runtime commands, not source or DB defects.
- Two new runtime bugs were fixed: initial SSR canonical-URL 302 loop (RED: 4 failing tests; GREEN: 26 passing after redirect guard), and stale `Navigation.Uri` returning from page-2 detail to page 1 (RED: 3 failing tests; GREEN: 29 passing after applied-search snapshot). Final independent focused run passed 29/29. API Release build passed with two existing NU1903 warnings; Web Release build passed with zero errors/warnings. Existing CS8601 appeared during tests. Tracked and all new-file whitespace checks passed. No Remitos, importer, or full-suite rerun; prior baseline failures remain distinct.
- RDD was off. Independent verifier/review found no severe confirmed blocker. Native ASSESS failed with invalid logical path due to protected `SPC.API/bin\\Debug/`; no native approval is claimed and that path was not altered.
- API defaults: page size 25/page 1; initial eight rows, final nine after the TEST fixture. Default window `2026-09-09..2026-10-08` came from current API-local `Europe/Madrid` (+02), as chosen by the user; this is not an Argentina-timezone policy change. Broad `2020-01-01..2026-10-08` search returned total 23,649, 25 rows each on pages 1/2, ordered with no overlap. Filters/status/lines, empty state, invalid-range HTTP 400/recovery, Clear, and page-2 detail/Volver preserving filters/page succeeded.
- Duplicate receipt 6985 resolved separately to ID 5967/branch 1/customer 217/Active and ID 44290/branch 2/customer 2369/Voided; each detail and PDF matched its identity, historical records unchanged. Use `1980-01-01..2026-10-08` to include ID 5967, whose date predates 2020. Search/navigation/printing left Payments 44,293 and Movements 89,275 unchanged. Print buttons each called a stubbed `window.print` once; PDFs were captured through `page.pdf`, not a native dialog or physical printer.
- Only new marked fixture ID 44294, branch 1, number 199025199030, customer 217, Billing amount 1 was created (HTTP 201), notes `SPC PAYMENT SEARCH TEST 20261008`, unique key `spc-payment-search-20261008-bd2365aa-2460-437e-852f-d95acb16c21b`. UI void `POST /44294/anular` returned 200 with a marked reason. SQL confirmed exactly one Billing movement -1 and one reversal +1; Billing `288320.54 -> 288319.54 -> 288320.54`, Budget stayed `-288320`. Final counts: Payments 44,294 / Movements 89,277. Retain the new voided TEST record; no cleanup or historical void.
- Evidence: `/tmp/evidence/spc-payments-search-20261008/`: `payments-initial.png`, `ui-broad-page1.png`, `ui-broad-page2.png`, `duplicate-search.png`, `branch1-id5967.png/.pdf`, `branch2-id44290.png/.pdf`, `ui-empty.png`, `ui-invalid-range.png`, `ui-clear-defaults.png`, `payment-before-void.png`, `payment-detail-before-void.png`, `payment-void-confirmation.png`, `payment-after-void.png`, `final-payments-clear.png`, `api-acceptance.json`, `payment-write-effects.json`, `payment-after-void-api.json`.
- Left live for user review: API `http://localhost:5233` (dotnet-run parent PID 28259), Web `http://localhost:5065/payments` (parent PID 33150), headed browser `spc-payment-search` (PID 30481), Pagos with cleared filters/page 1. Final HTTP checks: API search 200, Web payments 200; tab list verified. These are closure observations, not a promise that processes remain alive indefinitely.

## User acceptance / remaining follow-ups
- Open `http://localhost:5065/payments` through Pagos: default nine rows. Broaden dates to `2020-01-01..2026-10-08`, open a page-2 detail and Volver; filters/page should persist.
- Search receipt 6985 over `1980-01-01..2026-10-08`; use branch filters to verify different customers, then open and print each manually. Native print-dialog/physical-printer confirmation remains pending.
- Search new voided TEST number 199025199030; retain it. Do not void historical payments.
- No commit/push authorized; wait for user visual acceptance. This closure update is documentation-only and does not rerun app tests/builds, DB/browser/process checks.

## Acceptance — 2026-10-20
- User accepted the feature and authorized commit and push. Committed as `6c88720` (`feat(payments): add paginated search for registered payments`) and published to `origin/main`. Native print-dialog/physical-printer confirmation remains a manual follow-up.
