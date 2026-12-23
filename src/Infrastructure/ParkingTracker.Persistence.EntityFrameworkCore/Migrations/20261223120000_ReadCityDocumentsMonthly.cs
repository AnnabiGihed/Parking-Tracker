using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class ReadCityDocumentsMonthly : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The jobs host seeds a schedule once and never overwrites it, so the new default alone would leave a running server on the old one
        // (ADR-0052). Only the old default is replaced: a schedule that an admin changed stays.
        migrationBuilder.Sql("""
            UPDATE coverage_areas
            SET "Schedules" = jsonb_set("Schedules", '{CityDocuments,Cron}', '"20 6 1 * *"'), "Version" = "Version" + 1
            WHERE "Code" = 'bruxelles' AND "Schedules" #>> '{CityDocuments,Cron}' = '20 */6 * * *';
            """);

        migrationBuilder.Sql("""
            UPDATE coverage_areas
            SET "Schedules" = jsonb_set("Schedules", '{CitySectors,Cron}', '"30 4 1 * *"'), "Version" = "Version" + 1
            WHERE "Code" = 'region' AND "Schedules" #>> '{CitySectors,Cron}' = '30 4 * * *';
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE coverage_areas
            SET "Schedules" = jsonb_set("Schedules", '{CityDocuments,Cron}', '"20 */6 * * *"'), "Version" = "Version" + 1
            WHERE "Code" = 'bruxelles' AND "Schedules" #>> '{CityDocuments,Cron}' = '20 6 1 * *';
            """);

        migrationBuilder.Sql("""
            UPDATE coverage_areas
            SET "Schedules" = jsonb_set("Schedules", '{CitySectors,Cron}', '"30 4 * * *"'), "Version" = "Version" + 1
            WHERE "Code" = 'region' AND "Schedules" #>> '{CitySectors,Cron}' = '30 4 1 * *';
            """);
    }
}
