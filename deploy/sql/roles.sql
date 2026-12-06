-- Roles, database and schemas of Parking Tracker (ADR-0010, ADR-0028, ADR-0035).
--
-- pt-deploy-root runs this file before every migration, inside the postgres container as the superuser:
--   psql -U postgres -d postgres -f - < roles.sql
-- It is idempotent: it creates what is missing and sets the passwords again from the secret files, so a password
-- changed in /opt/apps/parking-tracker/secrets takes effect on the next deployment. The per-table rights are in
-- grants.sql, which runs after the migrator, when every table of the release exists.
--
-- pt_owner owns the database and the public schema and runs the migrations. pt_api serves the API, pt_jobs the jobs
-- host and owns the hangfire schema, pt_shadow is the shadow comparison's role: it reads the published data and writes
-- only its own shadow.comparisons table (S6 PR 9, removed in S7), pt_admin_hangfire is the admin web app's role for the
-- read-only Hangfire dashboard (S8): it reads the hangfire schema and nothing else.

\set ON_ERROR_STOP on
\set owner_password `cat /run/secrets/pt_owner_password`
\set api_password `cat /run/secrets/pt_api_password`
\set jobs_password `cat /run/secrets/pt_jobs_password`
\set shadow_password `cat /run/secrets/pt_shadow_password`
\set admin_hangfire_password `cat /run/secrets/pt_admin_hangfire_password`

SELECT 'CREATE ROLE pt_owner' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pt_owner') \gexec
SELECT 'CREATE ROLE pt_api' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pt_api') \gexec
SELECT 'CREATE ROLE pt_jobs' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pt_jobs') \gexec
SELECT 'CREATE ROLE pt_shadow' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pt_shadow') \gexec
SELECT 'CREATE ROLE pt_admin_hangfire' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pt_admin_hangfire') \gexec
SELECT format('ALTER ROLE pt_owner LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD %L', :'owner_password') \gexec
SELECT format('ALTER ROLE pt_api LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD %L', :'api_password') \gexec
-- Two pools (EF 4, Hangfire 5) and room for one more; a leak cannot take the shared server's connections.
SELECT format('ALTER ROLE pt_jobs LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE CONNECTION LIMIT 10 PASSWORD %L', :'jobs_password') \gexec
-- The shadow host keeps one small pool of its own; two connections are all it may take from the shared server.
SELECT format('ALTER ROLE pt_shadow LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE CONNECTION LIMIT 2 PASSWORD %L', :'shadow_password') \gexec
-- The admin app's dashboard keeps one small pool (3); it only ever reads.
SELECT format('ALTER ROLE pt_admin_hangfire LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE CONNECTION LIMIT 3 PASSWORD %L', :'admin_hangfire_password') \gexec

SELECT 'CREATE DATABASE parkingdata OWNER pt_owner'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'parkingdata') \gexec

REVOKE ALL ON DATABASE parkingdata FROM PUBLIC;
GRANT CONNECT ON DATABASE parkingdata TO pt_owner, pt_api, pt_jobs, pt_shadow, pt_admin_hangfire;

\connect parkingdata

-- PostGIS is not a trusted extension, so the superuser creates it; the migration's own
-- CREATE EXTENSION IF NOT EXISTS postgis then finds it and does nothing.
CREATE EXTENSION IF NOT EXISTS postgis;

REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO pt_owner;
GRANT USAGE ON SCHEMA public TO pt_api, pt_jobs, pt_shadow;

-- Hangfire (ADR-0035): an empty schema owned by pt_jobs. The jobs host creates and upgrades its tables at start-up, so
-- pt_jobs needs no CREATE right on the database and no other role can write there.
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION pt_jobs;
ALTER SCHEMA hangfire OWNER TO pt_jobs;
REVOKE ALL ON SCHEMA hangfire FROM PUBLIC;
