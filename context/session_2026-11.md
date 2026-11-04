# November 2026 — SPC 2.0

## Payment Allocations — 2026-11-03 (code complete; runtime pending)

- **Scope:** Allocate customer payments to receivable documents (imputación). L1 payments → Invoices and Debit Notes; L2 → Quotes and Internal Debit Notes; optional, partial, multi-document, remainder stays on account, later allocation, manual reversal with reason (never deleted), payment void reverses allocations, voiding an allocated Invoice/ND/Quote is blocked. Pre-existing documents marked historical ("Sin determinar") until manually allocated. Tracker: `odd/tasks/payment-allocations.md` (S1-S10, user decisions verbatim in Log).
- **Routing:** ODD large task; T1 inline, T2-T5 delegated to `gentle-ai-worker` (context backstop) by reference to the tracker; parent re-ran builds/suite before each commit.
- **Files:** `SPC.Shared/Models/PaymentAllocation.cs`, `SPC.Shared/Settlement/DocumentSettlement.cs`, `IsHistoricalSettlement` on Invoice/DebitNote/Quote/InternalDebitNote, `SPCDbContext`, migration `20261103201024_AddPaymentAllocations`; API `ReceivableDocumentQueryService`, `PaymentAllocationService`, `AllocatedDocumentGuard`, `PaymentCommandService`/`PaymentQueryService`, `PaymentsEndpoints`, new `ReceivablesEndpoints`, void endpoints for invoices/debit notes/quotes; Web `Components/Payments/AllocationPicker*`, `DocumentBalanceBlock`, payment create/detail, invoice/quote/debit-note views, `ApiService`.
- **Architecture:** Settlement rules are pure domain code in `SPC.Shared` (no framework deps); API services orchestrate persistence; allocations never post current-account movements (single aggregate payment movement unchanged). Contract additions only; existing payment fingerprints unchanged when no allocations.
- **TDD:** RED/GREEN per task (T1 20 unit, T2 16, T3 11, T4 9, T5 17 tests). Full suite 445 passed/5 skipped/0 failed (baseline 372/5/0). Web Release build 0 errors (pre-existing CS8601 only). `dotnet-ef` 10.0.3 installed globally with user approval; no pending model changes.
- **Commits (branch `feature/payment-allocations`, not pushed):** `27968cb` T1, `0860da3` T2, `da59609` T3, `7896614` T4, `7476f50` T5.
- **Incident:** a chained `git stash push`/`pop` applied the old PR3 `stash@{0}` partially; verified byte-identical against the stash and reverted; `stash@{0}` intact.
- **Pending (T6):** Docker Desktop was not running, so the migration was not applied and no runtime/UI check ran against `SPC TEST`. Needs: start Docker, verify `SPC TEST` identity, backup, apply migration, SQL Server translation of settlement queries, worker UI checklist (tracker L12), RDD review for high-risk items (migration marks existing rows; voiding rules), then merge decision.
- **Follow-ups:** concurrency between document-void guard and allocation (InMemory cannot prove); credit note created after allocation can over-settle an invoice (outstanding clamps at 0); Remitos "Registrar pago" link does not preselect a document; importer does not set `IsHistoricalSettlement` for future imports.

## Payment Allocations — 2026-11-04 (T6 runtime on SPC TEST)

- **Scope:** Applied migration `20261103201024_AddPaymentAllocations` to Docker `SPC TEST` (no backup, per user: no production yet) and verified the API on SQL Server.
- **Validation:** historical marking on all 4 document tables (10875 / 137 / 32247 / 24 rows); 23/23 HTTP checks for S1-S9 plus void guards on Quote and Debit Note; parallel over-allocation produced exactly one success (serializable transaction holds on SQL Server). Details: tracker L15.
- **Decisions:** user skips native RDD review; UI checked manually by the user (tracker L16).
- **Pending:** user's manual UI check, then merge/push decision for `feature/payment-allocations`.
- **UI (ego-browser):** full checklist passed after fixing historical preselect in `AllocationPicker` (tracker L18); suite 446/5/0. T6 closed. Printing to legacy formats requested as a separate feature (L17).
