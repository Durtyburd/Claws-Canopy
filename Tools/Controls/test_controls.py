"""Run with python Tools/Controls/test_controls.py after Unity resolves packages.

Uses Unity's bundled Roslyn and runtime, without opening the editor. Set
UNITY_DATA to the editor Data directory for a nonstandard Hub installation.
Only the temporary directory receives compiled outputs and fake preferences.
"""
import os
from pathlib import Path
import re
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


def generation_field(player):
    field, = re.findall(r"\[SyncVar\] (private uint _revivalGeneration;)", player)
    return field


def label_code():
    """Reuse the game's string expressions without pulling in Unity's GUI loop."""
    hud = read("PrototypePlayer.Hud.cs")
    art = read("OrbitalArt.cs")
    key_name, = re.findall(r"private static string KeyName\([^\n]+", hud)
    # RecoveryHint also says "Exit truck to reel". Only the driving prompt
    # in DrawFieldPrompts displays the brake and exit key combination.
    field = block(hud, "private void DrawFieldPrompts(")
    aimed = block(hud, "private string AimedPrompt(")
    methods = [key_name]
    warning, = re.findall(r"internal string HostSaveWarning\s*=>\s*([^;]+);", hud)
    methods.append("internal static string ShopWarning(bool isServer, SlotFixture.PrototypeSessionManager Session) => " +
                   warning.replace("&& Session ?", "&& Session != null ?") + ";")
    hint, = re.findall(r"string healthHint=[^;]+;", field)
    methods.append("internal static string ShopHint(float health, SlotFixture.Shop run) { " +
                   hint + " return healthHint; }")
    methods.append("static string Health() => ShopHint(100,null);")
    for name, marker in (("Pod", "to stand"), ("Shop", "to land in the forest"),
                         ("Seat", "Sit in pod"), ("Truck", "Exit truck"),
                         ("Power", "Recharge    {healthHint}")):
        source = aimed if name == "Seat" else field
        matches = [p for p in re.findall(r'\$"[^"\n]*"', source) if marker in p]
        if len(matches) != 1:
            raise ValueError(f"Expected one {name} HUD expression for {marker!r}, got {matches}")
        expression = matches[0]
        methods.append(f"static string {name}() => {expression};")
    # Keep the actual action, caption and panel dimensions, including both kiosk branches.
    calls = re.findall(r"ActionLabel\(root,.*?\);", art, re.S)
    if len(calls) != 3:
        raise ValueError("Review the sign fixture after OrbitalArt layout changes")
    calls = ["foreach (int side in new[]{-1,1}) " + c if "side" in c else c for c in calls]
    return ("\npartial class PrototypePlayer {\n" + "\n".join(methods) +
            "\n}\npartial class Sign {\ninternal static void Create() {\n" +
            "\n".join(calls) + "\n}\n" + block(art, "private void RefreshLabel()") + "\n}")


def seat_gates(development):
    """Keep the real early returns. Simulate a valid chair and a clear flight path."""
    action = block(read("PrototypePlayer.cs"), "private void CmdAction(")
    fixed = block(read("PrototypePlayer.cs"), "private void FixedUpdate()")
    flight = block(development, "public bool ApplyDevelopmentAction(")
    return ("\npartial class DragHost {\n" +
            "public void FootStep(bool fresh = true) {\n" +
            fixed[fixed.index("bool launch = _jumpRequested"):fixed.index("if (!IsAlive || _truck")] +
            fixed[fixed.index("UpdateDragging(fresh);"):fixed.index("if (DevelopmentCheatsEnabled && debugFlight)")] +
            fixed[fixed.index("if (launch &&"):fixed.index("float moveSpeed =")] + "}\n}\n" +
            "partial class SeatServer {\n" +
            action[:action.index("if (action == 4)")] +
            action[action.index("if (action == 0 && TryCrewUse()"):action.index("if (action == 0 && _truck")] +
            'if (action == 0) Seated = true;\n}\n' +
            flight[:flight.index("if (debugFlight)")] +
            flight[flight.index("debugFlight = !debugFlight"):flight.index("_debugLift = 0;")] +
            'return true; } throw new System.Exception("Unexpected development action"); }\n}')


def drive_code(player):
    """Keep both the server's choice of axis mode and the truck's argument order."""
    movement = block(player, "private void ReceiveMovement(")
    fixed = block(player, "private void FixedUpdate()")
    axes, = re.findall(r"static Vector2 DriveAxes\([^)]+\)\s*=>[^;]+;", player)
    assignment, = re.findall(r"_move\s*=\s*[^;]+;", movement)
    dispatch, = re.findall(r"_truck\.SetDriverInput\([^;]+;", fixed)
    fov, = re.findall(r"private const float DriverFov\s*=[^;]+;", player)
    return ("\npartial class DriveHost {\n" + axes +
            "\npublic void Receive(Vector2 movement) { " + assignment +
            " }\npublic void Tick(bool fresh) { " + dispatch + " }\n}\n" +
            "partial class PrototypePlayer {\n" + fov + "\n" +
            block(player, "private void FollowCab(") + "\n}\n")


def mapped_drive_code(player):
    """Production delivery actions with scripted first hits and clear exits."""
    truck = read("../Vehicles/PrototypeTruck.cs")
    fixed = block(player, "private void FixedUpdate()")
    action = block(player, "private void CmdAction(")
    station = block(player, "private bool UseStation(")
    axes, = re.findall(r"static Vector2 DriveAxes\([^)]+\)\s*=>[^;]+;", player)
    fresh, = re.findall(r"bool fresh = Time\.time - _lastInput [^;]+;", fixed)
    dispatch, = re.findall(r"_truck\.SetDriverInput\([^;]+;", fixed)
    return "\n".join([
        "partial class MappedTruck {", block(truck, "public void SetDriven("),
        block(truck, "public void SetDriverInput("), "}",
        "partial class MappedDriver {", generation_field(player), axes,
        block(player, "private void CmdFieldInput("), block(player, "private void ReceiveMovement("),
        "internal void Tick() {", fresh, "if (_truck != null) {",
        fixed[fixed.index("_controller.enabled = false;"):fixed.index("transform.position = _truck.Seat.position;")],
        dispatch, "} }",
        block(player, "private void RequestWinchAction(").replace("PrototypeWinch", "TestWinch"),
        block(player, "private void CmdWinchAction(").replace("PrototypeWinch", "TestWinch"),
        "void CmdAction(int action) {",
        action[action.index("if (action == 8 || Time.time"):action.index("if (action == 4)")],
        action[action.index("if (action == 0 && TryCrewUse()"):action.index("Vector3 origin =")],
        "var hit = scriptedHit;",
        action[action.index("if (action != 0) return;"):].replace("PrototypeTruck", "MappedTruck"),
        station[:station.index("if (!part.name.StartsWith")], "return false; }",
        block(player, "private void LeaveTruck("), "}",
    ])


def footstep_code(player):
    """Supply controller samples to the live reach and eligibility properties."""
    properties = [block(player, "internal float FootstepReach")]
    for name in ("IsSpectator", "IsAlive", "Seated", "ExposedOnFoot", "Jumping", "InShip"):
        prop, = re.findall(rf"(?:public|internal) bool {name}\s*=>[^;]+;", player)
        properties.append(prop)
    drag = read("PrototypePlayer.Drag.cs")
    hits, = re.findall(r"private readonly RaycastHit\[\] _dragPathHits\s*=[^;]+;", drag)
    late = block(player, "private void LateUpdate()")
    # Keep dispatch order relative to the spectator early return. Stub only the camera.
    dispatch = late[:late.index("if (IsSpectator)")] + "}"
    properties.extend([hits, block(drag, "internal bool InteractionRay("),
                       block(player, "private void SampleSteps()"), dispatch])
    return "\npartial class FootstepChecks {\n" + "\n".join(properties) + "\n}\n"


def turn_code(player):
    """Follow the command through the actual on-foot pose and pull calls."""
    fixed = block(player, "private void FixedUpdate()")
    fresh, = re.findall(r"bool fresh = Time\.time - _lastInput [^;]+;", fixed)
    motion = fixed[fixed.index("if (stamina <= 0)"):fixed.index("if (launch &&")]
    rotation, = re.findall(r"transform.rotation = Quaternion.Euler\([^;]+;",
                           fixed[fixed.index("ApplyDragForce(fresh);"):])
    axes, = re.findall(r"static Vector2 DriveAxes\([^)]+\)\s*=>[^;]+;", player)
    default, = re.findall(r'GetFloat\("FieldMenu.Sensitivity",\s*([.\d]+f)\)', read("FieldMenu.cs"))
    window, = re.findall(r"private const double TurnSeconds\s*=[^;]+;", read("PrototypeHuntTarget.Encounter.cs"))
    properties = []
    for name in ("LookDirection", "ExposedOnFoot", "RearThreat"):
        prop, = re.findall(rf"internal (?:Vector3|bool) {name}\s*=>[^;]+;", player)
        properties.append(prop)
    return ("\npartial class PrototypePlayer { const float DefaultSensitivity = " + default + "; }\n" +
            "partial class DragHost {\n" + window + "\n" + axes + "\n" + "\n".join(properties) + "\n" +
            block(player, "internal bool WarnRear(") + "\n" +
            block(player, "internal void ClearRear(") + "\n" +
            block(player, "public void ReceiveImpact(") + "\n" +
            generation_field(player) + "\n" +
            block(player, "private void CmdFieldInput(") + "\n" +
            block(player, "private void ReceiveMovement(") + "\n" +
            "internal bool FreshForFocus { get { " + fresh + " return fresh; } }\n" +
            "internal float FocusMotion() { " + fresh + "\n" + motion + "return move.z; }\n" +
            "internal void TurnStep() {\n" + fresh + "\nFootStep(fresh);\n" +
            "ApplyDragForce(fresh);\n" + rotation + "\n}\n}\n")


def drag_code():
    """Keep the server's range checks, claim transitions and retry timer intact."""
    drag = read("PrototypePlayer.Drag.cs")
    constants = drag[drag.index("private const float DragAcquireRange"):
                     drag.index("[SyncVar]")]
    methods = ("ReceiveDragInput", "UpdateDragging", "ApplyDragForce", "StopDragging", "CancelDragging")
    jumping, = re.findall(r"internal bool Jumping\s*=>[^;]+;", read("PrototypePlayer.cs"))
    hits, = re.findall(r"private readonly RaycastHit\[\] _dragPathHits\s*=[^;]+;", drag)
    gesture = drag[drag.index("private const float HookHoldSeconds"):drag.index("internal bool InteractionRay(")]
    return ("\npartial class DragHost {\n" + constants + jumping + "\n" +
            gesture + hits + "\n" + block(drag, "internal bool InteractionRay(") + "\n" +
            block(drag, "private bool HandleBodyUse(") + "\n" +
            block(drag, "private void CmdBodyUse(") + "\n" +
            block(drag, "private float DragSeparation(") + "\n" +
            "\n".join(block(drag, "private void " + method + "(") for method in methods) +
            "\n" + block(drag, "private bool TryBeginDragging(") + "\n}\n")


def recovery_code(player):
    """Exercise routing and cargo order. Leave rigidbodies and eligibility to Unity."""
    drag = read("PrototypePlayer.Drag.cs")
    winch = read("../Recovery/PrototypeWinch.cs")
    action = block(player, "private void CmdAction(")
    movement = block(player, "private void ReceiveMovement(")
    fixed = block(player, "private void FixedUpdate()")
    release = block(winch, "public void Release()")
    secure = block(winch, "public bool TrySecure()")
    timeout, = re.findall(r"else if \((_reeling && Time\.time [^)]+)\)", winch)
    operations = "\n".join([
        *(line.strip() for line in winch.splitlines() if line.strip().startswith(
            ("private void AdvanceRevision(", "internal ulong OperationRevision", "internal enum Intent"))),
        block(winch, "private void ClearTarget("), block(winch, "internal Intent ObservedIntent("),
        block(winch, "internal bool TryOperate(")])
    return ("\npartial class RecoveryHost {\n" +
            action[:action.index("if (action == 4)")] +
            "}\n" + block(player, "private void RequestWinchAction(").replace("PrototypeWinch", "TestWinch") +
            "\n" + block(player, "private void CmdWinchAction(").replace("PrototypeWinch", "TestWinch") +
            "\n" + block(drag, "private void ReceiveDragInput(") +
            "\n" + block(drag, "private void CancelDragging(") +
            "\npublic void Receive(bool reel, bool drag) {\n" +
            movement[movement.index("ReceiveDragInput(drag)"):movement.index("_sprint = sprint")] +
            "_reel = reel;\n}\npublic void Tick(bool fresh) {\n" +
            fixed[fixed.index("if (_winch != null && fresh"):fixed.index("if (transform.position.y < -15)")] +
            "}\n}\npartial class TestWinch {\n" + block(winch, "public void Reel(") +
            "\npublic bool Requested => " + timeout + ";\n" + operations + "\n" +
            secure[:secure.index("if (_truck.Body")] +
            secure[secure.index("PrototypeCarcass body"):secure.index("// Large cargo")] +
            secure[secure.index("_cargo.Add(body)"):secure.index("_cargoRotations[")] +
            "ClearTarget(); return true;\n}\n" +
            release[:release.index("_cargoRotations.Remove")] +
            release[release.index("body.SetSecured(false)"):release.index("body.Body.isKinematic")] +
            "AdvanceRevision(); }\n}\n")


def light_code(player):
    """Use the actual lamp commands, beam gate, battery drain and focus math."""
    late = block(player, "private void LateUpdate()")
    fixed = block(player, "private void FixedUpdate()")
    beam, = re.findall(r"public bool BeamActive\s*=>[^;]+;", player)
    drain, = re.findall(r"if\s*\([^;\n]*\)\s*charge\s*=[^;]+;", fixed)
    smoothing = late[late.index("float target = isLocalPlayer"):late.index("if (_remoteLight != null)")]
    return ("\npartial class PrototypePlayer {\n" +
            block(player, "private void RequestFocus(") +
            "\nvoid SampleFocus() {\n" + smoothing + "\n}\n}\n" +
            "partial class LightHost {\n" + beam +
            "\npublic void TickBattery() { " + drain + " }\n" +
            block(player, "private void CmdLamp(") + "\n" +
            block(player, "private void CmdFocus(") + "\n" +
            block(player, "private void ApplyBeam(") + "\n}")


def departure_code(player):
    """Use the real countdown and wipe decisions. Replace only aiming and scene work."""
    manager = read("PrototypeSessionManager.cs")
    chair = block(player, "private void TickChair(")
    fixed = block(player, "private void FixedUpdate()")
    cmd = block(player, "private void CmdFieldInput(")
    hold, = re.findall(r"_holdingScreen = [^;]+;", cmd)
    freshness, = re.findall(r"bool fresh = (.*?);", fixed)
    step, = re.findall(r"Fixed Timestep: ([\d.]+)",
                       (ROOT / "ProjectSettings/TimeManager.asset").read_text())
    update = block(manager, "public override void Update()")
    return ("\npartial class PrototypePlayer {\n" +
            "void SampleHold(bool interact) { " + hold + " }\n" +
            "bool InputFresh => " + freshness + ";\n" +
            "private void TickChair(bool fresh) {\n" +
            chair[chair.index("if (Session.Run.DepartureTime"):chair.index("!Physics.Raycast")] +
            "!aimedAtScreen)" + chair[chair.index('\n            {', chair.index("hit.collider.name")):] +
            "\n}\npartial class PrototypeSessionManager {\n" +
            block(manager, "internal void RequestDeparture(") + "\n" +
            block(manager, "private bool TickDeparture()") + "\n" +
            "public void Poll() {\n" + update[update.index("if (!NetworkServer.active"):] +
            "\n}\n}\nnamespace UnityEngine { static partial class Time {" +
            f" public const float fixedDeltaTime = {step}f; " + "}")


def crew_priority(player, drag):
    """Preserve the order of crew, dinosaur and station checks on the same rays."""
    action = block(player, "private void CmdAction(")
    hud = read("PrototypePlayer.Hud.cs")
    prompts = block(hud, "private void DrawFieldPrompts(")
    late = block(player, "private void LateUpdate()")
    camera, = re.findall(r"_camera\.transform\.rotation = [^;]+;", late)
    server, = re.findall(r"_serverYaw = yaw[^;]+; _serverPitch = [^;]+;",
                         block(player, "private void ReceiveMovement("))
    def section(source, start, end):
        i = source.index(start)
        return source[i:source.index(end, i)]
    return "\n".join([
        "internal void MovementPose(float yaw,float pitch) { " + server + " }",
        "void DisplayPose() { " + camera + " }",
        section(drag, "private const float DragAcquireRange", "private const float DragAcquireInterval"),
        section(drag, "private const float HookHoldSeconds", "internal bool InteractionRay("),
        block(drag, "private bool HandleBodyUse("), block(drag, "private void CmdBodyUse("),
        section(action, "private void CmdAction(", "if (action == 9)"),
        section(action, "if (action == 8 ||", "if (action == 4)"),
        section(action, "if (action == 0 && TryCrewUse()", "if (action == 0 && _truck"),
        section(action, "Vector3 origin =", "if (action == 6)"),
        section(action, "if (action != 0)", "var vehicle ="), "}",
        block(player, "private bool UseStation("),
        "void Preview() { bool inField=true; Collider aimed=null,dragHit=null;",
        section(prompts, "if (truckId==0 && !InShip && _camera", "if (inField)"),
        # Crew priority runs against a ready pad. CheckPodHints covers the lockout clock.
        "bool aimedSwitch, launchLocked=false, cachedLaunch=false;",
        section(prompts, "aimedSwitch=aimed", "if (OnCargoPad())"),
        section(prompts, "const string launching=", "bool launchLocked="),
        section(prompts, "string switchHint=null;", "// Use drops"),
        section(prompts, "if (inField && truckId==0)", "var winch="),
        section(prompts, "string hint=switchHint", "else if (Mathf.Abs").replace(",winch)", ",nearby)"),
        "}",
        block(hud, "private string AimedPrompt("),
    ])


def crew_code():
    """Run the complete crew partial in an isolated namespace with scripted scene hits."""
    player = read("PrototypePlayer.cs")
    drag = read("PrototypePlayer.Drag.cs")
    rescue = read("PrototypePlayer.Rescue.cs")
    carry = read("PrototypePlayer.CrewCarry.cs")
    stop, = re.findall(r"public override void OnStopServer\(\) [^\n]+", player)
    hits, = re.findall(r"private readonly RaycastHit\[\] _dragPathHits\s*=[^;]+;", drag)
    props = []
    for name in ("IsSpectator", "IsAlive", "EyeHeight", "RecoverableBody"):
        prop, = re.findall(rf"(?:public|internal) (?:bool|float) {name} => [^;]+;", player + rescue)
        props.append(prop)
    return ("\nnamespace CrewFixture {\n" + carry[carry.index("public sealed partial class"):].rstrip() +
            "\nnamespace CrewFixture { partial class PrototypePlayer {\n" +
            "\n".join([stop, hits, *props, crew_priority(player, drag), block(drag, "internal bool InteractionRay("),
                        block(player, "public void ReceiveImpact(")]) + "\n} }\n")


def settlement_code():
    """Real ledger publication, callback subscriptions, reset iterator and session invalidation."""
    manager = read("PrototypeSessionManager.cs")
    run = read("../Economy/PrototypeRun.cs")
    rescue = read("PrototypePlayer.Rescue.cs")
    hp, = re.findall(r"private const float RecoveryHealth\s*=[^;]+;", rescue)
    player = read("PrototypePlayer.cs")
    reset = block(player, "public void PrepareForNight(")
    action = block(player, "private void CmdAction(")
    # Exercise the ownership predicate without running Mirror or its weaver.
    if not re.search(r"\[Command\]\s+private void CmdAction\(", player):
        raise ValueError("Review CmdAction authority attributes")
    attributes = read("../../Mirror/Core/Attributes.cs")
    authority, = re.findall(r"public bool requiresAuthority = (true|false);",
                            block(attributes, "public class CommandAttribute", 4))
    rejected, = re.findall(r"if \((requiresAuthority && identity.connectionToClient != conn)\)",
                           read("../../Mirror/Core/NetworkServer.cs"))
    dispatch = ("internal void DispatchBuy(Connection conn) { var identity=this; bool requiresAuthority=" +
                authority + "; if (" + rejected + ") return; CmdAction(7); }")
    join = block(manager, "public override void OnServerAddPlayer(")
    # Keep purchase guards and the real local-connection checks on both sides
    # of the spawn. Replace scene instantiation and Mirror registration only.
    purchase = (action[:action.index("if (action == 9)")] +
                action[action.index("if (action == 8 ||"):action.index("if (action == 4)")] +
                action[action.index("if (action == 7"):action.index("if (action == 0 && TryCrewUse()")] + "}")
    spawn = ("internal void Join(Connection connection) {\n" +
             join[join.index("if (_slotLock"):join.index("Vector3 spawn")] +
             "var player = Register(connection);\n" +
             join[join.index("if (waiting) player.WaitForDeployment();"):join.index("NetworkServer.AddPlayerForConnection")] +
             join[join.index("if (!waiting) player.PrepareForNight();"):])
    # Preserve deployment, departure and expiry ordering. Omit scene spawning
    # and replace transforms with ship/seat flags in the offline player.
    deploy = block(manager, "public void BeginOrEndNight(")
    deploy = deploy[:deploy.index("#if UNITY_STANDALONE")] + deploy[deploy.index("Run.BeginNight();"):]
    leave = block(read("FieldMenu.cs"), "internal void HandleKeys(")
    leave_route, = re.findall(r"if \(NetworkServer.active\) manager.StopHost\(\); else manager.StopClient\(\);", leave)
    mirror = read("../../Mirror/Core/NetworkManager.cs")
    callbacks = ("public override void Update(", "public override void OnStopServer(", "private void SubscribeToRun(",
                 "private void UnsubscribeFromRun(", "private void OnNightExpired(",
                 "internal void RequestDeparture(", "private bool TickDeparture(",
                 "private IEnumerator ResetCrewAfterSettlement(")
    return ("\nnamespace ClawCanopy.Prototype.SlotFixture {\nusing System.Collections;\n" +
            "partial class PrototypePlayer { " + hp +
            "\n" + reset[:reset.index("charge = 100;")] + "Seated=false; InShip=!deploy; }\n" + purchase + "\n" + dispatch + "\n}\n" +
            "partial class PrototypeSessionManager {\n" + spawn + "\n" +
            deploy + "\n" + block(mirror, "public void StopHost()") +
            "\nvoid ConfirmLeave() { var manager=this; " + leave_route + " }\n" +
            "\n".join(block(manager, m) for m in callbacks) + "\n}\npartial class Shop {\n" +
            block(run, "public void BeginNight(") + "\n" + block(run, "public bool TryDeliver(") + "\n" +
            block(run, "private void Update()") + "\n" +
            block(run, "public bool TrySpend(") + "\n" +
            run[run.index("public event Action NightExpired;"):run.index("private void Start()")] +
            run[run.index("public void EndNightEarly()"):run.index("private void Publish()")] +
            block(run, "private void Publish()") + "\n}\n}\n")


def production():
    player = read("PrototypePlayer.cs")
    initial, = re.findall(r"_observedRevivalGeneration = _revivalGeneration;",
                          block(player, "public override void OnStartLocalPlayer("))
    development = read("PrototypePlayer.Development.cs")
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
            generation_field(player) + "\nvoid StartLocalInput() { " + initial + " }\n" +
            block(player, "private void CmdInput(") + "\n" +
            read("PrototypePlayer.cs").split("private float _nextStandRequest;",1)[1].split(
                "private void Update()",1)[0] +
            block(read("PrototypePlayer.cs"), "private void Update()") + "\n" +
            next(s for s in read("PrototypePlayer.cs").splitlines() if "private void FaceHatch()" in s) + "\n" +
            block(development, "private bool UpdateDevelopmentControls()") + "\n" +
            block(development, "private void SetDebugMenu(") + "\n" +
            block(read("PrototypePlayer.Spectator.cs"), "private void SpectatorInput(") +
            "\n}" + label_code() + seat_gates(development) +
            light_code(read("PrototypePlayer.cs")) + recovery_code(read("PrototypePlayer.cs")) +
            drive_code(player) + mapped_drive_code(player) + turn_code(player) + drag_code() +
            footstep_code(read("PrototypePlayer.cs")) +
            crew_code() + departure_code(read("PrototypePlayer.cs")) + "\n}")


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
        # Keep all live slot methods intact. Isolate the Unity and Mirror stand-ins.
        slots = read("PrototypeSessionManager.Saves.cs").replace("using Mirror;", "").replace(
            "namespace ClawCanopy.Prototype", "namespace ClawCanopy.Prototype.SlotFixture")
        (cwd / "Slots.cs").write_text(slots + settlement_code(), encoding="utf-8")
        shutil.copy(roslyn / "csc.runtimeconfig.json", cwd / "Controls.runtimeconfig.json")
        refs = ("System.Private.CoreLib", "System.Runtime", "System.Console", "System.Text.Json", "System.Memory",
                "System.Security.Cryptography.Algorithms", "System.Security.Cryptography.Primitives",
                "System.Linq", "System.Collections", "System.IO.FileSystem", "netstandard")
        subprocess.run([cls.dotnet, roslyn / "csc.dll", "/nologo", "/out:Controls.dll",
                        *(f"/r:{libs / (r + '.dll')}" for r in refs),
                        "Production.cs", "Slots.cs", HERE / "SlotChecks.cs", HERE / "GuestChecks.cs",
                        HERE / "CheckpointFlowChecks.cs",
                        HERE / "ControlsHarness.cs", HERE / "LabelChecks.cs",
                        HERE / "SeatChecks.cs", HERE / "LightChecks.cs", HERE / "RecoveryChecks.cs",
                        HERE / "DepartureChecks.cs", HERE / "DragChecks.cs", HERE / "DriveChecks.cs",
                        HERE / "MappedDriveChecks.cs",
                        HERE / "JumpChecks.cs", HERE / "BodyChecks.cs", HERE / "CrewChecks.cs",
                        HERE / "TurnChecks.cs", HERE / "FootstepChecks.cs", HERE / "LocalStepChecks.cs",
                        HERE / "FieldFocusChecks.cs", HERE / "ShopInputChecks.cs", HERE / "CrewPriorityChecks.cs",
                        HERE / "UseTurnChecks.cs", HERE / "ReviveReelChecks.cs",
                        HERE / "QuotaChecks.cs", SOURCE.parent / "Economy/QuotaLedger.cs"],
                       cwd=cwd, check=True)

    def run_case(self, *steps):
        # Only steps in the same run_case share fake preferences. Subtests are isolated.
        directory = Path(tempfile.mkdtemp(dir=self.cwd, prefix=self._testMethodName))
        for step in steps:
            subprocess.run([self.dotnet, self.cwd / "Controls.dll", step],
                           cwd=directory, check=True)

    def test_save_slots(self):
        for case in ("roundtrip", "corrupt", "duplicates", "failed-read", "failed-write", "gates", "startup"):
            with self.subTest(case=case):
                self.run_case("slots/" + case)

    def test_shop_input(self):
        for case in ("repeat", "remap", "held", "full", "partial", "last-point", "poor", "authority",
                     "shared", "both", "depleted", "blur-held", "blur-edge", "device", "menu"):
            with self.subTest(case=case):
                self.run_case("slots/input-" + case)

    def test_purchase_write_recovery(self):
        for buyer in ("host", "guest"):
            for action in ("retry", "press", "reopen", "backup"):
                with self.subTest(buyer=buyer, action=action):
                    self.run_case(f"slots/input-fault-{buyer}-{action}")

    def test_purchase_checkpoint_timer(self):
        for buyer in ("host", "guest"):
            for action in ("timer", "hunt", "backoff", "replace", "supersede", "switch"):
                with self.subTest(buyer=buyer, action=action):
                    self.run_case(f"slots/input-fault-{buyer}-{action}")

    def test_slot_settlement(self):
        for case in ("wipe", "expiry", "extract", "lost", "failure", "expiry-failure",
                     "extract-failure", "switch", "retry"):
            with self.subTest(case=case):
                self.run_case("slots/settle-" + case)

    def test_checkpoint_session_flow(self):
        for case in ("guest-rejoin", "host-returns", "host-lost", "leave-pending", "leave-retried",
                     "expiry-first", "retry-first", "quota-pass", "quota-fail"):
            with self.subTest(case=case):
                self.run_case("slots/flow-" + case)

    def test_guest_purchase(self):
        for case in ("rejoin", "settlement", "late", "host-away", "host-dead", "transition"):
            with self.subTest(case=case):
                self.run_case("slots/guest-" + case)

    def test_overlapping_slot_writers(self):
        directory = Path(tempfile.mkdtemp(dir=self.cwd, prefix="overlap"))
        command = [self.dotnet, self.cwd / "Controls.dll"]
        # The first process keeps the actual FileShare.None lock until explicitly released.
        with subprocess.Popen(command + ["slots/owner"], cwd=directory, stdin=subprocess.PIPE,
                              stdout=subprocess.PIPE, text=True) as owner:
            try:
                self.assertEqual(owner.stdout.readline().strip(), "locked")
                subprocess.run(command + ["slots/contender"], cwd=directory, check=True, timeout=15)
            finally:
                owner.communicate(input="release\n", timeout=15)
            self.assertEqual(owner.returncode, 0)
        subprocess.run(command + ["slots/reopen"], cwd=directory, check=True, timeout=15)

    def test_footstep_reach(self):
        self.run_case("footsteps")

    def test_local_step_support(self):
        for peer in ("host", "guest"):
            with self.subTest(peer=peer):
                self.run_case("local-steps/" + peer)

    def test_quota_checkpoints(self):
        for case in ("roundtrip", "failed", "saturation", "invalid", "history"):
            with self.subTest(case=case):
                self.run_case("quota/" + case)

    def test_persistence_across_processes(self):
        self.run_case("save", "reload-reset", "defaults")

    def test_invalid_layouts(self):
        self.run_case("invalid")

    def test_device_loss_and_reconnect(self):
        self.run_case("devices")

    def test_field_focus_gap(self):
        for case in ("missing", "idle", "held", "disabled", "drag", "reel", "body-null", "body-reset",
                     "body-gap", "body-drop", "pod-short", "pod-long", "pod-near", "pod-reset",
                     "pod-delay", "pod-late", "latched", "paused", "disconnect", "independent",
                     "guest", "guest-grip", "guest-drag", "device-grip", "not-ready",
                     "nonlocal", "spectator", "flight"):
            with self.subTest(case=case):
                self.run_case("field-focus/" + case)

    def test_binding_capture_and_escape(self):
        self.run_case("capture")

    def test_spectator_transitions(self):
        self.run_case("spectator")

    def test_revive_reel(self):
        for case in ("spawn", "stand", "deployment", "return", "held", "fresh",
                     "remap", "remap-fresh", "blur", "missing", "late", "early",
                     "queued", "unseen", "unseen-fresh", "unseen-unready", "immediate-neutral",
                     "subtick", "late-fresh", "transition-wait", "transition-wait-blur",
                     "transition-return", "transition-return-blur"):
            with self.subTest(case=case):
                self.run_case("revive-reel/" + case)

    def test_phase_reset_model(self):
        for case in ("model-wait", "model-wait-fresh", "model-shop", "model-deploy", "model-late", "model-late-walk"):
            with self.subTest(case=case):
                self.run_case("revive-reel/" + case)

    def test_rescue_input(self):
        for case in ("rescue-holds", "rescue-gesture", "rescue-menu"):
            with self.subTest(case=case):
                self.run_case(case)

    def test_mouse_only_spectator(self):
        self.run_case("mouse-only")

    def test_debug_overlay_close(self):
        for key in ("F5", "Escape"):
            for mode in ("foot", "flight", "seated", "spectator-left", "spectator-right"):
                with self.subTest(key=key, mode=mode):
                    self.run_case(f"overlay/{key}/{mode}")

    def test_world_hud_and_commands(self):
        self.run_case("labels")

    def test_rapid_stand(self):
        for case in ("held", "tap", "remap", "remap-held", "ack-first", "retry", "F5", "Escape",
                     "dev-double", "dev-ack-between", "normal-double"):
            with self.subTest(case=case):
                self.run_case("seat/" + case)

    def test_interaction_ray(self):
        for case in ("self", "blocker", "crew", "late-blocker", "late-crew", "legacy", "limits"):
            with self.subTest(case=case):
                self.run_case("body/ray-" + case)

    def test_body_use(self):
        for case in ("fallback", "hold", "mapped-hold", "cab", "mapped-cab", "miss", "switch", "menu",
                     "jump", "mapped-jump", "drop", "mapped-drop", "transfer", "reject", "lost"):
            with self.subTest(case=case):
                self.run_case("body/" + case)

    def test_pickup_impact(self):
        for case in ("impact-hold", "impact-miss", "impact-tap", "impact-cab"):
            with self.subTest(case=case):
                self.run_case("body/" + case)

    def test_crew_use_priority(self):
        for case in ("tap", "hold", "proxy", "direct", "behind", "wall", "blocked-side",
                     "seat", "button", "seat-front", "button-front", "drop-tap", "drop-hold",
                     "drop-button", "drop-seat", "seated", "dead", "revived"):
            with self.subTest(case=case):
                self.run_case("priority/" + case)

    def test_same_frame_use_turn(self):
        for mode in ("seat", "unlocked", "field", "debug", "remap"):
            with self.subTest(gate=mode):
                self.run_case("use-turn/gate-" + mode)
        for target in ("crew", "dino"):
            for timing in ("early", "due", "rendered", "synced"):
                for gesture in ("tap", "hold"):
                    case = f"{target}-{timing}-{gesture}"
                    with self.subTest(case=case):
                        self.run_case("use-turn/" + case)

    def test_crew_carry(self):
        for case in ("collider", "fallback", "aim", "blocked", "eligibility", "claim",
                     "carrier-disconnect", "body-disconnect", "death", "tick-death"):
            with self.subTest(case=case):
                self.run_case("crew/" + case)

    def test_crew_carry_gates(self):
        for case in ("crew", "mapped-crew"):
            with self.subTest(case=case):
                self.run_case("body/" + case)

    def test_jump(self):
        for case in ("foot", "remap", "blocked", "menu", "debug", "flight", "server",
                     "dev-sync", "dev-delay", "dev-remap", "drag", "drag-remap"):
            with self.subTest(case=case):
                self.run_case("jump/" + case)

    def test_long_names_and_reset(self):
        self.run_case("long-labels")

    def test_light_controls(self):
        for case in ("foot", "driver", "driver-off", "seat", "spectator", "field-menu", "debug-menu", "focus"):
            with self.subTest(case=case):
                self.run_case("light/" + case)

    def test_rear_turn(self):
        for case in ("fresh", "timing", "pitch", "cursor", "menu", "debug", "grip", "legacy",
                     "menu-grip", "menu-legacy"):
            with self.subTest(case=case):
                self.run_case("turn/" + case)

    def test_driver_and_foot_axes(self):
        self.run_case("drive-axes")

    def test_mapped_drive_exit(self):
        for case in ("braked", "simultaneous", "remap-braked", "remap-simultaneous"):
            with self.subTest(case=case):
                self.run_case("mapped-drive/" + case)

    def test_mapped_delivery_transitions(self):
        for case in ("delivery", "remap-delivery"):
            with self.subTest(case=case):
                self.run_case("mapped-drive/" + case)

    def test_mapped_steering_packets(self):
        for case in ("steering", "backlog"):
            with self.subTest(case=case):
                self.run_case("mapped-drive/" + case)

    def test_cab_view(self):
        self.run_case("cab-view")

    def test_drag_range_release_reclaim(self):
        self.run_case("recovery/drag-range")

    def test_recovery_routing(self):
        for case in ("remap", "hook", "unload", "no-winch", "secure-release",
                     "drag-reel", "field-menu", "debug-menu", "driver", "release-edge",
                     "exit-held", "release-repeat"):
            with self.subTest(case=case):
                self.run_case("recovery/" + case)

    def test_departure_boundaries(self):
        for case in ("hold", "aim", "release", "unsampled", "stale", "missing-keyboard",
                     "Escape", "F5", "late-neutral", "stand-first", "poll-first",
                     "second-pilot", "last-seat", "last-board", "spectator", "wipe",
                     "two-holds", "cancel-restart", "accepted-boards"):
            with self.subTest(case=case):
                self.run_case("pod/" + case)

    def test_immediate_recovery_release(self):
        for case in ("drag-use", "reel-use", "both", "remapped", "field", "debug",
                     "release-first", "keep-reel", "keep-drag", "still-held", "due", "release-g"):
            with self.subTest(case=case):
                self.run_case("recovery/fast-" + case)


if __name__ == "__main__":
    unittest.main(verbosity=2)
