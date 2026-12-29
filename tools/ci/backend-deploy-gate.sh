#!/usr/bin/env bash
# Holds the APK release until the server runs the same commit, so that a new app never meets an old server (ADR-0043).
# Two checks, in this order:
#   1. re-run guard: fails when a release newer than v1.0.<RUN_NUMBER> exists, so that --latest never moves back to an
#      older APK;
#   2. deploy gate: finds the backend.yml push run of COMMIT on main (latest attempt), waits through a grace period while
#      none exists, polls while it is queued, in progress or waiting, then passes only when its job "Deploy to the server"
#      concluded success. A skipped, cancelled or failed deploy, a missing run and a timeout all fail.
#
# Usage: backend-deploy-gate.sh
#   needs GH_TOKEN, GH_REPO, COMMIT and RUN_NUMBER; the GitHub CLI; the token needs actions: read
#   optional GRACE_SECONDS (300), BUDGET_SECONDS (2400), POLL_SECONDS (30) and RETRY_SECONDS (5); the time the gh calls
#   take counts in the two budgets
# Every failure is reported as a ::error:: line on stderr.
set -euo pipefail

GUARD_NAME="backend-deploy-gate.sh"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=tools/ci/common.sh
. "$here/common.sh"

DEPLOY_JOB="Deploy to the server"
RETRY_HINT="Deploys are refused 02:30-05:00 Brussels time: re-run the backend deploy job after 05:00, then re-run this job."

[[ -n "${GH_TOKEN:-}" ]] || fail "GH_TOKEN must be set." 2
[[ -n "${GH_REPO:-}" ]] || fail "GH_REPO must be set." 2
[[ -n "${COMMIT:-}" ]] || fail "COMMIT must be set." 2
[[ "${RUN_NUMBER:-}" =~ ^[0-9]+$ ]] || fail "RUN_NUMBER must be a number." 2

grace_seconds="${GRACE_SECONDS:-300}"
budget_seconds="${BUDGET_SECONDS:-2400}"
poll_seconds="${POLL_SECONDS:-30}"
retry_seconds="${RETRY_SECONDS:-5}"

# Runs gh api, retrying twice after a failure so that one network blip or rate limit does not end the wait:
# gh_api <what it reads> <gh api arguments>. Its output goes to standard output.
gh_api() {
  local what="$1" attempt
  shift
  for attempt in 1 2 3; do
    if gh api "$@"; then
      return 0
    fi
    [[ "$attempt" -lt 3 ]] && sleep "$retry_seconds"
  done
  fail "Reading $what failed after 3 attempts."
}

# Prints "<id> <status> <conclusion>" of the newest backend.yml push run of the commit on main, or nothing.
find_backend_run() {
  gh_api "the backend.yml runs" "repos/${GH_REPO}/actions/workflows/backend.yml/runs?head_sha=${COMMIT}&event=push&branch=main" \
    --jq '.workflow_runs | sort_by(.created_at) | reverse | .[0] // empty | "\(.id) \(.status) \(.conclusion // "-")"'
}

# Prints the conclusion of the deploy job of a run (latest attempt), or "none" when the run has no such job.
deploy_conclusion() {
  local run_id="$1"
  gh_api "the jobs of backend run $run_id" "repos/${GH_REPO}/actions/runs/${run_id}/jobs?filter=latest" \
    --jq ".jobs | map(select(.name == \"${DEPLOY_JOB}\")) | .[0].conclusion // \"none\""
}

refuse_newer_release() {
  local tags tag number
  tags="$(gh release list --exclude-drafts --limit 100 --json tagName --jq '.[].tagName')" \
    || fail "gh release list failed."
  while IFS= read -r tag; do
    if [[ "$tag" =~ ^v1\.0\.([0-9]+)$ ]]; then
      number="${BASH_REMATCH[1]}"
      if [[ "$((10#$number))" -gt "$((10#$RUN_NUMBER))" ]]; then
        fail "Release $tag is newer than v1.0.${RUN_NUMBER}; publishing would move --latest back to an older APK. Do not re-run this job."
      fi
    fi
  done <<< "$tags"
}

# Waits for a run to exist and to finish; sets run_id and run_conclusion. SECONDS counts the time of the gh calls too.
wait_for_backend_run() {
  local line status
  SECONDS=0
  run_id=""
  run_conclusion=""
  while true; do
    line="$(find_backend_run)"
    if [[ -n "$line" ]]; then
      read -r run_id status run_conclusion <<< "$line"
      case "$status" in
        completed) return 0 ;;
        queued | in_progress | waiting | pending | requested)
          echo "Backend run $run_id is $status; waiting." ;;
        *) fail "Backend run $run_id has the unexpected status '$status'." ;;
      esac
      if [[ "$SECONDS" -ge "$budget_seconds" ]]; then
        fail "Backend run $run_id did not finish within ${budget_seconds}s. $RETRY_HINT"
      fi
    else
      echo "No backend.yml run of ${COMMIT} yet; waiting."
      if [[ "$SECONDS" -ge "$grace_seconds" ]]; then
        fail "No backend.yml push run exists for ${COMMIT} after ${grace_seconds}s, so the server was not deployed. Check that the backend workflow ran for this commit, then re-run this job."
      fi
    fi
    sleep "$poll_seconds"
  done
}

refuse_newer_release
wait_for_backend_run

deploy="$(deploy_conclusion "$run_id")"
if [[ "$deploy" == "cancelled" || "$run_conclusion" == "cancelled" ]]; then
  fail "The backend deploy of ${COMMIT} (run $run_id) was cancelled, normally because a newer push replaced it. Release the newer commit instead; do not re-run this job."
fi
if [[ "$deploy" != "success" ]]; then
  fail "The job '${DEPLOY_JOB}' of backend run $run_id ended '${deploy}' (run conclusion '${run_conclusion}'), so the server does not run ${COMMIT}. $RETRY_HINT"
fi
echo "The server runs ${COMMIT} (backend run $run_id); the release may proceed."
