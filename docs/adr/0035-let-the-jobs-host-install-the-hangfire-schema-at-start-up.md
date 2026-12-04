# ADR-0035: Let the jobs host install and upgrade the Hangfire schema at start-up, as the owner of that schema

- Status: Accepted
- Date: 2026-12-02
- Deciders: Gihed Annabi
- Supersedes: ADR-0013 (in part: who creates the `hangfire` schema and its tables, and when), ADR-0023 (in part: "hosts
  never migrate at start-up", for the `hangfire` schema only)

## Context

ADR-0013 put Hangfire's storage in the schema `hangfire` of the parking database, used by the role `pt_jobs`, and left
open who creates it. ADR-0023 lets only the migrator change the schema, once per deployment, with the owner role
`pt_owner`, because several hosts starting against one database must not race on it.

`Hangfire.PostgreSql` ships its schema as versioned install scripts (23 versions in 1.21.1) that it runs itself when
`PrepareSchemaIfNecessary` is on, inside serializable transactions, recording the version in `hangfire.schema`. It
creates the schema only when `information_schema.schemata` does not list it, which is never the case for the schema's
owner. The S6 spike (2026-12-01) ran Hangfire.Core 1.8.25 with Hangfire.PostgreSql 1.21.1 on .NET 10 and Npgsql 10.0.3
against a schema the superuser had created with `AUTHORIZATION pt_jobs`: `pt_jobs` installed and upgraded every table,
owned them all, and needed no right on the database itself. Newtonsoft.Json must be pinned to 13.0.4.

Only the Jobs host runs a Hangfire server. The admin app (S8) reads the same storage for its dashboard, without a server
and without installing anything.

Options considered:

1. The Jobs host installs and upgrades the tables at start-up as `pt_jobs`; `roles.sql` creates the empty schema,
   owned by `pt_jobs`, as the superuser.
1. The migrator installs the tables as `pt_owner`, and `pt_jobs` gets rights on them.
1. Hangfire's install scripts are copied into EF Core migrations.
1. `pt_jobs` gets `CREATE` on the database and creates the schema itself at start-up.

## Decision

We let the Jobs host install and upgrade the `hangfire` schema's objects at start-up, as `pt_jobs` (option 1).

- `deploy/sql/roles.sql`, run by the superuser before every migration, creates the schema empty:
  `CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION pt_jobs`, sets its owner to `pt_jobs` again, and revokes it from
  `PUBLIC`. `pt_jobs` gets no `CREATE` right on the database and none on the `public` schema.
- The Jobs host configures `Hangfire.PostgreSql` with `SchemaName = "hangfire"`, `PrepareSchemaIfNecessary = true` and
  `AllowDegradedModeWithoutStorage = false`: a failed install stops the host, and the deploy gate, which waits for the
  release's Hangfire server heartbeat, rolls the application back.
- This is the only schema change a host makes at start-up. The migrator never touches `hangfire`, and `pt_owner` has no
  right in it. The admin app's dashboard (S8) runs with `PrepareSchemaIfNecessary = false`.
- Versions are pinned in `Directory.Packages.props`: Hangfire.Core and Hangfire.NetCore 1.8.25, Hangfire.PostgreSql
  1.21.1, Newtonsoft.Json 13.0.4, Npgsql 10.0.3. A Hangfire.PostgreSql upgrade is its own pull request, because its
  scripts only move forward.
- Every other rule of ADR-0013 and ADR-0023 stays.

## Consequences

### Positive

- Hangfire keeps its own upgrade path; no copied SQL to maintain.
- `pt_jobs` owns exactly one schema and nothing else, and needs no right on the database.
- A storage that cannot be installed fails the deployment visibly instead of starting a host without jobs.

### Negative

- A host changes a schema at start-up, which ADR-0023 otherwise forbids; contributors learn the exception here.
- A Hangfire.PostgreSql upgrade that changes the schema cannot be rolled back by redeploying the previous image; the
  pre-deploy dump is the way back.
- A second Jobs host would run the install concurrently; Hangfire's serializable transactions and version check make
  that safe, but scaling out stays a deliberate change (ADR-0012).

## Alternatives considered

- **The migrator installs the tables (option 2)** - rejected. The migrator image holds only the EF Core bundle, and
  Hangfire would still need `ALTER` rights at runtime for its own upgrades.
- **Hangfire's scripts as EF Core migrations (option 3)** - rejected. Every Hangfire.PostgreSql release would need its
  scripts copied by hand, and Hangfire's own version table would disagree with them.
- **`pt_jobs` creates the schema (option 4)** - rejected. `CREATE` on the database lets the role create any schema,
  more than it needs.
