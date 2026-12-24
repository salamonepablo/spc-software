/*
 * Backfill Customers.TaxConditionId and Invoices.SalesCondition from the legacy export (S10, T9).
 *
 * PURPOSE
 *   The first import left every customer without VAT condition and every invoice without sale
 *   condition. The legacy prints both on invoices (e.g. "Responsable Inscripto", "2 - Cuenta Corriente").
 *
 * SOURCE OF THE VALUES
 *   The CSV files exported from the Access database (SPC.Migration/data):
 *     clientes.csv    IDCliente (= Customers.Id), CondicionIva (RI, CF, MO, EX, NR, RN)
 *     facturas_c.csv  TipoFactura, IdSucursal, NroFactura, CondicionVenta
 *   Invoices are matched as the migration does: InvoiceType = TipoFactura,
 *   PointOfSale = IdSucursal when > 0 else 2, InvoiceNumber = NroFactura.
 *   Legacy codes NR ("No Responsable") and RN ("Responsable No Inscripto") are not seeded, so the
 *   script inserts them into dbo.TaxConditions (InvoiceType B) when missing.
 *
 * SAFETY
 *   - Only fills NULLs: never overwrites a value already stored (idempotent, safe to re-run).
 *   - Whole script runs in one transaction (XACT_ABORT) and rolls back on any error.
 *   - The previous values of both columns are saved once in dbo.Backup_20261224_TaxSalesCondition
 *     (created only if it does not exist, so a re-run keeps the original snapshot).
 *
 * HOW TO RUN (SQL Server in Docker; the CSV files are copied to /tmp inside the container)
 *   docker cp SPC.Migration/data/clientes.csv   sql-spc:/tmp/spc_clientes.csv
 *   docker cp SPC.Migration/data/facturas_c.csv sql-spc:/tmp/spc_facturas_c.csv
 *   docker cp scripts/sql/data-fixes/2026-12-24-backfill-tax-and-sales-condition.sql sql-spc:/tmp/backfill.sql
 *   docker exec sql-spc bash -c '$(find /opt -name sqlcmd -type f | head -1) -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d "SPC TEST" -b -i /tmp/backfill.sql'
 *   docker exec -u 0 sql-spc rm -f /tmp/spc_clientes.csv /tmp/spc_facturas_c.csv /tmp/backfill.sql
 *
 * HOW TO VERIFY
 *   SELECT t.Code, COUNT(*) FROM dbo.Customers c LEFT JOIN dbo.TaxConditions t ON t.Id = c.TaxConditionId GROUP BY t.Code;
 *   SELECT SalesCondition, COUNT(*) FROM dbo.Invoices GROUP BY SalesCondition;
 *   Compare a few rows with clientes.csv / facturas_c.csv. Customers with a blank CondicionIva and
 *   customers/invoices created after the export stay NULL.
 *
 * UNDO (puts back the NULLs this script filled)
 *   Run it only to revert the backfill itself. It clears only rows that were NULL before the backfill
 *   (backup value IS NULL), so values that existed before are never touched. It cannot tell a value
 *   written by this script from one a user set later on a row that used to be NULL: if users may have
 *   edited customers' VAT condition or invoices' sale condition since 2026-12-24, review those rows
 *   first instead of running the undo blindly.
 *   UPDATE c SET c.TaxConditionId = NULL
 *     FROM dbo.Customers c JOIN dbo.Backup_20261224_TaxSalesCondition b
 *       ON b.EntityType = 'Customer' AND b.EntityId = c.Id
 *    WHERE b.TaxConditionId IS NULL AND c.TaxConditionId IS NOT NULL;
 *   UPDATE i SET i.SalesCondition = NULL
 *     FROM dbo.Invoices i JOIN dbo.Backup_20261224_TaxSalesCondition b
 *       ON b.EntityType = 'Invoice' AND b.EntityId = i.Id
 *    WHERE b.SalesCondition IS NULL AND i.SalesCondition IS NOT NULL;
 *   (optional, after the updates above) remove NR and RN only if nothing references them:
 *   DELETE t FROM dbo.TaxConditions t
 *    WHERE t.Code IN ('NR','RN')
 *      AND NOT EXISTS (SELECT 1 FROM dbo.Customers c WHERE c.TaxConditionId = t.Id);
 */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- 1. Backup of the two columns (once)
IF OBJECT_ID(N'dbo.Backup_20261224_TaxSalesCondition', N'U') IS NULL
BEGIN
    SELECT CAST('Customer' AS varchar(10)) AS EntityType, CAST(c.Id AS int) AS EntityId,
           c.TaxConditionId, CAST(NULL AS nvarchar(50)) AS SalesCondition
    INTO dbo.Backup_20261224_TaxSalesCondition
    FROM dbo.Customers c;

    INSERT INTO dbo.Backup_20261224_TaxSalesCondition (EntityType, EntityId, TaxConditionId, SalesCondition)
    SELECT 'Invoice', i.Id, NULL, i.SalesCondition FROM dbo.Invoices i;
END;

-- 2. Missing tax conditions seen in the legacy data
IF NOT EXISTS (SELECT 1 FROM dbo.TaxConditions WHERE Code = 'NR')
    INSERT INTO dbo.TaxConditions (Code, Description, InvoiceType) VALUES ('NR', N'No Responsable', 'B');
IF NOT EXISTS (SELECT 1 FROM dbo.TaxConditions WHERE Code = 'RN')
    INSERT INTO dbo.TaxConditions (Code, Description, InvoiceType) VALUES ('RN', N'Responsable No Inscripto', 'B');

-- 3. Load the legacy CSV files (UTF-8, ';' separated). BULK INSERT has no CODEPAGE on Linux and reads the
--    file as code page 437 (accents are repaired in step 4).
CREATE TABLE #LegacyCustomers (
    IDCliente varchar(50), RazonSocial varchar(400), NombreFantasia varchar(400), CUIT varchar(50),
    Domicilio varchar(max), Localidad varchar(max), IdPais varchar(50), Pais varchar(200), Prov varchar(200),
    CP varchar(50), Tel varchar(200), Cel varchar(200), email varchar(400), PorcentajeDescuento varchar(50),
    CondicionIva varchar(50), ZonaVenta varchar(50), Vendedor varchar(50), LimiteCredito varchar(50),
    Observaciones varchar(max));

CREATE TABLE #LegacyInvoices (
    NroFactura varchar(50), TipoFactura varchar(10), FechaFactura varchar(50), TotalFactura varchar(50),
    PorcentajeIVA varchar(50), SubTotalFactura varchar(50), TotalIVA varchar(50), AlicuotaIIBB varchar(50),
    ImportePercepIIBB varchar(50), CodCliente varchar(50), PorcentajeDesc varchar(50), ImporteDesc varchar(50),
    CodVendedor varchar(50), FormaPago varchar(50), UnidadNegocio varchar(100), Cancelada varchar(20),
    IdSucursal varchar(50), NroRemito varchar(50), Cae varchar(50), FechaVC varchar(50),
    CondicionVenta nvarchar(200), AclaracionFactura varchar(max));

BULK INSERT #LegacyCustomers FROM '/tmp/spc_clientes.csv'
WITH (FORMAT = 'CSV', FIELDTERMINATOR = ';', FIELDQUOTE = '"', FIRSTROW = 2);
BULK INSERT #LegacyInvoices FROM '/tmp/spc_facturas_c.csv'
WITH (FORMAT = 'CSV', FIELDTERMINATOR = ';', FIELDQUOTE = '"', FIRSTROW = 2);

-- 4. Fill only NULLs
UPDATE c
SET c.TaxConditionId = t.Id
FROM dbo.Customers c
JOIN #LegacyCustomers l ON TRY_CAST(l.IDCliente AS int) = c.Id
JOIN dbo.TaxConditions t ON t.Code = CASE UPPER(LTRIM(RTRIM(l.CondicionIva))) WHEN 'M' THEN 'MO' ELSE UPPER(LTRIM(RTRIM(l.CondicionIva))) END
WHERE c.TaxConditionId IS NULL;
PRINT CONCAT('Customers updated: ', @@ROWCOUNT);

-- The UTF-8 bytes of "í" (C3 AD) arrive as NCHAR(9500) + NCHAR(161) (code page 437): restore "Días".
UPDATE i
SET i.SalesCondition = LEFT(REPLACE(LTRIM(RTRIM(l.CondicionVenta)), NCHAR(9500) + NCHAR(161), NCHAR(237)), 50)
FROM dbo.Invoices i
JOIN #LegacyInvoices l
  ON l.TipoFactura = i.InvoiceType
 AND TRY_CAST(l.NroFactura AS bigint) = i.InvoiceNumber
 AND CASE WHEN ISNULL(TRY_CAST(l.IdSucursal AS int), 0) > 0 THEN TRY_CAST(l.IdSucursal AS int) ELSE 2 END = i.PointOfSale
WHERE i.SalesCondition IS NULL
  AND NULLIF(LTRIM(RTRIM(l.CondicionVenta)), '') IS NOT NULL;
PRINT CONCAT('Invoices updated: ', @@ROWCOUNT);

DROP TABLE #LegacyCustomers;
DROP TABLE #LegacyInvoices;

COMMIT TRANSACTION;
