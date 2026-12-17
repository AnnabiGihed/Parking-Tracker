"""Tests of tools/ci/apk-sqlite-guard.sh: it fails when the APK or the built assemblies hold the SQLite stack of the removed device database.

Run: python -m unittest discover -s tools/ci/tests -v
Needs bash and unzip (the CI runner has both; on Windows, Git Bash).
"""

from __future__ import annotations

import os
import shutil
import subprocess
import tempfile
import unittest
import zipfile
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[1] / "apk-sqlite-guard.sh"
CLEAN_ENTRIES = ["AndroidManifest.xml", "classes.dex", "lib/arm64-v8a/libmonodroid.so", "assemblies/ParkingTracker.App.dll"]
CLEAN_ASSEMBLY = b"MZ\x90\x00 an assembly with a method named SignIn and the text Parking Tracker"


def find_bash() -> str:
    """Finds a bash that understands the paths of the script; on Windows the one of Git, not the WSL launcher on the path."""
    if os.name == "nt":
        for root in (os.environ.get("ProgramFiles"), os.environ.get("ProgramFiles(x86)")):
            candidate = Path(root or "") / "Git" / "bin" / "bash.exe"
            if root and candidate.is_file():
                return str(candidate)
    return shutil.which("bash") or "bash"


BASH = find_bash()


def run_guard(*paths: Path) -> subprocess.CompletedProcess[str]:
    """Runs the script; the paths go to bash with forward slashes so that Git Bash accepts them on Windows."""
    return subprocess.run(
        [BASH, SCRIPT.as_posix(), *(path.as_posix() for path in paths)],
        capture_output=True,
        text=True,
        check=False,
    )


class ApkSqliteGuardTests(unittest.TestCase):
    """The exit codes of the guard."""

    def setUp(self) -> None:
        """Gives each test an empty folder to build a fake APK and a fake assembly folder in."""
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.folder = Path(self._temp.name)
        self.assemblies = self.folder / "assemblies"
        self.assemblies.mkdir()

    def make_apk(self, entries: list[str]) -> Path:
        """Writes a fake APK (a zip file) that holds one small entry per name."""
        apk = self.folder / "ParkingTracker.apk"
        with zipfile.ZipFile(apk, "w") as archive:
            for name in entries:
                archive.writestr(name, b"x")
        return apk

    def write_assembly(self, content: bytes, name: str = "ParkingTracker.App.dll") -> None:
        """Writes a fake assembly with the given bytes into the assembly folder."""
        (self.assemblies / name).write_bytes(content)

    def test_clean_apk_passes_and_prints_its_size(self) -> None:
        """An APK without a SQLite entry passes, and the size is in the output."""
        result = run_guard(self.make_apk(CLEAN_ENTRIES))

        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("APK size:", result.stdout)

    def test_sqlite_net_assembly_entry_fails(self) -> None:
        """A loose sqlite-net assembly in the APK fails the guard."""
        result = run_guard(self.make_apk([*CLEAN_ENTRIES, "assemblies/SQLite-net.dll"]))

        self.assertEqual(1, result.returncode)
        self.assertIn("SQLite-net.dll", result.stderr)

    def test_native_sqlite_library_entry_fails(self) -> None:
        """The native SQLite library of the SQLitePCLRaw bundle fails the guard, in any case."""
        result = run_guard(self.make_apk([*CLEAN_ENTRIES, "lib/arm64-v8a/libe_sqlite3.so"]))

        self.assertEqual(1, result.returncode)
        self.assertIn("libe_sqlite3.so", result.stderr)

    def test_clean_assemblies_pass(self) -> None:
        """Built assemblies without a SQLite name pass."""
        self.write_assembly(CLEAN_ASSEMBLY)

        result = run_guard(self.make_apk(CLEAN_ENTRIES), self.assemblies)

        self.assertEqual(0, result.returncode, result.stderr)

    def test_sqlite_assembly_in_the_build_fails(self) -> None:
        """A SQLitePCLRaw assembly in the build output fails the guard."""
        self.write_assembly(CLEAN_ASSEMBLY)
        self.write_assembly(b"MZ", "SQLitePCLRaw.core.dll")

        result = run_guard(self.make_apk(CLEAN_ENTRIES), self.assemblies)

        self.assertEqual(1, result.returncode)
        self.assertIn("SQLitePCLRaw.core.dll", result.stderr)

    def test_reference_to_sqlite_net_in_our_assembly_fails(self) -> None:
        """An assembly of ours that still refers to sqlite-net fails the guard."""
        self.write_assembly(CLEAN_ASSEMBLY + b"\x00SQLite-net\x00")

        result = run_guard(self.make_apk(CLEAN_ENTRIES), self.assemblies)

        self.assertEqual(1, result.returncode)
        self.assertIn("refers to the SQLite stack", result.stderr)

    def test_assembly_folder_without_our_assemblies_fails(self) -> None:
        """A folder that holds no ParkingTracker assembly fails: the guard would check nothing."""
        self.write_assembly(CLEAN_ASSEMBLY, "Other.dll")

        result = run_guard(self.make_apk(CLEAN_ENTRIES), self.assemblies)

        self.assertEqual(1, result.returncode)

    def test_missing_apk_fails(self) -> None:
        """An APK path that does not exist fails."""
        result = run_guard(self.folder / "missing.apk")

        self.assertEqual(1, result.returncode)

    def test_missing_assembly_directory_fails(self) -> None:
        """An assembly directory that does not exist fails."""
        result = run_guard(self.make_apk(CLEAN_ENTRIES), self.folder / "missing")

        self.assertEqual(1, result.returncode)
        self.assertIn("does not exist", result.stderr)

    def test_apk_without_entries_fails(self) -> None:
        """An APK with no entries fails: the guard would check nothing."""
        result = run_guard(self.make_apk([]))

        self.assertEqual(1, result.returncode)

    def test_too_many_arguments_is_a_usage_error(self) -> None:
        """Three arguments are a usage error and exit with 2."""
        apk = self.make_apk(CLEAN_ENTRIES)

        result = run_guard(apk, self.assemblies, self.folder)

        self.assertEqual(2, result.returncode)

    def test_no_arguments_is_a_usage_error(self) -> None:
        """Without arguments the guard reports its usage and exits with 2."""
        result = run_guard()

        self.assertEqual(2, result.returncode)


if __name__ == "__main__":
    unittest.main()
