using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddAccountPreferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "account_preferences",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Language = table.Column<string>(type: "text", maxLength: 2, nullable: false),
                UpdatedOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_account_preferences", x => x.Id);
                table.ForeignKey(
                    name: "FK_account_preferences_user_accounts_Id",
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
            name: "account_preferences");
    }
}
