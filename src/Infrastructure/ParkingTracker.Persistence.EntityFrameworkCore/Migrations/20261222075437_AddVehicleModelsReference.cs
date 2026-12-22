using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddVehicleModelsReference : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "reference_vehicle_models",
            columns: table => new
            {
                SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                MakeCode = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                FirstYear = table.Column<int>(type: "integer", nullable: true),
                LastYear = table.Column<int>(type: "integer", nullable: true),
                Registrations = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference_vehicle_models", x => new { x.SnapshotId, x.Ordinal });
                table.ForeignKey(
                    name: "FK_reference_vehicle_models_dataset_snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "dataset_snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_reference_vehicle_models_SnapshotId_MakeCode",
            table: "reference_vehicle_models",
            columns: new[] { "SnapshotId", "MakeCode" });

        // The rows are copied before the snapshot row is saved, in the same publication transaction, so the key to the snapshot is checked at commit.
        migrationBuilder.Sql("ALTER TABLE reference_vehicle_models ALTER CONSTRAINT \"FK_reference_vehicle_models_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "reference_vehicle_models");
    }
}
