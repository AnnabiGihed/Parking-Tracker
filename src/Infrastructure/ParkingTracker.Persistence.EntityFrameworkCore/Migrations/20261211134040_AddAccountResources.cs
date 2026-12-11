using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddAccountResources : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "MaintenanceFailedOn",
            table: "account_profiles",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "MovedOn",
            table: "account_profiles",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "MovedRevision",
            table: "account_profiles",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "PayloadReducedOn",
            table: "account_profiles",
            type: "date",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Language",
            table: "account_preferences",
            type: "text",
            maxLength: 2,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text",
            oldMaxLength: 2);

        migrationBuilder.AddColumn<string>(
            name: "Appearance",
            table: "account_preferences",
            type: "text",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "MapLayersCarParks",
            table: "account_preferences",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "MapLayersChargers",
            table: "account_preferences",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "MapLayersSpaces",
            table: "account_preferences",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "MapLayersStreets",
            table: "account_preferences",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "MapLayersWorks",
            table: "account_preferences",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NavigationApp",
            table: "account_preferences",
            type: "text",
            maxLength: 16,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "account_cards",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false),
                SchemaVersion = table.Column<int>(type: "integer", nullable: false),
                KeyId = table.Column<string>(type: "text", maxLength: 8, nullable: false),
                Payload = table.Column<byte[]>(type: "bytea", nullable: false),
                UpdatedOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_account_cards", x => x.Id);
                table.ForeignKey(
                    name: "FK_account_cards_user_accounts_Id",
                    column: x => x.Id,
                    principalTable: "user_accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "account_parking_sessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false),
                SchemaVersion = table.Column<int>(type: "integer", nullable: false),
                KeyId = table.Column<string>(type: "text", maxLength: 8, nullable: false),
                Payload = table.Column<byte[]>(type: "bytea", nullable: false),
                UpdatedOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_account_parking_sessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_account_parking_sessions_user_accounts_Id",
                    column: x => x.Id,
                    principalTable: "user_accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "account_places",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false),
                SchemaVersion = table.Column<int>(type: "integer", nullable: false),
                KeyId = table.Column<string>(type: "text", maxLength: 8, nullable: false),
                Payload = table.Column<byte[]>(type: "bytea", nullable: false),
                UpdatedOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_account_places", x => x.Id);
                table.ForeignKey(
                    name: "FK_account_places_user_accounts_Id",
                    column: x => x.Id,
                    principalTable: "user_accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "account_cards");

        migrationBuilder.DropTable(
            name: "account_parking_sessions");

        migrationBuilder.DropTable(
            name: "account_places");

        migrationBuilder.DropColumn(
            name: "MaintenanceFailedOn",
            table: "account_profiles");

        migrationBuilder.DropColumn(
            name: "MovedOn",
            table: "account_profiles");

        migrationBuilder.DropColumn(
            name: "MovedRevision",
            table: "account_profiles");

        migrationBuilder.DropColumn(
            name: "PayloadReducedOn",
            table: "account_profiles");

        migrationBuilder.DropColumn(
            name: "Appearance",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "MapLayersCarParks",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "MapLayersChargers",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "MapLayersSpaces",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "MapLayersStreets",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "MapLayersWorks",
            table: "account_preferences");

        migrationBuilder.DropColumn(
            name: "NavigationApp",
            table: "account_preferences");

        migrationBuilder.AlterColumn<string>(
            name: "Language",
            table: "account_preferences",
            type: "text",
            maxLength: 2,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "text",
            oldMaxLength: 2,
            oldNullable: true);
    }
}
