using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NiftyPrediction.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBelPaperSignals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BelPaperSignals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Symbol = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ModelVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SignalType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TimestampUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RecordedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Inputs = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EntryUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EntryPrice = table.Column<decimal>(type: "decimal(20,8)", precision: 20, scale: 8, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FinishedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    After3 = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    After5 = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    After10 = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MaxAdverse = table.Column<decimal>(type: "decimal(20,12)", precision: 20, scale: 12, nullable: false),
                    MaxFavorable = table.Column<decimal>(type: "decimal(20,12)", precision: 20, scale: 12, nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BelPaperSignals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BelPaperSignals_FinishedUtc_TimestampUtc",
                table: "BelPaperSignals",
                columns: new[] { "FinishedUtc", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BelPaperSignals_TimestampUtc_Symbol_ModelVersion_SignalType",
                table: "BelPaperSignals",
                columns: new[] { "TimestampUtc", "Symbol", "ModelVersion", "SignalType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BelPaperSignals");
        }
    }
}
