using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Redactor.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the deadline rules, the holiday table and the deadline columns on requests (ADR 0005).
    /// Requests that already exist were all received before 2027, so they get the calendar-day rule. Holidays
    /// are seeded on startup, after this runs, so the backfill skips weekends only: re-save the received date of
    /// an existing request to recalculate it with holidays.
    /// </summary>
    public partial class DeadlineEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeadlineRuleId",
                table: "RecordsRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DeterminationDueDate",
                table: "RecordsRequests",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "RecordsRequests",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExtendedDueDate",
                table: "RecordsRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExtendedOn",
                table: "RecordsRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionReason",
                table: "RecordsRequests",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeadlineRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    InitialDays = table.Column<int>(type: "int", nullable: false),
                    ExtensionDays = table.Column<int>(type: "int", nullable: false),
                    DayType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    RollForwardToBusinessDay = table.Column<bool>(type: "bit", nullable: false),
                    Citation = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeadlineRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Holidays",
                columns: table => new
                {
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Holidays", x => x.Date);
                });

            migrationBuilder.InsertData(
                table: "DeadlineRules",
                columns: new[] { "Id", "Citation", "Code", "DayType", "EffectiveFrom", "ExtensionDays", "InitialDays", "Notes", "RollForwardToBusinessDay" },
                values: new object[,]
                {
                    { 1, "Gov. Code §7922.535 (former §6253(c) before 2023)", "CPRA-CALENDAR", "Calendar", new DateOnly(2000, 1, 1), 14, 10, "10 calendar days to determine, extendable by written notice by up to 14 days for unusual circumstances. A deadline on a weekend or holiday moves to the next business day (Gov. Code §6800; CCP §§12, 12a).", true },
                    { 2, "Gov. Code §7922.535, as amended by AB 1821 (2026)", "CPRA-AB1821", "Business", new DateOnly(2027, 1, 1), 14, 10, "10 business days to determine, extendable by written notice by up to 14 business days. Based on law-firm summaries; confirm against the chaptered text (ADR 0005).", true }
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecordsRequests_DeadlineRuleId",
                table: "RecordsRequests",
                column: "DeadlineRuleId");

            migrationBuilder.CreateIndex(
                name: "IX_RecordsRequests_Status_DueDate",
                table: "RecordsRequests",
                columns: new[] { "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_DeadlineRules_Code",
                table: "DeadlineRules",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeadlineRules_EffectiveFrom",
                table: "DeadlineRules",
                column: "EffectiveFrom",
                unique: true);

            migrationBuilder.Sql(
                """
                UPDATE r
                SET DeadlineRuleId = 1, DeterminationDueDate = d.Due, DueDate = d.Due
                FROM dbo.RecordsRequests AS r
                CROSS APPLY (SELECT DATEADD(day, 10, r.ReceivedDate) AS Raw) AS x
                -- Day 0 of 1900-01-01 was a Monday, so 5 is Saturday and 6 is Sunday.
                CROSS APPLY (SELECT DATEADD(day, CASE DATEDIFF(day, '19000101', x.Raw) % 7 WHEN 5 THEN 2 WHEN 6 THEN 1 ELSE 0 END, x.Raw) AS Due) AS d
                WHERE r.DeadlineRuleId = 0;
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_RecordsRequests_DeadlineRules_DeadlineRuleId",
                table: "RecordsRequests",
                column: "DeadlineRuleId",
                principalTable: "DeadlineRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RecordsRequests_DeadlineRules_DeadlineRuleId",
                table: "RecordsRequests");

            migrationBuilder.DropTable(
                name: "DeadlineRules");

            migrationBuilder.DropTable(
                name: "Holidays");

            migrationBuilder.DropIndex(
                name: "IX_RecordsRequests_DeadlineRuleId",
                table: "RecordsRequests");

            migrationBuilder.DropIndex(
                name: "IX_RecordsRequests_Status_DueDate",
                table: "RecordsRequests");

            migrationBuilder.DropColumn(
                name: "DeadlineRuleId",
                table: "RecordsRequests");

            migrationBuilder.DropColumn(
                name: "DeterminationDueDate",
                table: "RecordsRequests");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "RecordsRequests");

            migrationBuilder.DropColumn(
                name: "ExtendedDueDate",
                table: "RecordsRequests");

            migrationBuilder.DropColumn(
                name: "ExtendedOn",
                table: "RecordsRequests");

            migrationBuilder.DropColumn(
                name: "ExtensionReason",
                table: "RecordsRequests");
        }
    }
}
