# Architecture Decision Records

| # | Title | Status |
| --- | --- | --- |
| 1 | [Migrate the Android app to .NET 10 MAUI Blazor Hybrid on Pivot.Framework](0001-migrate-to-dotnet-maui-blazor-hybrid.md) | Superseded by [ADR-0009](0009-add-a-parking-data-service-and-keep-the-decision-on-the-phone.md) |
| 2 | [Use an own Android foreground service for location, parking alerts and timer notifications](0002-use-own-android-foreground-service-for-location-and-notifications.md) | Accepted |
| 3 | [Read parking-card photos with ML Kit text recognition on the device](0003-read-card-photos-with-ml-kit-on-device.md) | Accepted |
| 4 | [Migrate saved data from the Capacitor WebView storage once; keep the card in SecureStorage](0004-migrate-saved-data-from-the-capacitor-webview-once.md) | Superseded by ADR-0008 |
| 5 | [Waive StyleCop SA1514 where it conflicts with the region convention](0005-waive-stylecop-sa1514-for-the-region-convention.md) | Accepted |
| 6 | [Map the Pivot.Framework canonical layout onto an on-device mobile client](0006-mobile-client-layout.md) | Superseded by [ADR-0021](0021-map-the-canonical-layout-to-two-bounded-contexts.md) |
| 7 | [Exclude namespaces from CA1716 so the mandatory Features/Shared folder builds](0007-narrow-ca1716-to-exclude-namespaces.md) | Accepted |
| 8 | [Read the Capacitor data from the LevelDB files first, with a hidden web view as the fallback](0008-read-capacitor-data-from-leveldb-with-a-web-view-fallback.md) | Superseded by [ADR-0018](0018-keep-the-drivers-data-in-an-encrypted-on-device-sqlite-database.md) |
| 9 | [Add a parking data service on a VPS and keep the spot decision on the phone](0009-add-a-parking-data-service-and-keep-the-decision-on-the-phone.md) | Accepted |
| 10 | [Use PostgreSQL with PostGIS through Pivot's PostgreSQL persistence package](0010-use-postgresql-with-postgis-through-pivot-persistence.md) | Accepted |
| 11 | [Store upstream data as versioned snapshots per area with a publication guard and fail-closed freshness](0011-store-upstream-data-as-versioned-snapshots-with-fail-closed-freshness.md) | Accepted |
| 12 | [Drain the outbox in process in the Jobs host only, without a message broker](0012-drain-the-outbox-in-the-jobs-host-without-a-message-broker.md) | Accepted |
| 13 | [Run refresh jobs with Hangfire on PostgreSQL storage, outside Pivot's scheduling package](0013-run-refresh-jobs-with-hangfire-on-postgresql-outside-pivot-scheduling.md) | Accepted; the registration outside Pivot's scheduling package is superseded by [ADR-0049](0049-use-pivots-packages-for-hangfire-hosting-and-the-phones-google-sign-in.md) |
| 14 | [Sign in with Google directly and issue the API's own tokens, without Keycloak](0014-sign-in-with-google-directly-and-issue-api-tokens-without-keycloak.md) | Accepted; the phone's own use of Credential Manager is superseded by [ADR-0049](0049-use-pivots-packages-for-hangfire-hosting-and-the-phones-google-sign-in.md), our own validator of the Google ID token by [ADR-0051](0051-use-pivots-google-exchange-for-the-id-token-and-the-challenge.md), and the rule that every reused refresh token ends the session by [ADR-0059](0059-accept-the-last-refresh-token-again-after-a-lost-answer.md) |
| 15 | [Require sign-in in the mobile app and keep the driver's data on the phone](0015-require-sign-in-and-keep-the-drivers-data-on-the-phone.md) | Accepted |
| 16 | [Expose a REST API versioned by URL segment, documented with Swashbuckle, with Scalar in Development only](0016-expose-a-rest-api-versioned-by-url-segment-with-scalar-in-development.md) | Accepted |
| 17 | [Build a public admin web app on Blazor Server and Radzen, protected by Google sign-in and an allow-list](0017-build-a-public-admin-web-app-with-google-sign-in-and-an-allow-list.md) | Accepted |
| 18 | [Keep the driver's data in an encrypted on-device SQLite database through Pivot's SQLite package](0018-keep-the-drivers-data-in-an-encrypted-on-device-sqlite-database.md) | Superseded by [ADR-0026](0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md) |
| 19 | [Model aggregates per bounded context and keep the decision engine as value objects and pure services](0019-model-aggregates-per-bounded-context-and-keep-the-decision-engine-pure.md) | Accepted |
| 20 | [Use Radzen.Blazor for the phone screens and keep Leaflet for the map](0020-use-radzen-for-the-phone-screens-and-keep-leaflet-for-the-map.md) | Accepted |
| 21 | [Map the canonical layout to two bounded contexts with one Domain and two Application projects](0021-map-the-canonical-layout-to-two-bounded-contexts.md) | Accepted |
| 22 | [Host on one OVH VPS with Docker Compose, Caddy and PostgreSQL, with off-site backups to Backblaze B2](0022-host-on-one-ovh-vps-with-docker-compose-and-off-site-backups.md) | Superseded by ADR-0028 |
| 23 | [Deploy from GitHub Actions with private GHCR images and an SSH forced command, with migration bundles](0023-deploy-from-github-actions-through-an-ssh-forced-command.md) | Accepted |
| 24 | [Fall back to the upstream services when the API cannot answer, switchable remotely](0024-fall-back-to-upstream-services-when-the-api-cannot-answer.md) | Superseded by [ADR-0043](0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md) |
| 25 | [Test the API path with API-mode parity and Testcontainers PostgreSQL, without in-memory providers](0025-test-the-api-path-with-api-mode-parity-and-testcontainers.md) | Accepted |
| 26 | [Store the driver's data with sqlite-net-pcl on the phone](0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md) | Superseded by [ADR-0043](0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md) |
| 27 | [Run the app on a developer PC, not in CI](0027-run-the-app-on-a-developer-pc-not-in-ci.md) | Accepted |
| 28 | [Host on the shared OVH server, behind its Caddy, with OVH backups only](0028-host-on-the-shared-ovh-server-with-ovh-backups-only.md) | Accepted |
| 29 | [Trust forwarded headers only with a proxy key from the shared Caddy](0029-trust-forwarded-headers-only-with-a-proxy-key-from-the-shared-caddy.md) | Accepted |
| 30 | [Keep one map page with a side menu, map-mode pickers and dialogs through DialogService](0030-keep-one-map-page-with-a-side-menu-and-dialogs-through-dialogservice.md) | Accepted |
| 31 | [Keep one vehicle profile on the phone](0031-keep-one-vehicle-profile-on-the-phone.md) | Superseded by [ADR-0042](0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) |
| 32 | [Keep the driver's profile with the account, encrypted on the server](0032-keep-the-drivers-profile-with-the-account-encrypted-on-the-server.md) | Superseded by [ADR-0043](0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md) |
| 33 | [Detect parking from activity transitions and a confirmed drive, with GPS only while driving](0033-detect-parking-from-activity-transitions-and-a-confirmed-drive-with-gps-only-while-driving.md) | Accepted |
| 34 | [Share the upstream parsers in a domain-only infrastructure project](0034-share-the-upstream-parsers-in-a-domain-only-infrastructure-project.md) | Accepted |
| 35 | [Let the jobs host install and upgrade the Hangfire schema at start-up, as the owner of that schema](0035-let-the-jobs-host-install-the-hangfire-schema-at-start-up.md) | Accepted |
| 36 | [Restrict the egress network with host firewall rules that match only its own bridge](0036-restrict-the-egress-network-with-host-firewall-rules-on-its-own-bridge.md) | Accepted |
| 37 | [Read the published data in process for the shadow comparison, and gate the S6 admin by an allow-list role](0037-read-the-published-data-in-process-for-the-shadow-comparison-and-gate-admin-by-allow-list.md) | Accepted; the shared-audience part is superseded by [ADR-0038](0038-start-admin-sessions-only-from-the-admin-client.md) |
| 38 | [Start admin sessions only from the admin client](0038-start-admin-sessions-only-from-the-admin-client.md) | Accepted |
| 39 | [Give the owner data source mode to the admin allow-list](0039-give-the-owner-data-source-mode-to-the-admin-allow-list.md) | Deprecated |
| 40 | [Answer-first screens with a bottom tab bar over one kept map](0040-answer-first-screens-with-a-tab-bar-over-one-kept-map.md) | Accepted |
| 41 | [Suggest addresses while typing with Photon](0041-suggest-addresses-while-typing-with-photon.md) | Accepted |
| 42 | [Keep the vehicle with the account and pick it from a server catalogue of EEA and Open EV Data](0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) | Accepted |
| 43 | [Keep the driver's data and the reference data on the server, and run the phone without a database](0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md) | Accepted |
| 44 | [Offer French, English and Dutch from resources, with the language kept with the account](0044-offer-french-english-and-dutch-from-resources-with-the-language-kept-with-the-account.md) | Accepted |
| 45 | [Share spot availability as thresholded counts per street segment, opt-in and without identities](0045-share-spot-availability-as-thresholded-counts-per-street-segment.md) | Accepted |
| 46 | [Tell the user's car from other vehicles by the trip origin, and keep detection diagnostics in memory](0046-tell-the-users-car-from-other-vehicles-by-the-trip-origin-and-keep-detection-diagnostics-in-memory.md) | Accepted |
| 47 | [Trust the last check of the City documents for 14 days](0047-trust-the-last-check-of-the-city-documents-for-14-days.md) | Superseded by ADR-0052 |
| 48 | [Pick the car model from the RDW register](0048-pick-the-car-model-from-the-rdw-register.md) | Accepted |
| 49 | [Use Pivot's packages for Hangfire hosting and the phone's Google sign-in](0049-use-pivots-packages-for-hangfire-hosting-and-the-phones-google-sign-in.md) | Accepted |
| 50 | [Use Pivot's hosting extensions, and its Google sign-in for the admin app](0050-use-pivots-hosting-extensions-and-google-sign-in-for-the-admin-app.md) | Accepted; decision 5 (our own check of the Google token and the nonces) is superseded by [ADR-0051](0051-use-pivots-google-exchange-for-the-id-token-and-the-challenge.md) |
| 51 | [Use Pivot's Google exchange for the ID token and the challenge](0051-use-pivots-google-exchange-for-the-id-token-and-the-challenge.md) | Accepted |
| 52 | [Read the City documents once a month](0052-read-the-city-documents-once-a-month.md) | Accepted |
| 53 | [Let the admin's phone deliver the City documents](0053-let-the-admins-phone-deliver-the-city-documents.md) | Accepted |
| 54 | [Show the exact space of a consenting driver's car to signed-in users](0054-show-the-exact-space-of-a-consenting-drivers-car-to-signed-in-users.md) | Accepted |
| 55 | [Guess a car park from a signal lost while driving near one](0055-guess-a-car-park-from-a-signal-lost-while-driving-near-one.md) | Accepted |
| 56 | [Plan the alerts before the paid hours on the phone](0056-plan-the-alerts-before-the-paid-hours-on-the-phone.md) | Accepted |
| 57 | [Show the parked car in a home screen widget](0057-show-the-parked-car-in-a-home-screen-widget.md) | Accepted |
| 58 | [Share one parked car between two accounts through a link](0058-share-one-parked-car-between-two-accounts-through-a-link.md) | Accepted |
| 59 | [Accept the last refresh token again after a lost answer](0059-accept-the-last-refresh-token-again-after-a-lost-answer.md) | Accepted |
