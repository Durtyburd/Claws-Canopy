"""Replay production step receipt logic against a fake clock and voices, in memory.

Run with python -B Tools/Multiplayer/test_step_transitions.py (PowerShell 7).
Neither a transport nor an audio device is exercised by this harness.
"""
from pathlib import Path
import subprocess
import unittest


HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[1] / "Assets/Scripts/Prototype/PrototypeHuntTarget.Steps.cs"

# Keep the actual method bodies. Supply the two opt-in switches to the isolated
# source, without editing the project or loading any Unity/Mirror assemblies.
SCRIPT = r"""
$ErrorActionPreference = 'Stop'
$source = Get-Content -Raw -LiteralPath '../../Assets/Scripts/Prototype/PrototypeHuntTarget.Steps.cs'
$test = Get-Content -Raw -LiteralPath 'step_transition_harness.cs'
$flags = 'System.Environment.GetCommandLineArgs()'
if ($source.Split([string[]]@($flags), [StringSplitOptions]::None).Count -ne 2) {
    throw 'Expected exactly one preview argument reader'
}
$source = $source.Replace($flags, 'new string[] { "-csdev", "-cs-dino-steps" }')
$code = "#define UNITY_STANDALONE_WIN`n#define DEVELOPMENT_BUILD`n" + $source + "`n" + $test
Add-Type -TypeDefinition $code -Language CSharp
[ClawCanopy.Prototype.PrototypeHuntTarget]::Replay()
"""


class StepTransitions(unittest.TestCase):
    def test_extracted_steps(self):
        self.assertTrue(SOURCE.is_file(), SOURCE)
        run = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", SCRIPT],
                             cwd=HERE, capture_output=True, text=True, timeout=45)
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertIn("PASS", run.stdout)
        print(run.stdout.strip())


if __name__ == "__main__":
    unittest.main()
