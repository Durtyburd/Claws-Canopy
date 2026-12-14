"""Lobby routing with in-memory slots and simulated Mirror startup faults."""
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


def lobby_source():
    menu = read("SessionMenus.cs")
    saves = read("PrototypeSessionManager.Saves.cs")
    session = read("PrototypeSessionManager.cs")
    manager = read("../../Mirror/Core/NetworkManager.cs")
    server = read("../../Mirror/Core/NetworkServer.cs")
    # Exclude art, build labels and their file IO. Keep both input handlers intact.
    fields = menu[menu.index("private static readonly string[] Choices"):menu.index("private static Texture2D _forest")]
    state = menu[menu.index("private int _row;"):menu.index("internal void Draw(PrototypeSessionManager")]
    guard, = re.findall(r"if \(NetworkServer.active \|\| NetworkClient.isConnected\) return;", session)
    # Preserve the order in which Mirror sets mode, starts transport and marks
    # the server active. Omit scene setup, transport logging and message handlers.
    start = block(manager, "public void StartHost()")
    listen = block(server, "public static void Listen(")
    setup = block(manager, "void SetupServer()")
    reset = block(manager, "public static void ResetStatics()")
    assert setup.index("NetworkServer.Listen(") < setup.index("RegisterServerMessages();")
    return "\n".join([
        "using System; partial class Lobby {", fields, state,
        block(menu, "private void DrawActions(", 12), block(menu, "private void DrawSlots(", 12),
        "void Render(PrototypeSessionManager manager) {", guard, "DrawActions(manager); } }",
        "class ManagerBase {", block(manager, "public virtual void OnServerDisconnect("), "}",
        "partial class PrototypeSessionManager : ManagerBase {",
        saves[saves.index("private bool _hostStartRecovered;"):saves.index("internal bool TryHostSlot(")],
        block(saves, "internal bool TryHostSlot("), block(saves, "private void CloseSlot("),
        start[:start.index("SetupServer();")] + "SetupServer(); FinishStartHost(); }",
        block(manager, "public void StopHost()"), block(manager, "public void StopClient()"),
        block(session, "private void OnApplicationFocus("),
        block(session, "public override void OnServerDisconnect("),
        block(manager, "public virtual void OnApplicationQuit()"),
        reset[:reset.index("startPositions.Clear();")] + "}",
        "}",
        "static partial class NetworkServer {",
        listen[:listen.index("if (Transport.active is")] + "} " + listen[listen.index("active = true;"):],
        block(server, "public static void DestroyPlayerForConnection("), "}",
    ])


class SlotMenuTests(unittest.TestCase):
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
        (cwd / "Menu.cs").write_text(lobby_source(), encoding="utf-8")
        shutil.copy(roslyn / "csc.runtimeconfig.json", cwd / "Menu.runtimeconfig.json")
        subprocess.run([cls.dotnet, roslyn / "csc.dll", "/nologo", "/out:Menu.dll",
                        *(f"/r:{libs / (name + '.dll')}" for name in
                          ("System.Private.CoreLib", "System.Runtime", "System.Console")),
                        "Menu.cs", HERE / "SlotMenuChecks.cs"], cwd=cwd, check=True)

    def test_slot_menu(self):
        for case in ("slot1", "slot2", "slot3", "back", "escape", "mouse", "read",
                     "busy", "disconnect", "unrecovered", "bind", "partial", "late", "quit",
                     "mixed", "mixed-keypad", "mixed-back", "mixed-bind", "mixed-late"):
            with self.subTest(case=case):
                subprocess.run([self.dotnet, self.cwd / "Menu.dll", case], cwd=self.cwd, check=True)

    def test_slot_focus_gap(self):
        for case in ("return", "keypad", "both", "failed", "back", "held", "held-keypad",
                     "same", "same-keypad", "released", "missing", "held-both", "held-new", "mouse"):
            with self.subTest(case=case):
                subprocess.run([self.dotnet, self.cwd / "Menu.dll", "focus-"+case],
                               cwd=self.cwd, check=True)
