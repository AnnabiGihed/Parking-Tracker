using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddAvailabilitySegments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "availability_segments",
            columns: table => new
            {
                segment_key = table.Column<string>(type: "text", nullable: false),
                area_code = table.Column<string>(type: "text", nullable: false),
                french_street = table.Column<string>(type: "text", nullable: false),
                dutch_street = table.Column<string>(type: "text", nullable: false),
                geometry = table.Column<MultiPolygon>(type: "geometry(MultiPolygon,3857)", nullable: false),
                enabled = table.Column<bool>(type: "boolean", nullable: false),
                retired_on = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_availability_segments", x => x.segment_key);
            });

        migrationBuilder.CreateIndex(
            name: "IX_availability_segments_area_code",
            table: "availability_segments",
            column: "area_code");

        migrationBuilder.CreateIndex(
            name: "IX_availability_segments_geometry",
            table: "availability_segments",
            column: "geometry")
            .Annotation("Npgsql:IndexMethod", "gist");

        migrationBuilder.CreateIndex(
            name: "IX_availability_segments_retired_on",
            table: "availability_segments",
            column: "retired_on");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "availability_segments");
    }
}
