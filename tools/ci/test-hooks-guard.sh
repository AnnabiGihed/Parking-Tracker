#!/usr/bin/env bash
# Fails when the assemblies of the Release build contain the session test hooks (ptTest.seedSession and the types behind them).
# They sign a phone in without Google, so they must exist only in the test-hooks APK that is installed on emulators
# (docs/architecture-v2.md section 5.9). The check reads the managed assemblies before they are packed into the APK, because
# the packed ones are compressed. A .NET assembly keeps method and type names as UTF-8 and string literals as UTF-16.
#
# Scope: it scans only the host project's obj/Release (the directory the workflow passes), because the hook types live only
# in ParkingTracker.App; the other ParkingTracker assemblies in that folder are scanned as well and must be clean too.
#
# Usage: test-hooks-guard.sh <directory-with-the-built-assemblies>
#   for example the obj/Release directory of the host project, after `dotnet publish ... -c Release`
# Exit codes: 0 no hook found; 1 a hook name is in an assembly, no ParkingTracker assembly was found (the guard would check
#   nothing) or the directory does not exist; 2 wrong arguments.
# Every failure is reported as a ::error:: line on stderr. Tested by tools/ci/tests/test_test_hooks_guard.py.
set -euo pipefail

GUARD_NAME="test-hooks-guard.sh"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=tools/ci/common.sh
. "$here/common.sh"

[[ "$#" -eq 1 ]] || fail "Usage: $0 <directory-with-the-built-assemblies>" 2
[[ -d "$1" ]] || fail "Directory '$1' does not exist."

mapfile -t assemblies < <(find "$1" -name 'ParkingTracker*.dll' -type f | sort)
[[ "${#assemblies[@]}" -gt 0 ]] || fail "No ParkingTracker assembly found in '$1'; the guard would pass without checking anything."

# The name as a pattern for its UTF-16LE form: every character followed by any byte (the zero byte), so that this script
# holds no text that matches itself in a build output.
utf16_pattern() {
  local name="$1"
  printf '%s' "$name" | sed 's/./&./g'
}

found=0
for assembly in "${assemblies[@]}"; do
  for name in seedSession SessionTestHooks clearSession setClientConfig; do
    if LC_ALL=C grep -qaF "$name" "$assembly" || LC_ALL=C grep -qaE "$(utf16_pattern "$name")" "$assembly"; then
      echo "::error::${GUARD_NAME}: '$name' is in $assembly" >&2
      found=1
    fi
  done
done

[[ "$found" -eq 0 ]] || fail "The Release build contains the session test hooks."
echo "No session test hook in ${#assemblies[@]} assemblies."
