"""Run the complete server FixedUpdate against deterministic controller samples."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest

if __package__:
    from .test_controls import HERE, ROOT, block, read
else:
    from test_controls import HERE, ROOT, block, read


def sprint_source():
    player = read("PrototypePlayer.cs")
    drag = read("PrototypePlayer.Drag.cs")
    carry = read("PrototypePlayer.CrewCarry.cs")
    flag, = re.findall(r"\[SyncVar\]\s+private bool _runningSteps;", player)
    axes, = re.findall(r"private static Vector2 DriveAxes\([^)]+\)\s*=>[^;]+;", player)
    action = block(player, "private void CmdAction(")
    entry = block(action, "if (vehicle != null && !vehicle.IsDriven)", indent=12)
    members = [flag, axes, block(player, "public void ReceiveImpact("),
               block(player, "private void LeaveTruck("),
               "void Enter(Truck vehicle) { " + entry + " }",
               block(player, "private void ReceiveMovement("),
               block(player, "private void FixedUpdate()")]
    for source, names in ((player, ("IsAlive", "IsSpectator", "Seated")),
                          (carry, ("CarryingCrew",)), (drag, ("IsDragging", "IsDraggingLarge"))):
        for name in names:
            prop, = re.findall(rf"(?:public|internal|private) bool {name} =>[^;]+;", source)
            members.append(prop)
    return "partial class SprintChecks {\n" + "\n".join(members) + "\n}"


class ServerSprintTests(unittest.TestCase):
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
        (cwd / "Server.cs").write_text(sprint_source(), encoding="utf-8")
        shutil.copy(roslyn / "csc.runtimeconfig.json", cwd / "Sprint.runtimeconfig.json")
        subprocess.run([cls.dotnet, roslyn / "csc.dll", "/nologo", "/out:Sprint.dll",
                        *(f"/r:{libs / (name + '.dll')}" for name in
                          ("System.Private.CoreLib", "System.Runtime", "System.Console")),
                        "Server.cs", HERE / "ServerSprintChecks.cs"], cwd=cwd, check=True)

    def test_surviving_impact(self):
        for case in ("foot", "before-entry", "partial", "in-cab"):
            with self.subTest(case=case):
                subprocess.run([self.dotnet, self.cwd / "Sprint.dll", case], cwd=self.cwd, check=True)

    def test_server_running_steps(self):
        for case in ("stop", "stale", "empty", "exhausted", "intermittent", "threshold",
                     "normal-release", "low", "carry", "drag", "vehicle",
                     "seat", "death", "spectator", "flight", "client"):
            with self.subTest(case=case):
                subprocess.run([self.dotnet, self.cwd / "Sprint.dll", case], cwd=self.cwd, check=True)
