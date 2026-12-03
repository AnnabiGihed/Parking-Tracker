using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddRefreshPipelineSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refresh_runs_AreaCode_ScheduledForDate",
                table: "refresh_runs");

            migrationBuilder.AddColumn<string>(
                name: "Job",
                table: "refresh_runs",
                type: "text",
                nullable: false,
                defaultValue: "Daily");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_runs_AreaCode_Job_ScheduledForDate",
                table: "refresh_runs",
                columns: new[] { "AreaCode", "Job", "ScheduledForDate" });

            // The row foreign keys are deferrable so that a snapshot row can be inserted after its rows, once their hash is known.

            migrationBuilder.Sql("ALTER TABLE zone_surfaces ALTER CONSTRAINT \"FK_zone_surfaces_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE reserved_spaces ALTER CONSTRAINT \"FK_reserved_spaces_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE sector_mailles ALTER CONSTRAINT \"FK_sector_mailles_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE address_points ALTER CONSTRAINT \"FK_address_points_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE parking_rules ALTER CONSTRAINT \"FK_parking_rules_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE works ALTER CONSTRAINT \"FK_works_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE car_parks ALTER CONSTRAINT \"FK_car_parks_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE charging_points ALTER CONSTRAINT \"FK_charging_points_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");

            migrationBuilder.Sql("ALTER TABLE official_documents ALTER CONSTRAINT \"FK_official_documents_dataset_snapshots_SnapshotId\" DEFERRABLE INITIALLY IMMEDIATE;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE zone_surfaces ALTER CONSTRAINT \"FK_zone_surfaces_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE reserved_spaces ALTER CONSTRAINT \"FK_reserved_spaces_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE sector_mailles ALTER CONSTRAINT \"FK_sector_mailles_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE address_points ALTER CONSTRAINT \"FK_address_points_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE parking_rules ALTER CONSTRAINT \"FK_parking_rules_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE works ALTER CONSTRAINT \"FK_works_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE car_parks ALTER CONSTRAINT \"FK_car_parks_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE charging_points ALTER CONSTRAINT \"FK_charging_points_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");

            migrationBuilder.Sql("ALTER TABLE official_documents ALTER CONSTRAINT \"FK_official_documents_dataset_snapshots_SnapshotId\" NOT DEFERRABLE;");
            migrationBuilder.DropIndex(
                name: "IX_refresh_runs_AreaCode_Job_ScheduledForDate",
                table: "refresh_runs");

            migrationBuilder.DropColumn(
                name: "Job",
                table: "refresh_runs");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_runs_AreaCode_ScheduledForDate",
                table: "refresh_runs",
                columns: new[] { "AreaCode", "ScheduledForDate" });
        }
    }
}
