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
 * rights; the serving principal must never be able to run it). It is idempotent and fail-closed:
 *   1. It first validates that every matrix table exists; if any is missing (schema drift) it aborts
 *      with an error listing them BEFORE changing anything.
 *   2. Everything else runs in ONE transaction (XACT_ABORT ON): any failure rolls back to the
 *      previous grants, so the role is never left without them.
 *   3. Inside the transaction it creates spc_runtime_role if missing, revokes EVERY database-level
 *      (class 0), schema-level (class 3) and object/column-level (class 1) permission of the role,
 *      removes the role and its members from the broad fixed roles (db_owner, db_securityadmin,
 *      db_accessadmin, db_backupoperator, db_ddladmin, db_datareader, db_datawriter,
 *      db_denydatareader, db_denydatawriter), and grants exactly the matrix again. CONNECT is not
 *      granted to the role; members get it from their own user.
 *   4. After COMMIT it returns result sets: "OUTSIDE THE MATRIX" (any permission or membership of the
 *      role or its members that is not in the matrix; it must be EMPTY) and the tables without grant.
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

-- 1) Grant matrix. Ops: S=SELECT I=INSERT U=UPDATE D=DELETE.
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


-- 2) Fail closed: validate the matrix BEFORE touching any grant.
DECLARE @missing nvarchar(max) =
    (SELECT STRING_AGG(CAST(QUOTENAME(m.SchemaName) + N'.' + QUOTENAME(m.TableName) AS nvarchar(max)), N', ')
     FROM @matrix m
     WHERE OBJECT_ID(QUOTENAME(m.SchemaName) + N'.' + QUOTENAME(m.TableName), N'U') IS NULL);
IF @missing IS NOT NULL
BEGIN
    DECLARE @message nvarchar(2000) = LEFT(N'runtime-grants aborted, nothing was changed. Matrix tables missing from the database: ' + @missing, 2000);
    THROW 50001, @message, 1;
END;

BEGIN TRANSACTION;

IF DATABASE_PRINCIPAL_ID(N'spc_runtime_role') IS NULL
    CREATE ROLE [spc_runtime_role];

DECLARE @sql nvarchar(max) = N'';

-- 3) Revoke every database-level (0), schema-level (3) and object/column-level (1) GRANT of the role.
--    DENY entries are kept: a DBA may add them as defense in depth, and REVOKE would silently remove them.
SELECT @sql += N'REVOKE ' + dp.permission_name + CASE
        WHEN dp.class = 3 THEN N' ON SCHEMA::' + QUOTENAME(SCHEMA_NAME(dp.major_id))
        WHEN dp.class = 1 THEN N' ON ' + QUOTENAME(OBJECT_SCHEMA_NAME(dp.major_id)) + N'.' + QUOTENAME(OBJECT_NAME(dp.major_id))
             + CASE WHEN dp.minor_id > 0 THEN N' (' + QUOTENAME(COL_NAME(dp.major_id, dp.minor_id)) + N')' ELSE N'' END
        ELSE N'' END
    + N' FROM [spc_runtime_role] CASCADE;' + CHAR(10)
FROM sys.database_permissions dp
JOIN sys.database_principals p ON p.principal_id = dp.grantee_principal_id
WHERE p.name = N'spc_runtime_role'
  AND dp.state IN ('G', 'W')
  AND (dp.class IN (0, 3) OR (dp.class = 1 AND OBJECT_NAME(dp.major_id) IS NOT NULL));
IF LEN(@sql) > 0 EXEC sys.sp_executesql @sql;

-- 4) Remove the role and its members from broad fixed roles that widen access.
--    db_denydatareader/db_denydatawriter only restrict, so memberships there are kept.
SET @sql = N'';
SELECT @sql += N'ALTER ROLE ' + QUOTENAME(fr.name) + N' DROP MEMBER ' + QUOTENAME(mem.name) + N';' + CHAR(10)
FROM sys.database_role_members rm
JOIN sys.database_principals fr ON fr.principal_id = rm.role_principal_id
JOIN sys.database_principals mem ON mem.principal_id = rm.member_principal_id
WHERE fr.name IN (N'db_owner', N'db_securityadmin', N'db_accessadmin', N'db_backupoperator', N'db_ddladmin',
                  N'db_datareader', N'db_datawriter')
  AND (mem.name = N'spc_runtime_role'
       OR mem.principal_id IN (SELECT rm2.member_principal_id
                               FROM sys.database_role_members rm2
                               JOIN sys.database_principals r2 ON r2.principal_id = rm2.role_principal_id
                               WHERE r2.name = N'spc_runtime_role'));
IF LEN(@sql) > 0 EXEC sys.sp_executesql @sql;

-- 5) Grant the matrix.
SET @sql = N'';
SELECT @sql += N'GRANT ' + STUFF(
        CASE WHEN m.Ops LIKE '%S%' THEN N', SELECT' ELSE N'' END +
        CASE WHEN m.Ops LIKE '%I%' THEN N', INSERT' ELSE N'' END +
        CASE WHEN m.Ops LIKE '%U%' THEN N', UPDATE' ELSE N'' END +
        CASE WHEN m.Ops LIKE '%D%' THEN N', DELETE' ELSE N'' END, 1, 2, N'')
    + N' ON ' + QUOTENAME(m.SchemaName) + N'.' + QUOTENAME(m.TableName) + N' TO [spc_runtime_role];' + CHAR(10)
FROM @matrix m;
EXEC sys.sp_executesql @sql;

COMMIT TRANSACTION;

-- 6) Result set "OUTSIDE THE MATRIX": must be EMPTY. Permissions and memberships of the role or its
--    members that are not part of the matrix (members legitimately hold CONNECT on the database).
WITH principals AS (
    SELECT p.principal_id, p.name, CAST(1 AS bit) AS IsRole
    FROM sys.database_principals p WHERE p.name = N'spc_runtime_role'
    UNION
    SELECT mem.principal_id, mem.name, CAST(0 AS bit)
    FROM sys.database_role_members rm
    JOIN sys.database_principals r ON r.principal_id = rm.role_principal_id
    JOIN sys.database_principals mem ON mem.principal_id = rm.member_principal_id
    WHERE r.name = N'spc_runtime_role')
SELECT N'OUTSIDE THE MATRIX' AS Report, pr.name COLLATE DATABASE_DEFAULT AS Principal, N'PERMISSION' AS Kind,
       CAST(dp.state_desc + N' ' + dp.permission_name + N' on class ' + dp.class_desc
         + ISNULL(N' ' + CASE WHEN dp.class = 3 THEN SCHEMA_NAME(dp.major_id)
                              WHEN dp.class = 1 THEN OBJECT_SCHEMA_NAME(dp.major_id) + N'.' + OBJECT_NAME(dp.major_id) END, N'') AS nvarchar(400)) COLLATE DATABASE_DEFAULT AS Detail
FROM principals pr
JOIN sys.database_permissions dp ON dp.grantee_principal_id = pr.principal_id
WHERE dp.state <> 'D' -- kept DENY entries only restrict access
  AND NOT (pr.IsRole = 0 AND dp.class = 0 AND dp.permission_name = N'CONNECT' AND dp.state = 'G')
  AND NOT (dp.class = 1 AND dp.minor_id = 0 AND dp.state = 'G' AND EXISTS (
        SELECT 1 FROM @matrix m
        WHERE m.SchemaName = OBJECT_SCHEMA_NAME(dp.major_id) AND m.TableName = OBJECT_NAME(dp.major_id)
          AND pr.IsRole = 1
          AND m.Ops LIKE N'%' + CASE dp.permission_name WHEN N'SELECT' THEN 'S' WHEN N'INSERT' THEN 'I'
                                       WHEN N'UPDATE' THEN 'U' WHEN N'DELETE' THEN 'D' ELSE '!' END + N'%'))
UNION ALL
SELECT N'OUTSIDE THE MATRIX', pr.name COLLATE DATABASE_DEFAULT, N'MEMBERSHIP', CAST(N'member of ' + r.name AS nvarchar(400)) COLLATE DATABASE_DEFAULT
FROM principals pr
JOIN sys.database_role_members rm ON rm.member_principal_id = pr.principal_id
JOIN sys.database_principals r ON r.principal_id = rm.role_principal_id
WHERE r.name NOT IN (N'spc_runtime_role', N'db_denydatareader', N'db_denydatawriter');

-- 7) Any table in dbo/auth that is not in the matrix gets no access: report it for review.
SELECT s.name AS SchemaName, t.name AS TableNameWithoutGrant
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE s.name IN (N'dbo', N'auth')
  AND NOT EXISTS (SELECT 1 FROM @matrix m WHERE m.SchemaName = s.name AND m.TableName = t.name);
