using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddSpotAvailabilityCounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "availability_notice_version",
            table: "account_preferences",
            type: "text",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "share_availability",
            table: "account_preferences",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateOnly>(
            name: "share_availability_since",
            table: "account_preferences",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "show_availability_layer",
            table: "account_preferences",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "availability_counts",
            columns: table => new
            {
                segment_key = table.Column<string>(type: "text", nullable: false),
                bucket_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                parked = table.Column<int>(type: "integer", nullable: false),
                left = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_availability_counts", x => new { x.segment_key, x.bucket_start });
            });

        migrationBuilder.CreateTable(
            name: "availability_daily_totals",
            columns: table => new
            {
                day = table.Column<DateOnly>(type: "date", nullable: false),
                events_received = table.Column<int>(type: "integer", nullable: false),
                events_counted = table.Column<int>(type: "integer", nullable: false),
                segments_published = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_availability_daily_totals", x => x.day);
            });

        migrationBuilder.CreateIndex(
            name: "IX_availability_counts_bucket_start",
            table: "availability_counts",
            column: "bucket_start");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "availability_counts");

        migrationBuilder.DropTable(
            name: "availability_daily_totals");

        migrationBuilder.DropColumn(
            name: "availability_notice_version",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "share_availability",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "share_availability_since",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "show_availability_layer",
            table: "account_preferences");
    }
}
