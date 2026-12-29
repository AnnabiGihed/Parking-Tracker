using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddCarShares : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "car_shares",
            columns: table => new
            {
                owner_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                code_hash = table.Column<string>(type: "text", maxLength: 64, nullable: true),
                code_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                revision_base = table.Column<long>(type: "bigint", nullable: true),
                joined_on = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_car_shares", x => x.owner_account_id);
                table.CheckConstraint("ck_car_shares_code_with_expiry", "(code_hash IS NULL) = (code_expires_at IS NULL)");
                table.CheckConstraint("ck_car_shares_member_is_not_owner", "member_account_id <> owner_account_id");
                table.CheckConstraint("ck_car_shares_member_with_revision_base", "(member_account_id IS NULL) = (revision_base IS NULL)");
                table.ForeignKey(
                    name: "FK_car_shares_user_accounts_member_account_id",
                    column: x => x.member_account_id,
                    principalTable: "user_accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_car_shares_user_accounts_owner_account_id",
                    column: x => x.owner_account_id,
                    principalTable: "user_accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_car_shares_code_hash",
            table: "car_shares",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_car_shares_member_account_id",
            table: "car_shares",
            column: "member_account_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "car_shares");
    }
}
