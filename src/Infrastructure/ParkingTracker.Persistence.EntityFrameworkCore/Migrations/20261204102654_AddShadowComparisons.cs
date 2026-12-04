using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddShadowComparisons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "shadow");

            migrationBuilder.CreateTable(
                name: "comparisons",
                schema: "shadow",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PointId = table.Column<string>(type: "text", nullable: false),
                    Card = table.Column<string>(type: "text", nullable: false),
                    Class = table.Column<string>(type: "text", nullable: false),
                    UpstreamVerdict = table.Column<string>(type: "text", nullable: false),
                    ServerVerdict = table.Column<string>(type: "text", nullable: false),
                    UpstreamDetail = table.Column<string>(type: "text", nullable: false),
                    ServerDetail = table.Column<string>(type: "text", nullable: false),
                    UpstreamNotes = table.Column<string>(type: "text", nullable: false),
                    ServerNotes = table.Column<string>(type: "text", nullable: false),
                    UpstreamZoneId = table.Column<string>(type: "text", nullable: true),
                    ServerZoneId = table.Column<string>(type: "text", nullable: true),
                    UpstreamTariff = table.Column<string>(type: "text", nullable: true),
                    ServerTariff = table.Column<string>(type: "text", nullable: true),
                    ServerVerifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_comparisons", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_comparisons_RunAtUtc",
                schema: "shadow",
                table: "comparisons",
                column: "RunAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "comparisons",
                schema: "shadow");
        }
    }
}
