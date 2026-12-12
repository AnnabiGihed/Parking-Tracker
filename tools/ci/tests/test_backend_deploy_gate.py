"""Tests of tools/ci/backend-deploy-gate.sh with a fake GitHub CLI: the gate passes only after a successful deploy job.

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

SCRIPT = Path(__file__).resolve().parents[1] / "backend-deploy-gate.sh"

# The fake gh answers from files: one line per call of "api .../runs?" (the last line repeats), the deploy conclusion for
# "api .../jobs" and the tags for "release list".
FAKE_GH = """#!/usr/bin/env bash
if [[ "$1" == "release" ]]; then cat "$FAKE_DIR/tags"; exit 0; fi
left="$(cat "$FAKE_DIR/failures" 2>/dev/null || echo 0)"
if [[ "$left" -gt 0 ]]; then echo $((left - 1)) > "$FAKE_DIR/failures"; exit 1; fi
if [[ "$2" == *"/jobs"* ]]; then cat "$FAKE_DIR/job"; exit 0; fi
n="$(cat "$FAKE_DIR/calls" 2>/dev/null || echo 0)"
total="$(wc -l < "$FAKE_DIR/runs")"
n=$((n + 1)); echo "$n" > "$FAKE_DIR/calls"
[[ "$n" -gt "$total" ]] && n="$total"
[[ "$total" -eq 0 ]] && exit 0
sed -n "${n}p" "$FAKE_DIR/runs"
"""


def find_bash() -> str:
    """Finds a bash that understands the paths of the script; on Windows the one of Git, not the WSL launcher on the path."""
    if os.name == "nt":
        for root in (os.environ.get("ProgramFiles"), os.environ.get("ProgramFiles(x86)")):
            candidate = Path(root or "") / "Git" / "bin" / "bash.exe"
            if root and candidate.is_file():
                return str(candidate)
    return shutil.which("bash") or "bash"


BASH = find_bash()


class BackendDeployGateTests(unittest.TestCase):
    """Runs the script against a fake gh and checks the exit code and the message."""

    def setUp(self) -> None:
        self.dir = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.dir, True)
        gh = self.dir / "gh"
        gh.write_bytes(FAKE_GH.encode().replace(b"\r\n", b"\n"))
        gh.chmod(0o755)

    def run_gate(
        self, runs: list[str], job: str = "success", tags: str = "v1.0.5\n", failures: int = 0
    ) -> subprocess.CompletedProcess[str]:
        """Runs the gate with the given sequence of run lines, deploy conclusion and existing release tags."""
        (self.dir / "runs").write_text("".join(f"{line}\n" for line in runs), newline="\n")
        (self.dir / "job").write_text(f"{job}\n", newline="\n")
        (self.dir / "tags").write_text(tags, newline="\n")
        (self.dir / "failures").write_text(f"{failures}\n", newline="\n")
        env = dict(
            os.environ,
            PATH=f"{self.dir.as_posix()}{os.pathsep}{os.environ['PATH']}",
            FAKE_DIR=self.dir.as_posix(),
            GH_TOKEN="x",
            GH_REPO="owner/repo",
            COMMIT="abc123",
            RUN_NUMBER="10",
            GRACE_SECONDS="2",
            BUDGET_SECONDS="3",
            POLL_SECONDS="0",
            RETRY_SECONDS="0",
        )
        return subprocess.run([BASH, SCRIPT.as_posix()], capture_output=True, text=True, check=False, env=env)

    def test_passes_after_a_successful_deploy(self) -> None:
        result = self.run_gate(["7 completed success"])
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_waits_for_a_run_that_is_still_going(self) -> None:
        result = self.run_gate(["7 queued -", "7 in_progress -", "7 completed success"])
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_waits_through_the_grace_period_for_a_late_run(self) -> None:
        result = self.run_gate(["", "7 completed success"])
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_fails_when_no_run_ever_appears(self) -> None:
        result = self.run_gate([])
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("No backend.yml push run", result.stderr)

    def test_fails_on_timeout_while_the_run_is_in_progress(self) -> None:
        result = self.run_gate(["7 in_progress -"])
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("did not finish", result.stderr)

    def test_fails_when_the_deploy_is_skipped(self) -> None:
        result = self.run_gate(["7 completed success"], job="skipped")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("05:00", result.stderr)

    def test_fails_when_the_deploy_failed_or_was_cancelled(self) -> None:
        for conclusion in ("failure", "none"):
            with self.subTest(conclusion=conclusion):
                result = self.run_gate(["7 completed failure"], job=conclusion)
                self.assertNotEqual(result.returncode, 0)

    def test_retries_a_failed_api_call(self) -> None:
        result = self.run_gate(["7 completed success"], failures=2)
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_fails_when_the_api_keeps_failing(self) -> None:
        result = self.run_gate(["7 completed success"], failures=3)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("after 3 attempts", result.stderr)

    def test_a_cancelled_deploy_says_a_newer_push_replaced_it(self) -> None:
        result = self.run_gate(["7 completed cancelled"], job="cancelled")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("newer push", result.stderr)

    def test_compares_tag_numbers_in_base_ten(self) -> None:
        result = self.run_gate(["7 completed success"], tags="v1.0.08\n")
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_refuses_when_a_newer_release_exists(self) -> None:
        result = self.run_gate(["7 completed success"], tags="v1.0.11\nv1.0.5\n")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("v1.0.11", result.stderr)


if __name__ == "__main__":
    unittest.main()
