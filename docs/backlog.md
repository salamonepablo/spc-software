# Backlog

Planned work not yet started. Each item becomes an ODD feature document under `odd/tasks/` when it begins.

## Multi-language UI (i18n)

- **Requested:** 2026-12-23 by the product owner: make the system multi-language, starting with Spanish
  (Argentina, `es-AR`) and English (`en`).
- **Starting point:** UI copy is hard-coded, mostly in Spanish with some English leftovers (for example the
  Customers page shows "Customers" and "Nuevo Customer"). API error messages shown in the Web are Spanish strings
  (`AuthMessages`, validation texts).
- **Scope to decide when it starts:** how the language is chosen (per user setting, browser language, or both),
  whether API messages are localized or mapped to codes the Web translates, number/date/currency formats per
  culture, and whether printed documents (PDF delivery notes, receipts) follow the user's language or stay in
  Spanish for legal reasons.
- **Likely approach:** ASP.NET Core localization (`IStringLocalizer` with resource files) in SPC.Web, `es-AR` as
  the default culture, and stable error codes from the API.

## Security follow-ups

- Native review for the T7, T8 and T9 security commits never completed (provider blocked or consent declined).
- Runtime-test the remaining grants (invoices, credit/debit notes, quotes, payments, delivery notes, stock) on a
  replica before deploying.
- Polish review follow-ups (odd/tasks/polish.md L9): `ReceivableDocumentParts.Description()` doc comment should state the supported codes and the empty-letter case; replace the repeated `{1}` DTO comments with one class-level note; call-site tests for allocation mapping with a missing document.
- Next features in agreed order: see `docs/gap-analysis-vb6.md`.
- Before ARCA electronic invoicing (odd/tasks/document-printing.md L15): confirm with the accountant (1) invoice letter for Monotributo customers (legacy issues A with the Ley 27.618 legend) and (2) the point of sale to print and report (legacy used 4 with ARCA; SPC 2.0 prints the branch's 2 or 5, so reprints do not match ARCA's records).
- `SPC.Migration` is not in the solution and does not compile against the current models; update it before any new import.
- Printing follow-ups: proxy behavior for non-JSON 409 and 401/500 untested; quote prints zero-padded number (legacy printed it raw).
