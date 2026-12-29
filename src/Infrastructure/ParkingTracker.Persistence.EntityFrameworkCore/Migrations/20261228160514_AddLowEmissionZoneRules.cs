using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddLowEmissionZoneRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "reference_lez_rules",
            columns: table => new
            {
                SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                FuelGroup = table.Column<string>(type: "text", nullable: false),
                Step = table.Column<string>(type: "text", nullable: false),
                Allowed = table.Column<bool>(type: "boolean", nullable: false),
                LastAllowedDay = table.Column<DateOnly>(type: "date", nullable: true),
                RulesReadOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference_lez_rules", x => new { x.SnapshotId, x.Ordinal });
                table.ForeignKey(
                    name: "FK_reference_lez_rules_dataset_snapshots_SnapshotId",
                    column: x => x.SnapshotId,
                    principalTable: "dataset_snapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // The rows are copied before the snapshot row is saved, in the same publication transaction, so the key to the snapshot is checked at commit.
        migrationBuilder.Sql("ALTER TABLE reference_lez_rules ALTER CONSTRAINT \"FK_reference_lez_rules_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "reference_lez_rules");
    }
}
