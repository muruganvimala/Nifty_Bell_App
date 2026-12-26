using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NiftyPrediction.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMarketCollectionStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MarketCollectionStatuses",
                columns: table => new
                {
                    Symbol = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Interval = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    RequestedFromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RequestedToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ProcessedFromDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProcessedToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    InsertedCandles = table.Column<int>(type: "int", nullable: false),
                    SkippedDuplicates = table.Column<int>(type: "int", nullable: false),
                    FailedRequests = table.Column<int>(type: "int", nullable: false),
                    LastSuccessfulUpdateUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketCollectionStatuses", x => new { x.Symbol, x.Interval });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MarketCollectionStatuses");
        }
    }
}
