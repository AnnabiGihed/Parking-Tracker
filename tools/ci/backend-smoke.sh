#!/usr/bin/env bash
# Smoke test of the back-end images with deploy/compose.yaml, as backend.yml's smoke job runs it (ADR-0023).
#
# Usage:
#   backend-smoke.sh prepare <secrets dir>   throw-away passwords and connection strings, owned like on the server
#                                            (999 for postgres, 1654 for the .NET images), the token signing keys and the
#                                            subject hash key and the profile keys as provision.sh makes them, and the
#                                            `web` and `parking-tracker-egress` networks
#   backend-smoke.sh start                   PostgreSQL, deploy/sql/roles.sql, the migrator, deploy/sql/grants.sql, then the
#                                            API, the jobs host, the shadow host and the admin web app; needs PT_SECRETS,
#                                            API_IMAGE, JOBS_IMAGE, SHADOW_IMAGE, ADMIN_IMAGE, MIGRATOR_IMAGE and RELEASE in the
#                                            environment
#   backend-smoke.sh check <curl image>      from a container on `web`, as the shared Caddy reaches the API:
#                                            /health/live and /health/ready 200, /scalar and /swagger 404, and
#                                            /health/live 200 with a forged X-Forwarded-For and no proxy key, GET /api/v1/me 401
#                                            without a token, and POST /api/v1/sessions/challenges 200 (the nonce is written
#                                            as the less-privileged database role, so a missing grant fails here); then the
#                                            jobs host: running, a Hangfire server with a heartbeat, the
#                                            25 recurring jobs registered, 23 schedules across 20 seeded areas, no open port, and the
#                                            database roles and their rights as designed; then the admin web app (S8):
#                                            /health/ready 200, the Blazor script 200, an anonymous GET / is a 302 to
#                                            accounts.google.com, an anonymous /jobs is not 200, the security headers are on /, and
#                                            pt_admin_hangfire
#                                            reads the hangfire schema, cannot write it and has no right on the application
#                                            tables (dummy Google client values are written by `prepare`)
# Exit code 0 on success; 1 with an ::error:: line otherwise. Uses sudo for chown, as GitHub's runners allow.
set -euo pipefail

readonly COMPOSE_FILE=deploy/compose.yaml
readonly POSTGRES_UID=999
readonly DOTNET_APP_UID=1654

error() { echo "::error::$*" >&2; exit 1; }

compose() { docker compose -f "$COMPOSE_FILE" "$@"; }

write_secret() {
	local path=$1 owner=$2 value=$3
	printf '%s' "$value" >"$path"
	sudo chown "$owner:$owner" "$path"
	sudo chmod 400 "$path"
}

prepare() {
	local dir=$1 owner_password api_password jobs_password shadow_password admin_hangfire_password
	install -d -m 755 "$dir/postgres" "$dir/app"
	owner_password=$(openssl rand -hex 16)
	api_password=$(openssl rand -hex 16)
	jobs_password=$(openssl rand -hex 16)
	shadow_password=$(openssl rand -hex 16)
	admin_hangfire_password=$(openssl rand -hex 16)
	write_secret "$dir/postgres/postgres_password" "$POSTGRES_UID" "$(openssl rand -hex 16)"
	write_secret "$dir/postgres/pt_owner_password" "$POSTGRES_UID" "$owner_password"
	write_secret "$dir/postgres/pt_api_password" "$POSTGRES_UID" "$api_password"
	write_secret "$dir/postgres/pt_jobs_password" "$POSTGRES_UID" "$jobs_password"
	write_secret "$dir/postgres/pt_shadow_password" "$POSTGRES_UID" "$shadow_password"
	write_secret "$dir/postgres/pt_admin_hangfire_password" "$POSTGRES_UID" "$admin_hangfire_password"
	write_secret "$dir/app/migrator_connection" "$DOTNET_APP_UID" \
		"Host=postgres;Port=5432;Database=parkingdata;Username=pt_owner;Password=$owner_password;Maximum Pool Size=2"
	write_secret "$dir/app/api_connection" "$DOTNET_APP_UID" \
		"Host=postgres;Port=5432;Database=parkingdata;Username=pt_api;Password=$api_password;Maximum Pool Size=10"
	write_secret "$dir/app/jobs_connection" "$DOTNET_APP_UID" 		"Host=postgres;Port=5432;Database=parkingdata;Username=pt_jobs;Password=$jobs_password;Maximum Pool Size=4"
	write_secret "$dir/app/shadow_connection" "$DOTNET_APP_UID" 		"Host=postgres;Port=5432;Database=parkingdata;Username=pt_shadow;Password=$shadow_password;Maximum Pool Size=2"
	write_secret "$dir/app/admin_hangfire_connection" "$DOTNET_APP_UID" \
		"Host=postgres;Port=5432;Database=parkingdata;Username=pt_admin_hangfire;Password=$admin_hangfire_password;Maximum Pool Size=3"
	# Dummy Google Web client values: the admin app refuses to start without them. They are never sent to Google: the first challenge only
	# fetches Google's public discovery document, and the redirect to accounts.google.com is answered by the app itself.
	write_secret "$dir/app/admin_oidc_client_id" "$DOTNET_APP_UID" "smoke-client.apps.googleusercontent.com"
	write_secret "$dir/app/admin_oidc_client_secret" "$DOTNET_APP_UID" "$(openssl rand -hex 16)"
	write_secret "$dir/app/deadman_refresh_region_url" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/deadman_refresh_roadworks_url" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/deadman_refresh_bruxelles_url" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/deadman_refresh_municipalities_url" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/deadman_check_city_documents_url" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/deadman_shadow_url" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/admin_subjects" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/proxy_key" "$DOTNET_APP_UID" "$(openssl rand -hex 32)"
	local signing_key subject_key profile_key
	signing_key=$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256) || error "openssl could not make a signing key"
	subject_key=$(openssl rand -base64 32) || error "openssl could not make a subject hash key"
	profile_key=$(openssl rand -base64 32) || error "openssl could not make a profile key"
	[[ -n $signing_key && -n $subject_key && -n $profile_key ]] || error "a generated secret is empty"
	write_secret "$dir/app/token_signing_key_current.pem" "$DOTNET_APP_UID" "$signing_key"
	write_secret "$dir/app/token_signing_key_previous.pem" "$DOTNET_APP_UID" ""
	write_secret "$dir/app/subject_hash_key" "$DOTNET_APP_UID" "$subject_key"
	write_secret "$dir/app/profile_key_current" "$DOTNET_APP_UID" "$profile_key"
	write_secret "$dir/app/profile_key_previous" "$DOTNET_APP_UID" ""
	docker network inspect web >/dev/null 2>&1 || docker network create web >/dev/null
	docker network inspect parking-tracker-egress >/dev/null 2>&1 || docker network create --driver bridge --ipv6=false \
		--opt com.docker.network.bridge.name=pt-egress parking-tracker-egress >/dev/null
}

# Runs a SQL file as the superuser in the given database: roles.sql creates the roles and the schema from the
# maintenance database, grants.sql needs the application database where the migrator made the tables.
run_sql() {
	local file=$1 database=$2 suffix=$3
	compose exec -T postgres psql -v ON_ERROR_STOP=1 -U postgres -d "$database" -f - <"$file" >/dev/null || error "$file failed$suffix"
}

start() {
	: "${PT_SECRETS:?}" "${API_IMAGE:?}" "${JOBS_IMAGE:?}" "${SHADOW_IMAGE:?}" "${ADMIN_IMAGE:?}" "${MIGRATOR_IMAGE:?}" "${RELEASE:?}"
	compose up -d --wait postgres || error "PostgreSQL did not become healthy"
	run_sql deploy/sql/roles.sql postgres ""
	compose --profile migrate run --rm migrator || error "the migrator failed"
	run_sql deploy/sql/grants.sql parkingdata ""
	# Both steps run again, as on the second deployment, to prove they stay idempotent.
	run_sql deploy/sql/roles.sql postgres " on its second run"
	run_sql deploy/sql/grants.sql parkingdata " on its second run"
	compose up -d --no-deps api jobs shadow admin || error "the API, the jobs host, the shadow host or the admin web app did not start"
}

# Runs one query on the parking database as the superuser and prints the single value.
query() {
	local sql=$1
	compose exec -T postgres psql -U postgres -d parkingdata -tAc "$sql" | tr -d '[:space:]'
}

# Waits until a query prints the expected value.
expect_query() {
	local description=$1 sql=$2 expected=$3 value="" tries=0
	while ((tries < 40)); do
		value=$(query "$sql" 2>/dev/null || true)
		[[ $value == "$expected" ]] && { echo "$description -> $value"; return 0; }
		tries=$((tries + 1))
		sleep 3
	done
	error "$description is '$value', expected '$expected'"
}

check_jobs() {
	local container
	container=$(compose ps -q jobs)
	[[ -n $container && $(docker inspect --format '{{.State.Running}}' "$container") == true ]] || error "the jobs host is not running"
	expect_query "Hangfire servers of the release" 		"SELECT count(*) FROM hangfire.server WHERE id LIKE 'jobs-${RELEASE}:%' AND lastheartbeat > now() - interval '2 minutes'" 1
	expect_query "recurring jobs" "SELECT count(DISTINCT key) FROM hangfire.hash WHERE key IN ('recurring-job:heartbeat', 'recurring-job:cleanup:snapshots', 'recurring-job:check:city-documents') OR key LIKE 'recurring-job:refresh:%'" 25
	expect_query "area schedules" "SELECT count(*) FROM coverage_areas, jsonb_object_keys(\"Schedules\")" 23
	expect_query "seeded areas" "SELECT count(*) FROM coverage_areas" 20
	[[ -z $(docker port "$container") ]] || error "the jobs host publishes a port"
	expect_query "pt_jobs cannot create tables in public" "SELECT has_schema_privilege('pt_jobs', 'public', 'CREATE')" f
	# The API writes the admin changes and their events, and still cannot rewrite or delete history or the published rows.
	expect_query "pt_api can write the outbox" "SELECT has_table_privilege('pt_api', '\"OutboxMessages\"', 'INSERT')" t
	expect_query "pt_api cannot delete published datasets" "SELECT has_table_privilege('pt_api', 'published_datasets', 'DELETE')" f
	expect_query "pt_api cannot change the outbox" "SELECT has_table_privilege('pt_api', '\"OutboxMessages\"', 'UPDATE')" f
}

check_shadow() {
	local container
	container=$(compose ps -q shadow)
	[[ -n $container && $(docker inspect --format '{{.State.Running}}' "$container") == true ]] || error "the shadow host is not running"
	[[ -z $(docker port "$container") ]] || error "the shadow host publishes a port"
	expect_query "pt_shadow cannot write the published rows" "SELECT has_table_privilege('pt_shadow', 'zone_surfaces', 'INSERT')" f
	expect_query "pt_shadow can store its comparisons" "SELECT has_table_privilege('pt_shadow', 'shadow.comparisons', 'INSERT')" t
}

expect_status() {
	local curl_image=$1 path=$2 expected=$3 status="" tries=0 target=${SMOKE_TARGET:-parking-api:8080}
	shift 3
	# The API (and the admin app, with SMOKE_TARGET) answers inside the Docker network without TLS, as the shared Caddy reaches it in production (TLS ends at
	# Caddy, ADR-0028); curl uses that protocol for an address without a scheme.
	while ((tries < 30)); do
		status=$(docker run --rm --network web "$curl_image" -s -o /dev/null -w '%{response_code}' --max-time 5 \
			"$@" "$target$path" || true)
		[[ $status == "$expected" ]] && { echo "$path -> $status"; return 0; }
		tries=$((tries + 1))
		sleep 2
	done
	error "$path answered $status, expected $expected"
}

# Runs psql as pt_admin_hangfire inside the postgres container, over TCP so that the password is checked, and prints its
# standard output and error together.
as_admin_hangfire() {
	# The command runs in the container's shell, so its variables must stay unexpanded here.
	# shellcheck disable=SC2016
	compose exec -T postgres sh -c \
		'PGPASSWORD=$(cat /run/secrets/pt_admin_hangfire_password) psql -h postgres -U pt_admin_hangfire -d parkingdata -tA -c "$1" 2>&1' _ "$1"
}

check_admin() {
	local curl_image=$1 container headers
	container=$(compose ps -q admin)
	[[ -n $container && $(docker inspect --format '{{.State.Running}}' "$container") == true ]] || error "the admin web app is not running"
	[[ -z $(docker port "$container") ]] || error "the admin web app publishes a port"
	export SMOKE_TARGET=parking-admin:8080
	expect_status "$curl_image" /health/live 200
	expect_status "$curl_image" /health/ready 200
	# The Blazor script is a static file served to anyone; without it every page stays blank after the sign-in.
	expect_status "$curl_image" /_framework/blazor.web.js 200
	# Anonymous visitors are sent to Google; nothing of the app is served to them. The headers are on the redirect too.
	expect_status "$curl_image" / 302
	headers=$(docker run --rm --network web "$curl_image" -s -D - -o /dev/null --max-time 5 "$SMOKE_TARGET/") || error "GET / on the admin web app failed"
	grep -iq '^location: https://accounts\.google\.com/' <<<"$headers" || error "an anonymous GET / is not redirected to accounts.google.com: $headers"
	grep -iq '^strict-transport-security:' <<<"$headers" || error "the admin web app sends no Strict-Transport-Security"
	grep -iq "^content-security-policy:.*frame-ancestors 'none'" <<<"$headers" || error "the admin web app sends no CSP with frame-ancestors 'none'"
	grep -iq '^x-content-type-options: *nosniff' <<<"$headers" || error "the admin web app sends no X-Content-Type-Options: nosniff"
	grep -iq '^referrer-policy: *no-referrer' <<<"$headers" || error "the admin web app sends no Referrer-Policy: no-referrer"
	grep -iq '^permissions-policy:' <<<"$headers" || error "the admin web app sends no Permissions-Policy"
	local jobs_status
	jobs_status=$(docker run --rm --network web "$curl_image" -s -o /dev/null -w '%{response_code}' --max-time 5 "$SMOKE_TARGET/jobs" || true)
	[[ $jobs_status != 200 && $jobs_status =~ ^(302|401|403)$ ]] || error "an anonymous /jobs answered $jobs_status, expected 302, 401 or 403"
	echo "/jobs (anonymous) -> $jobs_status"
	local path
	for path in /jobs/stats /jobs/jobs/enqueued; do
		jobs_status=$(docker run --rm --network web "$curl_image" -s -o /dev/null -w '%{response_code}' --max-time 5 "$SMOKE_TARGET$path" || true)
		[[ $jobs_status =~ ^(302|401|403)$ ]] || error "an anonymous $path answered $jobs_status, expected 302, 401 or 403"
		echo "$path (anonymous) -> $jobs_status"
	done
	unset SMOKE_TARGET
	check_admin_role
}

# The admin app's database role reads the Hangfire schema (the pages of the dashboard) and nothing else.
check_admin_role() {
	local output
	output=$(as_admin_hangfire "SELECT (SELECT count(*) FROM hangfire.server) + (SELECT count(*) FROM hangfire.job) + (SELECT count(*) FROM hangfire.state) + (SELECT count(*) FROM hangfire.hash) + (SELECT count(*) FROM hangfire.set) + (SELECT count(*) FROM hangfire.counter) >= 0") \
		|| error "pt_admin_hangfire cannot read the hangfire schema: $output"
	[[ $output == t ]] || error "pt_admin_hangfire cannot read the hangfire schema: $output"
	if output=$(as_admin_hangfire "INSERT INTO hangfire.job DEFAULT VALUES"); then
		error "pt_admin_hangfire could insert into hangfire.job"
	fi
	grep -q 'permission denied' <<<"$output" || error "the insert into hangfire.job failed for another reason than the missing right: $output"
	echo "pt_admin_hangfire cannot write hangfire.job -> permission denied"
	expect_query "pt_admin_hangfire cannot update the hangfire schema" "SELECT has_table_privilege('pt_admin_hangfire', 'hangfire.job', 'UPDATE') OR has_table_privilege('pt_admin_hangfire', 'hangfire.job', 'DELETE')" f
	expect_query "pt_admin_hangfire has no right on a table of the application" "SELECT count(*) FROM pg_tables WHERE schemaname IN ('public', 'shadow') AND tableowner = 'pt_owner' AND has_table_privilege('pt_admin_hangfire', format('%I.%I', schemaname, tablename), 'SELECT,INSERT,UPDATE,DELETE')" 0
	expect_query "pt_admin_hangfire cannot create in public or read the shadow schema" "SELECT has_schema_privilege('pt_admin_hangfire', 'public', 'CREATE') OR has_schema_privilege('pt_admin_hangfire', 'shadow', 'USAGE')" f
	expect_query "pt_admin_hangfire has no right on the representative application tables" "SELECT bool_or(has_table_privilege('pt_admin_hangfire', format('public.%I', t), 'SELECT,INSERT')) FROM unnest(ARRAY['coverage_areas', 'refresh_runs', 'device_sessions']) AS t" f
}

check() {
	local curl_image=$1
	expect_status "$curl_image" /health/live 200
	expect_status "$curl_image" /health/ready 200
	expect_status "$curl_image" /scalar 404
	expect_status "$curl_image" /swagger/v1/swagger.json 404
	# A caller on `web` that is not the proxy cannot set the client address: the header is ignored, not an error.
	expect_status "$curl_image" /health/live 200 -H 'X-Forwarded-For: 203.0.113.9'
	# Every endpoint but the health, challenge and sign-in ones needs a token; the challenge works without one.
	expect_status "$curl_image" /api/v1/me 401
	expect_status "$curl_image" /api/v1/sessions/challenges 200 -X POST
	# A fresh smoke database has published nothing yet, so every required dataset is Missing and the data health is 503; the
	# check proves that the endpoint is routed, anonymous and answers from the database as pt_api.
	expect_status "$curl_image" /health/data 503
	check_jobs
	check_shadow
	check_admin "$curl_image"
}

case "${1:-}" in
	prepare) prepare "${2:?usage: backend-smoke.sh prepare <secrets dir>}" ;;
	start) start ;;
	check) check "${2:?usage: backend-smoke.sh check <curl image>}" ;;
	*) echo "usage: backend-smoke.sh prepare <dir> | start | check <curl image>" >&2; exit 2 ;;
esac
