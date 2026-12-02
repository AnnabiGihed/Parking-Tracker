#!/usr/bin/env bash
# Tests of the command parsing in deploy/server/pt-deploy and pt-deploy-root, and of the job window.
# Run: bash deploy/tests/test_pt_deploy.sh   Exit code 0 when every test passes, 1 otherwise.
set -uo pipefail

SERVER_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")/../server" && pwd)
# shellcheck source=../server/pt-deploy
source "$SERVER_DIR/pt-deploy"
# shellcheck source=../server/pt-deploy-root
source "$SERVER_DIR/pt-deploy-root"
set +e

failures=0
passes=0

check() {
	local description=$1 expected=$2
	shift 2
	"$@" >/dev/null 2>&1
	local status=$?
	if { [[ $expected == accept ]] && ((status == 0)); } || { [[ $expected == refuse ]] && ((status != 0)); }; then
		passes=$((passes + 1))
	else
		failures=$((failures + 1))
		echo "FAIL: $description (expected $expected, exit $status)" >&2
	fi
}

accepted_commands=(
	"deploy sha-0123456789ab"
	"deploy sha-0123456789ab force"
	"deploy sha-0123456789ab drill"
	"deploy sha-0123456789ab force drill"
	"rollback"
	"status"
)
refused_commands=(
	""
	"deploy"
	"deploy sha-0123456789a"
	"deploy sha-0123456789abc"
	"deploy sha-0123456789AB"
	"deploy main"
	"deploy sha-0123456789ab now"
	"deploy sha-0123456789ab force force"
	"deploy sha-0123456789ab; rm -rf /"
	"deploy sha-0123456789ab && id"
	"deploy \$(id)"
	"rollback now"
	"status --all"
	"bash"
	"scp -t /tmp"
)

for command in "${accepted_commands[@]}"; do
	check "pt-deploy accepts '$command'" accept parse_command "$command"
	# shellcheck disable=SC2086 # the helper receives the words one by one, as pt-deploy passes them
	check "pt-deploy-root accepts '$command'" accept valid_arguments $command
done
for command in "${refused_commands[@]}"; do
	check "pt-deploy refuses '$command'" refuse parse_command "$command"
done
check "pt-deploy-root refuses no arguments" refuse valid_arguments
check "pt-deploy-root refuses a bad sha" refuse valid_arguments deploy sha-xyz
check "pt-deploy-root refuses an unknown option" refuse valid_arguments deploy sha-0123456789ab now
check "pt-deploy-root refuses a repeated option" refuse valid_arguments deploy sha-0123456789ab drill drill
check "pt-deploy-root refuses one word with spaces" refuse valid_arguments "deploy sha-0123456789ab"
check "pt-deploy-root refuses a shell metacharacter" refuse valid_arguments deploy 'sha-0123456789ab;id'

for hhmm in 0230 0300 0459; do
	check "$hhmm is in the job window" accept in_job_window "$hhmm"
done
for hhmm in 0000 0229 0500 0800 2359; do
	check "$hhmm is outside the job window" refuse in_job_window "$hhmm"
done

# Regression: clean_up after a first release (no previous one, nothing to remove) must succeed under set -e and
# pipefail; it once returned grep's "no match" status and failed a deployment that had gone live.
first_release_clean_up() {
	(
		set -euo pipefail
		release_of_link() {
			local link=$1
			[[ $link == current ]] && echo sha-0123456789ab
			return 0
		}
		docker() { return 0; }
		clean_up
	)
}
check "clean_up succeeds after a first release" accept first_release_clean_up

# Regression: pt-backup's EXIT trap runs after restore_test has returned; it once read a local variable there, failed
# under set -u and left the throw-away container behind. pt-backup declares the same read-only names as pt-deploy-root,
# so it is sourced in a separate bash.
restore_test_trap_after_return() {
	local marker
	marker=$(mktemp)
	rm -f "$marker"
	# remove_scratch silences docker's output, so the stub leaves a file behind instead of printing.
	bash -c '
		set -euo pipefail
		source "$1"
		marker=$2
		docker() { if [[ $1 == rm && $3 == parking-tracker-restore-test-1 ]]; then touch "$marker"; fi; return 0; }
		start_scratch() { scratch=parking-tracker-restore-test-1; trap remove_scratch EXIT; }
		start_scratch
	' _ "$SERVER_DIR/pt-backup" "$marker"
	local status=$?
	[[ -f $marker ]] && rm -f "$marker" && ((status == 0))
}
check "pt-backup removes the restore-test container after the function returned" accept restore_test_trap_after_return

# provision.sh: the secrets of the sign-in are created once and never replaced by a rerun, an existing empty secret stops the
# script, a rotation moves the current key to the previous one and recreates the API container. The script is copied with its
# application folder pointed at a temporary one and the root check removed, so the functions run as the current user; chown
# records its calls instead of changing owners, docker records its arguments instead of running, and the current release is
# named by a function because a symbolic link needs rights that a developer PC may not give.
provision_copy() {
	local work=$1
	# The second expression matches the literal text $EUID in provision.sh, so it must not expand.
	# shellcheck disable=SC2016
	sed -e "s|^readonly APP_DIR=.*|readonly APP_DIR=$work/app|" -e 's|\[\[ \$EUID -eq 0 \]\]|true|' "$SERVER_DIR/provision.sh" >"$work/provision.sh"
}

provision_secrets_scenario() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		work=$1
		chown() { echo "$*" >>"$work/chown.log"; }
		docker() { echo "$*" >>"$work/docker.log"; }
		app=$APP_DIR/secrets/app
		mkdir -p "$app"
		create_token_secrets >/dev/null
		grep -q "BEGIN PRIVATE KEY" "$app/token_signing_key_current.pem"
		openssl pkey -in "$app/token_signing_key_current.pem" -noout -text | grep -q prime256v1
		[[ ! -s $app/token_signing_key_previous.pem ]]
		[[ $(base64 -d <"$app/subject_hash_key" | wc -c) -eq 32 ]]
		[[ $(base64 -d <"$app/profile_key_current" | wc -c) -eq 32 ]]
		[[ ! -s $app/profile_key_previous ]]
		[[ $(cat "$app/profile_key_current") != "$(cat "$app/subject_hash_key")" ]]
		for name in token_signing_key_current.pem token_signing_key_previous.pem subject_hash_key profile_key_current profile_key_previous; do
			grep -q "^1654:1654 $app/$name\." "$work/chown.log"
			case "$(uname -s)" in MINGW* | MSYS* | CYGWIN*) ;; *) [[ $(stat -c %a "$app/$name") == 400 ]] ;; esac
		done
		[[ -z $(ls -A "$app" | grep -v -e "^token_signing_key_" -e "^subject_hash_key$" -e "^profile_key_" || true) ]]
		before=$(cat "$app"/token_signing_key_current.pem "$app"/subject_hash_key "$app"/profile_key_current | sha256sum)
		create_token_secrets >/dev/null
		[[ $before == "$(cat "$app"/token_signing_key_current.pem "$app"/subject_hash_key "$app"/profile_key_current | sha256sum)" ]]
		[[ ! -s $app/token_signing_key_previous.pem ]]
		old_current=$(cat "$app/token_signing_key_current.pem")
		subject_key=$(cat "$app/subject_hash_key")
		profile_key=$(cat "$app/profile_key_current")
		release=$APP_DIR/releases/sha-0123456789ab
		mkdir -p "$release"
		current_release_dir() { echo "$release"; }
		rotate_signing_key >/dev/null
		[[ $(cat "$app/token_signing_key_previous.pem") == "$old_current" ]]
		[[ $(cat "$app/token_signing_key_current.pem") != "$old_current" ]]
		grep -q "BEGIN PRIVATE KEY" "$app/token_signing_key_current.pem"
		[[ $(cat "$app/subject_hash_key") == "$subject_key" ]]
		[[ $(cat "$app/profile_key_current") == "$profile_key" && ! -s $app/profile_key_previous ]]
		grep -qF -e "compose -p parking-tracker --project-directory $release -f $release/compose.yaml --env-file $release/.env up -d --force-recreate --no-deps api" "$work/docker.log"
		[[ -z $(ls -A "$app" | grep -v -e "^token_signing_key_" -e "^subject_hash_key$" -e "^profile_key_" || true) ]]
		create_token_secrets >/dev/null
		[[ $(cat "$app/token_signing_key_previous.pem") == "$old_current" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh creates the sign-in secrets once with owner and mode, keeps them on a rerun, rotates the key and recreates the API" accept provision_secrets_scenario

provision_rotation_before_a_release() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		work=$1
		chown() { :; }
		docker() { echo "$*" >>"$work/docker.log"; }
		app=$APP_DIR/secrets/app
		mkdir -p "$app"
		create_token_secrets >/dev/null
		rotate_signing_key >/dev/null
		[[ ! -e $work/docker.log ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh rotates without touching Docker when no release is deployed yet" accept provision_rotation_before_a_release

provision_rotation_when_the_recreate_fails() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -uo pipefail
		source "$1/provision.sh"
		chown() { :; }
		docker() { return 1; }
		app=$APP_DIR/secrets/app
		mkdir -p "$app"
		current_release_dir() { echo "$APP_DIR/releases/sha-0123456789ab"; }
		create_token_secrets >/dev/null
		rotate_signing_key
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh fails loudly when the API cannot be recreated after a rotation" refuse provision_rotation_when_the_recreate_fails

provision_with_an_empty_secret() {
	local file=$1 work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -uo pipefail
		source "$1/provision.sh"
		chown() { :; }
		app=$APP_DIR/secrets/app
		mkdir -p "$app"
		create_token_secrets >/dev/null
		: >"$app/$2"
		create_token_secrets
	' _ "$work" "$file" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh refuses an existing empty subject_hash_key" refuse provision_with_an_empty_secret subject_hash_key
check "provision.sh refuses an existing empty profile_key_current" refuse provision_with_an_empty_secret profile_key_current
check "provision.sh refuses an existing empty current signing key" refuse provision_with_an_empty_secret token_signing_key_current.pem

provision_rotation_without_a_key() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		source "$1/provision.sh"
		mkdir -p "$APP_DIR/secrets/app"
		rotate_signing_key
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh refuses to rotate when there is no current signing key" refuse provision_rotation_without_a_key

check "provision.sh refuses --rotate-signing-key with --deploy-key" refuse bash "$SERVER_DIR/provision.sh" --rotate-signing-key --deploy-key x

# pt-erasure-reapply: the file it applies is checked line by line before the database is touched.
erasure_check() {
	bash -c 'source "$1/pt-erasure-reapply"; shift; "$@"' _ "$SERVER_DIR" "$@"
}
erasure_file() {
	local file
	file=$(mktemp)
	printf '%b' "$1" >"$file"
	echo "$file"
}
erasure_file_check() {
	local content=$1 expected=$2 file
	file=$(erasure_file "$content")
	check "pt-erasure-reapply $expected the file $(printf '%q' "$content")" "$expected" erasure_check valid_log_file "$file"
	rm -f "$file"
}
hash64=$(printf 'a%.0s' {1..64})
erasure_file_check "" accept
erasure_file_check "$hash64,2026-11-20
" accept
erasure_file_check "$hash64,2026-11-20
$hash64,2026-11-21" accept
erasure_file_check "${hash64:1},2026-11-20
" refuse
erasure_file_check "${hash64}0,2026-11-20
" refuse
erasure_file_check "${hash64^^},2026-11-20
" refuse
erasure_file_check "$hash64,2026-11-2
" refuse
erasure_file_check "$hash64,2026-11-20,extra
" refuse
erasure_file_check "$hash64
" refuse
erasure_file_check "$hash64,2026-11-20

" refuse
erasure_file_check "$hash64,2026-11-20
\.
DROP TABLE user_accounts;
" refuse
erasure_file_check "$hash64,2026-11-20'); DROP TABLE user_accounts; --
" refuse
check "pt-erasure-reapply refuses a missing file" refuse erasure_check valid_log_file /nonexistent/erasure.csv
check "pt-erasure-reapply needs a command" refuse bash "$SERVER_DIR/pt-erasure-reapply"
check "pt-erasure-reapply refuses an unknown command" refuse bash "$SERVER_DIR/pt-erasure-reapply" drop
check "pt-erasure-reapply export needs a file" refuse bash "$SERVER_DIR/pt-erasure-reapply" export
check "pt-erasure-reapply apply needs a file" refuse bash "$SERVER_DIR/pt-erasure-reapply" apply
check "pt-erasure-reapply refuses an unknown option" refuse bash "$SERVER_DIR/pt-erasure-reapply" apply /tmp/x --force

# The transaction it sends: the rows of the file between COPY and the end marker, the SQL file, then ROLLBACK for the dry run.
erasure_script_is_wrapped() {
	local file sql script status=0
	file=$(erasure_file "$hash64,2026-11-20
")
	sql=$(mktemp)
	echo "SELECT 1;" >"$sql"
	script=$(erasure_check build_script "$file" ROLLBACK "$sql")
	[[ $script == *"BEGIN;"*"COPY erasure_import FROM STDIN WITH (FORMAT csv);"*"$hash64,2026-11-20"*'\.'*"SELECT 1;"*"ROLLBACK;" ]] || status=1
	rm -f "$file" "$sql"
	return "$status"
}
check "pt-erasure-reapply wraps the file and the SQL in one transaction that ends as asked" accept erasure_script_is_wrapped

# Real dates only: a month 13 or a 30th of February would reach the database as an error in the middle of the transaction.
erasure_file_check "$hash64,2026-13-01\n" refuse
erasure_file_check "$hash64,2026-02-30\n" refuse
erasure_file_check "$hash64,2026-00-10\n" refuse

# apply with a stub docker on the PATH that records what psql would read: the dry run must end with ROLLBACK, --commit with
# COMMIT, a failing psql must fail the tool.
erasure_apply_with_stub_docker() {
	local ending=$1 option=$2 psql_status=${3:-0} work file status=0 script
	work=$(mktemp -d)
	# The stub's own variables must stay literal in the file it writes, so they are single-quoted on purpose.
	# shellcheck disable=SC2016
	printf '#!/usr/bin/env bash
case $1 in ps) echo stubcontainer ;; exec) cat >"$CAPTURE"; exit "${STUB_PSQL_STATUS:-0}" ;; esac
' >"$work/docker"
	chmod +x "$work/docker"
	echo "SELECT 1;" >"$work/erasure-reapply.sql"
	file=$(erasure_file "$hash64,2026-11-20\n")
	CAPTURE="$work/captured" STUB_PSQL_STATUS=$psql_status PATH="$work:$PATH" bash -c '
		source "$1/pt-erasure-reapply"
		SQL_FILE=$2
		apply_log "$3" "$4"
	' _ "$SERVER_DIR" "$work/erasure-reapply.sql" "$file" "$option" || status=$?
	if ((psql_status == 0)); then
		script=$(cat "$work/captured")
		[[ ${script##*$'
'} == "$ending;" && $script == *"$hash64,2026-11-20"* && $script == *"SELECT 1;"* ]] || status=1
	fi
	rm -rf "$work" "$file"
	return "$status"
}
check "pt-erasure-reapply dry run ends the transaction with ROLLBACK" accept erasure_apply_with_stub_docker ROLLBACK ""
check "pt-erasure-reapply --commit ends the transaction with COMMIT" accept erasure_apply_with_stub_docker COMMIT --commit
check "pt-erasure-reapply fails when psql fails" refuse erasure_apply_with_stub_docker ROLLBACK --commit 3

# An invalid file is refused before the database is reached: docker is never called.
erasure_invalid_file_never_reaches_docker() {
	local work file status=0
	work=$(mktemp -d)
	# The stub's own variables must stay literal in the file it writes, so they are single-quoted on purpose.
	# shellcheck disable=SC2016
	printf '#!/usr/bin/env bash
touch "$CAPTURE"
' >"$work/docker"
	chmod +x "$work/docker"
	echo "SELECT 1;" >"$work/erasure-reapply.sql"
	file=$(erasure_file "$hash64,2026-13-01\n")
	CAPTURE="$work/docker-called" PATH="$work:$PATH" bash -c '
		source "$1/pt-erasure-reapply"
		SQL_FILE=$2
		apply_log "$3" --commit
	' _ "$SERVER_DIR" "$work/erasure-reapply.sql" "$file" && status=1
	[[ ! -e $work/docker-called ]] || status=1
	rm -rf "$work" "$file"
	return "$status"
}
check "pt-erasure-reapply refuses an impossible date before any docker call" accept erasure_invalid_file_never_reaches_docker

# --- S6 PR 6: the jobs host in the release (image variables, heartbeat gate, order of a deployment) -----------------------

fixture_dir=$(mktemp -d)
trap 'rm -rf "$fixture_dir"' EXIT

image_variables_of() {
	local compose_file=$1
	release_image_variables "$compose_file" | tr '\n' ' '
}

repository_image_variables() {
	[[ $(image_variables_of "$SERVER_DIR/../compose.yaml") == "API_IMAGE JOBS_IMAGE MIGRATOR_IMAGE " ]]
}
check "release_image_variables finds the API, jobs and migrator images of the repository compose.yaml" accept repository_image_variables

pre_s6_image_variables() {
	cat >"$fixture_dir/pre-s6.yaml" <<'YAML'
services:
  api:
    image: ${API_IMAGE:?API_IMAGE is not set}
  migrator:
    image: "${MIGRATOR_IMAGE:?MIGRATOR_IMAGE is not set}"
YAML
	[[ $(image_variables_of "$fixture_dir/pre-s6.yaml") == "API_IMAGE MIGRATOR_IMAGE " ]]
}
check "release_image_variables finds only the API and migrator images of a release from before S6 PR 6" accept pre_s6_image_variables

unknown_and_commented_image_variables() {
	cat >"$fixture_dir/evil.yaml" <<'YAML'
services:
  api:
    image: ${API_IMAGE}
  evil:
    image: ${EVIL_IMAGE}
  jobs:
    # image: ${JOBS_IMAGE}
    user: root
YAML
	[[ $(image_variables_of "$fixture_dir/evil.yaml") == "API_IMAGE " ]]
}
check "release_image_variables ignores an unknown image variable and a commented-out image line" accept unknown_and_commented_image_variables

heartbeat_query_names_the_release() {
	[[ $(jobs_heartbeat_query sha-0123456789ab) == *"id LIKE 'jobs-sha-0123456789ab:%'"* ]]
}
check "jobs_heartbeat_query looks for the Hangfire server of the release" accept heartbeat_query_names_the_release
check "jobs_heartbeat_query refuses anything but a release name" refuse jobs_heartbeat_query "sha-x'; DROP"

image_of_reads_the_env_file() {
	mkdir -p "$fixture_dir/release"
	printf 'API_IMAGE=a@sha256:1\nJOBS_IMAGE=j@sha256:2\nPT_SECRETS=/s\n' >"$fixture_dir/release/.env"
	[[ $(image_of "$fixture_dir/release" JOBS_IMAGE) == "j@sha256:2" ]]
}
check "image_of reads JOBS_IMAGE from the .env of a release" accept image_of_reads_the_env_file

# deploy/server/pt-deploy-root with its application folder pointed at a temporary one.
root_copy() {
	local work=$1
	sed -e "s|^readonly APP_DIR=.*|readonly APP_DIR=$work/app|" "$SERVER_DIR/pt-deploy-root" >"$work/pt-deploy-root"
}

clean_up_keeps_the_jobs_image_of_previous() {
	local work status=0
	work=$(mktemp -d)
	root_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/pt-deploy-root"
		work=$1
		mkdir -p "$RELEASES_DIR/sha-aaaaaaaaaaaa" "$RELEASES_DIR/sha-bbbbbbbbbbbb"
		printf "API_IMAGE=img/a@sha256:api\nMIGRATOR_IMAGE=img/m@sha256:mig\n" >"$RELEASES_DIR/sha-aaaaaaaaaaaa/.env"
		printf "API_IMAGE=img/a@sha256:oldapi\nJOBS_IMAGE=img/j@sha256:jobs\nMIGRATOR_IMAGE=img/m@sha256:oldmig\n" >"$RELEASES_DIR/sha-bbbbbbbbbbbb/.env"
		release_of_link() { [[ $1 == current ]] && echo sha-aaaaaaaaaaaa || echo sha-bbbbbbbbbbbb; }
		docker() {
			if [[ $1 == image && $2 == ls ]]; then
				printf "img/a@sha256:api\nimg/m@sha256:mig\nimg/j@sha256:jobs\nimg/a@sha256:oldapi\nimg/m@sha256:oldmig\nimg/j@sha256:unused\n"
			elif [[ $1 == image && $2 == rm ]]; then
				echo "$3" >>"$work/removed.log"
			fi
		}
		clean_up
		[[ $(cat "$work/removed.log") == "img/j@sha256:unused" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "clean_up keeps the jobs image of the previous release and removes an unused one" accept clean_up_keeps_the_jobs_image_of_previous

# A deployment with every outside call replaced: the stubs append the arguments of compose to a log, and the log is read
# back in order. $1 is a list of switches: nogrants (the release has no sql/grants.sql), jobsfails (no heartbeat). The
# running release is a pre-S6 release whose compose file has only the API.
deploy_scenario() {
	local switches=$1 work status=0
	work=$(mktemp -d)
	root_copy "$work"
	bash -c '
		set -uo pipefail
		source "$1/pt-deploy-root"
		work=$1
		switches=$2
		log=$work/compose.log
		login_registry() { :; }
		pull_digest() { echo "$1@sha256:0"; }
		in_job_window() { return 1; }
		dump_before_deploy() { echo "dump|" >>"$log"; }
		clean_up() { :; }
		record() { echo "record|$1 $2|" >>"$log"; }
		ln() { echo "ln|$*|" >>"$log"; }
		release_of_link() { [[ $1 == current ]] && echo sha-aaaaaaaaaaaa; return 0; }
		healthy_within_timeout() { return 0; }
		jobs_alive_within_timeout() { [[ $switches != *jobsfails* ]]; }
		prepare_release() {
			local dir=$2
			mkdir -p "$dir/sql"
			echo "ROLES_SQL" >"$dir/sql/roles.sql"
			[[ $switches == *nogrants* ]] || echo "GRANTS_SQL" >"$dir/sql/grants.sql"
			printf "API_IMAGE=api@sha256:0\nJOBS_IMAGE=jobs@sha256:0\nMIGRATOR_IMAGE=m@sha256:0\n" >"$dir/.env"
		}
		compose() {
			local dir=$1
			shift
			echo "compose|$*|" >>"$log"
			if [[ $1 == config && $2 == --services ]]; then
				if [[ $dir == *sha-aaaaaaaaaaaa ]]; then printf "postgres\napi\n"; else printf "postgres\napi\njobs\n"; fi
			fi
			if [[ " $* " == *" -f - "* ]]; then echo "stdin|$(cat)|" >>"$log"; fi
			return 0
		}
		deploy sha-0123456789ab force
	' _ "$work" "$switches" 2>"$work/stderr.log" >/dev/null
	status=$?
	DEPLOY_LOG=$work/compose.log
	DEPLOY_STDERR=$work/stderr.log
	DEPLOY_STATUS=$status
	return 0
}

# Prints success when every pattern is found in the log, in the given order (a pattern is a fixed text).
log_in_order() {
	local log=$1 pattern line
	shift
	pattern=$1
	shift
	while IFS= read -r line; do
		if [[ $line == *"$pattern"* ]]; then
			if (($# == 0)); then return 0; fi
			pattern=$1
			shift
		fi
	done <"$log"
	return 1
}

deploy_runs_in_order() {
	deploy_scenario ""
	((DEPLOY_STATUS == 0)) && log_in_order "$DEPLOY_LOG" \
		"up -d --wait postgres|" "stdin|ROLES_SQL|" "dump|" "--profile migrate run --rm migrator|" "stdin|GRANTS_SQL|" \
		"up -d --no-deps --remove-orphans api jobs|" "ln|"
}
check "a deployment runs roles, dump, migrator, grants, then starts the services" accept deploy_runs_in_order

deploy_without_grants() {
	deploy_scenario "nogrants"
	((DEPLOY_STATUS == 0)) && ! grep -q "GRANTS_SQL" "$DEPLOY_LOG" && grep -q "no sql/grants.sql" "$DEPLOY_STDERR"
}
check "a release without grants.sql still deploys and logs the skip" accept deploy_without_grants

deploy_with_a_failed_jobs_gate() {
	deploy_scenario "jobsfails"
	((DEPLOY_STATUS == 3)) && log_in_order "$DEPLOY_LOG" \
		"up -d --no-deps --remove-orphans api jobs|" "up -d --no-deps --remove-orphans api|" "record|rolled-back"
}
check "a failed jobs gate falls back to the earlier release with --remove-orphans and exits 3" accept deploy_with_a_failed_jobs_gate

# provision.sh: the connection strings of the hosts and the dead-man files.
provision_database_secrets_scenario() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		work=$1
		chown() { echo "$*" >>"$work/chown.log"; }
		mkdir -p "$SECRETS_DIR/postgres" "$SECRETS_DIR/app"
		create_database_secrets >/dev/null
		app=$SECRETS_DIR/app
		grep -q "Username=pt_jobs;Password=$(cat "$SECRETS_DIR/postgres/pt_jobs_password");Maximum Pool Size=4$" "$app/jobs_connection"
		grep -q "Username=pt_shadow;" "$app/shadow_connection"
		grep -q "Username=pt_api;.*Maximum Pool Size=10$" "$app/api_connection"
		for name in pt_jobs_password pt_shadow_password; do
			grep -q "^999:999 $SECRETS_DIR/postgres/$name\." "$work/chown.log"
		done
		for name in jobs_connection shadow_connection; do
			grep -q "^1654:1654 $app/$name\." "$work/chown.log"
		done
		before=$(cat "$SECRETS_DIR"/postgres/* | sha256sum)
		create_database_secrets >/dev/null
		[[ $before == "$(cat "$SECRETS_DIR"/postgres/* | sha256sum)" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh writes the jobs and shadow connection strings with owner 1654, keeps the passwords on a rerun" accept provision_database_secrets_scenario

provision_dead_man_files_scenario() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		chown() { :; }
		mkdir -p "$SECRETS_DIR/app"
		create_dead_man_files >/dev/null
		[[ -e $SECRETS_DIR/app/deadman_refresh_url && ! -s $SECRETS_DIR/app/deadman_refresh_url ]]
		rm -f "$SECRETS_DIR/app/deadman_refresh_url"
		printf "https://example.test/ping" >"$SECRETS_DIR/app/deadman_refresh_url"
		create_dead_man_files >/dev/null
		[[ $(cat "$SECRETS_DIR/app/deadman_refresh_url") == "https://example.test/ping" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh creates an empty deadman_refresh_url once and keeps its content on a rerun" accept provision_dead_man_files_scenario

# pt-backup: the time of a dump and the input of the restore checks. It is sourced in a separate bash because it declares
# the same read-only names as pt-deploy-root.
backup_check() {
	bash -c 'source "$1/pt-backup"; shift; "$@"' _ "$SERVER_DIR" "$@"
}
dump_time_is_read_from_the_name() {
	[[ $(backup_check dump_time_of /x/nightly-20261203T010203Z.dump) == "2026-12-03T01:02:03Z" ]]
}
check "pt-backup reads the time of a dump from its name" accept dump_time_is_read_from_the_name
check "pt-backup refuses a dump name without a time" refuse backup_check dump_time_of /x/nightly-x.dump

restore_script_is_ordered() {
	local dir
	dir=$(mktemp -d)
	echo "CHECKS_SQL" >"$dir/restore-checks.sql"
	echo "ERASURE_SQL" >"$dir/erasure-reapply.sql"
	local script
	script=$(backup_check restore_check_script "$dir" | tr '\n' '|')
	rm -rf "$dir"
	[[ $script == "CHECKS_SQL|BEGIN;|CREATE TEMP TABLE erasure_import (subject_hash text, erased_on date);|ERASURE_SQL|ROLLBACK;|" ]]
}
check "pt-backup builds the restore script: the checks, then the erasure SQL inside a transaction that is rolled back" accept restore_script_is_ordered

echo "pt-deploy tests: $passes passed, $failures failed"
((failures == 0))
