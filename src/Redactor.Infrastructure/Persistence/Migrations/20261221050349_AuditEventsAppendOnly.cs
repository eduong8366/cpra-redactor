using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Redactor.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Blocks UPDATE and DELETE on AuditEvents, even for logins that have the permission.
    /// TRUNCATE bypasses triggers; it needs ALTER on the table, which the application login is never
    /// granted (see Sql/grant-app-permissions.sql).
    /// </summary>
    public partial class AuditEventsAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TRIGGER dbo.TR_AuditEvents_AppendOnly
                ON dbo.AuditEvents
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                    THROW 51001, 'AuditEvents is append-only: UPDATE and DELETE are not allowed.', 1;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS dbo.TR_AuditEvents_AppendOnly;");
        }
    }
}
