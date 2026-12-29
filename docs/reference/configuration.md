# Configuration reference

The configuration sections of the server hosts (`ParkingTracker.ApiService`, `ParkingTracker.RefreshJobs` and
`ParkingTracker.ShadowCompare`), with their defaults and which keys are
secrets. Non-secret defaults live in `appsettings.json` and `appsettings.Production.json`; secrets are mounted as one
file per key under `/run/secrets`, named like the key with `__` for `:` (see
[the architecture, 6.6](../architecture-v2.md)). The OpenAPI document is the reference of the endpoints, not this page.

## Sections

| Key | Default | Secret | Meaning |
| --- | --- | --- | --- |
| `ConnectionStrings:ParkingData` | none | yes | The PostgreSQL connection string of the API role; the host refuses to start without it |
| `ReverseProxy:Key` | none | yes | The key the shared Caddy adds to every request; Production refuses to start without it (ADR-0029). The API and the admin app also refuse to start while `ASPNETCORE_FORWARDEDHEADERS_ENABLED` is `true`, because it would apply forwarded headers before the key is checked (ADR-0050) |
| `Authentication:Google:MetadataAddress` | Google's OpenID Connect metadata address | no | Where the signing keys of Google are read; outside Development it must be Google's |
| `Authentication:Google:Audiences` | none in `appsettings.json`; the production and the development Web clients in `appsettings.Production.json` | no | The Google client identifiers an ID token may be meant for; outside Development at least one is required |
| `Authentication:Google:AdminAudiences` | empty in `appsettings.json`; `appsettings.Production.json` lists the admin Web client | no | The Google client identifiers of the admin web app. A token issued to one is accepted like one for `Audiences`, and only such a token can start an admin session (the `role` claim `admin`, with the allow-list). An identifier may not be in both lists; the start-up check refuses it outside Development. Empty means nobody can start an admin session (ADR-0038) |
| `Tokens:Issuer` | `https://localhost`; `https://api.parking.pivotsoftwares.com` in Production | no | The issuer of the API access tokens; outside Development an https address |
| `Tokens:SigningKeys:Current` | none | yes | The P-256 private key (PEM) that signs the access tokens; outside Development it is required |
| `Tokens:SigningKeys:Previous` | empty | yes | The key of the rotation before, accepted for validation only; empty when there is none |
| `Accounts:SubjectHashKey` | none | yes | Base64 of 32 random bytes, the key of the subject hash; outside Development it is required; never rotated |
| `Profiles:Keys:Current` | none | yes | Base64 of 32 random bytes, the AES-256-GCM key that encrypts the stored account documents: card, places, vehicle and parking session (ADR-0032, ADR-0043); outside Development it is required; losing it makes every stored document unreadable, so the owner keeps a copy |
| `Profiles:Keys:Previous` | empty | yes | The profile key of the rotation before, used to decrypt only; empty when there is none. The provisioning script creates it empty and has no rotation of the profile key yet |
| `Admin:Subjects` | empty | yes | The Google `sub` of each admin, one per line (the server's `admin_subjects` file); hashed with the subject hash key when the API starts, so a change needs a restart of the API. Empty means nobody is an admin; the admin endpoints answer `403` (ADR-0037) |
| `ClientConfig:DataSourceMode` | none | no | Removed (ADR-0043, follow-up A). The server reads it and ignores any value: `GET /api/v1/client-config` always answers `Api`, and a value other than `Api` logs a warning at start-up and does not stop it. Delete the setting (runbook, "Client configuration: removed data source mode settings") |
| `ClientConfig:OwnerDataSourceMode` | none | no | Removed (ADR-0043, follow-up A). The server reads it and ignores any value: `GET /api/v1/client-config` always answers `Api`, and a value other than `Api` logs a warning at start-up and does not stop it. Delete the setting (runbook, "Client configuration: removed data source mode settings") |
| `Availability:Enabled` | `false`; `true` in `appsettings.Production.json` | no | The kill switch of spot availability (ADR-0045): off, the events route answers `503`, the read route answers empty lists, nothing is published and `GET /client-config` says `availability: false` |
| `OccupiedSpaces:Enabled` | `false`; `true` in `appsettings.Production.json` | no | The kill switch of the occupied parking spaces (ADR-0054): off, saving a parked car takes no space, `GET /occupied-spaces` answers an empty list and `GET /client-config` says `occupiedSpaces: false` |
| `CarSharing:Enabled` | `false`; `false` in `appsettings.Production.json` until the minimum app version `1.0.330` applies | no | The switch of the shared car (ADR-0058): off, every account works on its own car, `POST /me/car-share/code` and `/join` answer `404 CarShare.SwitchedOff`, `DELETE /me/car-share` still works and `GET /client-config` leaves `carSharing` out. On, the server also loads the decision engine for `GET /me/parking-session/answer`; off, it is not loaded and that route answers `404 CarShare.NotMember`. Existing shares are kept while the setting is off: each account then works on its own car, and the app hides the share: at once for the second person, after a restart of the app for the owner. After you switch it on again, an own car that the second person saved meanwhile stays hidden until the share ends, and an occupied space shown meanwhile stays until the next save or its expiry |
| `ClientConfig:MinimumAppVersion` | `0.0.0`; `1.0.330` in `appsettings.Production.json` | no | The oldest app version that may run, as `major.minor.build`, served to the phone. Raise it only after the release is published; a value above `LatestAppVersion` stops the start. It is also the oldest app version whose spot availability events are counted (ADR-0045), for the day in force, dated change included; an older or unreadable `X-App-Version` is accepted with `202` and not counted |
| `ClientConfig:PreviousMinimumAppVersion` | `0.0.0`; `1.0.203` in `appsettings.Production.json` | no | The minimum that `GET /client-config` answers until `MinimumAppVersionEffectiveOn`, as `major.minor.build`; not used for the answer when there is no date (it is still validated). A value above `MinimumAppVersion` stops the start (ADR-0043 step 7) |
| `ClientConfig:MinimumAppVersionEffectiveOn` | none; `2026-12-31` in `appsettings.Production.json` | no | The first UTC day (`yyyy-mm-dd`) on which `MinimumAppVersion` applies. Without it the minimum applies at once. A date with a minimum that is not above `PreviousMinimumAppVersion` stops the start (runbook, "Client configuration: removed data source mode settings") |
| `ClientConfig:LatestAppVersion` | `0.0.0`; the current release in `appsettings.Production.json` | no | The newest published app version, as `major.minor.build`. It only guards the minimum: set it to the release when it is published |

## Jobs host (`ParkingTracker.RefreshJobs`)

The jobs host (ADR-0049, ADR-0035) reads `appsettings.json` and the secret files like the API. It has no HTTP endpoint.

| Key | Default | Secret | Meaning |
| --- | --- | --- | --- |
| `ConnectionStrings:ParkingData` | none | yes | The PostgreSQL connection string of the role `pt_jobs` (the server's `jobs_connection`, pool 4); the host refuses to start without it |
| `RefreshJobs:ServerName` | `jobs-local`; `jobs-<release>` in Compose | no | The name of the Hangfire server; the deploy gate looks for a heartbeat of the server named after the release |
| `RefreshJobs:WorkerCount` | `2` | no | The number of jobs that run at the same time (1 to 4) |
| `RefreshJobs:HeartbeatCron` | `*/5 * * * *` | no | The schedule of the `heartbeat` job, read in Europe/Brussels time |
| `RefreshJobs:CleanupCron` | `10 5 * * *` | no | The schedule of the `cleanup:snapshots` job, read in Europe/Brussels time |
| `RefreshJobs:AvailabilitySegmentsCron` | `40 4 * * *` | no | The schedule of the `availability:segments` job, read in Europe/Brussels time; it is the daily safety net after the last municipality refresh (04:15); a publication of the zones of an area and a start-up with no stored segment queue a rebuild too |
| `RefreshJobs:AvailabilityCleanupCron` | `25 * * * *` | no | The schedule of the `cleanup:availability` job, read in Europe/Brussels time; it deletes spot availability counters older than 24 hours and daily totals older than 30 days |
| `RefreshJobs:OccupiedSpacesCleanupCron` | `5 * * * *` | no | The schedule of the `cleanup:occupied-spaces` job, read in Europe/Brussels time; it deletes the occupied parking spaces whose end has passed (ADR-0054) |
| `RefreshJobs:StuckRunAfter` | `02:00:00` | no | How long a refresh run may stay running before the next start of its job abandons it as stuck (10 minutes to 24 hours) |
| `RefreshJobs:HangfirePoolSize` | `5` | no | The maximum size of the pool Hangfire keeps on the database, next to the 4 of the domain data |
| `RefreshJobs:Outbox:PollingInterval` | `00:00:05` | no | The time between two polls of the outbox |
| `RefreshJobs:Outbox:BatchSize` | `20` | no | The number of outbox messages claimed per poll |
| `RefreshJobs:Upstream:PageSize` | `1000` | no | The features asked for per page of a WFS layer (1 to 5000); only an empty page ends the layer, and the next page starts after the features received |
| `RefreshJobs:Upstream:MaxPages` | `50` | no | The most pages read from one layer; more fails the source with `Refresh.PageLimit` (1 to 200) |
| `RefreshJobs:Upstream:MaxResponseBytes` | `16777216` | no | The largest answer read, in bytes; more fails the source with `Refresh.ResponseTooLarge` (1 MiB to 64 MiB) |
| `RefreshJobs:Upstream:MaxConcurrentRequestsPerHost` | `2` | no | The requests in flight to one upstream host across the process (1 to 4) |
| `RefreshJobs:Upstream:TileSpanDegrees` | `0.30` | no | The largest side of a tile in degrees (at least 0.26); at 0.30 the region is one tile |
| `RefreshJobs:Rdw:AppToken` | empty | yes | The application token of `opendata.rdw.nl` for the car models job (ADR-0048), sent in the header `X-App-Token`; empty sends no header; at most 200 characters, no control character; never logged |
| `RefreshJobs:Rdw:Timeout` | `00:02:00` | no | The limit of time of the one request of the car models job (10 seconds to 10 minutes); the register counts the whole fleet and answers in about 25 seconds |
| `RefreshJobs:Rdw:QueueFirstRun` | `true` | no | Whether the start-up work queues one run of the car models job when the region has no published models; the tests of the host switch it off |
| `DeadMan:Region` | none | yes | The https address pinged after each succeeded `refresh:region` run; when empty, the host reads the file `deadman_refresh_region_url` |
| `DeadMan:Roadworks` | none | yes | The https address pinged after each succeeded `refresh:roadworks` run; when empty, the host reads the file `deadman_refresh_roadworks_url` |
| `DeadMan:Bruxelles` | none | yes | The https address pinged after each succeeded `refresh:bruxelles` run; when empty, the host reads the file `deadman_refresh_bruxelles_url` |
| `DeadMan:Municipalities` | none | yes | The https address pinged once every municipality with an enabled daily schedule has a succeeded daily run for the day (S7), by the run that completes the set; when empty, the host reads the file `deadman_refresh_municipalities_url` |
| `DeadMan:CityDocuments` | none | yes | The https address pinged after each succeeded `check:city-documents` run; when empty, the host reads the file `deadman_check_city_documents_url` |
| `DeadMan:VehicleModels` | none | yes | The https address pinged after each succeeded `refresh:vehicle-models` run (ADR-0048); set only through the environment (`DeadMan__VehicleModels`), the host reads no file for it; empty or not https means no ping |

The files `deadman_refresh_region_url`, `deadman_refresh_roadworks_url`, `deadman_refresh_bruxelles_url` and
`deadman_refresh_municipalities_url` of the server's secrets folder are mounted on the jobs host as `DeadMan:Region`,
`DeadMan:Roadworks`, `DeadMan:Bruxelles` and `DeadMan:Municipalities` (S6 pull requests 7a and 8b, S7).
When those keys are empty the host also reads
`/run/secrets/deadman_refresh_region_url`, `/run/secrets/deadman_refresh_roadworks_url`,
`/run/secrets/deadman_refresh_bruxelles_url` and `/run/secrets/deadman_refresh_municipalities_url` (and
`deadman_check_city_documents_url` for `DeadMan:CityDocuments`). A missing or empty
value, or an address that is not https, means no ping; the address is never written to a log. The older file
`deadman_refresh_url` is not read.

The refresh schedules stored in `coverage_areas` (changed through `PUT /api/v1/admin/areas/{code}/schedules/{job}`) must
have five numeric cron fields and no run closer than 5 minutes (the minute field is checked, wrap to the next hour
included); the rule is `CronScheduleRule` and the runbook, "Change a schedule", lists it. `RefreshJobs:HeartbeatCron`,
`RefreshJobs:CleanupCron`, `RefreshJobs:AvailabilitySegmentsCron`, `RefreshJobs:AvailabilityCleanupCron` and
`RefreshJobs:OccupiedSpacesCleanupCron` are not
checked by it; the options validator of the jobs host checks each of them at start-up and refuses a value that is not
a cron expression.

## Shadow host (`ParkingTracker.ShadowCompare`)

The shadow host (ADR-0037) reads `appsettings.json` and the secret files like the jobs host. It has no HTTP endpoint and
runs the comparison of the phone's engine on the live upstream and on the published data.

| Key | Default | Secret | Meaning |
| --- | --- | --- | --- |
| `ConnectionStrings:ParkingData` | none | yes | The PostgreSQL connection string of the role `pt_shadow` (the server's `shadow_connection`, pool 2, `CONNECTION LIMIT 2`); the host refuses to start without it |
| `DeadMan:Shadow` | none | yes | The https address pinged after each run that stored its rows; read from the file `deadman_shadow_url` (mounted as `DeadMan__Shadow`); empty or not https means no ping |
| `Shadow:PointsPerRun` | `10` | no | How many of the points of `shadow-points.json` a run asks about; the points take turns by the hour |
| `Shadow:RoadworkSites` | `3` | no | The most current roadworks sites a run adds to its points |
| `Shadow:MinuteOfHour` | `35` | no | The minute of the hour a run starts at |
| `Shadow:FirstHour` | `7` | no | The first hour, in the zone below, with a run |
| `Shadow:LastHour` | `22` | no | The last hour, in the zone below, with a run |
| `Shadow:TimeZone` | `Europe/Brussels` | no | The zone of the hours |
| `Shadow:RunOnStart` | `false` | no | Runs once at start, before the schedule; for a check by hand, never in production |

## Admin host (`ParkingTracker.AdminWeb`)

The admin web app (S8, ADR-0017, ADR-0038) reads `appsettings.json` and the secret files like the API. Outside
Development it refuses to start while the Google client or the Hangfire connection is missing, and names the key; in
Development it starts without a Google client, and nobody can sign in. It
calls the API's admin endpoints; the API's own settings are in "Sections" above.

| Key | Default | Secret | Meaning |
| --- | --- | --- | --- |
| `Authentication:Google:ClientId` | none | yes | The identifier of the Google Web client of the admin app (the server's `admin_oidc_client_id`). The same value goes into `Authentication:Google:AdminAudiences` of the API |
| `Authentication:Google:ClientSecret` | none | yes | The secret of that client (the server's `admin_oidc_client_secret`) |
| `Admin:Subjects` | empty | yes | The Google `sub` of each admin, one per line (the server's `admin_subjects` file, the same one the API reads); compared raw, never hashed. A change needs a restart of `api` and `admin`. Empty means nobody gets in |
| `ReverseProxy:Key` | none | yes | The key the shared Caddy adds to every request (ADR-0029); forwarded headers are trusted only with it, and the app sends it to the API |
| `ConnectionStrings:Hangfire` | none | yes | The PostgreSQL connection string of the role `pt_admin_hangfire` (the server's `admin_hangfire_connection`, pool 3, `CONNECTION LIMIT 3`), which can only read the `hangfire` schema; used by the read-only dashboard at `/jobs` and by `/health/ready` |
| `AdminApi:BaseAddress` | `http://parking-api:8080/` in Compose | no | The internal address of the API; Caddy does not route `/api/v1/admin/*` from the internet |
| `DataProtection:KeysPath` | `/keys` in Compose | no | The folder of the Data Protection keys, the volume `parking-tracker-admin-keys`; losing it signs the admins out |

The server's secret files are mounted under `/run/secrets` with the names above (`Authentication__Google__ClientId`
and so on); the admin service never receives the subject hash key, the signing keys, the profile keys or the API's
connection string. The sessions and tokens of the admins are held in memory, so a restart signs them out.

## Development

In Development the signing key, the subject hash key and the profile key may be missing: the API makes one for the life
of the process, so
the tokens and the accounts of a run do not survive a restart. The audiences stay empty until a Web client identifier is
configured, so no Google ID token is accepted. In every other environment the start-up checks above refuse a missing or
unusable value, and name the key in the message without ever printing the value.

## Behaviours worth knowing

- **Unknown paths and wrong methods answer 404.** The fallback policy requires a signed-in user on every endpoint, so an
  anonymous catch-all endpoint keeps a path that does not exist, or a method that an endpoint does not serve, a plain 404
  (not 401 and not 405). This is intended.
- **A rotated Google key.** Google rotates its signing keys. A token signed with a key that is newer than the metadata the
  API holds is refused (reason `Google.TokenRefused.Signature`) until the metadata refresh interval passes; the refusal
  asks for a refresh, and the app asks for a new nonce and signs in again. The nonce of a refused token is kept, because
  the signature is checked before the nonce is consumed.
- **The reason of a refused Google token is in the line before.** The API logs `Sign-in refused: token.refused` as a
  warning. The line just before it, `Google sign-in was refused: Google.TokenRefused.<check>` of the category
  `Pivot.Framework.Authentication.Google.Mobile.GoogleMobileSignIn`, names the check that failed. It has the level
  Information, so keep that level for the category. `Challenge` means an unknown, used or expired nonce.
- **Body size.** `POST /api/v1/sessions` accepts a body of 16 KB at most and `POST /api/v1/sessions/refresh` one of 1 KB,
  and both answer 413 above it, with a problem document (`type` `about:blank`, `title` `Payload Too Large`).
- **Sign-out and erasure do not recall access tokens.** `DELETE /api/v1/sessions/current` revokes the device's refresh
  tokens at once, but an access token already issued stays valid until it expires (15 minutes at most). After
  `DELETE /api/v1/me` an old access token names an account that no longer exists, so `GET /api/v1/me` answers 401;
  a second `DELETE /api/v1/me` with such a token answers 204.

## Fixed values

The audience of the access tokens is `parkingtracker-api`, their life is 15 minutes, a nonce lives 5 minutes, and the
rate limits are 10 session requests (challenge and sign-in) and, separately, 30 refresh requests per minute per client
address, 120 requests per minute per account with a burst of 30, and, apart from that, 30 requests per minute per
account with a burst of 10 on the profile endpoints. They are constants of the code, not settings.

## Mobile sign-in build settings

Stage S5 adds an optional account sheet to the phone's side menu. These MSBuild properties are compiled into the
Android host; they are separate from the API settings above and contain no secrets.

| Property | Default | Meaning |
| --- | --- | --- |
| `GoogleWebClientId` | Production Web client ID for Release builds, development Web client ID for the others; `-p:GoogleWebClientId=...` overrides it | The Google Web client ID for Credential Manager; empty makes sign-in unavailable, and the sign-in screen says so |
| `ApiBaseUrl` | `https://api.parking.pivotsoftwares.com/` | The account API base address, ending with a slash |

The test-hooks APK that the emulator test installs is built with the development Web client ID, like pull request builds.

Override either property with `-p:GoogleWebClientId=...` or `-p:ApiBaseUrl=...` on the Android build command. The API's
`Authentication:Google:Audiences` must accept that Web client ID. Sign-in is mandatory since stage S9: without a
session the app shows only the sign-in screen, and an empty `GoogleWebClientId` leaves the phone unable to sign in.

The sign-in screen offers Google sign-in. The account sheet offers account details, sign-out and account deletion
with confirmation. Access and refresh
tokens are saved in encrypted storage, with the refresh token written first. Requests refresh an expiring access token
or retry once after a 401. A refresh that has started also finishes and saves its tokens when the request that needed
it is cancelled.
A refused refresh clears the session; network and server failures keep it. Sign-out clears the phone's session even
when the API cannot be reached. Account deletion clears it only after the API confirms success; it does not erase
parking cards or other data kept locally on the phone.
