"""Exercise the current host watch branch in memory, without Unity or a game build."""
from pathlib import Path
import re
import shutil
import subprocess
import unittest

HERE = Path(__file__).resolve().parent
SCRIPTS = HERE.parents[1] / "Assets/Scripts"


def source():
    proto = SCRIPTS / "Prototype"
    actor = (proto / "PrototypeHuntTarget.cs").read_text(encoding="utf-8-sig")

    def section(start, end):
        first = actor.index(start)
        return actor[first:actor.index(end, first)]

    # Include the whole host decision path through ecology. Crew combat is
    # outside this test. Keep the real sampling cadence and branch ordering.
    update = section("private void Update()", 'RecordMovementMode("CrewPursuit");')
    update += 'RecordMovementMode("CrewPursuit");\n}\n'
    update += section("private void StalkInCover(", "[ClientRpc]")
    update += section("private bool HasSight(", "\n        }") + "\n        }\n"
    update += section("private float _watchUntil", "private float _coverUntil")
    update += section("private const float StalkSpeed", "public bool WaitingInCover")
    for name in ("sightRange", "halfFieldOfView", "searchSeconds"):
        update += re.search(r"private float " + name + r"\s*=\s*[^;]+;", actor)[0] + "\n"

    stubs = (HERE / "OfflineStubs.cs").read_text()
    for declaration in ("class PrototypeHuntTarget", "class Physics", "class Mathf",
                        "struct Vector3", "struct Quaternion", "class Collider"):
        stubs = re.sub(r"\b" + declaration + r"\b", "partial " + declaration, stubs, count=1)
    stubs = stubs.replace("class PrototypePlayer\n", "public partial class PrototypePlayer\n")
    stubs = stubs.replace("public static float time;", "public static float time, deltaTime;")
    # PrototypeSight uses a dedicated ray buffer. Ground probes retain the
    # existing offline ground implementation and do not see the test wall.
    stubs = stubs.replace("rays++;", "if (hits.Length == 64) return SightHits(hits);\n            rays++;")
    grass = (proto / "PrototypeGrass.cs").read_text(encoding="utf-8-sig")
    start = grass.index("public static bool Fits(")
    fits = grass[start:grass.index("\n        }", start)] + "\n        }"
    tests = (HERE / "GazeTests.cs").read_text().replace("// HOST_DECISIONS", update)
    tests = tests.replace("// GRASS_FIT", fits)
    parts = [stubs, tests, (SCRIPTS / "Perception/PrototypeSight.cs").read_text(),
             (proto / "ForestHabitat.cs").read_text(), (proto / "Wildlife.cs").read_text()]
    return "#define DEVELOPMENT_BUILD\nusing System;\nusing Object=UnityEngine.Object;\nusing System.Collections.Generic;\nusing UnityEngine;\n" + (
        "\n".join(re.sub(r"(?m)^using [\w.]+;", "", part.lstrip("\ufeff")) for part in parts))


class DefensiveGaze(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        shell = shutil.which("pwsh")
        if not shell:
            raise unittest.SkipTest("PowerShell 7 is required for the in-memory C# fixture")
        command = """$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.GazeTests]::Run()"""
        result = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-Command", command],
                                input=source(), capture_output=True, encoding="utf-8", timeout=60)
        if result.returncode:
            raise RuntimeError(result.stderr)
        cls.output = result.stdout

    def test_host_decisions(self):
        self.assertIn("PASS", self.output)
        print(self.output.strip())

    def test_need_relief_at_cover_boundary(self):
        reports = re.findall(r"60s cover .*?hunger=([\d.]+)", self.output)
        self.assertEqual(len(reports), 4)
        self.assertTrue(all(float(h) < .4 for h in reports), self.output)


if __name__ == "__main__":
    unittest.main()
