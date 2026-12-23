using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddOccupiedSpaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "occupied_space_notice_version",
            table: "account_preferences",
            type: "text",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "share_occupied_space",
            table: "account_preferences",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateOnly>(
            name: "share_occupied_space_since",
            table: "account_preferences",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "occupied_spaces",
            columns: table => new
            {
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<Point>(type: "geometry(Point,3857)", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_occupied_spaces", x => x.claim_id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_occupied_spaces_expires_at",
            table: "occupied_spaces",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "IX_occupied_spaces_position",
            table: "occupied_spaces",
            column: "position")
            .Annotation("Npgsql:IndexMethod", "gist");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "occupied_spaces");

        migrationBuilder.DropColumn(
            name: "occupied_space_notice_version",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "share_occupied_space",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "share_occupied_space_since",
            table: "account_preferences");
    }
}
