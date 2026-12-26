using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NiftyPrediction.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLiveCollectorStatusAndCandleQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DataQuality",
                table: "MarketCandles",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ObservedTickCount",
                table: "MarketCandles",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "MarketLiveCollectorStatuses",
                columns: table => new
                {
                    Symbol = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ConnectionState = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    LastSuccessfulTickUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastFinalizedOneMinuteUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastFinalizedFiveMinuteUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReconnectionCount = table.Column<int>(type: "int", nullable: false),
                    ProcessingErrors = table.Column<int>(type: "int", nullable: false),
                    MissingDataDetected = table.Column<bool>(type: "bit", nullable: false),
                    LastGapUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Detail = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketLiveCollectorStatuses", x => x.Symbol);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MarketLiveCollectorStatuses");

            migrationBuilder.DropColumn(
                name: "DataQuality",
                table: "MarketCandles");

            migrationBuilder.DropColumn(
                name: "ObservedTickCount",
                table: "MarketCandles");
        }
    }
}
