"""Synthetic ground controller regression for the extracted TreeCover partial."""
from pathlib import Path
import shutil
import subprocess
import unittest

from test_defensive_gaze import source


def fixture():
    host = source()
    # Drop small horizontal requests instead of letting the ideal flat motor
    # slide them through. Capture vertical demand before GroundMove zeroes it.
    hook = "GroundMove(request);"
    assert host.count(hook) == 1
    return host.replace(hook, "CoverMotor(request);") + "\n" + Path(
        __file__).with_name("CoverStrideTests.cs").read_text()


class CoverStride(unittest.TestCase):
    def test_cover_stride(self):
        shell = shutil.which("pwsh")
        self.assertIsNotNone(shell, "PowerShell 7 required")
        cmd = """$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.GazeTests]::RunCoverStride()"""
        result = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-Command", cmd],
                                input=fixture(), capture_output=True, encoding="utf-8", timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr + result.stdout)
        self.assertIn("PASS cover stride", result.stdout)
        print(result.stdout.strip())


if __name__ == "__main__":
    unittest.main()
