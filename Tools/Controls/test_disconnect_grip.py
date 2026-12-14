"""Run server recovery callbacks against a shared truck and two simulated crew."""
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


def recovery_source():
    player = read("PrototypePlayer.cs")
    hud = read("PrototypePlayer.Hud.cs")
    drag = read("PrototypePlayer.Drag.cs")
    truck = read("../Vehicles/PrototypeTruck.cs")
    winch = read("../Recovery/PrototypeWinch.cs")
    cargo = read("PrototypeCarcass.cs")
    rescue = read("PrototypePlayer.Rescue.cs")

    def methods(source, *names):
        return "\n".join(block(source, name) for name in names)

    def line(source, signature):
        return next(s.strip() for s in source.splitlines() if s.strip().startswith(signature))

    axes, = re.findall(r"static Vector2 DriveAxes\([^)]+\)\s*=>[^;]+;", player)
    fixed = block(player, "private void FixedUpdate(")
    action = block(player, "private void CmdAction(")
    # For action 0 in a truck, crew pickup and pod seating do not apply.
    # Keep the shared timer and exit branch alongside the winch dispatch.
    # OnStopServer and ClearTarget are single-line methods.
    return "\n".join([
        "using Rigidbody = Body;",
        "class PrototypeDeliveryBay {", line(read("PrototypeDeliveryBay.cs"), "public static readonly Vector3 Pod"),
        line(read("PrototypeDeliveryBay.cs"), "public static readonly Vector3 Ship"), "}",
        "partial class PrototypePlayer {", axes,
        line(rescue, "private const float RecoveryHealth"), line(rescue, "internal bool RecoverableBody"),
        block(rescue, "internal void ReviveAtPod("), line(player, "public bool Seated"),
        line(player, "[SyncVar] private uint _revivalGeneration").replace("[SyncVar] ", ""),
        methods(player, "private Vector3 HatchPosition(", "private void CmdInput(", "private void CmdFieldInput("),
        methods(player, "internal static Vector3 ShopSpawn(", "public void PrepareForNight(",
                "private void MoveCrew(", "private void RpcSnapCrewPose(", "private void SnapCrewPose("),
        "Vector3 WalkingVelocity() {", line(fixed, "bool fresh ="),
        fixed[fixed.index("if (stamina <= 0)"):fixed.index("if (launch &&")],
        line(fixed, "float moveSpeed ="), "return move * moveSpeed; }",
        line(player, "public override void OnStopServer("),
        line(player, "public bool IsAlive"), line(player, "public bool IsSpectator"),
        methods(player, "internal void WaitForDeployment(", "private void LeaveTruck(",
                "private void ReceiveMovement(", "private PrototypeWinch NearestWinch("),
        line(drag, "public bool IsDragging"), line(drag, "private uint DragClaimId"),
        drag[drag.index("private const float DragAcquireRange"):drag.index("private const float DragAnchorDistance")],
        methods(drag, "private void CmdBodyUse(", "private void ReceiveDragInput(",
                "private void UpdateDragging(", "private float DragSeparation(",
                "private bool TryBeginDragging(", "private void CancelDragging(", "private void StopDragging("),
        "void RecoveryTick() {", line(fixed, "bool fresh ="), line(fixed, "if (Seated) { TickChair("),
        line(fixed, "UpdateDragging(fresh)"),
        fixed[fixed.index("if (_winch != null && fresh"):fixed.index("if (transform.position.y <")], "}",
        action[:action.index("if (Seated)")],
        action[action.index("if (action == 8 || Time.time"):action.index("if (action == 4)")],
        line(action, "if (action == 0 && _truck != null)"),
        'throw new System.Exception("legacy action reached gameplay"); }',
        line(hud, "private const float HudCableRange"), block(hud, "private PrototypeWinch NearestHudWinch("),
        block(player, "private void RequestWinchAction(").replace("CmdWinchAction(", "QueueWinch("),
        block(player, "private void CmdWinchAction("), "}",
        "partial class PrototypeCarcass {", line(cargo, "public bool IsClaimedBy"),
        block(cargo, "internal void PullTowards("),
        methods(cargo, "public bool TryClaim(", "internal bool TryTransferClaim(",
                "public void ReleaseClaim(", "public void SetSecured("), "}",
        "partial class PrototypeTruck {",
        methods(truck, "public void SetDriven(", "public void SetDriverInput("), "}",
        "partial class PrototypeWinch {", line(winch, "private uint ClaimId"),
        line(winch, "[SyncVar] private bool _largeTow").replace("[SyncVar] ", ""),
        line(winch, "[SyncVar] private bool _motionBlocked").replace("[SyncVar] ", ""),
        line(winch, "[SyncVar] private int _securedCount").replace("[SyncVar] ", ""),
        line(winch, "public int SecuredCount"),
        *[line(winch, "[SerializeField] private " + field).replace("[SerializeField] ", "")
          for field in ("float hookReach", "float cableRange", "float secureRange", "int smallCapacity",
                        "float pullAcceleration", "float maxPullSpeed")],
        block(winch, "private void Pull(").replace("{", "{ pulls++;", 1),
        line(winch, "[SyncVar] private ulong _operationRevision").replace("[SyncVar] ", ""),
        line(winch, "internal ulong OperationRevision"), line(winch, "internal enum Intent"),
        line(winch, "private void AdvanceRevision("),
        methods(winch, "private void ClearTarget(", "internal Intent ObservedIntent(",
                "internal bool TryOperate("),
        methods(winch, "public bool TryAttach(", "internal bool HasClearHookPath(",
                "public void Reel(", "public bool TrySecure(",
                "public void Release(", "private void FixedUpdate(", "private bool HasCargoRoom(",
                "private void PruneCargo(", "private void OnDestroy(", "private void PublishCargo(",
                "internal bool CanFit(", "public void ForgetDelivered("), "}",
    ])


class DisconnectGripTests(unittest.TestCase):
    def test_disconnect_grip(self):
        # Mirror resets netId after this callback. Mid-hunt joins wait as spectators.
        server = read("../../Mirror/Core/NetworkServer.cs")
        self.assertLess(server.index("identity.OnStopServer();"), server.index("identity.ResetState();"))
        session = read("PrototypeSessionManager.cs")
        self.assertIn("base.OnServerDisconnect(connection);", block(session, "public override void OnServerDisconnect("))
        self.assertIn("if (waiting) player.WaitForDeployment();", session)
        version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
        data = Path(os.getenv("UNITY_DATA", f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Data"))
        runtime = data / "NetCoreRuntime"
        roslyn = data / "DotNetSdkRoslyn"
        libs, = (runtime / "shared/Microsoft.NETCore.App").iterdir()
        dotnet = runtime / "dotnet.exe"
        with tempfile.TemporaryDirectory() as cwd:
            Path(cwd, "Recovery.cs").write_text(recovery_source(), encoding="utf-8")
            shutil.copy(roslyn / "csc.runtimeconfig.json", Path(cwd) / "Recovery.runtimeconfig.json")
            subprocess.run([dotnet, roslyn / "csc.dll", "/nologo", "/out:Recovery.dll",
                            *(f"/r:{libs / (name + '.dll')}" for name in
                              ("System.Private.CoreLib", "System.Runtime", "System.Console", "System.Collections")),
                            "Recovery.cs", HERE / "DisconnectGripChecks.cs", HERE / "DeploymentChecks.cs",
                            HERE / "ReleaseCooldownChecks.cs"],
                           cwd=cwd, check=True)
            for case in ("held", "latched", "failed-hook", "transfer", "reel", "driver-hook",
                         "hatch-use", "hatch-reel", "hatch-both", "hatch-far",
                         "hatch-base", "hatch-empty", "hatch-moving", "hatch-blocked",
                         "phase-wait", "phase-occupied", "phase-revived", "phase-return",
                         "phase-deploy", "phase-delayed", "phase-expired", "model-clear", "model-advance",
                         "release-exit", "release-blocked", "release-before-exit", "release-switch",
                         "release-stale", "release-replay", "release-repeat",
                         "driver-tow", "driver-bed", "other-claim", "shared-reel",
                         "silent-reel", "silent-held", "silent-latched", "waiting-hand",
                         "range-enter", "range-release", "range-out", "range-stale",
                         "range-teammate", "range-cache", "range-overlap", "range-offline",
                         "range-unspawned", "cargo-swap", "cargo-prune", "cargo-full",
                         "revision-legacy", "revision-prune", "revision-truck", "revision-rehook",
                         "revision-unhook", "revision-bed", "revision-secure",
                         "revision-unresolved", "revision-range"):
                with self.subTest(case=case):
                    subprocess.run([dotnet, "Recovery.dll", case], cwd=cwd, check=True)
