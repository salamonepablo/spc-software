/*
 * SPC runtime grants for the serving API principal (security baseline, S7 / T12).
 *
 * GUIDELINE, NOT A CERTIFIED SCRIPT. The matrix below was derived from the EF models of
 * SPCDbContext (schema dbo) and SPCIdentityDbContext (schema auth) and from the operations the
 * API code performs at the time of writing (see docs/deployment-security.md). It MUST be
 * re-derived and re-tested whenever the schema or the API data access changes (new table, new
 * write path, real deletes, new Identity feature). Run the API against the result on an
 * isolated replica before trusting it.
 *
 * Run it in the SPC database, as a DBA or migration identity (it needs ALTER ANY ROLE and GRANT
 * rights; the serving principal must never be able to run it). It is idempotent: it creates the
 * role spc_runtime_role if missing, revokes the old schema-level grants on dbo and auth, removes
 * every object-level permission the role holds, and grants exactly the matrix again.
 * Add the runtime user to the role separately (ALTER ROLE spc_runtime_role ADD MEMBER <user>).
 *
 * No DDL, no db_datareader/db_datawriter, no schema-level grants. Migrations stay with the
 * migration identity. sp_getapplock/sp_releaseapplock (EF migration lock) are executable by
 * public and need no grant. Hard DELETE is granted only where the code performs it:
 * auth.AspNetUsers (compensation when role assignment fails) and auth.AspNetUserRoles (role change);
 * business data uses soft deletes/voids.
 */
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DATABASE_PRINCIPAL_ID(N'spc_runtime_role') IS NULL
    CREATE ROLE [spc_runtime_role];

-- 1) Remove the previous schema-level grants.
REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo]  FROM [spc_runtime_role];
REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[auth] FROM [spc_runtime_role];

-- 2) Remove any object-level permission the role holds so the matrix below is the whole truth.
DECLARE @sql nvarchar(max) = N'';
SELECT @sql += N'REVOKE ' + dp.permission_name + N' ON ' + QUOTENAME(OBJECT_SCHEMA_NAME(dp.major_id))
             + N'.' + QUOTENAME(OBJECT_NAME(dp.major_id)) + N' FROM [spc_runtime_role];' + CHAR(10)
FROM sys.database_permissions dp
JOIN sys.database_principals p ON p.principal_id = dp.grantee_principal_id
WHERE p.name = N'spc_runtime_role' AND dp.class = 1 AND dp.minor_id = 0 AND dp.major_id > 0
  AND OBJECT_NAME(dp.major_id) IS NOT NULL;
IF LEN(@sql) > 0 EXEC sys.sp_executesql @sql;

-- 3) Grant matrix. Ops: S=SELECT I=INSERT U=UPDATE D=DELETE.
DECLARE @matrix TABLE (SchemaName sysname, TableName sysname, Ops varchar(4));
INSERT INTO @matrix (SchemaName, TableName, Ops) VALUES
-- EF migration history (startup Migrate/MigrateAsync only read it when current)
(N'dbo',  N'__EFMigrationsHistory', 'S'),
(N'auth', N'__EFMigrationsHistory', 'S'),
-- dbo: read-only catalogs, configuration and tables the API never writes
(N'dbo', N'Branches', 'S'),
(N'dbo', N'Categories', 'S'),
(N'dbo', N'CompanySettings', 'S'),
(N'dbo', N'DocumentTypes', 'S'),
(N'dbo', N'PaymentMethods', 'S'),
(N'dbo', N'SalesZones', 'S'),
(N'dbo', N'TaxConditions', 'S'),
(N'dbo', N'TaxSettings', 'S'),
(N'dbo', N'UnitsOfMeasure', 'S'),
(N'dbo', N'Warehouses', 'S'),
(N'dbo', N'CustomerAddresses', 'S'),
(N'dbo', N'Consignments', 'S'),
(N'dbo', N'ConsignmentDetails', 'S'),
(N'dbo', N'CasualDeliveryNotes', 'S'),
(N'dbo', N'CasualDeliveryNoteDetails', 'S'),
(N'dbo', N'InternalDebitNotes', 'S'),
(N'dbo', N'InternalDebitNoteDetails', 'S'),
(N'dbo', N'StockMovements', 'S'),
(N'dbo', N'StockMovementDetails', 'S'),
-- dbo: business masters (soft delete = UPDATE IsActive)
(N'dbo', N'Customers', 'SIU'),
(N'dbo', N'Products', 'SIU'),
(N'dbo', N'SalesReps', 'SI'),
(N'dbo', N'Stocks', 'SU'),
-- dbo: documents (created, then voided = UPDATE; lines are append-only)
(N'dbo', N'Invoices', 'SIU'),
(N'dbo', N'InvoiceDetails', 'SI'),
(N'dbo', N'CreditNotes', 'SIU'),
(N'dbo', N'CreditNoteDetails', 'SI'),
(N'dbo', N'DebitNotes', 'SIU'),
(N'dbo', N'DebitNoteDetails', 'SI'),
(N'dbo', N'Quotes', 'SIU'),
(N'dbo', N'QuoteDetails', 'SI'),
(N'dbo', N'DeliveryNotes', 'SI'),
(N'dbo', N'DeliveryNoteDetails', 'SI'),
(N'dbo', N'Payments', 'SIU'),
(N'dbo', N'PaymentDetails', 'SI'),
(N'dbo', N'PaymentAllocations', 'SIU'),
(N'dbo', N'BranchPaymentSequences', 'SIU'),
(N'dbo', N'BranchDeliveryNoteSequences', 'SIU'),
(N'dbo', N'CurrentAccounts', 'SIU'),
(N'dbo', N'CurrentAccountMovements', 'SI'),
-- auth: Identity
(N'auth', N'AspNetUsers', 'SIUD'),
(N'auth', N'AspNetRoles', 'SI'),
(N'auth', N'AspNetUserRoles', 'SID'),
(N'auth', N'AspNetUserTokens', 'SIU'),
(N'auth', N'AspNetUserClaims', 'S'),
(N'auth', N'AspNetUserLogins', 'S'),
(N'auth', N'AspNetRoleClaims', 'S'),
-- auth: API tokens (rotation and revocation = UPDATE, never DELETE)
(N'auth', N'RefreshTokens', 'SIU'),
(N'auth', N'RememberedDevices', 'SIU'),
(N'auth', N'TwoFactorChallenges', 'SIU');

SET @sql = N'';
SELECT @sql += N'GRANT ' + STUFF(
        CASE WHEN m.Ops LIKE '%S%' THEN N', SELECT' ELSE N'' END +
        CASE WHEN m.Ops LIKE '%I%' THEN N', INSERT' ELSE N'' END +
        CASE WHEN m.Ops LIKE '%U%' THEN N', UPDATE' ELSE N'' END +
        CASE WHEN m.Ops LIKE '%D%' THEN N', DELETE' ELSE N'' END, 1, 2, N'')
    + N' ON ' + QUOTENAME(m.SchemaName) + N'.' + QUOTENAME(m.TableName) + N' TO [spc_runtime_role];' + CHAR(10)
FROM @matrix m;

-- Fails loudly if a table in the matrix does not exist (schema drift).
EXEC sys.sp_executesql @sql;

-- Any table in dbo/auth that is not in the matrix gets no access: report it for review.
SELECT s.name AS SchemaName, t.name AS TableNameWithoutGrant
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name IN (N'dbo', N'auth')
  AND NOT EXISTS (SELECT 1 FROM @matrix m WHERE m.SchemaName = s.name AND m.TableName = t.name);
