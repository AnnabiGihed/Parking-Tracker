using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class AddCityDocumentUploads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "city_document_uploads",
            columns: table => new
            {
                Url = table.Column<string>(type: "text", nullable: false),
                Content = table.Column<byte[]>(type: "bytea", nullable: false),
                ETag = table.Column<string>(type: "text", nullable: true),
                LastModified = table.Column<string>(type: "text", nullable: true),
                Sha256 = table.Column<string>(type: "text", nullable: false),
                ReceivedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_city_document_uploads", x => x.Url);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "city_document_uploads");
    }
}
