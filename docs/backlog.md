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
- `scripts/sql/runtime-grants.sql` hardening (review advisories R1-001, R3-grants-failclosed): also remove broad role
  memberships (db_datareader/db_datawriter/db_ddladmin/db_owner) and report other schema- or database-level
  permissions; wrap revoke and grant in one transaction or validate the matrix first so schema drift cannot
  leave the role with no grants.
- `RefreshTokenRotationSqlServerTests` (advisory R3-init-leak): drop the scratch database when `InitializeAsync`
  fails after `CREATE DATABASE`.
- Runtime-test the remaining grants (invoices, credit/debit notes, quotes, payments, delivery notes, stock) on a
  replica before deploying.
