"""Isolated camera/exit fixture. Never opens Unity or reads a save."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest

if __package__:
    from .test_controls import HERE, ROOT, SOURCE, block, read
else:
    from test_controls import HERE, ROOT, SOURCE, block, read


def reverse_source():
    player = read("PrototypePlayer.cs")
    truck = read("../Vehicles/PrototypeTruck.cs")
    late = block(player, "private void LateUpdate()")
    fixed = block(player, "private void FixedUpdate()")
    drive = block(truck, "private void FixedUpdate()")
    action = block(player, "private void CmdAction(")
    hud = block(read("PrototypePlayer.Hud.cs"), "private void DrawFieldHud(")

    def line(source, pattern):
        match, = re.findall(pattern, source)
        return match

    def section(source, start, stop):
        i = source.index(start)
        return source[i:source.index(stop, i)]

    # Keep actual camera/seat selection, exit and packets. Omit unrelated
    # rendering, forces and the held-item commands. Pose in this test is level.
    return "\n".join([
        "using UnityEngine; using static ClawCanopy.Prototype.FieldMenu;",
        "namespace ClawCanopy.Prototype { partial class PrototypeTruck {",
        line(truck, r"public bool Reversing =>[^;]+;"),
        block(truck, "public void SetDriven("), block(truck, "public void SetDriverInput("),
        "internal void ReverseTick(float signedSpeed) {",
        section(drive, "bool freshInput", "if (HeadlightsOn)"),
        line(drive, r"_reverse=_isDriven[^;]+;"), "} }",
        "partial class PrototypePlayer {",
        *(line(player, rf"public bool {name} =>[^;]+;") for name in ("IsAlive", "IsSpectator", "Seated")),
        block(player, "private PrototypeTruck ViewedTruck"),
        line(player, r"private const float DriverFov[^;]+;"),
        block(player, "private void FollowCab("), block(player, "private void LeaveTruck("),
        block(player, "public override void OnStopLocalPlayer("),
        line(player, r"public override void OnStopServer\(\) [^\n]+"),
        line(player, r"private static Vector2 DriveAxes\([^)]+\)\s*=>[^;]+;"),
        block(player, "private void ReceiveMovement("),
        "void Use(int action=0) {", line(action, r"if \(action == 0 && _truck != null\).*"), "}",
        "void Frame() {", section(late, "if (isLocalPlayer)", "if (IsSpectator)"),
        "if (IsSpectator) return;",
        section(late, "if (!isLocalPlayer || _camera", "if (FollowCrewView())"),
        "}", "void Hud() {", section(hud, "if (IsSpectator)", "Block(new Rect(24,606"), "}",
        "Vector3 Motion() {", line(fixed, r"bool fresh = Time.time - _lastInput[^;]+;"),
        "if (_truck != null) {", line(fixed, r"_truck\.SetDriverInput\([^;]+;"), "return default; }",
        section(fixed, "if (stamina <= 0)", "if (launch &&"),
        line(fixed, r"float moveSpeed =[^;]+;"), "return move * moveSpeed; } } }",
    ])


class ReverseExitTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(temp.cleanup)
        cls.cwd = cwd = Path(temp.name)
        version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
        data = Path(os.getenv("UNITY_DATA", f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Data"))
        runtime = data / "NetCoreRuntime"
        cls.dotnet = runtime / "dotnet.exe"
        roslyn = data / "DotNetSdkRoslyn"
        libs, = (runtime / "shared/Microsoft.NETCore.App").iterdir()
        (cwd / "Exit.cs").write_text(reverse_source(), encoding="utf-8")
        shutil.copy(roslyn / "csc.runtimeconfig.json", cwd / "Exit.runtimeconfig.json")
        subprocess.run([cls.dotnet, roslyn / "csc.dll", "/nologo", "/out:Exit.dll",
                        *(f"/r:{libs / (name + '.dll')}" for name in
                          ("System.Private.CoreLib", "System.Runtime", "System.Console", "System.Collections")),
                        "Exit.cs", HERE / "ReverseExitChecks.cs", SOURCE / "PrototypePlayer.BackupView.cs"],
                       cwd=cwd, check=True)

    def test_reverse_exit(self):
        for case in ("exit", "guest", "menu", "seat", "spectator", "disconnect", "motion"):
            with self.subTest(case=case):
                subprocess.run([self.dotnet, self.cwd / "Exit.dll", case], cwd=self.cwd, check=True)
