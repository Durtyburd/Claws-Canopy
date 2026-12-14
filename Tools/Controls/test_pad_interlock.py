"""Exercise production launch, Use ordering, rescue and round clock with scripted hits."""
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


def pad_source():
    bay = read("PrototypeDeliveryBay.cs")
    player = read("PrototypePlayer.cs")
    crew = read("PrototypePlayer.CrewCarry.cs")
    rescue = read("PrototypePlayer.Rescue.cs")
    run = read("../Economy/PrototypeRun.cs")
    manager = read("PrototypeSessionManager.cs")
    action = block(player, "private void CmdAction(")
    station = block(player, "private bool UseStation(")

    def part(text, start, end):
        i = text.index(start)
        return text[i:text.index(end, i)]

    def line(text, name):
        return next(s.strip() for s in text.splitlines() if s.strip().startswith(name))

    def methods(text, *signatures):
        return "\n".join(block(text, sig) for sig in signatures)

    # Use only action 0 and the orbital button branch. Retain the production
    # cooldown, pickup/drop precedence, server ray and result notice assignment.
    return "\n".join([
        "using System; using System.Collections; using ClawCanopy.Prototype;",
        "partial class RoundHost {",
        methods(manager, "public override void Update(", "private void OnNightExpired(",
                "private bool TickDeparture(", "private IEnumerator ResetCrewAfterSettlement("), "}",
        "partial class PrototypeDeliveryBay {", line(bay, "public static readonly Vector3 Pod"),
        methods(bay, "private void Update(", "private bool OnPad(", "public string Launch("), "}",
        "partial class PrototypePlayer {",
        line(player, "public bool IsAlive"), line(player, "public bool Seated"),
        part(action, "private void CmdAction(", "if (action == 9)"),
        part(action, "if (action == 8 ||", "if (action == 4)"),
        line(action, "if (action == 0 && TryCrewUse()"), line(action, "if (action == 0 && _truck"),
        part(action, "Vector3 origin =", "if (action == 6)"),
        part(action, "if (action != 0)", "var vehicle ="), "}",
        part(station, "private bool UseStation(", "if (!part.name.StartsWith"), "return false; }",
        line(crew, "internal bool CarryingCrew"), line(crew, "internal bool IsCarriedByCrew"),
        part(crew, "private bool CanCarryCrew", "///"),
        methods(crew, "internal bool TryCrewUse(", "private bool CanPickUpCrew(", "private bool HasCrewLink(",
                "internal void TickCrewCarry(", "internal void ClearCrewCarry(", "private void ClearCrewLink("),
        line(rescue, "internal bool RecoverableBody"), line(rescue, "private const float RecoveryHealth"),
        line(player, "[SyncVar] private uint _revivalGeneration").replace("[SyncVar] ", ""),
        block(rescue, "internal void ReviveAtPod("),
        part(block(player, "public void PrepareForNight("), "public void PrepareForNight(", "charge = 100;"), "}",
        methods(player, "internal void LostOnExpedition(", "private Vector3 HatchPosition("),
        "void NoticeTick() {", line(player, "if (_launchNotice != null"), "} }",
        "partial class PrototypeCarcass {", block(read("PrototypeCarcass.cs"), "public bool TryDeliver("), "}",
        "partial class PrototypeRun {",
        *re.findall(r"\[SerializeField,[^\n]+?\] (private (?:float|int) [^;]+;)", run),
        part(run, "internal bool MatchesContract(", "private void Start()"),
        methods(run, "public bool TryDeliver(", "private void Update("),
        part(run, "public void BeginNight(", "/// <summary>Project the next shop"),
        part(run, "internal void LoadShop(", "private void Publish("),
        block(run, "private void Publish("), "}",
    ])


class PadInterlockTests(unittest.TestCase):
    def test_pad_interlock(self):
        version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
        data = Path(os.getenv("UNITY_DATA", f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Data"))
        runtime = data / "NetCoreRuntime"
        roslyn = data / "DotNetSdkRoslyn"
        libs, = (runtime / "shared/Microsoft.NETCore.App").iterdir()
        dotnet = runtime / "dotnet.exe"
        with tempfile.TemporaryDirectory() as cwd:
            Path(cwd, "Pad.cs").write_text(pad_source(), encoding="utf-8")
            shutil.copy(roslyn / "csc.runtimeconfig.json", Path(cwd) / "Pad.runtimeconfig.json")
            # Rescue resets fields whose consumers are outside the server slice.
            subprocess.run([dotnet, roslyn / "csc.dll", "/nologo", "/nowarn:0414", "/out:Pad.dll",
                            *(f"/r:{libs / (name + '.dll')}" for name in
                              ("System.Private.CoreLib", "System.Runtime", "System.Console", "System.Collections")),
                            "Pad.cs", HERE / "PadInterlockChecks.cs", SOURCE.parent / "Economy/QuotaLedger.cs"],
                           cwd=cwd, check=True)
            for case in ("host-first", "guest-first", "truck", "edges", "pickup", "drop-first",
                         "launch-first", "casualty", "excluded", "return", "wipe", "expire", "load",
                         "zero", "positive", "delayed", "stale-result", "rescue-expiry-first",
                         "rescue-launch-first", "rescue-wipe-first", "rescue-all-down-expiry",
                         "rescue-trade", "rescue-duplicate", "rescue-observer", "rescue-last-down"):
                with self.subTest(case=case):
                    subprocess.run([dotnet, "Pad.dll", case], cwd=cwd, check=True)
