#!/usr/bin/env bash
# Fails when the Release APK carries the SQLite stack of the removed device database (ADR-0043): the phone keeps no
# database, so sqlite-net-pcl, SQLitePCLRaw and the native SQLite library must not ship. It also prints the APK size, so
# that the size of every build is in the log (the budget check of test/ParkingTracker.E2E.Tests compares two APKs).
#
# It reads two places, because .NET for Android packs the managed assemblies into a store that the entry list does not
# name: the entry names of the APK (native libraries, loose assemblies) and, when given, the managed assemblies that the
# build wrote before packing (the obj/Release directory the test-hooks guard also reads).
#
# Usage: apk-sqlite-guard.sh <apk> [<directory-with-the-built-assemblies>]
# Exit codes: 0 no SQLite component found; 1 a component is in the APK or the assemblies, the APK has no entries or the
#   directory holds no ParkingTracker assembly (the guard would check nothing) or a path does not exist; 2 wrong arguments.
# Every failure is reported as a ::error:: line on stderr. Tested by tools/ci/tests/test_apk_sqlite_guard.py.
set -euo pipefail

GUARD_NAME="apk-sqlite-guard.sh"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=tools/ci/common.sh
. "$here/common.sh"

[[ "$#" -eq 1 || "$#" -eq 2 ]] || fail "Usage: $0 <apk> [<directory-with-the-built-assemblies>]" 2
apk="$1"
[[ -f "$apk" ]] || fail "APK '$apk' does not exist."

# The names that identify the stack, case-insensitive: the sqlite-net assembly, the SQLitePCLRaw bundle and its native library.
pattern='sqlite-net|sqlitepclraw|e_sqlite3'

size_bytes="$(wc -c < "$apk" | tr -d '[:space:]')"
echo "APK size: ${size_bytes} bytes ($(( size_bytes / 1024 / 1024 )) MiB), $(basename "$apk")"

entries="$(unzip -Z1 "$apk")" || fail "'$apk' is not a readable APK."
[[ -n "$entries" ]] || fail "'$apk' has no entries; the guard would pass without checking anything."

found=0
# grep -c does not exit on a match count of zero under set -e when its status is tested, so the lists are filtered with here-strings.
if hits="$(grep -iE "$pattern" <<< "$entries")"; then
  echo "::error::${GUARD_NAME}: the APK holds SQLite entries:" >&2
  echo "$hits" >&2
  found=1
fi

if [[ "$#" -eq 2 ]]; then
  [[ -d "$2" ]] || fail "Directory '$2' does not exist."
  mapfile -t assemblies < <(find "$2" -name '*.dll' -type f | sort)
  parking_count="$(printf '%s\n' "${assemblies[@]:-}" | grep -c 'ParkingTracker' || true)"
  [[ "$parking_count" -gt 0 ]] || fail "No ParkingTracker assembly found in '$2'; the guard would pass without checking anything."
  for assembly in "${assemblies[@]}"; do
    if grep -iqE "$pattern" <<< "$(basename "$assembly")"; then
      echo "::error::${GUARD_NAME}: the build holds the assembly $assembly" >&2
      found=1
    elif [[ "$(basename "$assembly")" == ParkingTracker*.dll ]] && LC_ALL=C grep -qaiE 'sqlite-net|sqlitepclraw' "$assembly"; then
      echo "::error::${GUARD_NAME}: $assembly refers to the SQLite stack" >&2
      found=1
    fi
  done
fi

[[ "$found" -eq 0 ]] || fail "The Release APK contains the SQLite stack of the removed device database (ADR-0043)."
echo "No SQLite component in the APK entries${2:+ or in the built assemblies}."
