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
	[[ $(image_variables_of "$SERVER_DIR/../compose.yaml") == "API_IMAGE JOBS_IMAGE SHADOW_IMAGE ADMIN_IMAGE MIGRATOR_IMAGE " ]]
}
check "release_image_variables finds the API, jobs, shadow, admin and migrator images of the repository compose.yaml" accept repository_image_variables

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

# A deployment or a rollback with every outside call replaced: the stubs append the arguments of compose to a log, and
# the log is read back in order. $1 is a list of switches: nogrants (the release has no sql/grants.sql), jobsfails (no
# heartbeat), nofirewall (the egress firewall is not in place), hasadmin (the new release has the admin site), adminfails
# (the health check of the admin site fails), rollback (runs `rollback` to the new release instead of `deploy`). The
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
		login_registry() { echo "login|" >>"$log"; }
		egress_firewall_in_place() { [[ $switches != *nofirewall* ]]; }
		pull_digest() { echo "$1@sha256:0"; }
		in_job_window() { return 1; }
		dump_before_deploy() { echo "dump|" >>"$log"; }
		clean_up() { :; }
		record() { echo "record|$1 $2|" >>"$log"; }
		ln() { echo "ln|$*|" >>"$log"; }
		release_of_link() { [[ $1 == current ]] && echo sha-aaaaaaaaaaaa; return 0; }
		healthy_within_timeout() {
			local service=$2 image=$3 url=$4
			echo "health|$service $image $url|" >>"$log"
			[[ $service != admin || $switches != *adminfails* ]]
		}
		jobs_alive_within_timeout() { [[ $switches != *jobsfails* ]]; }
		prepare_release() {
			local dir=$2
			mkdir -p "$dir/sql"
			echo "ROLES_SQL" >"$dir/sql/roles.sql"
			[[ $switches == *nogrants* ]] || echo "GRANTS_SQL" >"$dir/sql/grants.sql"
			printf "API_IMAGE=api@sha256:0\nJOBS_IMAGE=jobs@sha256:0\nADMIN_IMAGE=admin@sha256:0\nMIGRATOR_IMAGE=m@sha256:0\n" >"$dir/.env"
		}
		compose() {
			local dir=$1
			shift
			echo "compose|$*|" >>"$log"
			if [[ $1 == config && $2 == --services ]]; then
				if [[ $dir == *sha-aaaaaaaaaaaa ]]; then
					printf "postgres\napi\n"
				elif [[ $switches == *hasadmin* ]]; then
					printf "postgres\napi\njobs\nadmin\n"
				else
					printf "postgres\napi\njobs\n"
				fi
			fi
			if [[ " $* " == *" -f - "* ]]; then echo "stdin|$(cat)|" >>"$log"; fi
			return 0
		}
		if [[ $switches == *rollback* ]]; then
			release_of_link() {
				local link=$1
				if [[ $link == current ]]; then echo sha-aaaaaaaaaaaa; else echo sha-0123456789ab; fi
			}
			prepare_release "" "$RELEASES_DIR/sha-0123456789ab"
			rollback
		else
			deploy sha-0123456789ab force
		fi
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

deploy_with_a_healthy_admin_site() {
	deploy_scenario "hasadmin"
	((DEPLOY_STATUS == 0)) && log_in_order "$DEPLOY_LOG" "health|api api@sha256:0 https://api." \
		"health|admin admin@sha256:0 https://admin." "record|deployed"
}
check "a release with an admin site is live only after that site answered with its own image" accept deploy_with_a_healthy_admin_site

deploy_with_a_failed_admin_site() {
	deploy_scenario "hasadmin adminfails"
	((DEPLOY_STATUS == 3)) && grep -q "admin site" "$DEPLOY_STDERR" && ! grep -q "record|deployed" "$DEPLOY_LOG" &&
		log_in_order "$DEPLOY_LOG" "--remove-orphans api jobs admin|" "--remove-orphans api|" "record|rolled-back"
}
check "an admin site that does not start falls back to the earlier release and exits 3" accept deploy_with_a_failed_admin_site

deploy_without_an_admin_site() {
	deploy_scenario "adminfails"
	((DEPLOY_STATUS == 0)) && ! grep -q "health|admin" "$DEPLOY_LOG"
}
check "a release from before the admin site deploys without that check" accept deploy_without_an_admin_site

rollback_with_a_failed_admin_site() {
	deploy_scenario "rollback hasadmin adminfails"
	((DEPLOY_STATUS == 1)) && grep -q "admin site" "$DEPLOY_STDERR"
}
check "a rollback to a release whose admin site does not start exits 1 and says so" accept rollback_with_a_failed_admin_site

rollback_with_a_healthy_admin_site() {
	deploy_scenario "rollback hasadmin"
	((DEPLOY_STATUS == 0)) && grep -q "health|admin admin@sha256:0 https://admin." "$DEPLOY_LOG"
}
check "a rollback checks the admin site and exits 0 when it answers" accept rollback_with_a_healthy_admin_site

# The admin line of `status`: the services of the release, whether the site answers and the expected line.
admin_line_is() {
	local release_services=$1 answers=$2 expected=$3 work line
	work=$(mktemp -d)
	root_copy "$work"
	line=$(bash -c '
		work=$1 release_services=$2 answers=$3
		source "$work/pt-deploy-root"
		app_services() { printf "%s\n" $release_services; }
		curl() { [[ $answers == yes ]]; }
		admin_status "$work"
	' _ "$work" "$release_services" "$answers")
	rm -rf "$work"
	[[ $line == "$expected" ]]
}
check "status says that the admin site answers" accept admin_line_is "api admin" yes "admin:    ready"
check "status says that the admin site does not answer" accept admin_line_is "api admin" no "admin:    not ready"
check "status says that an older release has no admin site" accept admin_line_is "api" no "admin:    no admin site in this release"

# The real gate: a stubbed Docker and curl, with a timeout short enough for a test.
health_gate() {
	local running=$1 work status=0
	work=$(mktemp -d)
	root_copy "$work"
	sed -i 's/^readonly HEALTH_TIMEOUT_SECONDS=.*/readonly HEALTH_TIMEOUT_SECONDS=1/' "$work/pt-deploy-root"
	bash -c '
		work=$1 running=$2
		source "$work/pt-deploy-root"
		compose() {
			local service=$4
			echo "container-of-$service"
		}
		docker() {
			local command=$1 container=${4:-}
			if [[ $command == image ]]; then echo id-new; return 0; fi
			if [[ $container == container-of-admin ]]; then echo "$running"; else echo id-other; fi
		}
		curl() { return 0; }
		healthy_within_timeout "$work" admin admin@sha256:0 https://admin.example/health/ready
	' _ "$work" "$running" 2>/dev/null || status=$?
	rm -rf "$work"
	return "$status"
}
health_gate_with_the_new_image() { health_gate id-new; }
health_gate_with_the_old_image() { health_gate id-old; }
check "the health gate reads the container of the service it was asked for" accept health_gate_with_the_new_image
check "the health gate refuses a site that answers from another image" refuse health_gate_with_the_old_image

deploy_without_the_egress_firewall() {
	deploy_scenario "nofirewall"
	((DEPLOY_STATUS == 2)) && [[ ! -s $DEPLOY_LOG ]] && grep -q "egress firewall" "$DEPLOY_STDERR"
}
check "a deployment is refused, before any image is pulled, when the egress firewall is not in place" accept deploy_without_the_egress_firewall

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
		grep -q "Username=pt_admin_hangfire;Password=$(cat "$SECRETS_DIR/postgres/pt_admin_hangfire_password");Maximum Pool Size=3$" "$app/admin_hangfire_connection"
		grep -q "Username=pt_api;.*Maximum Pool Size=10$" "$app/api_connection"
		for name in pt_jobs_password pt_shadow_password pt_admin_hangfire_password; do
			grep -q "^999:999 $SECRETS_DIR/postgres/$name\." "$work/chown.log"
		done
		for name in jobs_connection shadow_connection admin_hangfire_connection; do
			grep -q "^1654:1654 $app/$name\." "$work/chown.log"
		done
		before=$(cat "$SECRETS_DIR"/postgres/* | sha256sum)
		create_database_secrets >/dev/null
		[[ $before == "$(cat "$SECRETS_DIR"/postgres/* | sha256sum)" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh writes the jobs, shadow and admin Hangfire connection strings with owner 1654, keeps the passwords on a rerun" accept provision_database_secrets_scenario

provision_dead_man_files_scenario() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		chown() { :; }
		app=$SECRETS_DIR/app
		mkdir -p "$app"
		create_dead_man_files >/dev/null
		for name in deadman_refresh_region_url deadman_refresh_roadworks_url deadman_refresh_bruxelles_url deadman_refresh_municipalities_url deadman_check_city_documents_url deadman_shadow_url; do
			[[ -e $app/$name && ! -s $app/$name ]]
		done
		[[ ! -e $app/deadman_refresh_url ]]
		write_secret "$app/deadman_refresh_region_url" 1654 "https://example.test/ping"
		create_dead_man_files >/dev/null
		[[ $(cat "$app/deadman_refresh_region_url") == "https://example.test/ping" ]]
		# An empty old file is deleted; one with content is kept unchanged; a missing one is no error.
		: >"$app/deadman_refresh_url"
		retire_old_dead_man_file >/dev/null
		[[ ! -e $app/deadman_refresh_url ]]
		retire_old_dead_man_file >/dev/null
		printf "https://example.test/old" >"$app/deadman_refresh_url"
		retire_old_dead_man_file >/dev/null
		[[ $(cat "$app/deadman_refresh_url") == "https://example.test/old" ]]
		rm -f "$app/deadman_refresh_url"
		case "$(uname -s)" in
			MINGW* | MSYS* | CYGWIN*) ;;
			*)
				ln -s deadman_refresh_region_url "$app/deadman_refresh_url"
				retire_old_dead_man_file >/dev/null
				[[ -L $app/deadman_refresh_url ]]
				;;
		esac
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh creates the five dead-man files once, keeps their content and retires only an empty deadman_refresh_url" accept provision_dead_man_files_scenario

provision_admin_subjects_scenario() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		chown() { :; }
		app=$SECRETS_DIR/app
		mkdir -p "$app"
		create_admin_subjects_file >/dev/null
		[[ -e $app/admin_subjects && ! -s $app/admin_subjects ]]
		write_secret "$app/admin_subjects" 1654 "google-subject-1"
		create_admin_subjects_file >/dev/null
		[[ $(cat "$app/admin_subjects") == "google-subject-1" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh creates an empty admin_subjects once and never overwrites it" accept provision_admin_subjects_scenario

provision_admin_oidc_scenario() {
	local work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		chown() { :; }
		app=$SECRETS_DIR/app
		mkdir -p "$app"
		create_admin_oidc_files >/dev/null
		for name in admin_oidc_client_id admin_oidc_client_secret; do
			[[ -e $app/$name && ! -s $app/$name ]]
		done
		write_secret "$app/admin_oidc_client_id" 1654 "client-1.apps.googleusercontent.com"
		write_secret "$app/admin_oidc_client_secret" 1654 "secret-1"
		create_admin_oidc_files >/dev/null
		[[ $(cat "$app/admin_oidc_client_id") == "client-1.apps.googleusercontent.com" ]]
		[[ $(cat "$app/admin_oidc_client_secret") == "secret-1" ]]
	' _ "$work" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh creates the empty admin OIDC client files once and never overwrites them" accept provision_admin_oidc_scenario

# --- S6 PR 7a: the egress firewall and the dead-man files ---

# The fakes of iptables, ip6tables, iptables-restore and docker, written once per scenario into $1.
# bin/iptables (and bin/ip6tables): one file per chain under $FAKE_STATE/<command>/<table>/, each line a rule as
# `iptables -S` prints it after "-A <chain> "; every call is appended to $FAKE_STATE/calls.log.
# bin/iptables-restore: a chain line creates the chain or empties it, an -A line appends; the input is kept in
# $FAKE_STATE/restore.log. With $FAKE_STATE/restore-fails present it changes nothing and exits 1.
# bin/docker: `network ls -q` prints $FAKE_STATE/networks, `network inspect` prints $FAKE_STATE/subnets (or, for the egress
# network itself, the attached containers in $FAKE_STATE/attached); with $FAKE_STATE/docker-fails present every call
# fails. With $FAKE_STATE/ip6-disabled present ip6tables fails, as it does when IPv6 is disabled.
write_egress_fakes() {
	local dir=$1
	mkdir -p "$dir"
	cat >"$dir/iptables" <<'FAKE'
#!/usr/bin/env bash
set -uo pipefail
family=$(basename "$0")
echo "$family $*" >>"$FAKE_STATE/calls.log"
[[ $family != ip6tables || ! -e $FAKE_STATE/ip6-disabled ]] || exit 3
table=filter
args=()
while (($#)); do
	case "$1" in
		-w) shift ;;
		-t) table=$2; shift 2 ;;
		*) args+=("$1"); shift ;;
	esac
done
dir=$FAKE_STATE/$family/$table
mkdir -p "$dir"
op=${args[0]:-}
chain=${args[1]:-}
file=$dir/$chain
spec="${args[*]:2}"
is_builtin() { [[ $chain =~ ^(PREROUTING|INPUT|FORWARD|OUTPUT|POSTROUTING)$ ]]; }
exists() { [[ -f $file ]] || is_builtin; }
case "$op" in
	-S)
		exists || exit 1
		if is_builtin; then echo "-P $chain ACCEPT"; else echo "-N $chain"; fi
		if [[ -f $file ]]; then sed "s|^|-A $chain |" "$file"; fi ;;
	-C) exists && grep -qxF -- "$spec" "$file" 2>/dev/null ;;
	-I)
		exists || exit 1
		spec="${args[*]:3}"
		{ echo "$spec"; cat "$file" 2>/dev/null; } >"$file.new"
		mv "$file.new" "$file" ;;
	-A) exists || exit 1; echo "$spec" >>"$file" ;;
	-D)
		exists || exit 1
		if ((${#args[@]} == 3)) && [[ ${args[2]} =~ ^[0-9]+$ ]]; then
			line=${args[2]}
		else
			line=$(grep -nxF -- "$spec" "$file" 2>/dev/null | head -n 1 | cut -d: -f1)
		fi
		[[ -n $line ]] && ((line <= $(wc -l <"$file"))) || exit 1
		sed -i "${line}d" "$file" ;;
	-N) [[ ! -f $file ]] || exit 1; : >"$file" ;;
	-F) exists || exit 1; : >"$file" ;;
	-X)
		if is_builtin || [[ ! -f $file || -s $file ]]; then exit 1; fi
		rm -f "$file" ;;
	*) exit 2 ;;
esac
FAKE
	cp "$dir/iptables" "$dir/ip6tables"
	cat >"$dir/iptables-restore" <<'FAKE'
#!/usr/bin/env bash
set -uo pipefail
echo "iptables-restore $*" >>"$FAKE_STATE/calls.log"
input=$(cat)
printf '%s\n--\n' "$input" >>"$FAKE_STATE/restore.log"
[[ ! -e $FAKE_STATE/restore-fails ]] || exit 1
table=""
while IFS= read -r line; do
	case "$line" in
		\**) table=${line#\*}; mkdir -p "$FAKE_STATE/iptables/$table" ;;
		:*) chain=${line#:}; chain=${chain%% *}; : >"$FAKE_STATE/iptables/$table/$chain" ;;
		"-A "*) rest=${line#-A }; chain=${rest%% *}; echo "${rest#* }" >>"$FAKE_STATE/iptables/$table/$chain" ;;
		COMMIT | "") ;;
		*) exit 1 ;;
	esac
done <<<"$input"
FAKE
	cat >"$dir/docker" <<'FAKE'
#!/usr/bin/env bash
echo "docker $*" >>"$FAKE_STATE/calls.log"
[[ ! -e $FAKE_STATE/docker-fails ]] || exit 1
case "$1 $2" in
	"network ls") cat "$FAKE_STATE/networks" ;;
	"network inspect")
		if [[ ${*: -1} == parking-tracker-egress ]]; then cat "$FAKE_STATE/attached" 2>/dev/null || true; else cat "$FAKE_STATE/subnets"; fi ;;
	"network disconnect") ;;
	*) exit 2 ;;
esac
FAKE
	chmod +x "$dir/iptables" "$dir/ip6tables" "$dir/iptables-restore" "$dir/docker"
}

# Runs one egress firewall scenario. A copy of pt-egress-firewall reads its resolvers, daemon.json and lock from a
# temporary folder; the fakes come first on the PATH. Docker's DOCKER-USER chain holds a rule of another application,
# raw PREROUTING one of Docker's own, the host resolver is a public address next to systemd-resolved's stub, and Docker
# reports a default-pool subnet, an IPv6 subnet and a subnet outside the fixed ranges. $1 is the body, run with the
# script sourced; the body sees $WORK and $FAKE_STATE and the helper state_digest.
egress_scenario() {
	local body=$1 work status=0
	work=$(mktemp -d)
	write_egress_fakes "$work/bin"
	sed -e "s|^readonly RESOLV_FILES=.*|readonly RESOLV_FILES=\"$work/resolv.conf $work/stub-resolv.conf\"|" \
		-e "s|^readonly DOCKER_DAEMON_CONFIG=.*|readonly DOCKER_DAEMON_CONFIG=$work/daemon.json|" \
		-e "s|^readonly INET6_FILE=.*|readonly INET6_FILE=$work/if_inet6|" \
		-e "s|^readonly LOCK_FILE=.*|readonly LOCK_FILE=$work/lock|" "$SERVER_DIR/pt-egress-firewall" >"$work/pt-egress-firewall"
	printf 'nameserver 213.186.33.99\nnameserver 2001:41d0:3:163::1\n' >"$work/resolv.conf"
	printf 'nameserver 127.0.0.53\n' >"$work/stub-resolv.conf"
	touch "$work/if_inet6"
	mkdir -p "$work/state/iptables/filter" "$work/state/iptables/raw" "$work/state/ip6tables/raw"
	echo "-s 10.9.9.9/32 -j DROP" >"$work/state/iptables/filter/DOCKER-USER"
	echo "-d 172.18.0.2/32 ! -i br-0123456789ab -j DROP" >"$work/state/iptables/raw/PREROUTING"
	printf -- '-j DOCKER-USER\n-j ufw-before-forward\n' >"$work/state/iptables/filter/FORWARD"
	printf 'aaa\nbbb\n' >"$work/state/networks"
	printf '172.18.0.0/16 fd00:1::/64 \n11.22.0.0/16 \n' >"$work/state/subnets"
	cp -r "$work/state" "$work/before"
	WORK=$work FAKE_STATE=$work/state PATH="$work/bin:$PATH" bash -c '
		set -euo pipefail
		source "$WORK/pt-egress-firewall"
		state_digest() { (cd "$FAKE_STATE" && find iptables ip6tables -type f | sort | while read -r f; do echo "== $f"; cat "$f"; done) | sha256sum; }
		eval "$1"
	' _ "$body" || status=$?
	rm -rf "$work"
	return "$status"
}

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply writes the chains and puts each jump first, before the other rules" accept egress_scenario '
	apply >/dev/null
	f=$FAKE_STATE/iptables/filter
	r=$FAKE_STATE/iptables/raw
	[[ $(sed -n 1p "$f/DOCKER-USER") == "-i pt-egress -j PT-EGRESS" ]]
	[[ $(sed -n 2p "$f/DOCKER-USER") == "-s 10.9.9.9/32 -j DROP" ]]
	[[ $(sed -n 1p "$r/PREROUTING") == "-i pt-egress -j PT-EGRESS-LOCAL" ]]
	[[ $(sed -n 2p "$r/PREROUTING") == "-d 172.18.0.2/32 ! -i br-0123456789ab -j DROP" ]]
	[[ $(cat "$FAKE_STATE/ip6tables/raw/PREROUTING") == "-i pt-egress -j DROP" ]]
	[[ $(sed -n 1p "$f/PT-EGRESS") == "-m conntrack --ctstate RELATED,ESTABLISHED -j RETURN" ]]
	[[ $(sed -n 2p "$f/PT-EGRESS") == "-d 213.186.33.99/32 -p udp --dport 53 -j RETURN" ]]
	[[ $(sed -n 3p "$f/PT-EGRESS") == "-d 213.186.33.99/32 -p tcp --dport 53 -j RETURN" ]]
	[[ $(tail -n 2 "$f/PT-EGRESS" | head -n 1) == "-p tcp --dport 443 -j RETURN" ]]
	[[ $(tail -n 1 "$f/PT-EGRESS") == "-j PT-EGRESS-DROP" ]]
	for range in 10.0.0.0/8 172.16.0.0/12 192.168.0.0/16 169.254.0.0/16 100.64.0.0/10 127.0.0.0/8 224.0.0.0/4 11.22.0.0/16 172.18.0.0/16; do
		grep -qxF -- "-d $range -j PT-EGRESS-DROP" "$f/PT-EGRESS"
	done
	[[ $(grep -c -- "--dport 53" "$f/PT-EGRESS") == 2 ]]
	if grep -qE "127\.0\.0\.53|2001:41d0|fd00:" "$f/PT-EGRESS"; then exit 1; fi
	[[ $(tail -n 1 "$f/PT-EGRESS-DROP") == "-j DROP" ]]
	[[ $(grep -c -- "--dst-type" "$r/PT-EGRESS-LOCAL") == 3 ]]
	grep -q "iptables-restore -w --noflush" "$FAKE_STATE/calls.log"
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply is idempotent and inserts the jumps only on the first run" accept egress_scenario '
	apply >/dev/null
	d=$(state_digest)
	apply >/dev/null
	[[ $d == "$(state_digest)" ]]
	[[ $(grep -c -- " -I " "$FAKE_STATE/calls.log") == 3 ]]
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply puts a displaced jump back first and keeps one copy" accept egress_scenario '
	apply >/dev/null
	iptables -t filter -I DOCKER-USER 1 -j RETURN
	iptables -t raw -A PREROUTING -i pt-egress -j PT-EGRESS-LOCAL
	apply >/dev/null
	f=$FAKE_STATE/iptables/filter
	r=$FAKE_STATE/iptables/raw
	[[ $(sed -n 1p "$f/DOCKER-USER") == "-i pt-egress -j PT-EGRESS" ]]
	[[ $(sed -n 1p "$r/PREROUTING") == "-i pt-egress -j PT-EGRESS-LOCAL" ]]
	[[ $(grep -cxF -- "-i pt-egress -j PT-EGRESS" "$f/DOCKER-USER") == 1 ]]
	[[ $(grep -cxF -- "-i pt-egress -j PT-EGRESS-LOCAL" "$r/PREROUTING") == 1 ]]
	grep -qxF -- "-j RETURN" "$f/DOCKER-USER"
	grep -qxF -- "-s 10.9.9.9/32 -j DROP" "$f/DOCKER-USER"
	grep -qxF -- "-d 172.18.0.2/32 ! -i br-0123456789ab -j DROP" "$r/PREROUTING"
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply restores what another tool flushed" accept egress_scenario '
	apply >/dev/null
	iptables -t filter -F DOCKER-USER
	iptables -t filter -F PT-EGRESS
	if (check) 2>/dev/null; then exit 1; fi
	apply >/dev/null
	check >/dev/null
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply keeps the fixed ranges when Docker cannot be asked" accept egress_scenario '
	touch "$FAKE_STATE/docker-fails"
	out=$(apply 2>&1)
	[[ $out == *"could not list the Docker networks"* ]]
	f=$FAKE_STATE/iptables/filter
	if grep -q "11.22.0.0/16" "$f/PT-EGRESS"; then exit 1; fi
	grep -qxF -- "-d 10.0.0.0/8 -j PT-EGRESS-DROP" "$f/PT-EGRESS"
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply changes nothing without Docker's DOCKER-USER chain" accept egress_scenario '
	f=$FAKE_STATE/iptables/filter
	rm "$f/DOCKER-USER"
	if (apply) 2>/dev/null; then exit 1; fi
	[[ ! -e $f/PT-EGRESS ]]
	if grep -q -e "iptables-restore" -e " -I " "$FAKE_STATE/calls.log"; then exit 1; fi
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply inserts no jump when iptables-restore fails" accept egress_scenario '
	touch "$FAKE_STATE/restore-fails"
	if (apply) 2>/dev/null; then exit 1; fi
	if grep -q " -I " "$FAKE_STATE/calls.log"; then exit 1; fi
	cmp "$FAKE_STATE/iptables/filter/DOCKER-USER" "$WORK/before/iptables/filter/DOCKER-USER"
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "check fails before apply and when the IPv6 drop is gone" accept egress_scenario '
	if (check) 2>/dev/null; then exit 1; fi
	apply >/dev/null
	check >/dev/null
	ip6tables -t raw -D PREROUTING -i pt-egress -j DROP
	if (check) 2>/dev/null; then exit 1; fi
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "remove deletes the chains and jumps only, twice in a row" accept egress_scenario '
	apply >/dev/null
	remove >/dev/null
	[[ -z $(find "$FAKE_STATE" -name "PT-EGRESS*") ]]
	cmp "$FAKE_STATE/iptables/filter/DOCKER-USER" "$WORK/before/iptables/filter/DOCKER-USER"
	cmp "$FAKE_STATE/iptables/raw/PREROUTING" "$WORK/before/iptables/raw/PREROUTING"
	[[ ! -s $FAKE_STATE/ip6tables/raw/PREROUTING ]]
	remove >/dev/null
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply adds nothing outside its chains but jumps on pt-egress" accept egress_scenario '
	apply >/dev/null
	cd "$FAKE_STATE"
	for file in $(find iptables ip6tables -type f ! -name "PT-EGRESS*"); do
		[[ $(grep -v -- "^-i pt-egress -j " "$file" || true) == "$(cat "$WORK/before/$file" 2>/dev/null || true)" ]]
	done
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "a failed apply disconnects every container attached to the egress network" accept egress_scenario '
	printf "abc123 def456\n" >"$FAKE_STATE/attached"
	touch "$FAKE_STATE/restore-fails"
	if (apply_or_isolate) 2>/dev/null; then exit 1; fi
	grep -qxF "docker network disconnect -f parking-tracker-egress abc123" "$FAKE_STATE/calls.log"
	grep -qxF "docker network disconnect -f parking-tracker-egress def456" "$FAKE_STATE/calls.log"
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "a successful apply disconnects nothing" accept egress_scenario '
	printf "abc123\n" >"$FAKE_STATE/attached"
	apply_or_isolate >/dev/null
	if grep -q "network disconnect" "$FAKE_STATE/calls.log"; then exit 1; fi
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply and check fail when a ufw chain comes before DOCKER-USER in FORWARD" accept egress_scenario '
	printf -- "-j ufw-before-forward\n-j DOCKER-USER\n" >"$FAKE_STATE/iptables/filter/FORWARD"
	if (apply) 2>/dev/null; then exit 1; fi
	if (check) 2>/dev/null; then exit 1; fi
	printf -- "-j DOCKER-USER\n-j ufw-before-forward\n" >"$FAKE_STATE/iptables/filter/FORWARD"
	apply >/dev/null
	check >/dev/null
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "check fails when a chain of the firewall was emptied" accept egress_scenario '
	apply >/dev/null
	for chain in "raw PT-EGRESS-LOCAL" "filter PT-EGRESS-DROP" "filter PT-EGRESS"; do
		iptables -t "${chain% *}" -F "${chain#* }"
		if (check) 2>/dev/null; then exit 1; fi
		apply >/dev/null
		check >/dev/null
	done
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply and check warn about missing resolvers and still succeed" accept egress_scenario '
	: >"$WORK/resolv.conf"
	out=$(apply 2>&1)
	[[ $out == *"no non-loopback IPv4 resolver"* ]]
	out=$(check 2>&1)
	[[ $out == *"no non-loopback IPv4 resolver"* ]]
	[[ $(grep -c -- "--dport 53" "$FAKE_STATE/iptables/filter/PT-EGRESS" || true) == 0 ]]
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply and check skip the IPv6 drop with a notice when the kernel has no IPv6" accept egress_scenario '
	rm "$WORK/if_inet6"
	out=$(apply 2>&1)
	[[ $out == *"the kernel has no IPv6"* ]]
	[[ ! -s $FAKE_STATE/ip6tables/raw/PREROUTING ]]
	out=$(check 2>&1)
	[[ $out == *"the kernel has no IPv6"* ]]
'

# shellcheck disable=SC2016 # the body is evaluated later, inside the scenario
check "apply and check skip the IPv6 drop with a notice when ip6tables has no raw table" accept egress_scenario '
	touch "$FAKE_STATE/ip6-disabled"
	out=$(apply 2>&1)
	[[ $out == *"IPv6 is disabled"* ]]
	out=$(check 2>&1)
	[[ $out == *"IPv6 is disabled"* ]]
'

check "pt-egress-firewall refuses no command" refuse bash "$SERVER_DIR/pt-egress-firewall"
check "pt-egress-firewall refuses an unknown command" refuse bash "$SERVER_DIR/pt-egress-firewall" drop
check "pt-egress-firewall refuses a command with an argument" refuse bash "$SERVER_DIR/pt-egress-firewall" apply now

provision_and_firewall_name_the_same_bridge() {
	grep -q '^readonly EGRESS_BRIDGE=pt-egress$' "$SERVER_DIR/provision.sh" &&
		grep -q '^readonly BRIDGE=pt-egress$' "$SERVER_DIR/pt-egress-firewall"
}
check "provision.sh and pt-egress-firewall name the same bridge" accept provision_and_firewall_name_the_same_bridge

# $1 is the state of the network (missing, or what `docker network inspect` prints), $2 what the script must do: creates
# (one `docker network create` with the exact arguments), keeps (no create) or refuses.
provision_egress_network_scenario() {
	local state=$1 expectation=$2 work status=0
	work=$(mktemp -d)
	provision_copy "$work"
	if [[ $state != missing ]]; then printf '%s\n' "$state" >"$work/network"; fi
	bash -c '
		set -euo pipefail
		source "$1/provision.sh"
		work=$1
		docker() {
			echo "$*" >>"$work/docker.log"
			if [[ $1 == network && $2 == inspect ]]; then cat "$work/network"; fi
		}
		if [[ $2 == refuses ]]; then
			if (ensure_egress_network) >/dev/null 2>&1; then exit 1; fi
			! grep -q "network create" "$work/docker.log"
		else
			ensure_egress_network >/dev/null
			if [[ $2 == creates ]]; then
				grep -qxF "network create --driver bridge --ipv6=false --opt com.docker.network.bridge.name=pt-egress --label be.parkingtracker.purpose=egress parking-tracker-egress" "$work/docker.log"
			else
				! grep -q "network create" "$work/docker.log"
			fi
		fi
	' _ "$work" "$expectation" || status=$?
	rm -rf "$work"
	return "$status"
}
check "provision.sh creates the egress network on the pt-egress bridge without IPv6 when it is missing" accept provision_egress_network_scenario missing creates
check "provision.sh keeps an egress network that has the right bridge" accept provision_egress_network_scenario "pt-egress false false bridge" keeps
check "provision.sh refuses an egress network without the bridge name" accept provision_egress_network_scenario "<no value> false false bridge" refuses
check "provision.sh refuses an egress network with IPv6" accept provision_egress_network_scenario "pt-egress true false bridge" refuses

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
