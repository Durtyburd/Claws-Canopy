"""Run with python Tools/Controls/test_controls.py after Unity resolves packages.

Uses Unity's bundled Roslyn and runtime, without opening the editor. Set
UNITY_DATA to the editor Data directory for a nonstandard Hub installation.
Only the temporary directory receives compiled outputs and fake preferences.
"""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SOURCE = ROOT / "Assets/Scripts/Prototype"


def read(name):
    return (SOURCE / name).read_text(encoding="utf-8-sig")


def block(source, signature, indent=8):
    """Extract a whole declaration using this project's closing brace indentation."""
    start = source.index(signature)
    end = source.index("\n" + " " * indent + "}", start)
    return source[start:end + indent + 2]


def production():
    keyboard, = (ROOT / "Library/PackageCache").glob(
        "com.unity.inputsystem@*/InputSystem/Devices/Keyboard.cs")
    enum = block(keyboard.read_text(encoding="utf-8-sig"), "public enum Key\n", 4)
    keys = read("FieldKeys.cs").split("private void DrawBindings()", 1)
    if len(keys) != 2:
        raise ValueError("Update the FieldKeys extraction boundary")
    return (keys[0] + "\n}\n}\nnamespace UnityEngine.InputSystem {\n" + enum +
            "\n}\nnamespace ClawCanopy.Prototype {\npartial class FieldMenu {\n" +
            block(read("FieldMenu.cs"), "internal void HandleKeys(") +
            "\n}\npartial class PrototypePlayer {\n" +
            block(read("PrototypePlayer.cs"), "private void Update()") + "\n" +
            block(read("PrototypePlayer.Spectator.cs"), "private void SpectatorInput(") +
            "\n}\n}")


class ControlsTests(unittest.TestCase):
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
        (cwd / "Production.cs").write_text(production(), encoding="utf-8")
        shutil.copy(roslyn / "csc.runtimeconfig.json", cwd / "Controls.runtimeconfig.json")
        refs = ("System.Private.CoreLib", "System.Runtime", "System.Console",
                "System.Linq", "System.Collections", "System.IO.FileSystem", "netstandard")
        subprocess.run([cls.dotnet, roslyn / "csc.dll", "/nologo", "/out:Controls.dll",
                        *(f"/r:{libs / (r + '.dll')}" for r in refs),
                        "Production.cs", HERE / "ControlsHarness.cs"], cwd=cwd, check=True)

    def run_case(self, *steps):
        directory = self.cwd / self._testMethodName
        directory.mkdir()
        for step in steps:
            subprocess.run([self.dotnet, self.cwd / "Controls.dll", step],
                           cwd=directory, check=True)

    def test_persistence_across_processes(self):
        self.run_case("save", "reload-reset", "defaults")

    def test_invalid_layouts(self):
        self.run_case("invalid")

    def test_device_loss_and_reconnect(self):
        self.run_case("devices")

    def test_binding_capture_and_escape(self):
        self.run_case("capture")

    def test_spectator_transitions(self):
        self.run_case("spectator")

    def test_mouse_only_spectator(self):
        self.run_case("mouse-only")


if __name__ == "__main__":
    unittest.main(verbosity=2)
