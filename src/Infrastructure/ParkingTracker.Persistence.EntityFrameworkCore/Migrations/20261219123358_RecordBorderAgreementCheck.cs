using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkingTracker.Persistence.EntityFrameworkCore.Migrations;

/// <inheritdoc />
public partial class RecordBorderAgreementCheck : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The check never read the border agreement of the sector Louise, so the phone could not confirm that sector, and the City's site
        // refuses the server, so the job cannot read it now. The agreement was downloaded from another network on 2026-12-19: its tag, size,
        // date and hash are those of the tolerance sectors seed. This publishes the ten known fingerprints plus that one as a new snapshot.
        // VerifiedAtUtc stays as it is: the other ten were not checked again, so their 14 days (ADR-0047) must not start anew.
        // Both hashes follow the canonical row encoding pt-rows-v1. The first one limits this to the dataset it was written for: an empty
        // database, or one where the job already published something else, is left alone. The second one makes the next succeeded check find
        // the eleven documents unchanged, instead of raising the event of a changed official list.
        migrationBuilder.Sql("""
            DO $$
            DECLARE
                ten_documents CONSTANT text := '9e6ea5f1667f1636dbea087163367f84996eba95541500d087778d4f7c598c3a';
                eleven_documents CONSTANT text := 'b7d3f04afd9dfe7436f352250b525f1f01d057374637529bb393252a8073861b';
                previous_id uuid;
                next_id uuid := gen_random_uuid();
            BEGIN
                SELECT published."SnapshotId" INTO previous_id
                FROM published_datasets AS published
                JOIN coverage_areas AS area ON area."Id" = published."CoverageAreaId"
                WHERE area."Code" = 'bruxelles' AND published."Source" = 'CityDocuments' AND published."ContentHash" = ten_documents
                FOR UPDATE OF published;

                IF previous_id IS NULL THEN
                    RETURN;
                END IF;

                INSERT INTO dataset_snapshots ("Id", "AreaCode", "Source", "FetchedAtUtc", "ContentHash", "RowCount", "Status", "RejectionCode", "Version")
                SELECT next_id, "AreaCode", "Source", now(), eleven_documents, 11, 'Published', NULL, 1
                FROM dataset_snapshots
                WHERE "Id" = previous_id;

                INSERT INTO official_documents ("SnapshotId", "Ordinal", "Url", "ETag", "Length", "LastModified", "Sha256")
                SELECT next_id, "Ordinal", "Url", "ETag", "Length", "LastModified", "Sha256"
                FROM official_documents
                WHERE "SnapshotId" = previous_id
                UNION ALL
                SELECT next_id, 10, 'https://www.bruxelles.be/sites/default/files/bxl/accord%20limitrophe%20Louise%20-%20Ixelles.pdf', '"6a9ea611-361c5"', 221637,
                    'Mon, 07 Sep 2026 11:54:57 GMT', 'fd6ffc486d37617c84721a251cdd686088577851e0225ad65743e308cf314e08';

                UPDATE published_datasets
                SET "SnapshotId" = next_id, "RowCount" = 11, "ContentHash" = eleven_documents
                WHERE "SnapshotId" = previous_id;

                UPDATE dataset_snapshots
                SET "Status" = 'Superseded', "Version" = "Version" + 1
                WHERE "Id" = previous_id;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Nothing to undo: the previous version serves a dataset of eleven documents as well, and its next succeeded check publishes its own list.
    }
}
