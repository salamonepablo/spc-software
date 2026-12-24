# Legacy data migration notes

## Customer VAT condition and invoice sale condition (S10)

Both fields were `NULL` in SPC TEST after the first import (1,452 customers, 10,877 invoices), although the legacy
prints them on invoices.

**Root cause**
- Customers: `clientes.csv` names the column `CondicionIva` (codes `RI`, `CF`, `MO`, `EX`, `NR`, `RN`), but the importer
  read `TaxCondition`, so the lookup never matched and `TaxConditionId` stayed `NULL`. `NR` and `RN` were also not
  seeded in `TaxConditions` (only RI, MO, CF, EX).
- Invoices: `facturas_c.csv` carries `CondicionVenta` ("1 - Contado", "2 - Cuenta Corriente", "5 - E-Cheque 30 Días"),
  but the invoice importer assigned it to a property (`CondicionVenta`) that no longer exists on `Invoice`
  (`SalesCondition`), so the value was never stored.

**Fix** (`SPC.Migration`): `LegacyConditionImportMapper` (column names, trimming, `M` -> `MO`, 50-character limit) is used by
`ImportFromCsv.cs`; the fallback seed now includes `NR` and `RN`. Covered by `SPC.Tests/Unit/MigrationMappingTests.cs`.

**Backfill of an existing database**: `scripts/sql/data-fixes/2026-12-24-backfill-tax-and-sales-condition.sql`
fills only `NULL` values from `SPC.Migration/data/*.csv`, runs in one transaction, saves the previous values in
`dbo.Backup_20261224_TaxSalesCondition` and documents the undo statements, run command and verification queries in its header.
It was applied to SPC TEST on 2026-12-24 (1,449 customers and 10,875 invoices filled; the rest stay `NULL`: customers
without a legacy condition or created after the export, and invoices created in SPC 2.0).

Note: the `SPC.Migration` project is not part of `SPC.slnx` and other parts of `ImportFromCsv.cs` still use pre-rename
property names, so it does not compile against the current models.
