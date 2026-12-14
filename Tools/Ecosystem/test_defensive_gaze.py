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

    # Exercise the full host tick including the normal post-landing impact gate.
    update = section("public void ReceiveShot(", "[ClientRpc]").replace("[SyncVar]", "")
    update += section("private bool HasSight(", "\n        }") + "\n        }\n"
    update += section("private float _watchUntil", "private float _coverUntil")
    update += section("private const float StalkSpeed", "public bool WaitingInCover")
    for name in ("sightRange", "halfFieldOfView", "searchSeconds"):
        update += re.search(r"private float " + name + r"\s*=\s*[^;]+;", actor)[0] + "\n"

    stubs = (HERE / "OfflineStubs.cs").read_text()
    for declaration in ("class PrototypeHuntTarget", "class Physics", "class Mathf", "class CharacterController",
                        "struct Vector3", "struct Quaternion", "class Collider"):
        stubs = re.sub(r"\b" + declaration + r"\b", "partial " + declaration, stubs, count=1)
    stubs = stubs.replace("class PrototypePlayer\n", "public partial class PrototypePlayer\n")
    stubs = stubs.replace("public static float time;", "public static float time, deltaTime;")
    stubs = stubs.replace("public void Move(Vector3 v)", "private void GroundMove(Vector3 v)")
    # PrototypeSight uses a dedicated ray buffer. Ground probes retain the
    # existing offline ground implementation and do not see the test wall.
    stubs = stubs.replace("rays++;", "if (hits.Length is 64 or 32) return SightHits(p,d,range,hits);\n            rays++;")
    stubs = stubs.replace("rays++;", "if (hits.Length == 16 && d.y > -.99f) return TerrainHit(hits);\n            rays++;")
    stubs = stubs.replace("public struct Ray { public Ray(Vector3 start,Vector3 direction) {} }",
                          "public record struct Ray(Vector3 origin,Vector3 direction);")
    stubs = stubs.replace("public Quaternion rotation;", "public Quaternion rotation; public Vector3 up=Vector3.up;")
    stubs = stubs.replace("public float BodyLengthMetres;", "public float BodyLengthMetres; public Vector3 FittedDimensionsMetres;")
    stubs = stubs.replace("public bool Raycast(Ray ray,", "public override bool Raycast(Ray ray,")
    grass = (proto / "PrototypeGrass.cs").read_text(encoding="utf-8-sig")
    start = grass.index("public static bool Fits(")
    fits = grass[start:grass.index("\n        }", start)] + "\n        }"
    tests = (HERE / "GazeTests.cs").read_text().replace("// HOST_DECISIONS", update)
    tests = tests.replace("// GRASS_FIT", fits)
    leap = (proto / "PrototypeHuntTarget.Leap.cs").read_text(encoding="utf-8-sig")
    leap = leap.replace("public sealed partial class", "partial class").replace("[SyncVar]", "")
    herd = (proto / "PrototypeHuntTarget.Herd.cs").read_text(encoding="utf-8-sig")
    herd = herd.replace("public sealed partial class", "partial class")
    stalker = (proto / "PrototypeHuntTarget.Stalker.cs").read_text(encoding="utf-8-sig")
    tree = (proto / "PrototypeHuntTarget.TreeCover.cs").read_text(encoding="utf-8-sig")
    encounter = (proto / "PrototypeHuntTarget.Encounter.cs").read_text(encoding="utf-8-sig")
    encounter = encounter[:encounter.index("[ClientRpc]")] + "}\n}"
    parts = [stubs, tests, leap, herd, stalker.replace("public sealed partial class", "partial class"),
             encounter.replace("public sealed partial class", "partial class"),
             (HERE / "LeapTests.cs").read_text(), (HERE / "HerdTests.cs").read_text(),
             (HERE / "StalkerTests.cs").read_text(),
             tree.replace("public sealed partial class", "partial class").replace("[SyncVar]", ""),
             (HERE / "TreeTests.cs").read_text(),
             (SCRIPTS / "Perception/PerceptionMemory.cs").read_text(),
             (SCRIPTS / "Perception/PrototypeSight.cs").read_text(),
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
        [ClawCanopy.Prototype.GazeTests]::Run()
        [ClawCanopy.Prototype.GazeTests]::RunLeaps()
        [ClawCanopy.Prototype.GazeTests]::RunHerd()
        [ClawCanopy.Prototype.GazeTests]::RunStalker()
        [ClawCanopy.Prototype.GazeTests]::RunTrees()"""
        # Exercise approach priority with an on-foot player. Warning and lethal
        # outcome overrides remain isolated in test_ambush.py.
        code = source().replace("ExposedOnFoot=>false", "ExposedOnFoot=>IsAlive")
        result = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-Command", command],
                                input=code, capture_output=True, encoding="utf-8", timeout=60)
        if result.returncode:
            raise RuntimeError(result.stderr)
        cls.output = result.stdout

    def test_host_decisions(self):
        self.assertIn("gaze assertions", self.output)
        print(self.output.strip())

    def test_crew_leaps(self):
        self.assertRegex(self.output, r"PASS \d+ leap assertions")

    def test_herd(self):
        self.assertRegex(self.output, r"PASS \d+ herd assertions")

    def test_raptor(self):
        self.assertRegex(self.output, r"PASS \d+ stalker assertions")

    def test_tree_cover(self):
        self.assertRegex(self.output, r"PASS \d+ tree assertions")

    def test_need_relief_at_cover_boundary(self):
        reports = re.findall(r"60s cover .*?hunger=([\d.]+)", self.output)
        self.assertEqual(len(reports), 4)
        self.assertTrue(all(float(h) < .4 for h in reports), self.output)


if __name__ == "__main__":
    unittest.main()
