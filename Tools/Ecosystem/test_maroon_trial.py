"""Exercise Windows development branches in memory with serialized terrain."""
import shutil
import subprocess
import unittest
from pathlib import Path
from test_maroon import program


class Trial(unittest.TestCase):
    def test_trial(self):
        source = "#define UNITY_STANDALONE_WIN\n" + program()
        # Enable Windows diagnostics only in the two classes under test.
        pos = source.index("class ForestHabitat")
        source = source[:pos].replace("#if UNITY_STANDALONE_WIN", "#if false") + source[pos:]
        begin = source.index("            foreach(float range in new[]{.82f,1.64f,2.46f})")
        end = source.index("        public static void Run()", begin)
        fixture = Path(__file__).with_name("MaroonTrialTests.cs").read_text()
        source = source[:begin] + fixture + "\n" + source[end:]
        source = source.replace("public static class Maroon\n", "public static partial class Maroon\n")
        cmd = """$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.Maroon]::Run()"""
        result = subprocess.run([shutil.which("pwsh"), "-NoProfile", "-NonInteractive", "-Command", cmd],
                                input=source, text=True, capture_output=True, timeout=60)
        print(result.stdout)
        self.assertEqual(result.returncode, 0, result.stderr[:1600])
        self.assertEqual(result.stdout.count("PASS "), 26)


if __name__ == "__main__":
    unittest.main()
