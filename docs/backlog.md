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

- Runtime SQL grants per object instead of schema-level CRUD (see `docs/deployment-security.md`).
- A SQL Server integration test for concurrent refresh-token rotation (the current test runs on SQLite).
- Native review for the T7, T8 and T9 security commits never completed (provider blocked or consent declined).
