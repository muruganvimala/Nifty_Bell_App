using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NiftyPrediction.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPredictionHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PredictionHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Symbol = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    PredictionClass = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    DownProbability = table.Column<double>(type: "float", nullable: false),
                    SidewaysProbability = table.Column<double>(type: "float", nullable: false),
                    UpProbability = table.Column<double>(type: "float", nullable: false),
                    InputCandleTimeUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PredictionTimeUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ModelVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ModelHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DataQuality = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    VolumeStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    InferenceDurationMs = table.Column<long>(type: "bigint", nullable: false),
                    AsOfUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PredictionHistory", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PredictionHistory_Symbol_ModelVersion_InputCandleTimeUtc",
                table: "PredictionHistory",
                columns: new[] { "Symbol", "ModelVersion", "InputCandleTimeUtc" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PredictionHistory");
        }
    }
}
