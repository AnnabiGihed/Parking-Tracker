using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddParkingData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "coverage_areas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Schedules = table.Column<string>(type: "jsonb", nullable: false),
                    Audit_CreatedBy = table.Column<string>(type: "text", nullable: true),
                    Audit_ModifiedBy = table.Column<string>(type: "text", nullable: true),
                    Audit_CreatedOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Audit_ModifiedOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedBy = table.Column<string>(type: "text", nullable: true),
                    DeletedOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_coverage_areas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "dataset_snapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AreaCode = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    FetchedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ContentHash = table.Column<string>(type: "text", maxLength: 64, nullable: false),
                    RowCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    RejectionCode = table.Column<string>(type: "text", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dataset_snapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "refresh_runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AreaCode = table.Column<string>(type: "text", nullable: false),
                    Trigger = table.Column<string>(type: "text", nullable: false),
                    Attempt = table.Column<int>(type: "integer", nullable: false),
                    ScheduledForDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FailureCode = table.Column<string>(type: "text", nullable: true),
                    Audit_CreatedBy = table.Column<string>(type: "text", nullable: true),
                    Audit_ModifiedBy = table.Column<string>(type: "text", nullable: true),
                    Audit_CreatedOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Audit_ModifiedOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refresh_runs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "address_points",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<Point>(type: "geometry(Point,3857)", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    HouseNumber = table.Column<int>(type: "integer", nullable: false),
                    HouseLetter = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_address_points", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_address_points_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "car_parks",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<Point>(type: "geometry(Point,3857)", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    Address = table.Column<string>(type: "text", nullable: false),
                    Capacity = table.Column<string>(type: "text", nullable: true),
                    DisabledCapacity = table.Column<string>(type: "text", nullable: true),
                    Operator = table.Column<string>(type: "text", nullable: true),
                    Phone = table.Column<string>(type: "text", nullable: true),
                    MaxHeight = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_car_parks", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_car_parks_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "charging_points",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<Point>(type: "geometry(Point,3857)", nullable: false),
                    Operator = table.Column<string>(type: "text", nullable: true),
                    Points = table.Column<string>(type: "text", nullable: true),
                    Power = table.Column<string>(type: "text", nullable: true),
                    Standard = table.Column<string>(type: "text", nullable: true),
                    Type = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_charging_points", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_charging_points_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "official_documents",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Url = table.Column<string>(type: "text", nullable: false),
                    ETag = table.Column<string>(type: "text", nullable: true),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    LastModified = table.Column<string>(type: "text", nullable: true),
                    Sha256 = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_official_documents", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_official_documents_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "parking_rules",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    ZoneType = table.Column<string>(type: "text", nullable: true),
                    Name = table.Column<string>(type: "text", nullable: true),
                    PaidDays = table.Column<int[]>(type: "integer[]", nullable: false),
                    StartHour = table.Column<string>(type: "text", nullable: true),
                    EndHour = table.Column<string>(type: "text", nullable: true),
                    PaidOnHolidays = table.Column<bool>(type: "boolean", nullable: false),
                    Charge60 = table.Column<decimal>(type: "numeric", nullable: true),
                    FreeTime = table.Column<int>(type: "integer", nullable: true),
                    MaxTime = table.Column<int>(type: "integer", nullable: true),
                    Fee = table.Column<decimal>(type: "numeric", nullable: true),
                    ActiveFrom = table.Column<string>(type: "text", nullable: true),
                    DisabledOn = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parking_rules", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_parking_rules_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "published_datasets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    RowCount = table.Column<int>(type: "integer", nullable: false),
                    ContentHash = table.Column<string>(type: "text", maxLength: 64, nullable: false),
                    VerifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastFailureCode = table.Column<string>(type: "text", nullable: true),
                    LastFailedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CoverageAreaId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_published_datasets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_published_datasets_coverage_areas_CoverageAreaId",
                        column: x => x.CoverageAreaId,
                        principalTable: "coverage_areas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_published_datasets_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reserved_spaces",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<Point>(type: "geometry(Point,3857)", nullable: false),
                    ReservationType = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reserved_spaces", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_reserved_spaces_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sector_mailles",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Shape = table.Column<MultiPolygon>(type: "geometry(MultiPolygon,3857)", nullable: false),
                    ZoneCode = table.Column<string>(type: "text", nullable: false),
                    NameFrench = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sector_mailles", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_sector_mailles_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "works",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Shape = table.Column<Geometry>(type: "geometry(Geometry,3857)", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Place = table.Column<string>(type: "text", nullable: false),
                    ToText = table.Column<string>(type: "text", nullable: true),
                    FromText = table.Column<string>(type: "text", nullable: true),
                    PerformedBy = table.Column<string>(type: "text", nullable: false),
                    Link = table.Column<string>(type: "text", nullable: false),
                    StartsAt = table.Column<string>(type: "text", nullable: true),
                    EndsAt = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_works", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_works_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "zone_surfaces",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Shape = table.Column<MultiPolygon>(type: "geometry(MultiPolygon,3857)", nullable: false),
                    ZoneId = table.Column<string>(type: "text", nullable: true),
                    FrenchName = table.Column<string>(type: "text", nullable: false),
                    DutchName = table.Column<string>(type: "text", nullable: false),
                    Municipality = table.Column<string>(type: "text", nullable: false),
                    ColourCode = table.Column<int>(type: "integer", nullable: true),
                    ZoneCode = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_zone_surfaces", x => new { x.SnapshotId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_zone_surfaces_dataset_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "dataset_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "source_fetches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    Outcome = table.Column<string>(type: "text", nullable: false),
                    Requests = table.Column<int>(type: "integer", nullable: false),
                    Rows = table.Column<int>(type: "integer", nullable: false),
                    Bytes = table.Column<long>(type: "bigint", nullable: false),
                    DurationMs = table.Column<int>(type: "integer", nullable: false),
                    FailureCode = table.Column<string>(type: "text", nullable: true),
                    FailureMessage = table.Column<string>(type: "text", nullable: true),
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: true),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_fetches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_source_fetches_refresh_runs_RunId",
                        column: x => x.RunId,
                        principalTable: "refresh_runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_address_points_Position",
                table: "address_points",
                column: "Position")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_car_parks_Position",
                table: "car_parks",
                column: "Position")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_charging_points_Position",
                table: "charging_points",
                column: "Position")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_coverage_areas_Code",
                table: "coverage_areas",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dataset_snapshots_AreaCode_Source_Status",
                table: "dataset_snapshots",
                columns: new[] { "AreaCode", "Source", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_parking_rules_SnapshotId_Code",
                table: "parking_rules",
                columns: new[] { "SnapshotId", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_published_datasets_CoverageAreaId_Source",
                table: "published_datasets",
                columns: new[] { "CoverageAreaId", "Source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_published_datasets_SnapshotId",
                table: "published_datasets",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_refresh_runs_AreaCode_ScheduledForDate",
                table: "refresh_runs",
                columns: new[] { "AreaCode", "ScheduledForDate" });

            migrationBuilder.CreateIndex(
                name: "IX_reserved_spaces_Position",
                table: "reserved_spaces",
                column: "Position")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_sector_mailles_Shape",
                table: "sector_mailles",
                column: "Shape")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_source_fetches_RunId_Source",
                table: "source_fetches",
                columns: new[] { "RunId", "Source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_works_Shape",
                table: "works",
                column: "Shape")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_zone_surfaces_Shape",
                table: "zone_surfaces",
                column: "Shape")
                .Annotation("Npgsql:IndexMethod", "gist");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "address_points");

            migrationBuilder.DropTable(
                name: "car_parks");

            migrationBuilder.DropTable(
                name: "charging_points");

            migrationBuilder.DropTable(
                name: "official_documents");

            migrationBuilder.DropTable(
                name: "parking_rules");

            migrationBuilder.DropTable(
                name: "published_datasets");

            migrationBuilder.DropTable(
                name: "reserved_spaces");

            migrationBuilder.DropTable(
                name: "sector_mailles");

            migrationBuilder.DropTable(
                name: "source_fetches");

            migrationBuilder.DropTable(
                name: "works");

            migrationBuilder.DropTable(
                name: "zone_surfaces");

            migrationBuilder.DropTable(
                name: "coverage_areas");

            migrationBuilder.DropTable(
                name: "refresh_runs");

            migrationBuilder.DropTable(
                name: "dataset_snapshots");
        }
    }
}
