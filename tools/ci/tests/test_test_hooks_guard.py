"""Tests of tools/ci/test-hooks-guard.sh: it fails when a scanned assembly holds the session test hooks, in UTF-8 or UTF-16LE.

Run: python -m unittest discover -s tools/ci/tests -v
Needs bash (the CI runner has it; on Windows, Git Bash).
"""

from __future__ import annotations

import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[1] / "test-hooks-guard.sh"


def find_bash() -> str:
    """Finds a bash that understands the paths of the script; on Windows the one of Git, not the WSL launcher on the path."""
    if os.name == "nt":
        for root in (os.environ.get("ProgramFiles"), os.environ.get("ProgramFiles(x86)")):
            candidate = Path(root or "") / "Git" / "bin" / "bash.exe"
            if root and candidate.is_file():
                return str(candidate)
    return shutil.which("bash") or "bash"


BASH = find_bash()
CLEAN = b"MZ\x90\x00 an assembly with a method named SignIn and the text Parking Tracker"


def run_guard(directory: Path) -> subprocess.CompletedProcess[str]:
    """Runs the script on a folder; the paths go to bash with forward slashes so that Git Bash accepts them on Windows."""
    return subprocess.run(
        [BASH, SCRIPT.as_posix(), directory.as_posix()],
        capture_output=True,
        text=True,
        check=False,
    )


class TestHooksGuardTests(unittest.TestCase):
    """The exit codes of the guard."""

    def setUp(self) -> None:
        """Gives each test an empty folder to build a fake assembly folder in."""
        self._temp = tempfile.TemporaryDirectory()
        self.addCleanup(self._temp.cleanup)
        self.folder = Path(self._temp.name)

    def write_assembly(self, content: bytes, name: str = "ParkingTracker.App.dll") -> None:
        """Writes a fake assembly with the given bytes into the folder."""
        (self.folder / name).write_bytes(content)

    def test_clean_assembly_passes(self) -> None:
        """An assembly without a hook name passes."""
        self.write_assembly(CLEAN)

        result = run_guard(self.folder)

        self.assertEqual(0, result.returncode, result.stderr)

    def test_hook_name_in_utf8_fails(self) -> None:
        """A hook name stored as UTF-8 (a method or type name) fails the guard."""
        self.write_assembly(CLEAN + b"\x00seedSession\x00")

        result = run_guard(self.folder)

        self.assertEqual(1, result.returncode)
        self.assertIn("seedSession", result.stderr)

    def test_hook_name_in_utf16le_fails(self) -> None:
        """A hook name stored as UTF-16LE (a string literal) fails the guard."""
        self.write_assembly(CLEAN + b"\x00" + "seedSession".encode("utf-16-le") + b"\x00")

        result = run_guard(self.folder)

        self.assertEqual(1, result.returncode)
        self.assertIn("seedSession", result.stderr)

    def test_hook_in_a_nested_assembly_fails(self) -> None:
        """A hook in an assembly in a sub-folder fails the guard."""
        nested = self.folder / "net10.0-android" / "linked"
        nested.mkdir(parents=True)
        (nested / "ParkingTracker.ViewModels.dll").write_bytes(CLEAN + b"SessionTestHooks")

        result = run_guard(self.folder)

        self.assertEqual(1, result.returncode)

    def test_folder_without_a_parking_tracker_assembly_fails(self) -> None:
        """A folder with no ParkingTracker assembly fails, because nothing was checked."""
        self.write_assembly(CLEAN, name="Other.dll")

        result = run_guard(self.folder)

        self.assertEqual(1, result.returncode)
        self.assertIn("No ParkingTracker assembly", result.stderr)

    def test_missing_folder_fails(self) -> None:
        """A folder that does not exist fails."""
        result = run_guard(self.folder / "does-not-exist")

        self.assertEqual(1, result.returncode)

    def test_wrong_arguments_exit_with_two(self) -> None:
        """A call without the folder argument exits with 2."""
        result = subprocess.run([BASH, SCRIPT.as_posix()], capture_output=True, text=True, check=False)

        self.assertEqual(2, result.returncode)


if __name__ == "__main__":
    unittest.main()
