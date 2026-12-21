-- Least-privilege permissions for the application's database user.
--
-- Run as a database administrator after migrations, for example:
--   sqlcmd -S <server> -d Redactor -v AppUser="redactor-app" -i grant-app-permissions.sql
--
-- Migrations run under a separate, privileged identity (the deployment pipeline in S12). The
-- application user can read and write data but cannot change the schema, and it can only INSERT and
-- SELECT audit events. Together with the TR_AuditEvents_AppendOnly trigger and the hash chain this
-- makes the audit log append-only:
--   * DENY UPDATE, DELETE   - the app cannot rewrite or remove audit rows;
--   * no ALTER              - the app cannot TRUNCATE the table or disable the trigger;
--   * the trigger           - blocks UPDATE and DELETE for anyone who does have the permission;
--   * the hash chain        - makes any change made by an administrator detectable (GET /audit/verify-chain).
--
-- The script is idempotent. On Azure SQL with a managed identity, create the user first with:
--   CREATE USER [$(AppUser)] FROM EXTERNAL PROVIDER;

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF DATABASE_PRINCIPAL_ID(N'redactor_app_role') IS NULL
    CREATE ROLE redactor_app_role;

-- Data access on the dbo schema (tables and the request-number sequence). No DDL rights.
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO redactor_app_role;

-- The audit log: insert and read only.
DENY UPDATE, DELETE ON OBJECT::dbo.AuditEvents TO redactor_app_role;

-- Migration history is managed by the pipeline, not the app.
DENY INSERT, UPDATE, DELETE ON OBJECT::dbo.__EFMigrationsHistory TO redactor_app_role;

IF DATABASE_PRINCIPAL_ID(N'$(AppUser)') IS NOT NULL
   AND IS_ROLEMEMBER(N'redactor_app_role', N'$(AppUser)') = 0
    ALTER ROLE redactor_app_role ADD MEMBER [$(AppUser)];

COMMIT TRANSACTION;
