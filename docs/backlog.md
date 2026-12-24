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
- i18n review follow-ups (odd/tasks/i18n.md L21): make the `AuthService` logger required and test the unmapped-Identity Warning at the change-password and user-management call sites; comment the `Validation_MaxLength|{1}` convention on the DTOs.
- i18n D2 (odd/tasks/i18n.md L22): document type descriptions from the API ("Factura A 0002-…", "Presupuesto 142303", current account "PG Pago") stay Spanish in English mode; add a stable document type code to those responses and translate it in the Web.
- Customer form: postal code and credit limit show a red border without a validation message (pre-existing); Home title "Sistema de Gestion" lacks the accent.
