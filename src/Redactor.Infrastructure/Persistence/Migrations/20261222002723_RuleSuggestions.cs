using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Redactor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RuleSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categories",
                columns: table => new
                {
                    Code = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Layer = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categories", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "DetectionRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    Version = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SuggestionCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DetectionRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DetectionRuns_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Suggestions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    DetectionRunId = table.Column<long>(type: "bigint", nullable: true),
                    Source = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    CategoryCode = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CharStart = table.Column<int>(type: "int", nullable: false),
                    CharEnd = table.Column<int>(type: "int", nullable: false),
                    Segments = table.Column<string>(type: "varchar(400)", unicode: false, maxLength: 400, nullable: false),
                    DetectorId = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Confidence = table.Column<double>(type: "float", nullable: true),
                    Status = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    DecidedByUserId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suggestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Suggestions_AspNetUsers_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Suggestions_Categories_CategoryCode",
                        column: x => x.CategoryCode,
                        principalTable: "Categories",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Suggestions_DetectionRuns_DetectionRunId",
                        column: x => x.DetectionRunId,
                        principalTable: "DetectionRuns",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Suggestions_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SuggestionRegions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SuggestionId = table.Column<long>(type: "bigint", nullable: false),
                    PageNumber = table.Column<int>(type: "int", nullable: false),
                    X0 = table.Column<double>(type: "float", nullable: false),
                    Y0 = table.Column<double>(type: "float", nullable: false),
                    X1 = table.Column<double>(type: "float", nullable: false),
                    Y1 = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SuggestionRegions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SuggestionRegions_Suggestions_SuggestionId",
                        column: x => x.SuggestionId,
                        principalTable: "Suggestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Categories",
                columns: new[] { "Code", "DisplayName", "Layer" },
                values: new object[,]
                {
                    { "DL_NUMBER", "Driver's license number", "Both" },
                    { "DOB", "Date of birth", "Both" },
                    { "EMAIL", "Personal email address", "Both" },
                    { "FINANCIAL_ACCT", "Bank, routing or card number", "Both" },
                    { "HOME_ADDRESS", "Home or mailing address", "Llm" },
                    { "MEDICAL", "Medical information", "Llm" },
                    { "PERSON_NAME", "Name of a private person", "Llm" },
                    { "PHONE", "Personal phone number", "Both" },
                    { "SSN", "Social Security number", "Both" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_DetectionRuns_DocumentId",
                table: "DetectionRuns",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_SuggestionRegions_SuggestionId",
                table: "SuggestionRegions",
                column: "SuggestionId");

            migrationBuilder.CreateIndex(
                name: "IX_Suggestions_CategoryCode",
                table: "Suggestions",
                column: "CategoryCode");

            migrationBuilder.CreateIndex(
                name: "IX_Suggestions_DecidedByUserId",
                table: "Suggestions",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Suggestions_DetectionRunId",
                table: "Suggestions",
                column: "DetectionRunId");

            migrationBuilder.CreateIndex(
                name: "IX_Suggestions_DocumentId_CharStart",
                table: "Suggestions",
                columns: new[] { "DocumentId", "CharStart" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SuggestionRegions");

            migrationBuilder.DropTable(
                name: "Suggestions");

            migrationBuilder.DropTable(
                name: "Categories");

            migrationBuilder.DropTable(
                name: "DetectionRuns");
        }
    }
}
