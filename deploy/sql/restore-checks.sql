-- Checks of a restored nightly dump (architecture-v2 7.5, ADR-0028), run by pt-backup restore-test inside the
-- throw-away container as its superuser, with ON_ERROR_STOP and the psql variable dumped_at (the dump's UTC time).
-- A failed check raises an exception, which fails the restore test and withholds its dead-man ping; a NOTICE only
-- reports. Every check holds on any dump of a release from S6 PR 6 on, before and after the first refresh.

-- psql variables do not reach inside DO blocks, so the dump time travels as a setting.
SELECT set_config('restore.dumped_at', :'dumped_at', false);

DO $$
DECLARE
	dumped_at timestamptz := current_setting('restore.dumped_at')::timestamptz;
	migrations bigint;
	dangling bigint;
	newest timestamptz;
	unpublished text;
BEGIN
	-- 1. The schema came back.
	SELECT count(*) INTO migrations FROM "__EFMigrationsHistory";
	IF migrations = 0 THEN
		RAISE EXCEPTION 'restore check: the migration history is empty';
	END IF;

	-- 2. Every published dataset points at a snapshot that is published (ADR-0011).
	SELECT count(*) INTO dangling
	FROM published_datasets p LEFT JOIN dataset_snapshots s ON s."Id" = p."SnapshotId"
	WHERE s."Id" IS NULL OR s."Status" <> 'Published';
	IF dangling > 0 THEN
		RAISE EXCEPTION 'restore check: % published datasets point at a snapshot that is not published', dangling;
	END IF;

	-- 3. Once anything is published, the newest verification is less than 48 h older than the dump.
	SELECT max("VerifiedAtUtc") INTO newest FROM published_datasets;
	IF newest IS NOT NULL AND newest < dumped_at - interval '48 hours' THEN
		RAISE EXCEPTION 'restore check: the newest verification (%) is more than 48 h older than the dump (%)', newest, dumped_at;
	END IF;

	-- 4. Areas without any published dataset are reported, not failed, until every area publishes (owner decision).
	SELECT string_agg(a."Code", ', ' ORDER BY a."Code") INTO unpublished
	FROM coverage_areas a
	WHERE NOT EXISTS (SELECT 1 FROM published_datasets p WHERE p."CoverageAreaId" = a."Id");
	IF unpublished IS NOT NULL THEN
		RAISE NOTICE 'restore check: no published dataset yet for %', unpublished;
	END IF;
END
$$;

-- What came back, for the journal.
SELECT
	(SELECT count(*) FROM "__EFMigrationsHistory") AS migrations,
	(SELECT count(*) FROM user_accounts) AS accounts,
	(SELECT count(*) FROM coverage_areas) AS areas,
	(SELECT count(*) FROM published_datasets) AS published_datasets,
	(SELECT count(*) FROM refresh_runs) AS runs;
