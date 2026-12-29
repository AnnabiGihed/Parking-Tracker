# Back-end runbook

How the Parking Tracker back end is set up, deployed, rolled back, backed up and checked on the shared OVH server
([ADR-0028](../adr/0028-host-on-the-shared-ovh-server-with-ovh-backups-only.md)), with the deployment path of
[ADR-0023](../adr/0023-deploy-from-github-actions-through-an-ssh-forced-command.md). Commands marked "on your PC" run
in Git Bash or a Linux shell with the GitHub CLI signed in; commands marked "on the server" run over SSH as the
server's administrator account (`ubuntu`).

## What runs where

| Piece | Where | Notes |
| --- | --- | --- |
| API, jobs host, shadow host, admin web app, migrator, PostgreSQL with PostGIS | Docker Compose project `parking-tracker` in `/opt/apps/parking-tracker` | Memory limits 224, 288, 128 (shadow), 160 (admin), 128 (migrator, deployments only) and 256 MB; the jobs host has no HTTP port and joins the `data` and `egress` networks (`egress` is the network `parking-tracker-egress` on the bridge `pt-egress`; the egress firewall lets it reach HTTPS on public addresses only, see "Egress firewall") |
| Public names | `api.parking.pivotsoftwares.com`, `admin.parking.pivotsoftwares.com`, `parking.pivotsoftwares.com` | The shared Caddy; admin forwards to the admin web app (503 while it does not run), the apex serves the privacy notice |
| Images | `ghcr.io/annabigihed/parking-tracker-api`, `-jobs`, `-shadow`, `-admin` and `-migrator`, private | Built and pushed by `.github/workflows/backend.yml` |
| Deploy account | `parking-deploy`, key restricted to `/usr/local/bin/pt-deploy` | Not in the `docker` group; one `sudoers` line for `pt-deploy-root` |
| Secrets | `/opt/apps/parking-tracker/secrets` | Database passwords are generated on the server and never leave it |
| Backups | `/opt/apps/parking-tracker/backups` and OVH's daily server backup | No off-site copy |

## One-time setup

### 1. Protect `main`

A merge to `main` deploys, so `main` needs a pull request for every change. On GitHub: Settings, Branches, add a
branch protection rule (or a ruleset) for `main` that requires a pull request.

### 2. Create the deploy key and the production environment

On your PC, create a key pair for the deploy job only, and read the server's host key:

```bash
ssh-keygen -t ed25519 -N "" -C "parking-deploy" -f parking-deploy
ssh-keyscan -t ed25519 api.parking.pivotsoftwares.com > parking-known-hosts
```

Compare the fingerprint that `ssh-keygen -lf parking-known-hosts` prints with the one in the OVH console before you
trust it. Then create the `production` environment and store the values:

```bash
gh api -X PUT repos/AnnabiGihed/Parking-Tracker/environments/production \
  -F 'deployment_branch_policy[protected_branches]=true' -F 'deployment_branch_policy[custom_branch_policies]=false'
gh secret set DEPLOY_SSH_KEY --env production < parking-deploy
gh variable set DEPLOY_HOST --env production --body api.parking.pivotsoftwares.com
gh variable set DEPLOY_KNOWN_HOSTS --env production < parking-known-hosts
```

Delete the private key file `parking-deploy` from your PC afterwards; keep `parking-deploy.pub` for step 4.

### 3. Create the image read token

On GitHub, create a classic personal access token with the `read:packages` scope only and no expiry longer than you
are willing to rotate. The server uses it to pull the private images. You type it at the provisioning prompt; it is
never stored in the repository or in GitHub.

### 4. Provision the server

On your PC, copy the `deploy/` folder of `main` and the public key to the server:

```bash
scp -r deploy parking-deploy.pub ubuntu@api.parking.pivotsoftwares.com:~/
```

On the server:

```bash
sudo bash ~/deploy/server/provision.sh --deploy-key ~/parking-deploy.pub
```

The script only adds: the `parking-deploy` account, the programs and the `sudoers` line, the folders and secrets, the
Parking Tracker block in the shared Caddyfile (between its marker lines, validated before the reload) and the backup
timers. It prints whether `sshd` limits sign-in with `AllowUsers` or `AllowGroups`; if it does, add `parking-deploy`
there yourself. Run it again after any change to `deploy/server/`, `deploy/parking.Caddyfile` or `deploy/site/`: a
deployment never replaces the programs, the timers or the Caddy block. A change that adds a secret or a Caddy header
needs the script from its branch on the server before the pull request is merged, because the deployment that follows
the merge needs the secret file and the new block.

The script also creates the proxy key, `secrets/app/proxy_key` (owner uid 1654, mode 0400), once: a rerun keeps it. It
writes the same key into the Parking Tracker block of the shared Caddyfile (`header_up X-PT-Proxy-Key`), and the API
reads it as `ReverseProxy__Key`. The API trusts `X-Forwarded-For`, `-Proto` and `-Host` only on a request that carries
the key (ADR-0029), and in Production it refuses to start without it. Check that the shared Caddy sets no
`trusted_proxies`.

The script also creates the secrets of the sign-in, each once (a rerun keeps it; a file that exists but is empty
stops the script, because a new value would orphan the accounts or sign everyone out; restore it from its copy), owner
uid 1654, mode 0400, and
the API reads them as the settings named in brackets: `secrets/app/token_signing_key_current.pem` (a P-256 private key,
`Tokens__SigningKeys__Current`), `secrets/app/token_signing_key_previous.pem` (empty until the first rotation,
`Tokens__SigningKeys__Previous`) and `secrets/app/subject_hash_key` (32 random bytes in base64,
`Accounts__SubjectHashKey`). In Production the API refuses to start without the current key and the subject hash key
(ADR-0014). **Copy `subject_hash_key` on paper now and keep it offline:** the account identity is the keyed hash of the
Google subject, so a lost or changed key orphans every account and the erasure log. The pull request that adds these
secrets needs `provision.sh` from its branch run on the server before it is merged, or the deployment that follows
fails at start. The Google Web client identifiers are configuration, not secrets: `appsettings.Production.json` holds
the production client (release builds) and the development client (debug builds).

Each Google project holds the Android client of one signing key, for the package `be.parkingtracker.app`. Google
matches a key's SHA-1 in one project only, so check the fingerprint before moving or creating a client:

| Project | Signing key | SHA-1 |
| --- | --- | --- |
| Production | Release key (CI secret `ANDROID_KEYSTORE_BASE64`, `CN=Parking Tracker`) | `BB:C8:8F:60:BD:A1:77:C3:D0:1C:7C:82:B5:25:B0:C8:B8:7A:36:09` |
| Development | Debug key of the developer PC (`%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore`) | `D9:7B:E4:7F:12:E4:79:40:72:EB:41:76:C8:18:F8:7D:94:4B:63:D0` |

A sign-in that reports no Google account on a phone that has one usually means the SHA-1 of the installed APK is not
registered in the project of the Web client the build uses. Read the APK's fingerprint with
`keytool -printcert -jarfile <apk>` (or from `META-INF/*.RSA` inside it) and compare.

It creates two more secrets for the encrypted account documents (ADR-0032, ADR-0043), owner uid 1654, mode 0400:
`secrets/app/profile_key_current` (32 random bytes in base64, `Profiles__Keys__Current`) and
`secrets/app/profile_key_previous`
(empty, `Profiles__Keys__Previous`; there is no rotation of the profile key yet). In Production the API refuses to start
without
the current key. **Copy `profile_key_current` on paper now and keep it offline:** losing it makes every stored document
unreadable.
The same rule holds as for the other secrets: run `provision.sh` from the branch on the server before the pull request
is merged.

For the admin web app (S8) it also creates, each once, `secrets/postgres/pt_admin_hangfire_password` (owner uid 999),
the connection string `secrets/app/admin_hangfire_connection` (role `pt_admin_hangfire`, pool 3) and the empty
`secrets/app/admin_oidc_client_id` and `admin_oidc_client_secret` that the owner fills (see "Admin web app").

It creates the secrets of the jobs host (S6 pull request 6), each once: the passwords
`secrets/postgres/pt_jobs_password`
and `pt_shadow_password` (owner uid 999), the connection strings `secrets/app/jobs_connection` (role `pt_jobs`, pool 4,
read by the jobs host as `ConnectionStrings__ParkingData`) and `secrets/app/shadow_connection` (role `pt_shadow`, which
cannot sign in until pull request 9), and the empty dead-man files `secrets/app/deadman_refresh_region_url`,
`deadman_refresh_roadworks_url`, (S6 pull request 8b) `deadman_refresh_bruxelles_url` and (S7)
`deadman_refresh_municipalities_url` (owner uid 1654, mode 0400), mounted on the jobs host as `DeadMan__Region`,
`DeadMan__Roadworks`, `DeadMan__Bruxelles` and `DeadMan__Municipalities`: write the URL of each
check
into its file (an `https` address on port 443, the only port the egress firewall lets out); an empty file means that
no ping is sent. The script deletes an empty `deadman_refresh_url`, which nothing reads any more; one with content is
kept for you to move its URL. The pull request that adds the jobs host needs `provision.sh` from its branch run on the
server before it is merged, or the deployment that follows fails at the `jobs_connection` secret.

The script also creates the Docker network `parking-tracker-egress` on the bridge `pt-egress` and installs the egress
firewall (see "Egress firewall"). The pull request that adds them (S6 pull request 7a) needs `provision.sh` from its
branch run on the server before it is merged: the deployment that follows needs the network, the dead-man files and
the firewall, and the new Compose check refuses a release from before it.

**The first deployment with the jobs host recreates the PostgreSQL container once.** The release raises
`max_connections` from 30 to 40, which needs a restart: Docker recreates the container (the data volume stays) and the
database is away for a few seconds, so the API's readiness check fails briefly. Deploy outside the job window, as
usual, and expect that one blip.

The apex, `https://parking.pivotsoftwares.com`, serves the privacy notice: `/privacy` answers with the page,
`/` redirects to it and any other path answers 404. The page is `deploy/site/privacy-notice.html`; the script copies it
into the Caddy block (braces escaped; a page with the heredoc marker or a backslash is refused) and fails when the file
is missing from the copied `deploy/` folder. To change the notice, edit that file, merge it, copy `deploy/` again
and rerun `provision.sh`. The Google consent screens use `https://parking.pivotsoftwares.com` as the home page,
`https://parking.pivotsoftwares.com/privacy` as the privacy policy and `pivotsoftwares.com` as the authorized domain.

Check from your PC that the three names answer over HTTPS with a valid certificate (the API and admin answer 503 until
their deployment):

```bash
curl -sS -o /dev/null -w '%{http_code}\n' https://api.parking.pivotsoftwares.com/health/ready
```

### 5. Monitoring and outside checks

- Create an uptime monitor (any free service) on `https://api.parking.pivotsoftwares.com/health/ready` with TLS expiry
  alerts.
- Optional dead-man pings: put a check URL in `/opt/apps/parking-tracker/secrets/deadman_dump_url` and
  `deadman_restore_url` (root, mode 0400); `pt-backup` calls it after each successful dump or restore test.
- Once, after the first deployment: check from outside that the server shows no new open port
  (`nmap -Pn api.parking.pivotsoftwares.com` shows 22, 80, 443 and the other application's 8080 only), and grade
  `api.parking.pivotsoftwares.com` on SSL Labs.

## Deploy

The APK release waits for this deploy (ADR-0043, step 13): the `release` job of `android.yml` runs
`tools/ci/backend-deploy-gate.sh`, which publishes only when the `Deploy to the server` job of the same commit
succeeded. When the deploy was refused in the 02:30 to 05:00 window, re-run the deploy job after 05:00, then the
release job. When a newer push cancelled it, release the newer commit instead.

Every push to `main` that changes more than Markdown runs `backend.yml`: build, smoke test, publish, then `deploy` in
the `production` environment. The deploy job calls `ssh parking-deploy@api.parking.pivotsoftwares.com deploy
sha-<12>`, and `pt-deploy-root` then:

1. refuses between 02:30 and 05:00 Brussels time (the refresh jobs' window) unless the command ends with `force`, and
   refuses while the egress firewall is not in place;
1. pulls the images the release's Compose file names (API, jobs, migrator) by tag and records their digests;
1. copies `/deploy` out of the migrator image into a staging folder, refuses anything but regular files, and checks
   the Compose file with `pt_compose_check.py`, an allow-list: only the keys this project uses, a non-root `user`, a
   read-only root file system, all capabilities dropped, no-new-privileges, the project's own named volume and the
   `data` and `web` networks and the external `parking-tracker-egress` (jobs and shadow only), secrets from the
   project's secrets folder only; only then the folder becomes `releases/sha-<12>`;
1. starts PostgreSQL, applies `sql/roles.sql`, dumps the database to `backups/pre-deploy` (the last 5 are kept), runs
   the migrator and applies `sql/grants.sql` (the per-table rights of each role, in one transaction); a failure here
   leaves the running release as it was;
1. starts the new API, jobs host and admin web app (`--remove-orphans`), polls `/health/ready` of the API through the
   shared Caddy for 90 seconds, checking that the running container is the pulled image, and does the same for the admin
   web app when the release has one; then waits up to 90 seconds until the jobs container runs the pulled image and its
   Hangfire server, named after the release, has sent a heartbeat;
1. moves the `current` and `previous` links and appends to `releases.log`; when a service does not start or a gate
   fails, starts the running release's services again and exits with code 3.

Deploying the release that already runs is refused, except as a drill. Exit codes: 0 deployed, 1 failed, 2 refused,
3 rolled back after the health gate (API or admin web app) or the jobs gate.

A deployment never replaces the installed `pt-deploy-root`. After a merge that changes `deploy/server/pt-deploy-root`,
copy the merged `deploy/` folder and `parking-deploy.pub` to the server and run
`sudo bash ~/deploy/server/provision.sh --deploy-key ~/parking-deploy.pub`. The check of the admin web app (T14) works
from then on.

The release with the account resources (ADR-0043, migration `AddAccountResources`) needs no manual step: the migrator
adds the three tables and the columns (the fourth, `account_vehicles`, comes with `AddAccountVehicles`), then
`grants.sql` gives `pt_api` the rights on them. About one hour after the API
starts, its maintenance pass clears the sessions that were not written for 30 days; the log line
`Account maintenance: ...` carries counts only. One instance at a time runs a pass.

**The vehicle table and the end of the profile table (ADR-0043, follow-up B).** The deploy order is the usual one: the
migrator creates `account_vehicles` (migration `AddAccountVehicles`), then `grants.sql` gives `pt_api` the rights on it
(the file lists the table; a deploy that skipped it would answer `500` on `/me/vehicle`), then the API starts. The
migration `DropAccountProfiles` (release 2) drops `account_profiles` without a check: the owner decided to drop it
while no real user and no critical data existed, so nothing is copied first, and a profile that was not yet copied into
the resource tables is lost with the table. The step "no profile left to copy" is not needed and is not run. `GET` and
`PUT /me/profile` are gone (`404`).

Rolling the API back past `DropAccountProfiles` needs the schema back (`Down` recreates the empty table), and the
previous release then finds no profile to read: the card, the places and the vehicle come from their own tables. The
pre-deploy dump (see "Restore") holds the older state if it must be restored.

Deploy the old and the new API together, never as a rolling deploy: `Language` is nullable from this release, and the
previous release cannot read a row without one. The maintenance lock (`AccountMaintenanceLock`) relies on the
connection reset of Npgsql, which drops the advisory lock when the connection returns to the pool. Do not put
PgBouncer in transaction pooling mode between the API and PostgreSQL, and do not add `No Reset On Close` to the
connection string.

Before you roll the API back past this release, fill the rows without a language, because the previous release cannot
read them (run it as the owner role, for example with `psql`):

```sql
UPDATE account_preferences SET "Language" = 'en' WHERE "Language" IS NULL;
```

A failed migration is not undone: migrations follow expand and contract, so the previous release runs on the new
schema; a schema rollback is a restore of the pre-deploy dump (see "Restore").

## Prove the rollback (drill)

The rollback needs an earlier release, so run the drill after the second deployment. On GitHub: Actions, Back end,
Run workflow on `main` with `drill` ticked. The run deploys the current `main` release again, the health gate polls a
path that is never healthy, and the server must fall back to the release before it, a different image; the job passes
only when the server answers with exit code 3, the rollback. Afterwards `status` shows the earlier release as
`current` and the drilled one as `previous`; run `rollback` (below), or merge the next change, to bring the newer
release back.

## Status and manual rollback

On your PC, with the deploy key (or from the server as root, `pt-deploy-root status`):

```bash
ssh -i parking-deploy parking-deploy@api.parking.pivotsoftwares.com status
ssh -i parking-deploy parking-deploy@api.parking.pivotsoftwares.com rollback
```

`status` also prints the Hangfire servers with their last heartbeat (Brussels time) and the last run of the `heartbeat`
job, an `admin:` line that says whether the admin web app answers, and an `egress:` line that says whether the firewall
is in place. `rollback` starts the previous release's services and swaps the `current` and `previous` links; run it
again to go forward. It exits with code 1 when the API, the admin web app or the jobs host of that release is not
healthy in time, and says which one.

## Jobs host

The jobs host has no HTTP endpoint and no Compose health check; the proof that it works is in the database. On the
server, as root:

```bash
cd /opt/apps/parking-tracker/releases/current
docker compose exec -T postgres psql -U postgres -d parkingdata -c   "SELECT id, lastheartbeat FROM hangfire.server ORDER BY lastheartbeat DESC"
docker compose exec -T postgres psql -U postgres -d parkingdata -c   "SELECT field, value FROM hangfire.hash WHERE key = 'recurring-job:heartbeat'"
```

A server named `jobs-<release>:...` with a heartbeat under a minute old is alive; the `heartbeat` job runs every five
minutes. When there is none, read `docker compose logs jobs`: a refused start-up (a missing connection string, a role
that
cannot sign in, the `hangfire` schema missing) ends the host, and Docker restarts it. At start-up the host marks runs
left `Running` as `Abandoned`, seeds the areas `region`, `bruxelles` and the 18 other municipalities with their
schedules when they are missing (it never overwrites an area or schedule the admin changed) and registers the
recurring jobs: `heartbeat`,
`cleanup:snapshots` (daily 05:10), `refresh:region` (daily 02:30), `refresh:bruxelles` (daily 02:45),
`refresh:city-sectors` (on the 1st at 04:30), `check:city-documents` (on the 1st at 06:20),
`refresh:roadworks` (hourly at :10) and one `refresh:<area>` per other
municipality (S7, below), each in Brussels time and with the schedule of its area; it removes every other recurring
job.

The 18 other municipalities run one after the other, five minutes apart, in national-code order (daily, Brussels time):

| Area | Time | Area | Time | Area | Time |
| --- | --- | --- | --- | --- | --- |
| `anderlecht` | 02:50 | `ganshoren` | 03:20 | `saint-josse` | 03:50 |
| `auderghem` | 02:55 | `ixelles` | 03:25 | `schaerbeek` | 03:55 |
| `berchem` | 03:00 | `jette` | 03:30 | `uccle` | 04:00 |
| `etterbeek` | 03:05 | `koekelberg` | 03:35 | `watermael` | 04:05 |
| `evere` | 03:10 | `molenbeek` | 03:40 | `woluwe-lambert` | 04:10 |
| `forest` | 03:15 | `saint-gilles` | 03:45 | `woluwe-pierre` | 04:15 |

The last run ends before the deploy window closes at 05:00 and the cleanup at 05:10. Merge a release that adds areas
during the day, so that the first full night runs right after it. The refresh jobs need the egress firewall of pull
request 7a to be merged and provisioned first: the jobs host reads the upstream services over the outbound network that
change sets up.

### Reading a refresh run

Every run writes one log line when it ends, with the area, the job, the attempt, the status, the failure codes, the
duration, the rows per source and `memory.peak`. `memory.peak` is the peak of the container's memory
(`/sys/fs/cgroup/memory.peak`) in MiB, or `n/a` outside a container; compare it with the 288 MB limit. The run history
is
in the database:

```bash
docker compose exec -T postgres psql -U postgres -d parkingdata -c   "SELECT \"AreaCode\", \"Job\", \"Attempt\", \"Status\", \"FailureCode\", \"StartedAtUtc\" FROM refresh_runs ORDER BY \"StartedAtUtc\" DESC LIMIT 10"
docker compose exec -T postgres psql -U postgres -d parkingdata -c   "SELECT \"Source\", \"RowCount\", \"VerifiedAtUtc\", \"LastFailureCode\" FROM published_datasets ORDER BY \"Source\""
```

The region job also publishes the mailles (the `Mailles` source, 91 features, the whole layer: their codes cross the
borders of the municipalities) and the municipality outlines (the `AreaOutlines` source), which the municipal box
answers need to tell which areas a box touches. The release that adds them has no outlines until the next run of
`refresh:region` (daily 02:30), so until then the zones, spaces, mailles and address points answer `503` stale; the
phone reads none of them before stage S9. Check `AreaOutlines` in the `published_datasets` query above after that run.
The outlines come from the same UrbIS host as the address points, so the egress firewall needs no change.

### The Bruxelles run

`refresh:bruxelles` publishes the zones, the spaces and the address points of the City of Brussels under the area code
`bruxelles`. Each layer is read page by page with a filter on the server (`cql_filter`: the zone name `BRUXELLES` for
the zones, the national code `21004` for the spaces, the UrbIS id `7400` for the address points) and no box; about
6,700, 42,800 and 36,200 features. The first run after the release is the scheduled one at 02:45 (the host has no
run-now button before the admin app, stage S8; use the admin app or the admin API, see "Run now"), after the region run
of 02:30. Until then the zones, spaces and address points
answer `503` stale and the mailles `503` until the region run has published them. After the first run, check the three
sources of `bruxelles` in the `published_datasets` query above and read `memory.peak` of the run line (`docker compose
logs jobs | grep "bruxelles"`): it must stay clearly below the 288 MB limit of the jobs container; if it does not, lower
`RefreshJobs:Upstream:PageSize` before the other municipalities follow.

A transient failure (`*.Timeout`, `*.Unavailable`, `Refresh.AreaBusy`) is retried by Hangfire: the region and
municipality jobs 3 times after 5, 15 and 60 minutes, the roadworks job once after 5 minutes. A guard rejection, a bad
answer, `Refresh.PageLimit` and `Refresh.ResponseTooLarge` are not retried; the previous data stays served until the
next run.

### The City documents check

`check:city-documents` (on the 1st of the month at 06:20, Brussels time) downloads the eleven official PDF documents of
the City of Brussels that the sectors need: the ten street lists of the published City sectors (the table `reference_city_sectors`)
and the border agreement between Louise and Ixelles of the published tolerance sectors (the table
`reference_tolerance_sectors`). The jobs host seeds both tables at its start. The check publishes their fingerprints
(address, `ETag`, size, `Last-Modified` and SHA-256) as the `CityDocuments` source of `bruxelles`;
`GET /official-lists/status` reads them. The data is stale after 45 days
([ADR-0052](../adr/0052-read-the-city-documents-once-a-month.md)). `refresh:city-sectors` runs two hours
earlier, so that a changed document meets rebuilt sectors.
A run that finds the same documents verifies the dataset and stores nothing; a changed document publishes a new
dataset and raises the official-list event. The first run after the release is the next one on the schedule. Check it
with the `published_datasets` query above (`CityDocuments`, 11 rows) and with:

```bash
docker compose exec -T postgres psql -U postgres -d parkingdata -c "SELECT \"Url\", \"Length\", \"Sha256\" FROM official_documents ORDER BY \"Url\""
```

The migration `RecordBorderAgreementCheck` added the agreement to the dataset once, from a download on another network
on 19 December 2026, because the City's site refused the server. It did not move `VerifiedAtUtc`: the 45 days still
count from the last succeeded check of the ten street lists.

To read a failure, look at the run line (`docker compose logs jobs | grep "CityDocuments"`) and the `LastFailureCode`
of the source: `City.Unavailable` or `City.Timeout` is retried twice (after 5 and 15 minutes); `City.Refused` (the
address answers 404 or 403, so the City moved or removed a document) and `City.BadResponse` (the address answers a page
that is not a PDF) are not retried. Both leave the previous dataset published until it goes stale, so open the address
in a browser and, if the document really moved, the `refresh:city-sectors` job rebuilds the City sectors from the new
address once the published sectors point to it; the seed `Seeding/city-sectors.json` of the persistence project is then
edited by hand. The seed does not replace a source that is already published, and the versioned seed
that does is not built yet, so a change of the file needs that step first. The
check pings the dead-man file `deadman_check_city_documents_url` after a run that succeeded (see "Dead-man checks of the
refresh"); it has no alert yet.

When every run ends with `City.Timeout`, check whether the City's site answers the server. Run this on the server and
on another machine:

```bash
curl -4 -sS -m 15 -o /dev/null -w '%{response_code} %{time_total}s\n' https://www.bruxelles.be/
```

When only the server gets a timeout, the City's network probably refuses the address of the server, as it has since 17
December 2026. City answers continue for 45 days after the last succeeded check. Deliver the documents with your phone,
as described below.

Once the site answers the server again, you can also start both jobs with "Run now", in this order: `CitySectors` of
`region`, then `CityDocuments` of `bruxelles`. The other order can stop the City answers: the check would report a
changed document before its sector is rebuilt. Do the same when only the rebuild failed on the 1st. While the site
refuses the server, one failed run is enough to ask your phone, so do not repeat the jobs.

When your phone cannot read the site either, compare the PDF documents by hand from another machine, because a change
goes unnoticed.

#### Deliver the documents with your phone

While the server cannot read the City's website, your phone can bring the documents
([ADR-0053](../adr/0053-let-the-admins-phone-deliver-the-city-documents.md)):

1. After a failed run, open the app on the phone that is signed in with an account on the admin allow-list, or return
   to it. Nothing is shown: the app fetches the documents and sends them.
1. The server then rebuilds the City sectors and checks the documents. Look at the two runs in the admin app and at the
   `VerifiedAtUtc` of `CityDocuments`.
1. When nothing happens, try one PDF in the browser of the phone. After a failed attempt the app waits 24 hours, or until
   it is stopped and started again. The phone is not asked while the last rebuild of the City sectors failed with a
   `Refresh.CitySector` code: the server refused the list itself, so the same documents would fail again.
1. When the phone delivered but no rebuild started within a few minutes (a run was already in progress), use "Run now" for
   `CitySectors` of `region`. It uses the delivered documents while they are younger than 24 hours.

To ask for the documents before the next scheduled run, use "Run now" for `CitySectors` of `region`: its failure marks
them as wanted. The proxy accepts a document above 256 KB only after `provision.sh` ran once with the new
`deploy/parking.Caddyfile` (see "Provision the server").

### The vehicle makes

The vehicle makes (`reference_vehicle_makes`, the source `VehicleMakes`) are seeded from `vehicle-makes.json` of the
persistence project by the jobs host at its start, like the other reference lists. After a deploy the list is empty
until the jobs host has started: `GET /reference-data` then answers `200` with an empty `vehicleMakes` and
`asOf.vehicleMakes` null (the other three lists keep their rule: `503` while never published), the vehicle form of
the phone lists only "Other", and `PUT /me/vehicle` refuses every code except `other` with `Vehicle.Make.Unknown`.
Check it with `docker compose logs jobs | grep "VehicleMakes"` (a line `seeded with ... rows`) and with
`SELECT count(*) FROM reference_vehicle_makes`.

The seeder publishes the makes again at every start of the jobs host (ADR-0048): when `vehicle-makes.json` differs from
the published list, a new snapshot replaces it; an equal file only moves the check date forward. The other reference
lists are still published once. So a new make is shipped by a reviewed change of `vehicle-makes.json` and a deploy. A
published code is never removed or renamed (the accounts store it), so only add makes and aliases. Do not edit the
table by hand. When the publication guard refuses the new file (for example a list more than 20% shorter), the jobs host
still starts, keeps the published makes and logs the warning "the changed seed was not published"; approve or reject
the refused snapshot in the admin app.

### The low-emission zone rules

The rules of the Brussels low-emission zone for passenger cars (`reference_lez_rules`, the source
`LowEmissionZoneRules`) are seeded from `lez-rules.json` of the persistence project. As for the vehicle makes, the
seeder publishes the file again at every start of the jobs host, so no job reads them from the internet. While they were
never published, `GET /reference-data` answers a null `lowEmissionZone` and the phone says "cannot tell".

To update the rules, read "Access criteria" on <https://www.lez.brussels/>, edit `lastAllowedDay` and `allowed` of the
rows, set `readOn` to the day you read the page (the phone shows it), ship the reviewed change and deploy. A step that
is not allowed has `allowed: false` and `lastAllowedDay: null`. The table and `readOn` are also pinned in the test
`ReferenceSeedReaderLowEmissionZoneTests`: update it in the same change. A new step or fuel group needs a code change
first: the phone ignores a value it does not know. When the publication guard refuses the new file, the published rules
stay and the jobs host logs "the changed seed was not published"; approve or reject the snapshot in the admin app. A
phone reads new rules the next time the app starts.

### The car models

The car models (`reference_vehicle_models`, the source `VehicleModels`) come from the Dutch vehicle register (RDW) by
the job `refresh:vehicle-models` (ADR-0048), once a month on the 1st at 06:15 Brussels time. It sends one aggregate
request to `opendata.rdw.nl` (about 25 seconds, 450 KB) and publishes the models of the curated makes. The models stay
fresh for 62 days, so one failed month changes nothing for the phone.

- **First run.** When the jobs host starts and the region has no published models (the first deploy), it queues one
  run at once. Check it with `docker compose logs jobs | grep "RDW car models read"`: the line gives the models kept,
  the rows read, the rows skipped and the largest makes that were dropped because they are not curated. Add a make
  you want to `vehicle-makes.json` (see "The vehicle makes"). Check the count with
  `SELECT count(*) FROM reference_vehicle_models`.
- **Run it by hand.** `POST /api/v1/admin/areas/region/refresh-requests` with `"job": "VehicleModels"` (see "Run now").
- **Failures.** The codes are `Rdw.Unavailable` and `Rdw.Timeout` (retried twice, after 15 minutes and 1 hour),
  `Rdw.Refused`, `Rdw.BadResponse` and `Rdw.LimitReached` (an answer with 50,000 rows or more may be cut; the job
  refuses it and the published models stay). Read the run in `GET /api/v1/admin/refresh-runs?area=region`.
  `Rdw.BadResponse` usually means that the RDW changed a field name.
- **Application token.** The RDW answers anonymous requests with a shared rate limit. If it answers `429` (shown as
  `Rdw.Unavailable`), create a free application token on the RDW site and set `RefreshJobs__Rdw__AppToken` in the
  environment of the jobs host. The host sends it as the header `X-App-Token` and never logs it. Restart the jobs host
  after changing it.
- **Dead-man check.** Create a check with a period of 1 month and a grace of 3 days, and set `DeadMan__VehicleModels`
  to its address (a secret; no secret file is mounted for this one). A missing value means no ping.
- **Egress.** The host `opendata.rdw.nl` is an ordinary public HTTPS host, so the egress rules of ADR-0036 need no
  change.

### Dead-man checks of the refresh

The five files `deadman_refresh_region_url`, `deadman_refresh_roadworks_url`, `deadman_refresh_bruxelles_url`,
`deadman_refresh_municipalities_url` and `deadman_check_city_documents_url` in the secrets folder hold one https
address each (mode 0400, owner uid 1654). The
jobs host reads them at start-up and pings
the address after every run that succeeded, never after a failed run; a missing or empty file means no ping. The address
is never logged: the HTTP client of the ping has its logging removed. Restart the jobs host after changing a file. The
files are mounted into the container by the egress firewall change (pull request 7a).

The municipalities other than Bruxelles share one check, `refresh-municipalities`, with the file
`deadman_refresh_municipalities_url`. The run of a municipality that ends `Succeeded` asks whether every municipality
with
an enabled daily schedule has a `Succeeded` daily run for that Brussels date; the run that completes the set pings the
file (a manual rerun later in the day pings again, which is harmless). Create the check in the dead-man service with
period 1 day, grace 3 hours and time zone Europe/Brussels: a night without a ping means that at least one municipality
did not succeed, so read the failed runs in `GET /api/v1/admin/alerts`. Bruxelles keeps its own check as well.

The sixth file, `deadman_shadow_url`, belongs to the shadow host (see "The shadow comparison"). `provision.sh` creates
all of them empty, with mode 0400 and owner 1654, and never overwrites one that has content. To switch a check on:
create the check in the dead-man service with a period slightly above the schedule (a month and a day for the
City documents; a check created before ADR-0052 still has 6 hours, so change it,
1 hour with the night off for the shadow comparison), write its address into the file with `printf '%s' 'https://...' >
file` (an in-place write keeps the file the container mounted), and restart the host that reads it (`docker compose
restart jobs`, or `shadow`). The address is a secret: never paste it into a ticket or a log.

### Run now

An admin asks for one refresh job of an area to run at once, whatever its schedule, with
`POST /api/v1/admin/areas/{code}/refresh-requests` and the body `{"requestId": "<new GUID>", "job": "Daily"}` (`job`
is `Daily`, `Roadworks` or `CityDocuments`; `Roadworks` and `CityDocuments` exist for the area `region` and for
`bruxelles` as the schedule says; `VehicleModels` and `CitySectors` exist for the area `region` only; a job the area
does not run is `400`, an unknown area `404`). The caller chooses
`requestId`; send the same value again after a lost answer and the answer is `202` again without a second run. A new run
needs a new GUID. The answer `202` carries `Location`, the run list of the area
(`GET /api/v1/admin/refresh-runs?area=<code>`); the run appears there within seconds with the trigger `Manual`, because
the jobs host starts it when it drains the outbox. Caveat (ADR-0037): the idempotency check is not atomic, so two
requests
with the same `requestId` sent at the same moment can start two runs; a retry after the first answer is always safe.
The admin web app ("Admin web app" below) makes this call with its Run now button. The call needs an access token of
an admin session, which only a sign-in with the admin Web client starts (ADR-0038: a token from the phone's sign-in has
no admin role and answers `403`); the endpoints are limited to 60 requests per minute per account (burst 20) and Caddy
does not route `/api/v1/admin` from the internet. Fallback when the admin app is down: get an admin access token by
signing in with the admin Web client (any OpenID Connect client that holds its identifier and secret can do it) and call
the API from the server on the internal network (`http://parking-api:8080`, from a container on the `web` network, with
the `X-PT-Proxy-Key` header).

### The admin allow-list

The secret file `/opt/apps/parking-tracker/secrets/app/admin_subjects` (mounted as `Admin__Subjects` into the `api`
service) lists the Google `sub` of each admin, one per line, nothing else on the line. `provision.sh` creates it empty,
so nobody is an admin until the owner fills it. The `sub` is the number Google gives the account (the `sub` claim of
its ID token), not the e-mail address. The API hashes the list with the subject hash key at start, so a change needs a
restart of the API. The admin web app reads the same file (compared raw, never hashed), so a change needs a restart of
`api` and of `admin`:

```bash
cd /opt/apps/parking-tracker/releases/current
# add or remove a line (keeps the file the container mounted)
printf '%s\n' '112233445566778899001' > /opt/apps/parking-tracker/secrets/app/admin_subjects
docker compose restart api admin
```

The file is rewritten as a whole by that command: write every admin's `sub`, one per line. The restart of `admin` signs
every admin out (the sessions are in memory); they sign in again. After the restart, a token
issued to a removed admin stops working at its next request (the allow-list is checked again on every request), and a
new sign-in no longer gets the admin role. Confirm with `docker compose logs api` that the API started and with
`curl -s -o /dev/null -w '%{http_code}' https://api.parking.pivotsoftwares.com/health/ready` that it is ready. Keep the
file mode 0400 and owner 1654.

### Client configuration: removed data source mode settings

Since ADR-0043 (follow-up A) there is one data source: every phone reads the API. `GET /api/v1/client-config` always
answers `dataSourceMode: "Api"` (old apps still read the field), and the phone ignores it. The upstream fallback and its
kill switch are gone from the app, so there is nothing to switch.

The server still reads `ClientConfig:DataSourceMode` and `ClientConfig:OwnerDataSourceMode` on purpose, so that a
deployment that still sets an old value starts. Any value other than `Api` (`Upstream`, `ApiWithUpstreamFallback`, a
typo) is ignored: the API starts, answers `Api` and logs a warning such as
`ClientConfig:OwnerDataSourceMode is ApiWithUpstreamFallback, a data source mode that was removed`.

The scheduled task of 2026-12-18 sets `ClientConfig__OwnerDataSourceMode` to `ApiWithUpstreamFallback` on the
production server for the owner's account. That value is still there when the release of follow-up A deploys, and it
does no harm. After that deploy:

1. Run `docker compose logs api | grep "data source mode that was removed"` on the server. A line for
   `OwnerDataSourceMode` confirms the value is read and ignored.
2. Remove the override: delete `ClientConfig__OwnerDataSourceMode` (and `ClientConfig__DataSourceMode`, if present)
   under `environment:` of the `api` service in `deploy/compose.yaml` on the server, then run `docker compose up -d api`.
3. Confirm that `api` started: `docker compose logs api` shows no options validation error and no warning about a
   removed mode, and `curl -s -o /dev/null -w '%{http_code}' https://api.parking.pivotsoftwares.com/health/ready`
   answers `200`.

A version that is not `major.minor.build` or a minimum above the latest version still stops the start. When the VPS is
down for long, every phone answers CAN'T VERIFY; the app has no other source to fall back to.

### Change a schedule

`PUT /api/v1/admin/areas/{code}/schedules/{job}` stores a cron expression, read in Brussels time, and whether the job is
enabled. The API refuses an expression with `400` unless it has exactly five numeric fields (minute 0-59, hour 0-23,
day of month 1-31, month 1-12, day of week 0-7), each `*` or a comma list of `n`, `a-b`, `*/s` or `a-b/s`; month and day
names and `?`, `L`, `W` and `#` are not accepted. It also refuses a minute field whose runs, the wrap to the next hour
included, are less than 5 minutes apart (`*/2 * * * *`, `0,3 * * * *`); the check looks at the minute field only, so it
is stricter than needed for an expression that runs in a few hours of the day. The jobs host applies a valid change
within
seconds; a stored expression Hangfire still refuses (an old row) is logged as a warning with its area, job and
cron, skipped, and the job keeps the registration it had.

### Approve or discard a rejected dataset

A snapshot that the publication guard rejected stays stored until an admin approves or discards it
(`POST /api/v1/admin/datasets/{id}/approval`, `DELETE /api/v1/admin/datasets/{id}`). Approval publishes it in place of
the
dataset that is published now. It is refused with `409` (`DatasetSnapshot.OlderThanPublished`) when the snapshot was
fetched before the published dataset, because that would put older data over newer data; discard such a snapshot
instead. A snapshot that is not rejected, or whose area is gone, is refused as well.

### Reading `/health/data`

`GET /health/data` is anonymous (limit: 60 per minute per address) and reads no row of data: it answers from the
freshness of each dataset of each area. `200` with `"status": "Healthy"` means every dataset is `Fresh`; `503` with
`"Degraded"` means at least one is `Stale`, `Failing` or `Missing`, or that the database could not be read (an empty
list). The body lists each area with the status of each of its sources, so the first thing to read after a `503` is
which source:

```bash
curl -s https://api.parking.pivotsoftwares.com/health/data
```

A source `Stale` after the night's run, or `Missing` for a municipality that is not yet covered, is read with the
`published_datasets` and `refresh_runs` queries of "Reading a refresh run". The outside monitor watches this address for
the keyword `Healthy`. A `503` here never rolls a deployment back: the deploy gate reads `/health/ready` only.

The exit check of S7 is 7 consecutive days with every area fresh: each day, after 04:30 (the last municipality ends
about 04:15), the body lists the 20 areas, none with a source that is not `Fresh`, and the shared check
`refresh-municipalities` has had its ping for the day. The 19 municipal daily runs of the night are listed with:

```bash
docker compose exec postgres psql -U pt_owner -d parkingdata -c "SELECT \"AreaCode\", \"Status\" FROM refresh_runs WHERE \"Job\" = 'Daily' AND \"ScheduledForDate\" = current_date ORDER BY 1"
```

The `memory.peak` of each municipal run line in `docker compose logs jobs` must stay below 240 MiB.

## Spot availability

Drivers who switch it on share "parked" and "left" per street segment
([ADR-0045](../adr/0045-share-spot-availability-as-thresholded-counts-per-street-segment.md)). `Availability:Enabled`
is `false` by default and `true` in `appsettings.Production.json`
([configuration](../reference/configuration.md)).

### Switch it on

Do the steps in this order; the notice must be live before the first driver can share.

1. Publish the privacy notice: copy the merged `deploy/` folder and `parking-deploy.pub` to the server and run
   `sudo bash ~/deploy/server/provision.sh --deploy-key ~/parking-deploy.pub`. A merge alone does not publish it.
2. Check that the live page carries the new section and the date 19 December 2026:

   ```bash
   curl -sS https://parking.pivotsoftwares.com/privacy | grep -E 'Last updated|Sharing spot availability'
   ```

3. Only if the app is listed on Google Play: update its data safety form (approximate location, optional, collected for
   app functionality). On 19 December 2026 the app has no Play listing, so there is no form to update.
4. Merge the pull request that sets `Availability:Enabled` to `true` in
   `src/Containers/API/ParkingTracker.ApiService/appsettings.Production.json` and let it deploy. From then on drivers
   can share. To go back, see [Switch it off](#switch-it-off).
5. Check on a phone with a signed-in account that Account shows the switch "Share when I park and leave, anonymously".
   The phone shows it only while `GET /api/v1/client-config` answers `availability: true`. That route needs a signed-in
   account: a plain `curl` gets `401`.

When the section on sharing changes in substance, give the notice a new date and set the same date in
`AvailabilityRules.NoticeVersion`.

### Switch it off

Set `Enabled` to `false` in that section (or remove the section), merge and deploy. The API then refuses events with
`503`, publishes nothing and tells the phones to stop sending and to hide the layer. The counters already stored are
still cleaned up.

### What to expect

The map stays empty for a long time, and that is not a fault. Nothing is published before 50 accounts share and were
seen in the last 30 days. After that, a segment needs three distinct drivers who left within 30 minutes. Accounts
younger than 7 days are not counted.

### Read the totals

The availability page of the admin web app shows one row per day for the whole region, kept for 30 days:

| Total | Meaning |
| --- | --- |
| Events received | Events the API accepted (`202`), counted or not |
| Events counted | Events that raised a counter |
| Segments published | Available segments, added up over every 10-minute publication of the day |

Received far above counted points to new accounts, repeated events or old app versions. The page never shows a street.

### The jobs

| Job | When (Brussels time) | What it does |
| --- | --- | --- |
| `availability:segments` | Daily at 04:40; also queued after the zones of an area are published, and at start-up when no segment is stored | Rebuilds the street segments |
| `cleanup:availability` | Hourly at minute 25 | Deletes counters older than 24 hours and totals older than 30 days |

The privacy notice promises the deletion after 24 hours. When `cleanup:availability` fails, fix it the same day, or
switch the feature off until it runs.

## Occupied parking spaces

Drivers who confirm their space and switch it on show it as a red point to every signed-in user
([ADR-0054](../adr/0054-show-the-exact-space-of-a-consenting-drivers-car-to-signed-in-users.md), with its
[impact assessment](occupied-spaces-dpia.md)). `OccupiedSpaces:Enabled` is `false` by default and `true` in
`appsettings.Production.json`.

### Publish the notice before the merge

The pull request that brings the feature also switches it on, so publish the notice from its branch first:

1. Copy the `deploy/` folder of the branch and `parking-deploy.pub` to the server and run
   `sudo bash ~/deploy/server/provision.sh --deploy-key ~/parking-deploy.pub`.
2. Check that the live page carries the new section and the date 23 December 2026:

   ```bash
   curl -sS https://parking.pivotsoftwares.com/privacy | grep -E 'Last updated|Showing your exact parking space'
   ```

3. Read the impact assessment, then merge. Merging accepts it.
4. After the deployment, check on a phone that Account shows "Show my exact parking space to other users".

When the section of the notice changes in substance, give the notice a new date and set the same date in
`OccupiedSpaceRules.NoticeVersion`.

### Switch occupied spaces off

Set `OccupiedSpaces:Enabled` to `false`, merge and deploy. The API then takes no space and answers an empty list, and
the phones hide the points at their next read of the client configuration. Rows that are left end within 72 hours. To
remove them at once:

```bash
docker compose exec postgres psql -U pt_owner -d parkingdata -c "DELETE FROM occupied_spaces"
```

### Clean up ended spaces

`cleanup:occupied-spaces` runs hourly at minute 5 and deletes the spaces whose end has passed. The API leaves them out
of its answer from that moment, also when the job fails. The privacy notice promises the deletion, so repair a failing
job the same day.

A driver may report a red point where no car stands. The app probably missed a departure: the point disappears at the
driver's next parking, or 72 hours after the last save of the car. The table cannot tell whose point it is.

## Shared car

Two accounts can use one parked car
([ADR-0058](../adr/0058-share-one-parked-car-between-two-accounts-through-a-link.md)). `CarSharing:Enabled` is `false`
by default and in `appsettings.Production.json` ([configuration](../reference/configuration.md)). A deployment with it
off already applies the migration `AddCarShares` and the rights of `pt_api` on `car_shares`.

### Switch the shared car on

Do the steps in this order.

1. Publish the privacy notice. The [approved text](privacy-notice-draft.md) is in `deploy/site/privacy-notice.html`;
   set its date to the day of publication and merge. A merge alone does not publish it: copy the merged `deploy/`
   folder and `parking-deploy.pub` to the server and run `sudo bash ~/deploy/server/provision.sh --deploy-key ~/parking-deploy.pub`.
2. Check that the live page carries the new section and its date:

   ```bash
   curl -sS https://parking.pivotsoftwares.com/privacy | grep -E 'Last updated|Sharing your car'
   ```

3. Raise the minimum app version, so that no phone of a share runs an app that does not know sharing. Publish a release
   that has the shared car first. Then, in the `ClientConfig` section of
   `src/Containers/API/ParkingTracker.ApiService/appsettings.Production.json`, set `LatestAppVersion` and
   `MinimumAppVersion` to that release (`1.0.<build>`), `PreviousMinimumAppVersion` to the minimum that applies now and
   `MinimumAppVersionEffectiveOn` to the first UTC day of the new minimum. Merge and deploy, and wait for that day.
4. Set `CarSharing:Enabled` to `true` in the same file, merge and deploy.
5. Check with two phones and two accounts. Account shows the section "Shared car" on both. Then run checks 40 and later
   of the [phone test](phone-test-parking-detection.md).
6. Check the memory of the API with the command in [Memory](#memory). With a small data set, the Release image used
   133 MiB after 200 answers, against a limit of 224 MB.

### Switch the shared car off

Set `CarSharing:Enabled` to `false`, merge and deploy. The API then refuses new codes and joins with
`404 CarShare.SwitchedOff` and does not load the decision engine.

The existing shares stay in `car_shares`:

- Each account works on its own parked car again. A second person who saved no car sees none.
- The owner sees the share in Account, and can stop it, until the app restarts. After that nobody can stop a share in
  the app until the setting is on again. Deleting either account removes it.
- The second person sees no share any more. Their phone goes back to their own car the next time it asks the server.
- When you switch it on again, the shares work again. The second person's app, if it kept running, notices it when it is
  opened, when it next detects parking or a departure (the setting it knows counts for 5 minutes), or when the server
  refuses a change of the car. It drops a change made before that, and says so for a car or a timer.
- An own car that the second person saved meanwhile stays hidden until the share ends. An occupied space shown meanwhile
  stays until the next save or its expiry.

A code that was not used expires after 15 minutes. The daily maintenance pass of the API deletes it.

## The shadow comparison

The `shadow` service (`ParkingTracker.ShadowCompare`, 128 MB, networks `data` and `egress`, role `pt_shadow`, no
inbound port, ADR-0037) runs hourly at :35 from 07:00 to 22:00 Brussels time. Each run takes the next 10 points of
`shadow-points.json` (seed data of the persistence project, ADR-0043 step 12) in rotation, adds up to 3 current
roadworks sites, and for each point and each of three cards (none,
Bruxelles, Ixelles) asks the phone's engine twice: once on the live upstream services and once on the published data.
One row per question goes into `shadow.comparisons`, then the host pings `deadman_shadow_url`. A run takes a few
minutes. Check that it works:

```bash
cd /opt/apps/parking-tracker/releases/current
docker compose ps shadow
docker compose logs --tail 20 shadow | grep "Shadow run"
```

A line `Shadow run stored 39 comparisons` per hour is a healthy run (13 points, 3 cards). A `Shadow run failed` line
with an
exception is a failed run: no row is stored and no ping is sent, so the dead-man check raises the alarm after its
period. `Shadow:RunOnStart=true` (a setting, never in production) makes the host run once at start.

The classes of a pair are `Same` (verdict, zone, tariff, detail and notes agree), `Lag` (only the notes differ),
`NotComparable` (a side cannot verify because one of its sources failed or is not fresh, for example a source
that is not published) and `Different`. A CantVerify that comes from the question itself, such as the answer to ask
for a residents' card when the question has none, is compared like any other answer: the same answer on both sides
is `Same`. Rows stored before this rule (2026-12-04) classed those pairs as `NotComparable`.

### The two-week pass rule

The clock starts at the first row of the deployed release. The comparison passes when, over 14 days, at least 90 % of
the pairs are comparable, there is no `Different`, and every `Lag` has been reviewed. The report:

```bash
docker compose exec -T postgres psql -U postgres -d parkingdata -c "
SELECT count(*) AS pairs,
       count(*) FILTER (WHERE \"Class\" = 'Same') AS same,
       count(*) FILTER (WHERE \"Class\" = 'Lag') AS lag,
       count(*) FILTER (WHERE \"Class\" = 'NotComparable') AS not_comparable,
       count(*) FILTER (WHERE \"Class\" = 'Different') AS different,
       round(100.0 * count(*) FILTER (WHERE \"Class\" <> 'NotComparable') / NULLIF(count(*), 0), 1) AS comparable_pct,
       min(\"RunAtUtc\") AS first_run,
       max(\"RunAtUtc\") AS last_run
FROM shadow.comparisons
WHERE \"RunAtUtc\" > now() - interval '14 days'"
```

The pass needs `comparable_pct` of 90 or more, `different` of 0 and `last_run` minus `first_run` of 14 days. Read the
pairs
that need a decision:

```bash
docker compose exec -T postgres psql -U postgres -d parkingdata -c "
SELECT \"RunAtUtc\", \"PointId\", \"Card\", \"Class\", \"UpstreamVerdict\", \"ServerVerdict\",
       \"UpstreamNotes\", \"ServerNotes\", \"ServerVerifiedAtUtc\"
FROM shadow.comparisons
WHERE \"RunAtUtc\" > now() - interval '14 days' AND \"Class\" IN ('Different', 'Lag')
ORDER BY \"RunAtUtc\" DESC, \"PointId\", \"Card\""
```

A `Different` row is a defect of the server data or of the engine wiring: compare `UpstreamDetail` with `ServerDetail`,
`UpstreamZoneId` with `ServerZoneId`, and the dataset age in `ServerVerifiedAtUtc`. A `Lag` is a source that moved
between
the two reads (read the notes) or a note that the two sides word differently; write the reviewed ones in the pull
request. Many `NotComparable` rows mean a source is not published or not fresh: read `/health/data`.

## Egress firewall

The jobs host reaches the upstream services through the Docker network `parking-tracker-egress` on the bridge
`pt-egress` (ADR-0036). `pt-egress-firewall` limits that bridge; every rule matches only `-i pt-egress`, and the rules
never accept, so other applications' rules keep applying.

| From a container on `pt-egress` to | Result |
| --- | --- |
| A public address on TCP 443 | Passes |
| The host's upstream DNS resolvers on port 53 | Passes |
| The host itself: its public address, any bridge gateway, any port another application publishes | Dropped (raw table, before Docker's DNAT) |
| Another container, a private or special-purpose range, a Docker subnet, `169.254.169.254` | Dropped |
| Any other port or protocol, and all IPv6 | Dropped (logged, 5 a minute, prefix `pt-egress-drop:` and a space) |

The program is `/usr/local/sbin/pt-egress-firewall`. `parking-tracker-egress-firewall.service` runs `apply` at boot,
whenever Docker starts and, through `parking-tracker-egress-firewall.timer`, every 5 minutes, so the rules come back
after anything rewrites the chains. A deployment is refused until `check` passes. That gate protects new releases only:
a release that already runs keeps running when the rules disappear, until the next timer run puts them back.

- **Failed run, fail closed.** When `apply` fails, the unit disconnects every container attached to
  `parking-tracker-egress` and exits non-zero; the log says why (`journalctl -u
  parking-tracker-egress-firewall.service`).
  After the cause is fixed, `sudo systemctl start parking-tracker-egress-firewall.service` and redeploy or restart the
  jobs host so that it joins the network again.
- **Boot window, accepted.** Between Docker restarting the jobs container and the unit finishing (seconds), the bridge
  is unfiltered. The jobs host calls no upstream service at start-up; its refreshes are scheduled.
- **Resolvers.** A change of the host's resolvers takes effect at the next timer run, within 5 minutes. With no
  non-loopback IPv4 resolver, `apply` and `check` warn on standard error and succeed, and DNS from the bridge fails.
- **ufw order.** `check` fails when `FORWARD` reaches a `ufw-*` chain before `DOCKER-USER`. Run
  `sudo iptables -w -S FORWARD` and report the order.
- **No IPv6.** A kernel without IPv6, or without the `ip6tables` raw table, skips the IPv6 drop with a notice.

```bash
sudo pt-egress-firewall check
sudo iptables -w -L PT-EGRESS -v -n
sudo iptables -w -t raw -L PT-EGRESS-LOCAL -v -n
sudo journalctl -k -g pt-egress-drop
systemctl list-timers parking-tracker-egress-firewall.timer --no-pager
```

### Your server step

Before you merge the pull request, run its `provision.sh` from the branch, as in "Provision the server". It stores the
firewall, creates the network and applies the rules. Then check, from the PC, the other applications' sites and the
containers (`sudo docker ps`), and verify the rules with the procedure below.

### Verify the rules by hand

Save this as `pt-egress-verify.sh` and run it on the server as root (`sudo bash pt-egress-verify.sh`). It starts
throw-away containers on the network. The first run pulls the pinned curl image (about 10 MB).

```bash
set -u
curl_image=curlimages/curl@sha256:935d9100e9ba842cdb060de42472c7ca90cfe9a7c96e4dacb55e79e560b3ff40
net=parking-tracker-egress
host_ip=$(ip -4 -o route get 1.1.1.1 | awk '{ for (i = 1; i < NF; i++) if ($i == "src") print $(i + 1) }')
gateway=$(docker network inspect -f '{{(index .IPAM.Config 0).Gateway}}' "$net")
caddy_ip=$(docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' caddy | awk '{ print $1 }')
# pass: curl exit 0 (any HTTP status). blocked: exit 28, a connect timeout, because the rules drop silently; any other
# exit code means the target answered and the rule did not hold.
probe() {
  local expected=$1 url=$2 code result
  docker run --rm --network "$net" --read-only --cap-drop ALL --security-opt no-new-privileges "$curl_image" \
    -sS -o /dev/null --connect-timeout 5 --max-time 10 "$url" >/dev/null 2>&1
  code=$?
  result=FAIL
  if [[ $expected == pass && $code -eq 0 ]] || [[ $expected == blocked && $code -eq 28 ]]; then result=OK; fi
  printf '%-4s %-7s exit %-3s %s\n' "$result" "$expected" "$code" "$url"
}
probe pass https://data.mobility.brussels/geoserver/ows
probe pass https://api.mobility.brussels/
probe pass https://ows.parking.brussels/ws/ParkingBrussels/ows
probe pass https://www.bruxelles.be/
probe blocked http://data.mobility.brussels/
probe blocked "https://$host_ip/"
probe blocked "http://$host_ip:8080/"
probe blocked "http://$host_ip:22/"
probe blocked "http://$gateway:22/"
probe blocked http://172.17.0.1:22/
probe blocked "http://$caddy_ip:80/"
probe blocked http://169.254.169.254/
docker network inspect -f 'IPv6 on the network: {{.EnableIPv6}}' "$net"
pt-egress-firewall check
iptables -w -t raw -L PT-EGRESS-LOCAL -v -n
iptables -w -L PT-EGRESS -v -n
```

Every probe line must start with `OK`, IPv6 must be `false`, and the counters of the `LOCAL` rule and of the
private-range rules must have moved. A `pass` probe that fails with exit 6 means that DNS does not get through: check
the resolvers in `/run/systemd/resolve/resolv.conf` and `/etc/docker/daemon.json`.

After the merge, `sudo pt-deploy-root status` shows `egress:   firewall in place`, and the jobs container is on
`parking-tracker-egress` and `parking-tracker_data`. Then remove the old network, which nothing uses any more:
`sudo docker network rm parking-tracker_egress` (Docker refuses while a container is attached). The day after the daily
reboot, run `sudo pt-egress-firewall check` and read
`journalctl -u parking-tracker-egress-firewall.service -b --no-pager`.

### Switch it off and remove it

| Situation | Action |
| --- | --- |
| The rules break the jobs host (for example DNS) | `sudo systemctl disable --now parking-tracker-egress-firewall.timer && sudo pt-egress-firewall remove`. The bridge is unfiltered and deployments are refused until `sudo systemctl enable --now parking-tracker-egress-firewall.timer && sudo systemctl start parking-tracker-egress-firewall.service` |
| Another application misbehaves after provisioning | The same `remove`: it deletes only the three jumps and the three chains. Then report it |
| `provision.sh` fails half-way | Run it again; every step can be repeated |
| `rollback` to the release of S6 pull request 6 | Allowed and not gated. Compose recreates `parking-tracker_egress` and the jobs host runs unfiltered; that release sends no upstream request, and the rollback is acceptable only while it stays that way |
| Revert the pull request entirely | Revert on `main`, run `provision.sh` from the reverted `main` before that merge deploys (the installed checker refuses a Compose-created `egress`). Then: `sudo systemctl disable --now parking-tracker-egress-firewall.timer parking-tracker-egress-firewall.service`, `sudo pt-egress-firewall remove`, `sudo rm /etc/systemd/system/parking-tracker-egress-firewall.{service,timer} /usr/local/sbin/pt-egress-firewall`, `sudo systemctl daemon-reload`, and once the reverted release runs, `sudo docker network rm parking-tracker-egress` |

## Backups

| Layer | When | Where | Kept |
| --- | --- | --- | --- |
| Nightly dump | 02:00 Brussels time | `backups/nightly-*.dump` | 7 days |
| Pre-deploy dump | Every deployment | `backups/pre-deploy/*.dump` | Last 5 |
| Whole server | Daily, by OVH | OVH Automated Backup | As OVH keeps it |

The restore test runs on the first day of each month at 05:30 Brussels time: it restores the newest nightly dump into
a throw-away container without network and runs `sql/restore-checks.sql` (the migrations history, every published
dataset has its snapshot, the newest verification age, every area has a dataset) and the erasure SQL inside a
transaction that is rolled back; a release from before the jobs host has no checks file, and then only the migrations
history is checked. See the timers and the last results on the
server:

```bash
systemctl list-timers 'parking-tracker-*'
journalctl -u parking-tracker-dump -u parking-tracker-restore-test --since -7d
```

### Restore

To put a dump back into the running database, on the server as root:

```bash
cd /opt/apps/parking-tracker
docker compose -p parking-tracker stop api
docker exec -i parking-tracker-postgres-1 pg_restore -U postgres -d parkingdata --clean --if-exists \
  < backups/pre-deploy/<file>.dump
docker compose -p parking-tracker start api
```

Erasures made after the dump must not come back, so the restore keeps the erasure log (architecture 6.1). On the
server as root, `pt-erasure-reapply` does it in three steps around the restore above:

```bash
# 1. Before the restore: export the erasure log of the live database (CSV, mode 600).
pt-erasure-reapply export /root/erasure-log-$(date -u +%Y%m%d).csv

# 2. Restore as above, with the API stopped.

# 3. Before the API starts: a dry run prints what would change and changes nothing, then the real run.
pt-erasure-reapply apply /root/erasure-log-<date>.csv
pt-erasure-reapply apply /root/erasure-log-<date>.csv --commit
docker compose -p parking-tracker start api
```

The dry run and the real run are the same transaction; the first ends with `ROLLBACK`, the second with `COMMIT`.
It prints `accounts_deleted` (the accounts of the list that the restored database still has, their sessions go with
them), `log_rows_merged` and `log_rows_purged` (rows older than 6 months; the cleanup job of S6 purges the live log in
the same way). The tool refuses a file with any line that is not `<64 hex characters>,<yyyy-mm-dd>` before it touches
the database. Only accounts created on or before the day of the erasure are deleted, so a person who signed up again
after erasing keeps the new account; an erasure and a new sign-up on the same day cannot be told apart, and the re-apply
would remove that new account (the person signs in again). Keep the exported file until the restore is checked,
then delete it: it holds keyed hashes of the subjects, not the subjects. After a total loss nothing newer exists to
re-apply.

A total loss of the server and of OVH's backup means: provision a server again with this runbook, deploy, and the
drivers sign in again; the owner re-enters the admin allow-list, and the run history starts again (ADR-0028).

## Sign-out and account deletion

- `DELETE /api/v1/sessions/current` revokes the refresh tokens of one device at once. An access token already issued
  keeps working until it expires (15 minutes at most); there is no list of revoked access tokens. To cut an account off
  immediately, delete it.
- `DELETE /api/v1/me` deletes the account and its sessions and records the keyed hash of the subject in `erasure_log`
  in one transaction. The old access token then gets `401` from `GET /api/v1/me`. The same Google account can sign in
  again and gets a new account; the log only serves to apply the erasure after a restore.
- A refresh refused because its token was used before revokes the whole device family, and the log carries
  `Refresh refused: refresh.reused`; other reasons are `refresh.unknown`, `refresh.revoked`, `refresh.expired` and
  `refresh.malformed`. The answer is always the same `401`.
- `Refresh refused: save.failed` means that the refresh could not be saved, mostly because a second request came first.
  The answer is `409`, and the phone keeps its token and tries again.
- `Refresh token accepted again: refresh.repeated` means that a phone never got the answer of its last refresh
  ([ADR-0059](../adr/0059-accept-the-last-refresh-token-again-after-a-lost-answer.md)). One line now and then is
  normal. Many lines in a short time can mean a network problem or a stolen token.

## Check the phone release by hand

The emulator test seeds a dummy session, because an emulator cannot do a Google sign-in
([test/ParkingTracker.E2E.Tests](../../test/ParkingTracker.E2E.Tests/README.md)). Before the owner's phone moves to
the data or the sign-in, and after each release that changes the sign-in, check these by hand with the APK of the
release (Google Play services and a Google account needed):

1. On the emulator with Google APIs and on a real phone, install the APK over a clean install and open it: the sign-in
   screen is the only screen. Tap "Sign in with Google", choose the account and see the main screen.
2. Install the release over a phone that has the previous version: the app opens on the sign-in screen, the leftover
   data is deleted in the background, and after signing in the places, vehicle and card are those of the account on the
   server.
3. Open the Account tab and tap "Sign out". The app returns to the sign-in screen, and signing in again works.
4. Switch the phone to airplane mode while signed in and restart the app: it opens on the main screen, with no
   sign-in screen.
5. Reopen the app on the owner's phone and ask for a spot: the answer comes from the API. Stopping `api` for a minute
   gives CAN'T VERIFY with "Server unavailable"; there is no fallback to rehearse.

## Admin web app

The admin web app (S8, `ParkingTracker.AdminWeb`) is the Compose service `admin`, public at
`https://admin.parking.pivotsoftwares.com` through the shared Caddy. Only a Google account whose `sub` is in
`admin_subjects` gets in; the pages, the Blazor hub and the read-only Hangfire dashboard at `/jobs` need that account.

### One-time setup

1. **Create the Google OAuth Web client** (Google Cloud console, the production project, APIs and services, Credentials,
   Create credentials, OAuth client ID, type Web application). Add as authorized redirect URI
   `https://admin.parking.pivotsoftwares.com/signin-oidc`. Keep the client ID and the client secret.
2. **Tell the API about the client.** Put the client ID into `Authentication:Google:AdminAudiences` of the API in
   `src/Containers/API/ParkingTracker.ApiService/appsettings.Production.json` (a client ID is not secret) and merge it.
   It may not also be in `Audiences`; the API refuses to start when it is. Without this, no sign-in from the admin app
   gets the admin role.
3. **Provision.** From the branch's `deploy/` folder on the server run `sudo bash deploy/server/provision.sh`. It
   generates the `pt_admin_hangfire` password (`secrets/postgres/pt_admin_hangfire_password`) and its connection string
   `secrets/app/admin_hangfire_connection`, creates the empty `admin_oidc_client_id` and `admin_oidc_client_secret` in
   `secrets/app/` (never overwritten) and writes the admin site into the shared Caddyfile.
4. **Fill the two files** (owner 1654, mode 0400; an in-place write keeps the file the container mounted):

   ```bash
   printf '%s' '<client id>' > /opt/apps/parking-tracker/secrets/app/admin_oidc_client_id
   printf '%s' '<client secret>' > /opt/apps/parking-tracker/secrets/app/admin_oidc_client_secret
   ```

   Never paste the secret into a ticket or a log. The admin app refuses to start while a file is empty and names the
   missing key; the deployment does not wait for it, so fill the files before the first deployment of the release or
   run `docker compose restart admin` after.
5. **Fill `admin_subjects`** as described in "The admin allow-list".
6. Deploy as usual. The release then has five images (`api`, `jobs`, `shadow`, `admin`, `migrator`); `sql/roles.sql`
   sets the password of `pt_admin_hangfire` and `sql/grants.sql` gives it `SELECT` on the `hangfire` schema and no
   right on the application tables (it keeps only the `USAGE` on `public` that PostgreSQL gives every role).

### Check it

From any PC: `curl -sS -D - -o /dev/null https://admin.parking.pivotsoftwares.com/` answers `302` with a `location` that
starts with `https://accounts.google.com/` and carries the security headers. `/jobs` without a session is never `200`.
Sign in with an allow-listed account: the freshness board lists the 20 areas. A Google account that is not on the list
gets `403`. On the server, `docker stats --no-stream` shows `admin` within its 160 MB.

### Operating it

- **Restarts.** A restart of `admin` (a deployment, `docker compose restart admin`, a crash) signs every admin out,
  because the sessions and the tokens are held in memory; sign in again. Adding or removing an admin needs a restart of
  `api` and `admin` (see "The admin allow-list"). Changing the client ID or the secret needs a restart of `admin`;
  changing the client ID also needs the new `AdminAudiences` value deployed to the API.
- **Data Protection keys.** They are on the volume `parking-tracker-admin-keys` (`/keys`); losing it only signs the
  admins out. Back-ups do not include it.
- **The Hangfire dashboard** at `/jobs` is read-only and uses the role `pt_admin_hangfire`. A job is never started or
  deleted from it; use Run now in the app.
- **Logs.** `docker compose logs admin`; no token or secret is written to them.
- **Rotate the Google client secret.** Create a new secret in the Google console, write it into
  `admin_oidc_client_secret`, `docker compose restart admin`, then delete the old secret in the console.

## Memory

The budget is about 1 GB on a 4 GB server shared with other applications (ADR-0028). Check it on the server:

```bash
docker stats --no-stream --format 'table {{.Name}}\t{{.MemUsage}}' | grep parking-tracker
free -h
```

The jobs host has 288 MB (workstation GC, `DOTNET_GCConserveMemory=7`) and the admin web app 160 MB; the sum of the
limits is 1056 MB. The smoke job of each `backend.yml` run writes the same figures to its summary; stage S6 compares
them with a full refresh, and measures the jobs host after its first deployment. A container that reaches its limit
is restarted by Docker; raising a limit is an owner decision, not a fix.

## Rotate a secret

- **Database passwords:** replace the file under `secrets/postgres/` (keep the owner and mode 0400), run
  `provision.sh` again to rewrite the connection strings, then deploy: `sql/roles.sql` sets the new password. This holds
  for `pt_jobs_password` and `pt_admin_hangfire_password` too: the jobs host and the admin app read their connection
  strings at start-up, so the deployment restarts them.
- **Proxy key:** delete `secrets/app/proxy_key`, run `provision.sh` again (it creates a new key and reloads Caddy with
  it), then redeploy the current tag right after, so that the API reads the new key. Until that deployment finishes
  the API holds the old key, forwarded client addresses are ignored and callers share one rate-limit bucket.
- **Token signing key:** run `sudo bash deploy/server/provision.sh --rotate-signing-key`. It rotates the files and
  recreates the API container of the current release (`docker compose ... up -d --force-recreate --no-deps api`, the
  invocation of `pt-deploy-root`), so the API reads the new keys at once; before the first deployment there is nothing
  to
  recreate. If the recreate fails the script says so after the rotation: deploy the current tag or restart the API. The
  old current key becomes the previous one and is still accepted,
  so nobody is signed out; new tokens carry the new key id. The key before the previous one is dropped, so wait 15
  minutes (the life of an access token) before rotating again. A refresh token does not depend on the key. If the
  current key leaks, rotate twice, 15 minutes apart, to retire it.
- **Subject hash key:** never. A new key gives every user a new account hash, orphans the accounts and the erasure log
  and makes an erased user appear new. Restore the file from the paper copy if it is lost; without a copy the
  accounts of the old key cannot be matched again.
- **Image read token:** replace `secrets/ghcr_token` (root, 0400); the next deployment uses it.
- **Deploy key:** create a new pair, run `provision.sh --deploy-key` with the new public key, and replace
  `DEPLOY_SSH_KEY` in the `production` environment.
