using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddReferenceData : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "reference_city_sectors",
            columns: table => new
            {
                SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                SectorId = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                NameNl = table.Column<string>(type: "text", nullable: false),
                Municipality = table.Column<string>(type: "text", nullable: true),
                South = table.Column<decimal>(type: "numeric", nullable: true),
                West = table.Column<decimal>(type: "numeric", nullable: true),
                North = table.Column<decimal>(type: "numeric", nullable: true),
                East = table.Column<decimal>(type: "numeric", nullable: true),
                Sources = table.Column<string>(type: "jsonb", nullable: false),
                Streets = table.Column<string>(type: "jsonb", nullable: false),
                Tolerances = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference_city_sectors", x => new { x.SnapshotId, x.Ordinal });
                table.ForeignKey(
                    name: "FK_reference_city_sectors_dataset_snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "dataset_snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "reference_municipalities",
            columns: table => new
            {
                SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                MunicipalityId = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                NameNl = table.Column<string>(type: "text", nullable: false),
                Mu = table.Column<string>(type: "text", nullable: false),
                Kind = table.Column<string>(type: "text", nullable: false),
                Prefixes = table.Column<string>(type: "jsonb", nullable: false),
                Lims = table.Column<string>(type: "jsonb", nullable: false),
                NoteKey = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference_municipalities", x => new { x.SnapshotId, x.Ordinal });
                table.ForeignKey(
                    name: "FK_reference_municipalities_dataset_snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "dataset_snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "reference_tolerance_sectors",
            columns: table => new
            {
                SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                SectorId = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                NameNl = table.Column<string>(type: "text", nullable: false),
                Municipality = table.Column<string>(type: "text", nullable: true),
                South = table.Column<decimal>(type: "numeric", nullable: true),
                West = table.Column<decimal>(type: "numeric", nullable: true),
                North = table.Column<decimal>(type: "numeric", nullable: true),
                East = table.Column<decimal>(type: "numeric", nullable: true),
                Sources = table.Column<string>(type: "jsonb", nullable: false),
                Streets = table.Column<string>(type: "jsonb", nullable: false),
                Tolerances = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference_tolerance_sectors", x => new { x.SnapshotId, x.Ordinal });
                table.ForeignKey(
                    name: "FK_reference_tolerance_sectors_dataset_snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "dataset_snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // The rows are copied before the snapshot row is saved, in the same publication transaction, so the key to the snapshot is checked at commit.
        migrationBuilder.Sql("ALTER TABLE reference_municipalities ALTER CONSTRAINT \"FK_reference_municipalities_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
        migrationBuilder.Sql("ALTER TABLE reference_city_sectors ALTER CONSTRAINT \"FK_reference_city_sectors_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
        migrationBuilder.Sql("ALTER TABLE reference_tolerance_sectors ALTER CONSTRAINT \"FK_reference_tolerance_sectors_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "reference_city_sectors");

        migrationBuilder.DropTable(
            name: "reference_municipalities");

        migrationBuilder.DropTable(
            name: "reference_tolerance_sectors");
    }
}
