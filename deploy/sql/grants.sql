-- Per-table rights of the application roles (ADR-0010, ADR-0035).
--
-- pt-deploy-root runs this file after every migration, inside the postgres container as the superuser, connected to
-- the application database:
--   psql -v ON_ERROR_STOP=1 -U postgres -d parkingdata -f - < grants.sql
-- It is one transaction and idempotent: it takes every right away and grants the list below again, so a right removed
-- here is removed on the server. A table the migrations add has no right until it is named here. Each pull request
-- grants exactly what its merged code needs. Plain SQL only (no psql meta-commands), so the persistence tests run this file.

BEGIN;

-- Until S6 the API got every right on every new table through default privileges; the rights are per table now.
ALTER DEFAULT PRIVILEGES FOR ROLE pt_owner IN SCHEMA public REVOKE ALL ON TABLES FROM pt_api;
ALTER DEFAULT PRIVILEGES FOR ROLE pt_owner IN SCHEMA public REVOKE ALL ON SEQUENCES FROM pt_api;

REVOKE ALL ON ALL TABLES IN SCHEMA public FROM pt_api, pt_jobs, pt_shadow, pt_admin_hangfire;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM pt_api, pt_jobs, pt_shadow;

-- API: the accounts, sessions, sign-in challenges, erasure log and preferences it keeps (ADR-0014, ADR-0044),
-- and the encrypted card, places, vehicle and parking session (ADR-0043). The jobs role has no right on any of them: the daily clean-up of the account resources runs
-- in the API host, which holds the profile key.
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
	user_accounts, device_sessions, sign_in_challenges, erasure_log, account_preferences,
	account_cards, account_places, account_vehicles, account_parking_sessions
	TO pt_api;

-- API: the shared cars (ADR-0058). The jobs role has no right on them: the daily clean-up of the expired codes runs in the API host.
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE car_shares TO pt_api;

-- API: the parking data it serves and the history of the runs it lists (ADR-0011).
GRANT SELECT ON TABLE
	coverage_areas, published_datasets, dataset_snapshots, refresh_runs, source_fetches,
	zone_surfaces, reserved_spaces, sector_mailles, address_points, parking_rules, works, car_parks, charging_points,
	official_documents, area_outlines
	TO pt_api;

-- API: the reference data it serves to the phone (ADR-0043), with the low-emission zone rules, and the car models of the vehicle catalogue (ADR-0048).
GRANT SELECT ON TABLE reference_municipalities, reference_city_sectors, reference_tolerance_sectors, reference_vehicle_makes,
	reference_vehicle_models, reference_lez_rules TO pt_api;

-- API: the street segments of spot availability, to give each zone surface the key of its segment in GET /zones (ADR-0045).
GRANT SELECT ON TABLE availability_segments TO pt_api;

-- API: the counters of spot availability and the region-wide daily totals (ADR-0045). The API raises a counter with one upsert
-- (INSERT and UPDATE), reads the last three buckets to publish, and never deletes: the hourly job of the jobs host does. Neither table
-- holds an account, so the right to read them tells nothing about a person.
GRANT SELECT, INSERT, UPDATE ON TABLE availability_counts, availability_daily_totals TO pt_api;

-- Occupied parking spaces (ADR-0054): the API takes, renews and frees a space together with the parked car, and reads the spaces of a box;
-- the hourly job of the jobs host deletes the ones that ended, and needs SELECT because the DELETE filters on a column. The table holds
-- no account, and nothing in it leads to one.
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE occupied_spaces TO pt_api;
GRANT SELECT, DELETE ON TABLE occupied_spaces TO pt_jobs;

-- API: the admin endpoints (S6 PR 9): change a schedule, approve a rejected snapshot (the area publishes it) or discard one, and
-- raise the events that the jobs host drains. Never a DELETE on the published rows or the runs, never a change to the outbox
-- messages. The delete of a snapshot cascades to its rows as the owner of the row tables, so the API needs no right on them.
GRANT UPDATE ON TABLE coverage_areas TO pt_api;
GRANT INSERT, UPDATE ON TABLE published_datasets TO pt_api;
GRANT UPDATE, DELETE ON TABLE dataset_snapshots TO pt_api;
GRANT INSERT ON TABLE "OutboxMessages" TO pt_api;
GRANT SELECT, INSERT ON TABLE "OutboxMessageConsumers" TO pt_api;

-- City documents the admin's phone delivers (ADR-0053): the API stores one per address, the jobs host reads them and deletes them
-- after use or after 24 hours.
GRANT SELECT, INSERT, UPDATE ON TABLE city_document_uploads TO pt_api;
GRANT SELECT, DELETE ON TABLE city_document_uploads TO pt_jobs;

-- Jobs host, start-up work and the refresh pipeline (S6 PR 6 and 7): seeds and updates the coverage areas, publishes datasets,
-- records the runs and their steps, writes the snapshots and deletes the expired ones.
GRANT SELECT, INSERT, UPDATE ON TABLE coverage_areas, published_datasets TO pt_jobs;
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE refresh_runs, dataset_snapshots TO pt_jobs;
GRANT SELECT, INSERT ON TABLE source_fetches TO pt_jobs;
-- COPY of the region sources (S6 PR 7, PR 8a: the municipality outlines, PR 8b: the mailles) and of the municipality
-- sources (PR 8b: the zones, the spaces and the address points of the City of Brussels; PR 8c: the fingerprints of the City
-- documents). The cascade of a deleted snapshot and the foreign key checks run as the owner of the tables, so the jobs
-- role needs no DELETE or SELECT on the row tables.
GRANT INSERT ON TABLE parking_rules, works, car_parks, charging_points, area_outlines, sector_mailles,
	zone_surfaces, reserved_spaces, address_points, official_documents TO pt_jobs;

-- Jobs host, reference data (ADR-0043): the seeder copies the municipalities, the two sector sets the vehicle makes and the low-emission zone rules, the monthly job copies the car models (ADR-0048), and the City documents
-- check reads the addresses of the documents from the published City sectors and tolerance sectors, and the car models job reads the published
-- vehicle makes to know which makes of the register it keeps.
GRANT INSERT ON TABLE reference_municipalities, reference_city_sectors, reference_tolerance_sectors, reference_vehicle_makes,
	reference_vehicle_models, reference_lez_rules TO pt_jobs;
GRANT SELECT ON TABLE reference_city_sectors, reference_tolerance_sectors, reference_vehicle_makes TO pt_jobs;

-- Jobs host, street segments of spot availability (ADR-0045): the rebuild reads the published zone surfaces, the one row table of the
-- parking data besides the two sector sets that the jobs role may read, and writes the segments it builds, retires and deletes.
GRANT SELECT ON TABLE zone_surfaces TO pt_jobs;
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE availability_segments TO pt_jobs;

-- Jobs host, clean-up of the spot availability counters older than 24 hours and of the daily totals older than 30 days (ADR-0045). SELECT is
-- needed because the DELETE filters on a column; the jobs role never writes a count.
GRANT SELECT, DELETE ON TABLE availability_counts, availability_daily_totals TO pt_jobs;

-- Jobs host, outbox (ADR-0012): writes the events of its own saves, claims and marks messages, records the inbox.
GRANT SELECT, INSERT, UPDATE ON TABLE "OutboxMessages" TO pt_jobs;
GRANT SELECT, INSERT ON TABLE "OutboxMessageConsumers" TO pt_jobs;

-- Admin web app, read-only Hangfire dashboard (S8): reads the hangfire schema and nothing else. It has no right on the
-- tables of public and none on the shadow schema (it keeps the USAGE that PostgreSQL gives PUBLIC on public, which
-- shows no data), so a flaw in the dashboard cannot reach the application data. The default privilege covers the
-- tables that the jobs host creates or adds when it upgrades its schema at start-up.
REVOKE ALL ON SCHEMA hangfire FROM pt_admin_hangfire;
REVOKE ALL ON ALL TABLES IN SCHEMA hangfire FROM pt_admin_hangfire;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA hangfire FROM pt_admin_hangfire;
GRANT USAGE ON SCHEMA hangfire TO pt_admin_hangfire;
GRANT SELECT ON ALL TABLES IN SCHEMA hangfire TO pt_admin_hangfire;
ALTER DEFAULT PRIVILEGES FOR ROLE pt_jobs IN SCHEMA hangfire GRANT SELECT ON TABLES TO pt_admin_hangfire;

-- Shadow comparison host (S6 PR 9, removed in S7): reads the published data through the query handlers of the API and nothing
-- else of the application; writes only its own table. It has no right on the outbox, the runs, the accounts or any published
-- table beyond SELECT. "__EFMigrationsHistory": the owner only.
GRANT SELECT ON TABLE
	coverage_areas, published_datasets, dataset_snapshots,
	zone_surfaces, reserved_spaces, sector_mailles, address_points, parking_rules, works, car_parks, charging_points,
	official_documents, area_outlines
	TO pt_shadow;
REVOKE ALL ON SCHEMA shadow FROM pt_shadow;
GRANT USAGE ON SCHEMA shadow TO pt_shadow;
REVOKE ALL ON ALL TABLES IN SCHEMA shadow FROM pt_shadow;
GRANT SELECT, INSERT ON TABLE shadow.comparisons TO pt_shadow;

COMMIT;
