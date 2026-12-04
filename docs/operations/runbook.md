# Back-end runbook

How the Parking Tracker back end is set up, deployed, rolled back, backed up and checked on the shared OVH server
([ADR-0028](../adr/0028-host-on-the-shared-ovh-server-with-ovh-backups-only.md)), with the deployment path of
[ADR-0023](../adr/0023-deploy-from-github-actions-through-an-ssh-forced-command.md). Commands marked "on your PC" run
in Git Bash or a Linux shell with the GitHub CLI signed in; commands marked "on the server" run over SSH as the
server's administrator account (`ubuntu`).

## What runs where

| Piece | Where | Notes |
| --- | --- | --- |
| API, jobs host, migrator, PostgreSQL with PostGIS | Docker Compose project `parking-tracker` in `/opt/apps/parking-tracker` | Memory limits 224, 288, 128 (deployments only) and 256 MB; the jobs host has no HTTP port and joins the `data` and `egress` networks (`egress` is the network `parking-tracker-egress` on the bridge `pt-egress`; the egress firewall lets it reach HTTPS on public addresses only, see "Egress firewall") |
| Public names | `api.parking.pivotsoftwares.com`, `admin.parking.pivotsoftwares.com`, `parking.pivotsoftwares.com` | The shared Caddy; admin answers 503 until stage S8, the apex serves the privacy notice |
| Images | `ghcr.io/annabigihed/parking-tracker-api`, `-jobs` and `-migrator`, private | Built and pushed by `.github/workflows/backend.yml` |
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
stops the script, because a new value would orphan the accounts or sign everyone out; restore it from its copy), owner uid 1654, mode 0400, and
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

It creates two more secrets for the encrypted account profiles (ADR-0032), owner uid 1654, mode 0400:
`secrets/app/profile_key_current` (32 random bytes in base64, `Profiles__Keys__Current`) and `secrets/app/profile_key_previous`
(empty, `Profiles__Keys__Previous`; there is no rotation of the profile key yet). In Production the API refuses to start without
the current key. **Copy `profile_key_current` on paper now and keep it offline:** losing it makes every stored profile unreadable.
The same rule holds as for the other secrets: run `provision.sh` from the branch on the server before the pull request is merged.

It creates the secrets of the jobs host (S6 pull request 6), each once: the passwords `secrets/postgres/pt_jobs_password`
and `pt_shadow_password` (owner uid 999), the connection strings `secrets/app/jobs_connection` (role `pt_jobs`, pool 4,
read by the jobs host as `ConnectionStrings__ParkingData`) and `secrets/app/shadow_connection` (role `pt_shadow`, which
cannot sign in until pull request 9), and the empty dead-man files `secrets/app/deadman_refresh_region_url`,
`deadman_refresh_roadworks_url` and (S6 pull request 8b) `deadman_refresh_bruxelles_url` (owner uid 1654, mode 0400),
mounted on the jobs host as `DeadMan__Region`, `DeadMan__Roadworks` and `DeadMan__Bruxelles`: write the URL of each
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
1. starts the new API and jobs host (`--remove-orphans`), polls `/health/ready` through the shared Caddy for 90 seconds,
   checking that the running container is the pulled image, then waits up to 90 seconds until the jobs container runs
   the pulled image and its Hangfire server, named after the release, has sent a heartbeat;
1. moves the `current` and `previous` links and appends to `releases.log`; when a service does not start or a gate
   fails, starts the running release's services again and exits with code 3.

Deploying the release that already runs is refused, except as a drill. Exit codes: 0 deployed, 1 failed, 2 refused,
3 rolled back after the health gate or the jobs gate.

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
job, and an `egress:` line that says whether the firewall is in place. `rollback` starts the previous release's services
and swaps the `current` and `previous` links; run it again to go forward.

## Jobs host

The jobs host has no HTTP endpoint and no Compose health check; the proof that it works is in the database. On the
server, as root:

```bash
cd /opt/apps/parking-tracker/releases/current
docker compose exec -T postgres psql -U postgres -d parkingdata -c   "SELECT id, lastheartbeat FROM hangfire.server ORDER BY lastheartbeat DESC"
docker compose exec -T postgres psql -U postgres -d parkingdata -c   "SELECT field, value FROM hangfire.hash WHERE key = 'recurring-job:heartbeat'"
```

A server named `jobs-<release>:...` with a heartbeat under a minute old is alive; the `heartbeat` job runs every five
minutes. When there is none, read `docker compose logs jobs`: a refused start-up (a missing connection string, a role that
cannot sign in, the `hangfire` schema missing) ends the host, and Docker restarts it. At start-up the host marks runs
left `Running` as `Abandoned`, seeds the pilot areas `region` and `bruxelles` with their schedules when they are missing
(it never overwrites an area or schedule the admin changed) and registers the recurring jobs: `heartbeat`,
`cleanup:snapshots` (daily 05:10), `refresh:region` (daily 02:30), `refresh:bruxelles` (daily 02:45),
`check:city-documents` (every 6 hours at :20) and `refresh:roadworks` (hourly at :10), each in Brussels time and with
the schedule of its area; it removes every other recurring job. The refresh jobs need the egress firewall of pull
request 7a to be merged and provisioned first: the jobs host reads the upstream services over the outbound network that
change sets up.

### Reading a refresh run

Every run writes one log line when it ends, with the area, the job, the attempt, the status, the failure codes, the
duration, the rows per source and `memory.peak`. `memory.peak` is the peak of the container's memory
(`/sys/fs/cgroup/memory.peak`) in MiB, or `n/a` outside a container; compare it with the 288 MB limit. The run history is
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
run-now before the admin app, stage S8), after the region run of 02:30. Until then the zones, spaces and address points
answer `503` stale and the mailles `503` until the region run has published them. After the first run, check the three
sources of `bruxelles` in the `published_datasets` query above and read `memory.peak` of the run line (`docker compose
logs jobs | grep "bruxelles"`): it must stay clearly below the 288 MB limit of the jobs container; if it does not, lower
`RefreshJobs:Upstream:PageSize` before the other municipalities follow.

A transient failure (`*.Timeout`, `*.Unavailable`, `Refresh.AreaBusy`) is retried by Hangfire: the region and
municipality jobs 3 times after 5, 15 and 60 minutes, the roadworks job once after 5 minutes. A guard rejection, a bad
answer, `Refresh.PageLimit` and `Refresh.ResponseTooLarge` are not retried; the previous data stays served until the
next run.

### The City documents check

`check:city-documents` (every 6 hours at :20, Brussels time) downloads the ten official PDF documents of the City of
Brussels listed in `city-sectors.json` and publishes their fingerprints (address, `ETag`, size, `Last-Modified` and
SHA-256) as the `CityDocuments` source of `bruxelles`; `GET /official-documents` reads them. The data is stale after 7
hours. A run that finds the same documents verifies the dataset and stores nothing; a changed document publishes a new
dataset and raises the official-list event. The first run after the release is the next one on the schedule. Check it
with the `published_datasets` query above (`CityDocuments`, 10 rows) and with:

```bash
docker compose exec -T postgres psql -U postgres -d parkingdata -c "SELECT \"Url\", \"Length\", \"Sha256\" FROM official_documents ORDER BY \"Url\""
```

To read a failure, look at the run line (`docker compose logs jobs | grep "CityDocuments"`) and the `LastFailureCode`
of the source: `City.Unavailable` or `City.Timeout` is retried twice (after 5 and 15 minutes); `City.Refused` (the
address answers 404 or 403, so the City moved or removed a document) and `City.BadResponse` (the address answers a page
that is not a PDF) are not retried. Both leave the previous dataset published until it goes stale, so open the address
in a browser and, if the document really moved, update `city-sectors.json` with `tools/build_city_sectors.py`. This
check has no dead-man ping and no alert yet; they come with pull request 10.

### Dead-man checks of the refresh

The three files `deadman_refresh_region_url`, `deadman_refresh_roadworks_url` and `deadman_refresh_bruxelles_url` in the
secrets folder hold one https address each (mode 0400, owner uid 1654). The jobs host reads them at start-up and pings
the address after every run that succeeded, never after a failed run; a missing or empty file means no ping. The address
is never logged: the HTTP client of the ping has its logging removed. Restart the jobs host after changing a file. The
files are mounted into the container by the egress firewall change (pull request 7a).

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
| Any other port or protocol, and all IPv6 | Dropped (logged, 5 a minute, prefix `pt-egress-drop: `) |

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
  `Refresh refused: refresh.reused`; other reasons are `refresh.unknown`, `refresh.revoked`, `refresh.expired`,
  `refresh.malformed` and `save.failed` (a second request won the race for the same token). The answer is always the
  same `401`.

## Memory

The budget is about 1 GB on a 4 GB server shared with other applications (ADR-0028). Check it on the server:

```bash
docker stats --no-stream --format 'table {{.Name}}\t{{.MemUsage}}' | grep parking-tracker
free -h
```

The jobs host has 288 MB (workstation GC, `DOTNET_GCConserveMemory=7`); the sum of the limits is 928 MB. The smoke job
of each `backend.yml` run writes the same figures to its summary; stage S6 compares them with a full refresh, and
measures the jobs host after its first deployment. A container that reaches its limit is restarted by Docker; raising a limit is an owner decision, not a fix.

## Rotate a secret

- **Database passwords:** replace the file under `secrets/postgres/` (keep the owner and mode 0400), run
  `provision.sh` again to rewrite the connection strings, then deploy: `sql/roles.sql` sets the new password. This holds
  for `pt_jobs_password` too: the jobs host reads its connection string at start-up, so the deployment restarts it.
- **Proxy key:** delete `secrets/app/proxy_key`, run `provision.sh` again (it creates a new key and reloads Caddy with
  it), then redeploy the current tag right after, so that the API reads the new key. Until that deployment finishes
  the API holds the old key, forwarded client addresses are ignored and callers share one rate-limit bucket.
- **Token signing key:** run `sudo bash deploy/server/provision.sh --rotate-signing-key`. It rotates the files and
  recreates the API container of the current release (`docker compose ... up -d --force-recreate --no-deps api`, the
  invocation of `pt-deploy-root`), so the API reads the new keys at once; before the first deployment there is nothing to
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
