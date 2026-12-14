"""Simulate visible extremities with different eye, hook and pull paths to the centre."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

if __package__:
    from .test_controls import HERE, ROOT, block, read
else:
    from test_controls import HERE, ROOT, block, read


def transfer_source():
    drag = read("PrototypePlayer.Drag.cs")
    fixed = block(read("PrototypePlayer.cs"), "private void FixedUpdate()")
    winch = read("../Recovery/PrototypeWinch.cs")
    cargo = read("PrototypeCarcass.cs")

    def section(text, first, last):
        start = text.index(first)
        return text[start:text.index(last, start)]

    def line(text, first):
        return next(s.strip() for s in text.splitlines() if s.strip().startswith(first))

    def methods(text, *signatures):
        return "\n".join(block(text, sig) for sig in signatures)

    # Preserve the order around CharacterController.Move. Script displacement
    # between the two calls so the threshold crossing tick is observable.
    assert fixed.index("UpdateDragging(fresh);") < fixed.index("var collisions = _controller.Move(") < fixed.index("ApplyDragForce(fresh);")
    return "\n".join([
        "using System.Collections.Generic;",
        "partial class PrototypePlayer {",
        "void DragStep(Vector3 displacement) {", line(fixed, "bool fresh ="),
        line(fixed, "UpdateDragging(fresh);"), "position+=displacement;",
        line(fixed, "ApplyDragForce(fresh);"), "}",
        section(drag, "private const float DragAcquireRange", "public PrototypeCarcass DraggedCarcass"),
        methods(drag, "private void ReceiveDragInput(", "private void UpdateDragging(",
                "private float DragSeparation(", "private bool TryBeginDragging(",
                "private void ApplyDragForce(", "private bool HasClearDragPath(",
                "private void StopDragging(", "private void CancelDragging("),
        line(drag, "private uint DragClaimId"), "}",
        "partial class PrototypeCarcass {", line(cargo, "public bool IsClaimedBy"),
        block(cargo, "internal void PullTowards(").replace("{", "{ pulls++;", 1),
        methods(cargo, "public bool TryClaim(", "internal bool TryTransferClaim(", "public void ReleaseClaim("), "}",
        "partial class PrototypeWinch {",
        section(winch, "[SerializeField] private float hookReach", "private LineRenderer"),
        section(winch, "private readonly List<PrototypeCarcass>", "public PrototypeCarcass Target"),
        line(winch, "private uint ClaimId"),
        line(winch, "private void AdvanceRevision("),
        methods(winch, "public bool TryAttach(", "internal bool HasClearHookPath(",
                "private bool PathBlocked(", "private void PruneCargo(",
                "private void PublishCargo(", "private bool HasCargoRoom(", "internal bool CanFit("), "}",
    ]).replace("[SyncVar] ", "").replace("[SerializeField] ", "").replace("[Command]", "")


class BlockedTransferTests(unittest.TestCase):
    def test_blocked_transfer(self):
        version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
        data = Path(os.getenv("UNITY_DATA", f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Data"))
        runtime = data / "NetCoreRuntime"
        roslyn = data / "DotNetSdkRoslyn"
        libs, = (runtime / "shared/Microsoft.NETCore.App").iterdir()
        dotnet = runtime / "dotnet.exe"
        with tempfile.TemporaryDirectory() as cwd:
            Path(cwd, "Transfer.cs").write_text(transfer_source(), encoding="utf-8")
            shutil.copy(roslyn / "csc.runtimeconfig.json", Path(cwd) / "Transfer.runtimeconfig.json")
            subprocess.run([dotnet, roslyn / "csc.dll", "/nologo", "/nowarn:0414,0169", "/out:Transfer.dll",
                            *(f"/r:{libs / (name + '.dll')}" for name in
                              ("System.Private.CoreLib", "System.Runtime", "System.Console", "System.Collections")),
                            "Transfer.cs", HERE / "BlockedTransferChecks.cs", HERE / "BlockedPullChecks.cs"],
                           cwd=cwd, check=True)
            for case in ("held", "tap", "hold", "held-clear", "move", "move-v", "reclaim", "lost-aim", "drop", "other-owner",
                         "stale-free", "atomic", "same-id", "both-e", "both-v", "hook-v",
                         *(f"pull-{case}-{key}" for case in ("range", "clear", "timeout", "teammate", "cross")
                           for key in ("e", "v"))):
                with self.subTest(case=case):
                    subprocess.run([dotnet, "Transfer.dll", case], cwd=cwd, check=True)
