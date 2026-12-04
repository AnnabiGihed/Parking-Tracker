using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddAreaOutlines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "area_outlines",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    AreaCode = table.Column<string>(type: "text", nullable: false),
                    NationalCode = table.Column<string>(type: "text", nullable: false),
                    FrenchName = table.Column<string>(type: "text", nullable: false),
                    DutchName = table.Column<string>(type: "text", nullable: false),
                    Shape = table.Column<MultiPolygon>(type: "geometry(MultiPolygon,3857)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_area_outlines", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_area_outlines_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_area_outlines_Shape",
                table: "area_outlines",
                column: "Shape")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.Sql("ALTER TABLE area_outlines ALTER CONSTRAINT \"FK_area_outlines_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "area_outlines");
        }
    }
}
