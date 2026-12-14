#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ClawCanopy.Prototype
{
    // Only the hook route shares the deck. Obstruction is always server-only.
    public sealed class DriverPairCheck : MonoBehaviour
    {
        [Serializable] private sealed class DriverSample
        {
            public string phase;
            public uint vehicle;
            public int frame, listeners, denials, steps;
            public double time, expiry;
            public bool driven, notice, controller, canopy, brake;
            public float fov, viewError, throttle, steer, wheel;
            public Vector3 feet, truck;
        }

        [Serializable] private sealed class CargoSample
        {
            public string phase, receipt, species, revision;
            public uint truck, winch, body, driver;
            public int frame, count, cash, credit, parts, pairs, ignored;
            public bool large, claimed, attached, secured, delivered, hook, smallFits, largeFits, driven, frozen;
            public float bedGap;
            public Vector3 center;
        }

        [Serializable] private sealed class Report
        {
            public string run, role, scope, phase, endpoint, error = "";
            public int pid, day, denials, forward, neutral, steering;
            public uint host, guest, truck;
            public float footFov;
            public Vector3 exit;
            public bool complete, slotless, cleaned, finalBrake, oldViewGone;
            public int finalListeners;
            public float finalSteer, finalThrottle, finalWheel;
            public List<DriverSample> samples = new List<DriverSample>();
            public string arm = "", cargoStage = "";
            public int releaseRequests;
            public int poseRows;
            public string poseFormat;
            public bool hookMode, haulMode;
            public HookEvidence hook;
            public List<CargoSample> loads = new List<CargoSample>();
        }

        private readonly Report report = new Report();
        private readonly WaitForEndOfFrame rendered = new WaitForEndOfFrame();
        private PrototypeSessionManager manager;
        private CampaignLoopback loop;
        private PrototypePlayer host, guest;
        private PrototypeTruck truck;
        private PrototypeWinch winch;
        private PrototypeCarcass cargo;
        private ulong loadedRevision;
        private bool Loaded => report.arm != "";
        private bool poseRequested;
        private bool Large => report.arm == "large";
        private string Species => Large ? "TRex" : "Raptor";
        private Camera view;
        private AudioListener ear;
        private GameObject blocker;
        private string folder, root, failure;
        private bool watchHunt;
        private double deadline;
        private const float Deck = 150f, WalkPitch = 3.375f, DrivePitch = 7.375f;
        private const string Denial = "InvokeUserCode_TargetExitBlocked__NetworkConnectionToClient__UInt32";
        private bool Hosting => report.role == "host";
        private PrototypePlayer Local => Hosting ? host : guest;
        private PrototypeRun Run => manager.Run;
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private string At(string name) => Path.Combine(folder, name);
        private static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-driver-pair")) return;
            try
            {
                string[] flags = { "-csdev", "-cs-driver-pair", "-cs-driver-role", "-cs-driver-run" };
                const string cargoFlag = "-cs-driver-cargo";
                string arm = "";
                if (args.Contains(cargoFlag))
                {
                    flags = flags.Concat(new[] { cargoFlag }).ToArray();
                    arm = args[Array.IndexOf(args, cargoFlag) + 1];
                    Check(arm == "small" || arm == "large", "Invalid driver cargo arm");
                }
                const string poseFlag = "-cs-driver-pose";
                if (args.Contains(poseFlag))
                {
                    Check(arm != "", "Pose capture requires cargo");
                    flags = flags.Concat(new[] { poseFlag }).ToArray();
                }
                const string hookFlag = "-cs-driver-hook";
                const string haulFlag = "-cs-driver-haul";
                if (args.Contains(haulFlag))
                {
                    Check(arm == "" && !args.Contains(hookFlag), "Haul must run alone");
                    flags = flags.Concat(new[] { haulFlag }).ToArray();
                    arm = "small";
                }
                if (args.Contains(hookFlag))
                {
                    Check(arm == "", "Hook requires empty driver route");
                    flags = flags.Concat(new[] { hookFlag }).ToArray();
                }
                Check(!Application.isBatchMode && flags.All(f => args.Count(a => a == f) == 1) &&
                    args.All(a => !a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) || flags.Contains(a)),
                    "Dedicated driver launcher required");
                string role = args[Array.IndexOf(args, flags[2]) + 1];
                string token = args[Array.IndexOf(args, flags[3]) + 1];
                Check((role == "host" || role == "guest") && Guid.ParseExact(token, "N").ToString("N") == token &&
                    token[12] == '4' && "89ab".Contains(token[16]), "Invalid driver arguments");
                string path = Path.Combine(Path.GetTempPath(), "driver-pair-" + token);
                Check((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                    File.ReadAllText(Path.Combine(path, "run.txt")) == token &&
                    !File.Exists(Path.Combine(path, role + ".json")), "Invalid evidence directory");
                Application.runInBackground = true;
                var test = new GameObject("Driver pair").AddComponent<DriverPairCheck>();
                test.folder = path;
                test.report.run = token;
                test.report.role = role;
                test.report.arm = arm;
                test.poseRequested = args.Contains(poseFlag);
                test.report.hookMode = args.Contains(hookFlag);
                test.report.haulMode = args.Contains(haulFlag);
                if (test.report.hookMode || test.report.haulMode) test.report.hook = new HookEvidence();
                if (arm != "") test.report.cargoStage = "setup";
                test.report.pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                test.deadline = Now + 150;
                test.StartCoroutine(test.Guard());
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private void Mark(string name)
        {
            File.WriteAllText(At(name + ".tmp"), report.run);
            File.Move(At(name + ".tmp"), At(name));
        }

        private bool Seen(string name)
        {
            if (!File.Exists(At(name))) return false;
            Check(File.ReadAllText(At(name)) == report.run, "Stale marker " + name);
            return true;
        }

        private void Isolation(bool inspect)
        {
            Check(manager && manager == NetworkManager.singleton && manager.SaveCheckPinned(root) &&
                manager.SaveCheckClosed && loop && loop.Port == 17985 &&
                manager.transport == loop && Transport.active == loop, "Isolation lost");
            if (inspect) Check((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0 &&
                !Directory.EnumerateFileSystemEntries(root).Any(), "Save scope changed");
        }

        private void OnDestroy()
        {
            NetworkDiagnostics.InMessageEvent -= Incoming;
            RemoveKeys();
        }

        private void Update()
        {
            if (Now > deadline) { Debug.LogError("Driver watchdog " + report.phase); Application.Quit(2); }
        }

        private IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Trial());
            while (stack.Count > 0)
            {
                object wait;
                try
                {
                    Check(failure == null, failure);
                    Check(!File.Exists(At("abort")), "Peer cancelled");
                    if (root != null) Isolation(false);
                    if (watchHunt) Check(Run && Run.IsNightActive && Run.Day == report.day && host &&
                        host.netId == report.host && host.IsAlive && !host.DriverNotice && host.DriverUntil == 0, "Hunt or host changed");
                    if (Hosting && guest) Check(!guest.DriverNotice && guest.DriverUntil == 0, "Host received guest notice");
                    if (trackingHook) Check(!guest.IsDragging && !guest.GripLatched &&
                        (report.haulMode || !cargo.IsSecured) && !cargo.IsDelivered &&
                        (!cargo.IsAttached || cargo.IsClaimedBy(truck.netId)),
                        "Unexpected hand or load state");
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception e)
                {
                    report.error = (Loaded ? report.cargoStage + " " : "") + report.phase + " " + e;
                    Debug.LogError(report.error);
                    break;
                }
                yield return wait;
            }
            NetworkDiagnostics.InMessageEvent -= Incoming;
            try
            {
                RemoveKeys();
                if (report.error == "") { Isolation(true); report.slotless = report.complete = true; }
                File.WriteAllText(At(report.role + ".json"), JsonUtility.ToJson(report, true));
                Mark(report.role + (report.complete ? ".done" : ".failure"));
                Application.Quit(report.complete ? 0 : 1);
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private IEnumerator Until(string label, Func<bool> predicate, double limit = 15)
        {
            report.phase = label;
            double end = Now + limit;
            while (!predicate())
            {
                Check(Now < end, "Timeout " + label);
                yield return null;
            }
        }

        private IEnumerator Barrier(string phase)
        {
            Isolation(true);
            Mark(report.role + "." + phase);
            yield return Until(phase, () => Seen((Hosting ? "guest." : "host.") + phase), 45);
        }

        private static bool Hatch(PrototypePlayer p)
        {
            var d = p.transform.position - PrototypeDeliveryBay.Pod;
            return p.IsAlive && !p.Seated && Mathf.Abs(d.y) < .4f && Mathf.Abs(d.z - 2.05f) < .25f &&
                Mathf.Abs(d.x) < 2.6f;
        }

        private bool Deployed() => Run.IsNightActive && Hatch(host) && Hatch(guest) &&
            Mathf.Abs(host.transform.position.x - guest.transform.position.x) > 1;

        private void OpenGuest()
        {
            Check(!Hosting && manager.LobbyReady && manager.mode == NetworkManagerMode.Offline, "Expected lobby");
            manager.networkAddress = "127.0.0.1";
            manager.StartClient();
        }

        private bool Ready() => NetworkClient.ready && NetworkClient.localPlayer && Run;


        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            try
            {
                if (Hosting && trackingHook && info.message is CommandMessage command)
                    HookCommand(command,info.channel);
                if (info.message is RpcMessage rpc)
                {
                    var method = Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(rpc.functionHash)?.Method;
                    if (method?.Name != Denial) return;
                    var reader = new NetworkReader(rpc.payload);
                    Check(!Hosting && guest && guest.isOwned && method.DeclaringType == typeof(PrototypePlayer) &&
                        rpc.netId == report.guest && rpc.componentIndex == guest.ComponentIndex &&
                        info.channel == Channels.Reliable && reader.ReadVarUInt() == report.truck &&
                        reader.Remaining == 0, "Misdirected denial");
                    Check(++report.denials <= 2, "Extra denial");
                    return;
                }
                if (!Hosting || !guest || !(info.message is CommandMessage msg) ||
                    msg.netId != report.guest || msg.componentIndex != guest.ComponentIndex ||
                    Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(msg.functionHash)?.Method.Name
                        .StartsWith("InvokeUserCode_CmdFieldInput__", StringComparison.Ordinal) != true) return;
                var r = new NetworkReader(msg.payload);
                var move = r.ReadVector2();
                float yaw = r.ReadFloat(), pitch = r.ReadFloat();
                if (pitch != WalkPitch && pitch != DrivePitch) return;
                bool driving = pitch == DrivePitch;
                Check(info.channel == Channels.Reliable && !r.ReadBool() && !r.ReadBool() && !r.ReadBool() &&
                    !r.ReadBool() && r.ReadBool() == driving && !r.ReadBool() &&
                    r.ReadVarUInt() == guest.RescueGeneration && r.Remaining == 0, "Bad marked input");
                if (driving)
                {
                    Check(guest.DriverId == report.truck && move == new Vector2(.625f,.375f) && yaw == 0,
                        "Wrong driver input");
                    report.steering++;
                }
                else
                {
                    Check(guest.DriverId == 0 && yaw == 180, "Walk in cab");
                    if (move == Vector2.up) report.forward++;
                    else if (move == Vector2.zero && report.forward > 0) report.neutral++;
                    else throw new InvalidOperationException("Wrong walking input");
                }
            }
            catch (Exception e) { failure = e.ToString(); }
        }

        private void BuildDeck()
        {
            Check(!Physics.CheckBox(Vector3.up*Deck,new Vector3(16,12,16),Quaternion.identity,~0,
                QueryTriggerInteraction.Ignore), "Occupied test area");
            var deck = new GameObject("Driver pair deck").AddComponent<BoxCollider>();
            deck.size = new Vector3(32,6,32);
            deck.transform.position = Vector3.up * (Deck - 3);
            Physics.SyncTransforms();
        }

        private void Stage()
        {
            if (!report.hookMode && !report.haulMode) BuildDeck();
            var body = truck.Body;
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.transform.SetPositionAndRotation(Vector3.up * (Deck + 6), Quaternion.identity);
            Physics.SyncTransforms();
            float bottom = truck.GetComponentsInChildren<Collider>().Where(c => c.enabled &&
                !c.isTrigger && c.attachedRigidbody == body).Min(c => c.bounds.min.y);
            body.transform.position += Vector3.up * (Deck - bottom);
            Physics.SyncTransforms();
            Check(truck.TryDriverExit(out report.exit) && Mathf.Abs(report.exit.y - Deck) < .2f,
                "No clear supported driver side");
            blocker = new GameObject("Driver exit blocker");
            blocker.SetActive(false);
            blocker.AddComponent<BoxCollider>().size = new Vector3(1.4f,2,1.4f);
            blocker.transform.position = report.exit + Vector3.up*.9f;
            host.RescuePlace(new Vector3(6,Deck+.1f,-4));
            guest.RescuePlace(report.exit);
            Physics.SyncTransforms();
        }

        private void Block(bool active)
        {
            blocker.SetActive(active);
            Physics.SyncTransforms();
            bool clear = truck.TryDriverExit(out var point);
            Check(clear != active && (!clear || Vector3.Distance(point, report.exit) < .02f),
                "Unexpected standing probe " + active);
        }

        private T Control<T>(string name) => (T)typeof(PrototypeTruck).GetField(name,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(truck);

        private void Released()
        {
            Check(!truck.IsDriven && !truck.Reversing && !truck.HeadlightsOn &&
                Control<float>("_throttle") == 0 && Control<float>("_steer") == 0 &&
                Control<float>("_wheel") == 0 && Control<bool>("_brake"), "Truck controls retained");
        }

        private int Listeners() => FindObjectsByType<AudioListener>(FindObjectsSortMode.None)
            .Count(a => a.isActiveAndEnabled);

        private void View(bool cab)
        {
            Check(view && view.isActiveAndEnabled && Camera.main == view && ear && ear.isActiveAndEnabled &&
                ear.transform == view.transform && Local.GetComponentInChildren<Camera>() == view &&
                Local.GetComponentInChildren<AudioListener>() == ear && Listeners() == 1 &&
                Local.DriverCameraId == (cab ? report.truck : 0u) &&
                Mathf.Abs(view.fieldOfView - (cab ? 70f : report.footFov)) < .01f &&
                Vector3.Distance(view.transform.position, cab ? truck.DriverViewPosition :
                    Local.transform.position + Vector3.up*Local.EyeHeight) < .02f, "Camera/listener mismatch");
        }

        private bool State(bool cab) => truck && guest && truck.IsDriven == cab &&
            guest.DriverId == (cab ? report.truck : 0u) && guest.DriverHasViewTruck == cab &&
            guest.GetComponent<CharacterController>().enabled == (Hosting && !cab) &&
            (cab ? Vector3.Distance(guest.transform.position,truck.Seat.position) < .15f :
                Mathf.Abs(guest.transform.position.y-Deck) < .25f);

        private IEnumerator Sample(string phase, bool cab, int count, bool denied = false)
        {
            yield return rendered;
            Check(State(cab) && host.DriverId == 0 && host.netId == report.host &&
                guest.netId == report.guest && truck.netId == report.truck && guest.IsAlive &&
                !host.IsSpectator && !guest.IsSpectator && !Local.ReturningToShip(Run) &&
                Local.PodRoster.Count == 2 && Local.isOwned && Local.isLocalPlayer &&
                !(Hosting ? guest : host).isOwned && guest.DriverHasAuthorityTruck == (Hosting && cab) &&
                loop.VerifyEndpoint(Hosting) == report.endpoint, "Crew or seat changed " + phase);
            View(!Hosting && cab);
            Check(report.denials == (Hosting ? 0 : count) && guest.DriverNotice == (!Hosting && denied) &&
                (denied && !Hosting ? guest.DriverUntil > Time.unscaledTimeAsDouble : guest.DriverUntil == 0),
                "Wrong denial state " + phase);
            report.samples.Add(new DriverSample {
                phase=phase, frame=Time.frameCount, time=Time.unscaledTimeAsDouble, expiry=guest.DriverUntil,
                feet=guest.transform.position, truck=truck.transform.position, vehicle=guest.DriverId,
                driven=truck.IsDriven, controller=guest.GetComponent<CharacterController>().enabled,
                listeners=Listeners(), fov=view.fieldOfView, viewError=Vector3.Distance(view.transform.position, Local.ViewPosition),
                denials=report.denials, notice=guest.DriverNotice, steps=Local.DriverSteps,
                canopy=view.GetComponents<AudioSource>().Any(a => a.clip && a.clip.name=="ancient_canopy_loop" && a.isPlaying),
                throttle=Hosting ? Control<float>("_throttle") : 0, steer=Hosting ? Control<float>("_steer") : 0,
                wheel=Hosting ? Control<float>("_wheel") : 0, brake=Hosting && Control<bool>("_brake")
            });
            if (Loaded && (phase == "cab2" || phase == "denied2" || phase == "steering"))
                LoadSample(phase,report.guest);
            yield return Barrier(phase);
        }

        private IEnumerator Enter(int attempt)
        {
            if (!Hosting)
            {
                // Aim at the chassis, not the authored view point above the seat.
                Vector3 aim = truck.transform.position + Vector3.up*.55f - guest.ViewPosition;
                var angles = Quaternion.LookRotation(aim).eulerAngles;
                guest.PodInput(Vector2.zero, angles.y, Mathf.DeltaAngle(0,angles.x),false);
                guest.PodAction(0);
            }
            yield return Until("entry " + attempt, () => State(true));
            yield return Sample("cab" + attempt,true,attempt-1);
            if (Hosting) Block(true);
            yield return Barrier("block" + attempt);
            if (!Hosting)
            {
                yield return new WaitForSeconds(.18f);
                guest.PodAction(0);
                yield return Until("notice", () => guest.DriverNotice && report.denials == attempt);
                Mark("notice" + attempt);
            }
            else yield return Until("guest denial", () => Seen("notice" + attempt));
            yield return Sample("denied" + attempt,true,attempt,true);
        }

        private IEnumerator Walk()
        {
            double expiry = guest.DriverUntil;
            if (Hosting) Block(false);
            yield return Barrier("clear");
            if (!Hosting)
            {
                yield return new WaitForSeconds(.18f);
                Check(guest.DriverNotice, "Notice expired before retry");
                guest.PodAction(0);
            }
            yield return Until("foot exit", () => State(false) &&
                Vector3.Distance(guest.transform.position,report.exit) < .3f);
            if (Hosting) Released();
            else Check(Time.unscaledTimeAsDouble < expiry && guest.DriverUntil == 0, "Late notice clear");
            yield return Sample("foot",false,1);
            if (!Hosting)
            {
                double end = Now+5;
                while (guest.transform.position.z > report.exit.z-1.1f)
                {
                    Check(Now < end,"No guest movement");
                    guest.PodInput(Vector2.up,180,WalkPitch,false);
                    yield return null;
                }
                guest.PodInput(Vector2.zero,180,WalkPitch,false);
                Mark("neutral");
            }
            yield return Until("forward and neutral", () => Seen("neutral") &&
                (!Hosting || (report.forward > 0 && report.neutral == 1)) &&
                guest.transform.position.z <= report.exit.z-1);
            yield return new WaitForSecondsRealtime(.35f);
            yield return Sample("walk",false,1);
        }

        // Isolate the lifecycle transition. The server stages pickup, never the claim.
        private IEnumerator SecureCargo()
        {
            report.phase = "cargo setup";
            winch = truck.GetComponent<PrototypeWinch>();
            Check(winch && winch.netId == truck.netId && !winch.HasHookTargetId && !winch.Target &&
                winch.SecuredCount == 0 && winch.CanFit(false) && winch.CanFit(true), "Expected empty truck");
            int cash = Run.Cash, credit = Run.QuotaCredit;
            yield return Barrier("empty");
            if (Hosting)
            {
                var prefab = manager.spawnPrefabs.Single(p => p &&
                    p.TryGetComponent<PrototypeCarcass>(out var body) && body.SpeciesKey == Species);
                // Lateral orientation keeps the full-length tow on the flat deck.
                var obj = Instantiate(prefab,new Vector3(0,Deck+.1f,-9),
                    Large ? Quaternion.Euler(0,90,0) : Quaternion.identity);
                NetworkServer.Spawn(obj);
                cargo = obj.GetComponent<PrototypeCarcass>();
                var target = obj.GetComponent<PrototypeHuntTarget>();
                var rig = obj.GetComponent<PrototypeCreatureRagdoll>();
                Physics.SyncTransforms();
                target.TakeDamage(10000);
                Check(target.IsDead && rig && rig.IsActive && cargo.IsLarge == Large, "Cargo death handoff");
                yield return new WaitForSeconds(2);
                var original = host.transform.position;
                var pickup = truck.WinchPoint.position + Vector3.back*2.4f;
                // Preserve the fallen tow's ground height when translating it into cable range.
                if (Large) pickup.y = cargo.Body.worldCenterOfMass.y;
                rig.Relocate(cargo.Body.position + (pickup-cargo.Body.worldCenterOfMass),cargo.Body.rotation);
                host.RescuePlace(pickup + Vector3.back*2);
                Physics.SyncTransforms();
                Check(winch.TryAttach(cargo,host.transform) && winch.Target == cargo &&
                    cargo.IsClaimedBy(winch.netId),"Setup attach " + winch.Status);
                bool secured = winch.TrySecure();
                Check(secured, "Setup secure " + winch.Status);
                host.RescuePlace(original);
                Physics.SyncTransforms();
                report.cargoStage = "retention";
                for (int i=0;i<25;i++) yield return new WaitForFixedUpdate();
                Mark("loaded");
            }
            else
            {
                yield return Until("server setup", () => Seen("loaded"));
                report.cargoStage = "replication";
                yield return Until("replicated truck claim", () =>
                {
                    cargo = NetworkClient.spawned.Values.Select(id => id.GetComponent<PrototypeCarcass>())
                        .SingleOrDefault(c => c && c.IsClaimedBy(winch.netId) && c.IsSecured);
                    return cargo && cargo.GetComponent<PrototypeCreatureRagdoll>().IsActive &&
                        winch.SecuredCount == 1 && !winch.HasHookTargetId;
                });
            }
            Check(Run.Cash == cash && Run.QuotaCredit == credit, "Payment during setup");
            loadedRevision = winch.OperationRevision;
            LoadSample("loaded",0);
            yield return Barrier("loaded");
            if (poseRequested) yield return CapturePoses();
            report.cargoStage = "retention";
        }

        // Read-only diagnostic. No physics sync, wake, network flush or pose writes.
        [Serializable] private sealed class PoseTrace
        {
            public string format = "driver-pose-2", run, role, arm, receipt, revision, mesh;
            public uint truck, body;
            public int pid, count, shapes;
            public bool complete;
            public string[] bones;
            public List<PosePoint> rows = new List<PosePoint>();
        }

        [Serializable] private sealed class PosePoint
        {
            public int pair, frame, interpolation;
            public string phase, revision;
            public uint body, truck, generation;
            public double realtime, local, fixedTime, timeline, buffer, lastBatch, adjustment, offset;
            public double playback;
            public double[] boneTimes;
            public RootKey[] snapshots;
            public Vector3 root, scale, rb, localCom, worldCom, recoveryCenter, bed, truckPosition;
            public Quaternion rotation, rbRotation, truckRotation;
            public bool kinematic, autoCom, rendererEnabled;
            public Vector3[] source, render, rigid;
            public ShapePoint[] colliders;
        }

        [Serializable] private sealed class RootKey
        {
            public double adjusted, arrival, inferredSource;
            public Vector3 position;
            public Quaternion rotation;
        }

        [Serializable] private sealed class ShapePoint
        {
            public string path, kind;
            public int owner;
            public bool enabled, active, trigger;
            public Vector3 local, world, boundsCenter, extents;
        }

        private static T ReadField<T>(object obj,string name)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            return (T)obj.GetType().GetField(name,flags).GetValue(obj);
        }

        private string PosePath(Transform part)
        {
            string key = "";
            while (part != cargo.transform)
            {
                Check(part,"Pose part outside cargo");
                key = "/" + part.name + "[" + part.GetSiblingIndex() + "]" + key;
                part = part.parent;
            }
            return "." + key;
        }

        private ShapePoint Shape(Collider c, Rigidbody[] parts)
        {
            Vector3 center;
            if (c is CharacterController controller) center = controller.center;
            else if (c is CapsuleCollider capsule) center = capsule.center;
            else if (c is SphereCollider sphere) center = sphere.center;
            else if (c is BoxCollider box) center = box.center;
            else throw new InvalidOperationException("Unknown shape " + c.GetType().Name);
            int owner = !c.attachedRigidbody ? -1 : c.attachedRigidbody == cargo.Body ? 0 :
                Array.IndexOf(parts,c.attachedRigidbody)+1;
            Check(owner != 0 || c.attachedRigidbody == cargo.Body, "Unknown shape owner");
            var bounds = c.bounds;
            return new ShapePoint { path=PosePath(c.transform), kind=c.GetType().Name, owner=owner,
                active=c.gameObject.activeInHierarchy, enabled=c.enabled, trigger=c.isTrigger,
                local=center, world=c.transform.TransformPoint(center),
                boundsCenter=bounds.center, extents=bounds.extents };
        }

        private IEnumerator CapturePoses()
        {
            report.cargoStage = "pose";
            var rig = cargo.GetComponent<PrototypeCreatureRagdoll>();
            var parts = ReadField<Rigidbody[]>(rig,"articulatedBodies");
            var shapes = cargo.GetComponentsInChildren<Collider>(true);
            var nt = cargo.GetComponent<NetworkTransformReliable>();
            var renderer = cargo.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.enabled &&
                r.sharedMesh && r.sharedMesh.name.StartsWith("Fallen ",StringComparison.Ordinal));
            var bones = renderer.bones;
            Check(nt && nt.target == cargo.transform && parts.Length == 14 && bones.Length == 15 &&
                bones[0] == cargo.transform && shapes.Any(c => c is CharacterController),
                "Pose schema requires network root, fallen rig and controller");
            for (int i=0;i<parts.Length;i++)
                Check(bones[i+1] && bones[i+1].name == "Skin " + parts[i].name, "Unexpected render binding");
            var trace = new PoseTrace { run=report.run, role=report.role, arm=report.arm, pid=report.pid,
                body=cargo.netId, truck=truck.netId, receipt=cargo.CargoId, revision=loadedRevision.ToString(),
                mesh=renderer.sharedMesh.name, shapes=shapes.Length,
                bones=parts.Select(p=>PosePath(p.transform)).ToArray() };

            void Record(string phase,int pair)
            {
                Check(cargo && cargo.netId == trace.body && cargo.CargoId == trace.receipt &&
                    winch.OperationRevision == loadedRevision && truck.netId == trace.truck &&
                    cargo.IsClaimedBy(winch.netId) && cargo.IsSecured && !cargo.IsDelivered &&
                    winch.SecuredCount == 1 && !winch.HasHookTargetId && !truck.IsDriven &&
                    guest && guest.DriverId == 0 && host.DriverId == 0, "Cargo changed during capture");
                var rb = cargo.Body;
                var multiplier = nt.sendIntervalMultiplier;
                double adjustment = NetworkServer.sendInterval * (multiplier-1);
                double offset = nt.timelineOffset ? NetworkServer.sendInterval * multiplier : 0;
                int count = ReadField<int>(rig,"_frameCount");
                var frames = ReadField<Array>(rig,"_frames");
                var times = new double[count];
                for (int i=0;i<count;i++) times[i]=ReadField<double>(frames.GetValue(i),"time");
                // Keys include Mirror's offset and may contain rewritten history.
                // lastBatch is the latest connection stamp, not tied to a particular transform.
                var keys = nt.clientSnapshots.Values.Select(k => new RootKey {
                    adjusted=k.remoteTime, arrival=k.localTime, inferredSource=k.remoteTime-adjustment-offset,
                    position=k.position, rotation=k.rotation }).ToArray();
                trace.rows.Add(new PosePoint {
                    pair=pair, phase=phase, frame=Time.frameCount, realtime=Now,
                    local=NetworkTime.localTime, fixedTime=Time.fixedTimeAsDouble, timeline=NetworkTime.time,
                    lastBatch=Hosting ? 0 : NetworkClient.connection.remoteTimeStamp,
                    buffer=NetworkClient.bufferTime, adjustment=adjustment, offset=offset, snapshots=keys,
                    generation=ReadField<uint>(rig,"_generation"), boneTimes=times,
                    playback=ReadField<double>(rig,"_playbackTime"),
                    body=cargo.netId, truck=truck.netId, revision=winch.OperationRevision.ToString(),
                    root=cargo.transform.position, rotation=cargo.transform.rotation, scale=cargo.transform.lossyScale,
                    rb=rb.position, rbRotation=rb.rotation, interpolation=(int)rb.interpolation,
                    kinematic=rb.isKinematic, autoCom=rb.automaticCenterOfMass,
                    localCom=rb.centerOfMass, worldCom=rb.worldCenterOfMass,
                    recoveryCenter=cargo.RecoveryCenter,
                    truckPosition=truck.transform.position, truckRotation=truck.transform.rotation,
                    bed=truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f)),
                    rendererEnabled=renderer.enabled && renderer.gameObject.activeInHierarchy,
                    source=parts.Select(p=>p.transform.position).ToArray(),
                    rigid=parts.Select(p=>p.position).ToArray(),
                    render=bones.Skip(1).Select(b=>b.position).ToArray(),
                    colliders=shapes.Select(c=>Shape(c,parts)).ToArray()
                });
            }

            yield return Barrier("poseReady");
            if (!Hosting)
            {
                yield return Until("host pose start", () => Seen("poseStart"));
                yield return new WaitForSecondsRealtime(.5f);
            }
            var tick = new WaitForFixedUpdate();
            double stop = double.PositiveInfinity;
            for (int pair=0;pair<80;pair++)
            {
                double next = Now+.05;
                yield return tick;
                Record("fixed",pair);
                yield return rendered;
                Record("render",pair);
                if (Hosting && pair==0) Mark("poseStart");
                if (!Hosting && trace.rows[trace.rows.Count-2].timeline-trace.rows[0].timeline >= 1.25 &&
                    NetworkTime.time-trace.rows[1].timeline >= 1.25)
                {
                    Mark("poseEnd");
                    trace.complete = true;
                    break;
                }
                if (Hosting && Seen("poseEnd"))
                {
                    if (double.IsPositiveInfinity(stop)) stop = Now+.15;
                    if (Now >= stop) { trace.complete = true; break; }
                }
                while (Now < next) yield return null;
            }
            trace.count = trace.rows.Count;
            report.poseRows = trace.count;
            report.poseFormat = trace.format;
            string name = report.role + ".pose.json";
            File.WriteAllText(At(name+".tmp"),JsonUtility.ToJson(trace));
            File.Move(At(name+".tmp"),At(name));
            Check(trace.complete,"Pose sample budget exhausted");
            yield return Barrier("poseSaved");
        }

        private void LoadSample(string phase, uint driver, bool released = false)
        {
            report.phase = phase;
            Check(cargo && winch && truck && truck.netId == report.truck && winch.netId == report.truck &&
                cargo.netId != 0 && NetworkClient.spawned.TryGetValue(cargo.netId,out var id) &&
                id == cargo.netIdentity && cargo.GetComponent<PrototypeHuntTarget>().IsDead &&
                cargo.isServer == Hosting && !cargo.isOwned && !truck.isOwned &&
                (Hosting ? NetworkServer.spawned[cargo.netId] == id &&
                    NetworkServer.spawned[truck.netId] == truck.netIdentity &&
                    cargo.connectionToClient == null && truck.connectionToClient == null : true),
                "Missing or client-owned load/truck " + phase);
            var parts = cargo.GetComponentsInChildren<Rigidbody>();
            var s = new CargoSample {
                phase=phase, frame=Time.frameCount, driver=driver, driven=truck.IsDriven,
                truck=truck.netId, winch=winch.netId, body=cargo.netId, receipt=cargo.CargoId,
                species=cargo.SpeciesKey, large=cargo.IsLarge, revision=winch.OperationRevision.ToString(),
                claimed=cargo.IsClaimedBy(winch.netId), attached=cargo.IsAttached, secured=cargo.IsSecured,
                delivered=cargo.IsDelivered, count=winch.SecuredCount, hook=winch.HasHookTargetId || winch.Target,
                smallFits=winch.CanFit(false), largeFits=winch.CanFit(true), cash=Run.Cash, credit=Run.QuotaCredit,
                parts=parts.Length, frozen=cargo.Body.isKinematic, center=cargo.Body.worldCenterOfMass
            };
            if (Hosting)
            {
                var truckShapes = truck.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToArray();
                foreach (var a in cargo.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger))
                    foreach (var b in truckShapes)
                    {
                        s.pairs++;
                        if (Physics.GetIgnoreCollision(a,b)) s.ignored++;
                    }
                if (!Large && !released)
                    s.bedGap = Vector3.Distance(s.center,truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f)));
            }
            report.loads.Add(s);
            var first = report.loads[0];
            // The report names the player driving. Each player's DriverId names the occupied truck.
            Check(s.body == first.body && s.receipt == first.receipt && !string.IsNullOrEmpty(s.receipt) &&
                s.large == Large && s.species == Species && !s.delivered && s.cash == first.cash &&
                s.credit == first.credit && s.driven == (driver != 0) &&
                host.DriverId == (driver == report.host ? report.truck : 0u) &&
                (!guest || guest.DriverId == (driver == report.guest ? report.truck : 0u)), "Load identity or crew changed");
            Check(loadedRevision > 0 && winch.OperationRevision == loadedRevision + (released ? 1UL : 0UL) &&
                s.count == (released ? 0 : 1) && !s.hook && s.smallFits == (released || !Large) &&
                s.largeFits == released && s.claimed == !released && s.attached == !released &&
                s.secured == !released, "Unexpected cargo operation " + winch.Status);
            Check(s.parts > 1 && parts.All(b => b.isKinematic == (!Hosting || (!released && !Large))) &&
                (!Hosting || (s.pairs > 0 && s.ignored == (released ? 0 : s.pairs) && s.bedGap < .01f)),
                "Rig mode, bed slot or truck ignores changed");
        }

        private IEnumerator Takeover()
        {
            report.cargoStage = "takeover";
            Check(truck.TryDriverExit(out var point),"Driver side no longer clear");
            host.RescuePlace(point);
            yield return new WaitForFixedUpdate();
            yield return Until("entry cooldown", () => host.DriverActionReady);
            var aim = Quaternion.LookRotation(truck.transform.position + Vector3.up*.55f - host.ViewPosition).eulerAngles;
            host.PodInput(Vector2.zero,aim.y,Mathf.DeltaAngle(0,aim.x),false);
            host.PodAction(0);
            var controller = host.GetComponent<CharacterController>();
            yield return Until("host driver", () => truck.IsDriven && host.DriverId == report.truck &&
                host.DriverHasAuthorityTruck && !controller.enabled &&
                Vector3.Distance(host.transform.position,truck.Seat.position)<.15f);
            yield return rendered;
            View(true);
            LoadSample("takeover",report.host);
            yield return Until("exit cooldown", () => host.DriverActionReady);
            Check(truck.TryDriverExit(out point),"Host exit obstructed");
            host.PodAction(0);
            yield return Until("host exit", () => !truck.IsDriven && host.DriverId == 0 &&
                !host.DriverHasAuthorityTruck && controller.enabled && controller.isGrounded &&
                Vector3.Distance(host.transform.position,point)<.3f);
            yield return rendered;
            View(false);
            Released();
            LoadSample("hostFoot",0);
            yield return Until("release cooldown", () => host.DriverActionReady);
            Check(Vector3.Distance(host.transform.position,truck.transform.position)<5 &&
                winch.ObservedIntent(false)==PrototypeWinch.Intent.Unload, "Host cannot request unload");
            report.cargoStage = "unload";
            report.releaseRequests++;
            host.DriverUnload();
            yield return Until("host unload", () => !cargo.IsSecured && winch.SecuredCount == 0, 3);
            Check(!host.DriverActionReady, "Unload did not consume action cooldown");
            LoadSample("released",0,true);
            for (int i=0;i<10;i++) yield return new WaitForFixedUpdate();
            yield return rendered;
            View(false);
            Released();
            Check(host.PodRoster.Count == 1 && loop.VerifyEndpoint(true) == report.endpoint &&
                NetworkServer.connections.Count == 1 && host.DriverId == 0 && controller.isGrounded,
                "Host changed after release");
            LoadSample("stable",0,true);
        }

        private IEnumerator Disconnect()
        {
            if (Hosting)
            {
                yield return Until("authoritative steering", () => report.steering > 0 &&
                    Control<float>("_steer") == .625f && Control<float>("_throttle") == .375f &&
                    Control<bool>("_brake"));
                Check(!truck.TryDriverExit(out _),"Exit cleared before disconnect");
                Mark("steering");
            }
            else
            {
                do
                {
                    guest.DriverSteer(DrivePitch);
                    yield return null;
                } while (!Seen("steering"));
            }
            yield return Sample("steering",true,2,true);
            var previous = NetworkClient.connection;
            var roster = Local.PodRoster;
            if (Hosting)
            {
                Check(State(true) && !truck.TryDriverExit(out _) && Control<float>("_steer")==.625f &&
                    Control<float>("_throttle")==.375f && Control<bool>("_brake"), "Lost staged driver input");
                Mark("leave");
                yield return Until("seat cleanup", () => !guest && host.PodRoster.Count == 1 &&
                    PrototypePlayer.Active.Count == 1 && NetworkServer.connections.Count == 1 &&
                    !NetworkServer.spawned.ContainsKey(report.guest) && !NetworkClient.spawned.ContainsKey(report.guest));
                yield return new WaitForFixedUpdate();
                yield return rendered;
                Released();
                View(false);
                Check(host.PodRoster[0] == host && previous == NetworkClient.connection &&
                    loop.VerifyEndpoint(true) == report.endpoint && truck.netId == report.truck &&
                    !truck.TryDriverExit(out _), "Host changed or obstruction lost");
                report.finalSteer = Control<float>("_steer");
                report.finalThrottle = Control<float>("_throttle");
                report.finalWheel = Control<float>("_wheel");
                report.finalBrake = Control<bool>("_brake");
                if (Loaded) LoadSample("departed",0);
                Block(false);
            }
            else
            {
                yield return Until("disconnect consent", () => Seen("leave"));
                Check(State(true) && guest.DriverNotice, "Lost denied seat before StopClient");
                watchHunt = false;
                manager.StopClient();
                yield return Until("lobby", () => !NetworkClient.active && manager.LobbyReady &&
                    manager.mode == NetworkManagerMode.Offline);
                yield return null;
                yield return rendered;
                Check(!NetworkClient.ready && NetworkClient.connection == null && !NetworkClient.localPlayer &&
                    previous.owned.Count == 0 && NetworkClient.spawned.Count == 0 && roster.Count == 0 &&
                    !guest && !host && !view && !ear, "Guest ownership or old listener survived");
            }
            report.oldViewGone = !view && !ear;
            report.finalListeners = Listeners();
            report.cleaned = true;
            if (Loaded)
            {
                yield return Barrier("departed");
                if (Hosting) yield return Takeover();
                report.cargoStage = Hosting ? "released" : "offline";
            }
            yield return Barrier("clean");
        }

        [Serializable] private sealed class HookPlan
        {
            public string run, receipt, limb, revision;
            public uint body;
            public Vector3 point;
        }

        [Serializable] private sealed class HookEvidence
        {
            public HookPlan plan;
            public string use, release, secure, reel, drag, releaseRevision, commandLimb;
            public int uses, releases, holdFrames, cash, credit;
            public float duration, progress, commandRange;
            public uint expected, releaseTruck;
            public bool useEdge, releaseEdge, removed;
            public bool reelEdge, reelUp, secureEdge;
            public int reelPackets, neutralPackets, securePackets;
            public uint generation, secureTruck;
            public string secureRevision;
            public List<HaulTick> ticks = new List<HaulTick>();
            public string species;
            public List<HookFrame> frames = new List<HookFrame>();
        }

        [Serializable] private sealed class HookFrame
        {
            public string phase, limb, revision, prompt, status, receipt;
            public int frame;
            public uint target, body;
            public double timeline;
            public bool enabled, attached, claimed, dragging, secured, delivered;
            public int cash, credit, count;
            public float range, reach, operatorRange, gap, rawGap, motion, lateShift, cableError, startError;
            public Vector3 start, end, mount, anchor, raw, capsule, before;
            public Vector3 bed;
            public bool frozen;
        }

        private bool trackingHook;
        private Keyboard keys;
        private HookEvidence Hook => report.hook;
        private LineRenderer cable;
        private CapsuleCollider rootCapsule;
        private Vector3 previousAnchor;

        private void RemoveKeys()
        {
            if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
            keys = null;
        }

        private string Limb(RaycastHit hit)
        {
            var shape = hit.collider;
            if (!shape || shape.GetComponentInParent<PrototypeCarcass>() != cargo ||
                !shape.attachedRigidbody || shape.attachedRigidbody == cargo.Body) return "";
            return PosePath(shape.transform) + "/" + shape.GetType().Name + "#" +
                Array.IndexOf(shape.GetComponents<Collider>(),shape);
        }

        private bool TraceLimb(Vector3 origin, Vector3 direction, out RaycastHit hit) =>
            guest.InteractionRay(origin,direction.normalized,out hit,4f,~0,QueryTriggerInteraction.Ignore)
            && Limb(hit) != "";

        private HookPlan PlanHook()
        {
            var eye = guest.ViewPosition;
            // Prefer the widest unobstructed articulated target. Check a small aim margin
            // before locking one world point for the entire trial.
            foreach (var c in cargo.GetComponentsInChildren<Collider>()
                .Where(c => c.enabled && !c.isTrigger && c.attachedRigidbody && c.attachedRigidbody != cargo.Body)
                .OrderByDescending(c => c.bounds.extents.sqrMagnitude))
            {
                var point = c.bounds.center;
                var ray = point-eye;
                if (!TraceLimb(eye,ray,out var hit) || hit.collider != c) continue;
                if (!new[] {Vector3.up,Vector3.down,Vector3.left,Vector3.right,Vector3.forward,Vector3.back}
                    .All(axis => TraceLimb(eye,ray+axis*.04f,out var probe) && probe.collider == c)) continue;
                return new HookPlan { run=report.run, body=cargo.netId, receipt=cargo.CargoId,
                    revision=winch.OperationRevision.ToString(), point=point, limb=Limb(hit) };
            }
            throw new InvalidOperationException("Staging: no clear articulated limb");
        }

        private void HookCommand(CommandMessage msg,int channel)
        {
            if (msg.netId != report.guest || msg.componentIndex != guest.ComponentIndex) return;
            var method = Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(msg.functionHash)?.Method;
            if (method == null || method.DeclaringType != typeof(PrototypePlayer)) return;
            var name = method.Name;
            if (report.haulMode && name.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal))
                HaulInput(msg,channel);
            if (name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal))
                Check(new NetworkReader(msg.payload).ReadVarInt()!=0,"Use fell through to interaction");
            if (name.StartsWith("InvokeUserCode_CmdBodyUse__",StringComparison.Ordinal))
            {
                var r = new NetworkReader(msg.payload);
                Hook.expected = r.ReadVarUInt();
                bool hook = r.ReadBool(), drop = r.ReadBool();
                float yaw = r.ReadFloat(), pitch = r.ReadFloat();
                Check(channel==Channels.Reliable && ++Hook.uses==1 && Hook.releases==0 &&
                    Hook.expected==cargo.netId && hook && !drop && r.Remaining==0,"Wrong held Use command");
                var dir = Quaternion.Euler(Mathf.Clamp(pitch,-80,80),yaw%360,0)*Vector3.forward;
                Check(TraceLimb(guest.ViewPosition,dir,out var hit),"Command ray missed");
                Hook.commandRange = hit.distance;
                Hook.commandLimb = Limb(hit);
                Check(Hook.commandLimb==Hook.plan.limb,"Command changed limb");
            }
            if (name.StartsWith("InvokeUserCode_CmdWinchAction__",StringComparison.Ordinal))
            {
                var r = new NetworkReader(msg.payload);
                if (report.haulMode)
                {
                    Hook.secureTruck=r.ReadVarUInt();
                    byte action=r.ReadByte();
                    ulong seen=r.ReadVarULong();
                    Hook.secureRevision=seen.ToString();
                    Check(channel==Channels.Reliable && Hook.uses==1 && ++Hook.securePackets==1 &&
                        Hook.secureTruck==truck.netId && action==(byte)PrototypeWinch.Intent.Secure &&
                        seen==loadedRevision+1 && r.Remaining==0 && secureAllowed && Hook.neutralPackets>0,
                        "Unexpected secure command");
                    return;
                }
                Hook.releaseTruck = r.ReadVarUInt();
                byte intent = r.ReadByte();
                ulong revision = r.ReadVarULong();
                Hook.releaseRevision = revision.ToString();
                Check(channel==Channels.Reliable && Hook.uses==1 && ++Hook.releases==1 &&
                    Hook.releaseTruck==truck.netId && intent==(byte)PrototypeWinch.Intent.Unhook &&
                    revision==loadedRevision+1 && r.Remaining==0,"Wrong release command");
            }
        }

        private bool HookState(int step)
        {
            bool hooked = step==1;
            bool claimed = hooked || step==3;
            return winch.OperationRevision==loadedRevision+(ulong)step && winch.HasHookTargetId==hooked &&
                winch.Target==(hooked ? cargo : null) && cargo.IsAttached==claimed &&
                cargo.IsClaimedBy(truck.netId)==claimed && (!hooked || guest.GripWinchId==truck.netId) &&
                cargo.IsSecured==(step==3) && winch.SecuredCount==(step==3 ? 1 : 0);
        }

        private HookFrame ReadHook(string phase,int step,Vector3 before)
        {
            var plan = Hook.plan;
            Check(State(false) && guest.IsAlive && !guest.InShip && cargo.netId==plan.body &&
                cargo.CargoId==plan.receipt && !cargo.isOwned && !truck.isOwned && cargo.isServer==Hosting &&
                cargo.Body.isKinematic==(!Hosting || step==3) && cargo.GetComponent<PrototypeHuntTarget>().IsDead &&
                winch.netId==report.truck && HookState(step) &&
                Run.Cash==Hook.cash && Run.QuotaCredit==Hook.credit && !winch.MotionBlocked &&
                (!Hosting || guest.GripGrounded),"Hook state or economy changed");
            Vector3 origin = Hosting ? guest.ViewPosition : view.transform.position;
            Vector3 dir = Hosting ? plan.point-origin : view.transform.forward;
            bool aim=!report.haulMode || phase=="loose" || phase=="hooked";
            RaycastHit hit=default;
            if (aim) Check(TraceLimb(origin,dir,out hit) && Limb(hit)==plan.limb,"Aim lost in " + phase);
            Check(rootCapsule.enabled && rootCapsule.attachedRigidbody==cargo.Body &&
                cable.gameObject.activeInHierarchy && cable.useWorldSpace && cable.positionCount==2,
                "Root shape or cable unavailable");
            var f = new HookFrame {
                phase=phase, frame=Time.frameCount, timeline=NetworkTime.time, body=cargo.netId,
                receipt=cargo.CargoId, limb=aim ? Limb(hit) : "", range=hit.distance,
                bed=truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f)), frozen=cargo.Body.isKinematic,
                revision=winch.OperationRevision.ToString(), target=winch.Target ? winch.Target.netId : 0,
                dragging=guest.IsDragging || guest.GripLatched, secured=cargo.IsSecured,
                delivered=cargo.IsDelivered, cash=Run.Cash, credit=Run.QuotaCredit, count=winch.SecuredCount,
                claimed=cargo.IsClaimedBy(truck.netId), attached=cargo.IsAttached, status=winch.Status,
                enabled=cable.enabled, start=cable.GetPosition(0), end=cable.GetPosition(1),
                mount=truck.WinchPoint.position, anchor=cargo.RecoveryCenter, raw=cargo.Body.worldCenterOfMass,
                capsule=rootCapsule.transform.TransformPoint(rootCapsule.center), before=before,
                operatorRange=Vector3.Distance(guest.transform.position,truck.transform.position)
            };
            f.reach=Vector3.Distance(guest.transform.position,f.anchor);
            f.gap=Vector3.Distance(f.mount,f.anchor);
            f.rawGap=Vector3.Distance(f.mount,f.raw);
            f.motion=Vector3.Distance(previousAnchor,f.anchor);
            f.lateShift=Vector3.Distance(before,f.anchor);
            previousAnchor=f.anchor;
            f.cableError=Vector3.Distance(f.end,f.anchor);
            f.startError=Vector3.Distance(f.start,f.mount);
            if (!Hosting)
            {
                Check(Application.isFocused && Keyboard.current==keys,"Guest focus or keyboard lost");
                f.prompt=aim ? guest.DriverPrompt(hit.collider) ?? "" : "";
            }
            Hook.frames.Add(f);
            Check(f.enabled==(step==1) && f.operatorRange<5 && (!aim || f.reach<=4) && f.gap<=30 &&
                Vector3.Distance(f.anchor,Hosting ? f.raw : f.capsule)<=.0001f,
                "Hook visibility, reach or recovery reference " + phase);
            if (report.haulMode)
            {
                if (aim) Check(f.gap>3.5f,"Already in secure range before Reel");
                if (phase=="ready") Check(f.gap<=3.5f && f.status=="Ready to secure","Lost secure readiness");
                if (phase=="bed") Check(Vector3.Distance(f.anchor,f.bed)<(Hosting ? .01f : .05f),
                    "Bed offset " + Vector3.Distance(f.anchor,f.bed));
            }
            return f;
        }

        private IEnumerator ObserveHook(string phase,int step)
        {
            yield return Until(phase+" replication",()=>HookState(step) &&
                (!Hosting || (Hook.uses==(step>0 ? 1 : 0) && Hook.releases==(step==2 ? 1 : 0))));
            yield return Barrier(phase+"Ready");
            if (!Hosting)
            {
                yield return Until(phase+" bracket",()=>Seen(phase+"Start"));
                yield return new WaitForSecondsRealtime(.32f);
            }
            int stable=0, count=0;
            previousAnchor=cargo.RecoveryCenter;
            do
            {
                yield return null;
                var before=cargo.RecoveryCenter;
                yield return rendered;
                var f=ReadHook(phase,step,before);
                Check(++count<=600,"Unsettled hook window " + phase);
                if (Hosting && count==1) Mark(phase+"Start");
                if (f.lateShift<=.0001f && f.motion<=.0001f)
                {
                    Check(!f.enabled || (f.cableError<=.0001f && f.startError<=.0001f),
                        "Settled cable mismatch " + phase);
                    stable++;
                }
                else stable=0;
            } while (stable<3 || (Hosting && !Seen("guest."+phase)));
            if (!Hosting)
            {
                var image=ScreenCapture.CaptureScreenshotAsTexture();
                Check(image && image.width==Screen.width && image.height==Screen.height,"Guest frame missing");
                try { File.WriteAllBytes(At("guest."+phase+".png"),image.EncodeToPNG()); }
                finally { Destroy(image); }
            }
            yield return Barrier(phase);
        }

        private IEnumerator MappedEdge(FieldAction action)
        {
            var key=FieldKeys.For(action);
            Check(Application.isFocused && keys==Keyboard.current && !keys[key].isPressed &&
                !guest.IsDragging && !guest.GripLatched,"Input not neutral");
            InputSystem.QueueStateEvent(keys,new KeyboardState(key));
            yield return null;
            yield return rendered;
            Check(keys==Keyboard.current && Application.isFocused && keys[key].wasPressedThisFrame &&
                keys[key].isPressed,"Missing mapped edge " + action);
            if (action==FieldAction.Use)
            {
                Hook.useEdge=true;
                Check(guest.GripPendingBody==cargo.netId,"Use did not pin correct body");
                float start=Time.unscaledTime;
                while (guest.GripPendingBody!=0)
                {
                    Check(guest.GripPendingBody==cargo.netId && keys[key].isPressed && keys==Keyboard.current &&
                        Application.isFocused && Time.unscaledTime-start<3 &&
                        TraceLimb(view.transform.position,view.transform.forward,out var hit) &&
                        Limb(hit)==Hook.plan.limb,"Use interrupted or lost limb");
                    Hook.holdFrames++;
                    Hook.progress=Mathf.Max(Hook.progress,guest.HookHoldProgress);
                    yield return rendered;
                }
                Hook.duration=Time.unscaledTime-start;
                Check(Hook.duration>=PrototypePlayer.GripHoldSeconds && keys[key].isPressed &&
                    Hook.progress>0,"Incomplete Use hold");
            }
            else if (action==FieldAction.Secure) Hook.secureEdge=true;
            else Hook.releaseEdge=true;
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            yield return null;
            yield return rendered;
            Check(!keys[key].isPressed && keys[key].wasReleasedThisFrame,"Missing key up");
        }

        [Serializable] private sealed class HaulTick
        {
            public double time;
            public uint generation;
            public int positive, neutral;
            public float gap, clearance, speed, refreshAge;
            public bool active, held;
            public Vector3 center, mount, operatorCenter;
            public float radius;
            public string status;
        }

        private bool reelAllowed, crossed, secureAllowed;

        private void HaulInput(CommandMessage msg,int channel)
        {
            var r=new NetworkReader(msg.payload);
            var move=r.ReadVector2();
            float yaw=r.ReadFloat(), pitch=r.ReadFloat();
            bool sprint=r.ReadBool(), crouch=r.ReadBool(), reel=r.ReadBool(), drag=r.ReadBool();
            bool brake=r.ReadBool(), interact=r.ReadBool();
            uint generation=r.ReadVarUInt();
            Check(channel==Channels.Reliable && r.Remaining==0 && generation==Hook.generation &&
                generation==guest.RescueGeneration && float.IsFinite(yaw) && float.IsFinite(pitch) &&
                move==Vector2.zero && !sprint && !crouch && !drag && !brake,
                "Unexpected field input during haul");
            if (reel)
            {
                Check(reelAllowed && Hook.neutralPackets==0 && Hook.uses==1 && !interact && HookState(1),
                    "Unexpected Reel input");
                if (Hook.reelPackets++==0)
                    Check(Vector3.Distance(cargo.Body.worldCenterOfMass,truck.WinchPoint.position)>3.5f,
                        "Passive crossing before Reel receipt");
            }
            else if (Hook.reelPackets>0)
            {
                Check(crossed && !interact,"Reel released before authoritative crossing");
                Hook.neutralPackets++;
            }
        }

        // Sample after the previous physics step. Read production refresh state separately
        // from the player's held bit. A neutral packet does not immediately remove tension.
        private void FixedUpdate()
        {
            if (!trackingHook || !Hosting || !report.haulMode || failure!=null) return;
            try
            {
                if (cargo.IsSecured) { Check(secureAllowed,"Unexpected secure"); return; }
                var cc=guest.GetComponent<CharacterController>();
                var scale=cc.transform.lossyScale;
                var t=new HaulTick {
                    time=Time.fixedTimeAsDouble, generation=guest.RescueGeneration,
                    positive=Hook.reelPackets, neutral=Hook.neutralPackets, status=winch.Status,
                    center=cargo.Body.worldCenterOfMass, mount=truck.WinchPoint.position,
                    speed=cargo.Body.linearVelocity.magnitude,
                    operatorCenter=cc.transform.TransformPoint(cc.center),
                    radius=cc.radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.z)),
                    held=ReadField<bool>(guest,"_reel"),
                    refreshAge=Time.time-ReadField<float>(winch,"_lastReelRequest")
                };
                t.active=ReadField<bool>(winch,"_reeling") && t.refreshAge<.5f;
                Vector3 axis=t.mount-t.center;
                t.gap=axis.magnitude;
                axis.y=0;
                var op=t.operatorCenter-t.center;
                op.y=0;
                t.clearance=(op-axis*Mathf.Clamp01(Vector3.Dot(op,axis)/Mathf.Max(1e-8f,axis.sqrMagnitude))).magnitude-t.radius;
                Check(Hook.ticks.Count<1500,"Fixed haul limit");
                Hook.ticks.Add(t);
                Check(t.clearance>0 && cc.enabled && !cc.Raycast(new Ray(t.center,t.mount-t.center),out _,t.gap)
                    && guest.GripGrounded && !truck.IsDriven && truck.Body.isKinematic &&
                    !cargo.Body.isKinematic && !winch.MotionBlocked && Run.Cash==Hook.cash &&
                    Run.QuotaCredit==Hook.credit && t.generation==Hook.generation &&
                    Vector3.Distance(guest.transform.position,truck.transform.position)<5,
                    "Operator overlaps cable or invalid haul state");
                if (t.gap<=3.5f && !crossed)
                {
                    Check(t.positive>0 && t.held && t.active && HookState(1),"Passive secure crossing");
                    crossed=true;
                }
            }
            catch (Exception e) { failure=e.ToString(); }
        }

        private IEnumerator HaulTrial()
        {
            report.cargoStage="mapped reel";
            reelAllowed=true;
            yield return Barrier("reelArmed");
            var key=FieldKeys.For(FieldAction.Reel);
            if (!Hosting)
            {
                Check(!keys[key].isPressed && Keyboard.current==keys && Application.isFocused,"Reel not neutral");
                InputSystem.QueueStateEvent(keys,new KeyboardState(key));
            }
            int count=0;
            previousAnchor=cargo.RecoveryCenter;
            bool notified=false;
            double timeout=Now+10;
            while (true)
            {
                yield return null;
                Vector3 before=cargo.RecoveryCenter;
                yield return rendered;
                var f=ReadHook("pull",1,before);
                Check(++count<3000 && Now<timeout,"No sustained Reel crossing or neutral");
                if (f.motion<=.0001f && f.lateShift<=.0001f)
                    Check(f.startError<=.0001f && f.cableError<=.0001f,"Stationary cable error during Reel");
                if (Hosting)
                {
                    if (!notified && crossed && Hook.reelPackets>=2 && f.gap<=3.5f)
                    {
                        Mark("crossed");
                        notified=true;
                    }
                    var last=Hook.ticks[Hook.ticks.Count-1];
                    if (last.neutral>0 && !last.held && !last.active && last.refreshAge>=.5f &&
                        f.gap<=3.5f && winch.Status=="Ready to secure")
                    {
                        Mark("expired");
                        break;
                    }
                }
                else
                {
                    if (count==1)
                    {
                        Check(keys[key].wasPressedThisFrame,"Missing Reel edge");
                        Hook.reelEdge=true;
                    }
                    if (!notified)
                    {
                        Check(keys[key].isPressed,"Reel lost");
                        if (f.gap<=3.5f && Seen("crossed"))
                        {
                            InputSystem.QueueStateEvent(keys,new KeyboardState());
                            notified=true;
                        }
                    }
                    else
                    {
                        if (!Hook.reelUp)
                        {
                            Check(keys[key].wasReleasedThisFrame && !keys[key].isPressed,"Missing Reel neutral");
                            Hook.reelUp=true;
                        }
                        if (Seen("expired") && f.gap<=3.5f && winch.Status=="Ready to secure") break;
                    }
                }
            }
            reelAllowed=false;
            report.cargoStage="in range";
            if (!Hosting) guest.DriverAim(cargo.RecoveryCenter-guest.ViewPosition);
            yield return ObserveHook("ready",1);
            if (Hosting) yield return Until("server secure cooldown",()=>guest.DriverActionReady);
            Check(HookState(1) && winch.Status=="Ready to secure" &&
                Vector3.Distance(cargo.RecoveryCenter,truck.WinchPoint.position)<=3.5f,"Readiness lost");
            secureAllowed=true;
            yield return Barrier("secureReady");
            report.cargoStage="mapped secure";
            if (!Hosting) yield return MappedEdge(FieldAction.Secure);
            yield return Until("secured on bed",()=>HookState(3) && (!Hosting || Hook.securePackets==1));
            if (Hosting)
            {
                for (int i=0;i<25;i++) yield return new WaitForFixedUpdate();
                Mark("loaded");
            }
            else
            {
                yield return Until("host retention",()=>Seen("loaded"));
                guest.DriverAim(truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f))-guest.ViewPosition);
                yield return new WaitForSecondsRealtime(.35f);
            }
            yield return ObserveHook("bed",3);
            Check(HookState(3) && !cable.enabled && Hook.releases==0,"Missing retained bed state");
            trackingHook=false;
            RemoveKeys();
            report.cargoStage="retention";
            loadedRevision=winch.OperationRevision;
            yield return null;
            LoadSample("loaded",0);
            yield return Barrier("loaded");
            if (Hosting) guest.RescuePlace(report.exit);
            yield return Until("return to truck",()=>State(false) && Vector3.Distance(guest.transform.position,report.exit)<.25f);
            yield return new WaitForSecondsRealtime(.35f);
            yield return Barrier("haulClean");
        }

        private IEnumerator HookTrial()
        {
            report.phase="hook setup";
            winch=truck.GetComponent<PrototypeWinch>();
            cable=truck.transform.Find("Winch cable").GetComponent<LineRenderer>();
            Hook.cash=Run.Cash;
            Hook.credit=Run.QuotaCredit;
            Check(winch && !winch.HasHookTargetId && !winch.Target && winch.SecuredCount==0 &&
                !cable.enabled && !truck.IsDriven,"Expected free parked truck");
            var spot=report.haulMode ? new Vector3(.35f,Deck+.1f,-4.45f) : new Vector3(2.45f,Deck+.1f,-3.7f);
            if (report.haulMode)
            {
                Hook.generation=guest.RescueGeneration;
                yield return Barrier("empty");
            }
            if (Hosting)
            {
                var prefab=manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var b)
                    && b.SpeciesKey=="Raptor");
                var obj=Instantiate(prefab,new Vector3(0,Deck+.1f,-9),Quaternion.identity);
                NetworkServer.Spawn(obj);
                cargo=obj.GetComponent<PrototypeCarcass>();
                var rig=obj.GetComponent<PrototypeCreatureRagdoll>();
                Physics.SyncTransforms();
                obj.GetComponent<PrototypeHuntTarget>().TakeDamage(10000);
                Check(rig && rig.IsActive && !cargo.IsLarge,"Raptor handoff failed");
                yield return new WaitForSeconds(2);
                var goal=truck.WinchPoint.position+(report.haulMode ? new Vector3(-2.35f,0,-3) : Vector3.back*2.8f);
                goal.y=cargo.Body.worldCenterOfMass.y;
                rig.Relocate(cargo.Body.position+(goal-cargo.Body.worldCenterOfMass),cargo.Body.rotation);
                guest.RescuePlace(spot);
                Physics.SyncTransforms();
                yield return new WaitForSeconds(2);
                Check(guest.GripGrounded && winch.HasClearHookPath(cargo,guest.transform) &&
                    guest.GripNearestWinch==winch && truck.Body.isKinematic,"Hook staging path or operator");
                Hook.plan=PlanHook();
                File.WriteAllText(At("hook.json"),JsonUtility.ToJson(Hook.plan));
                Mark("hookPlan");
            }
            else
            {
                yield return Until("hook plan",()=>Seen("hookPlan"));
                Hook.plan=JsonUtility.FromJson<HookPlan>(File.ReadAllText(At("hook.json")));
                Check(Hook.plan.run==report.run && Hook.plan.body!=0,"Stale hook plan");
                yield return Until("guest hull",()=>NetworkClient.spawned.TryGetValue(Hook.plan.body,out var id) &&
                    (cargo=id.GetComponent<PrototypeCarcass>()) && cargo.CargoId==Hook.plan.receipt &&
                    cargo.GetComponent<PrototypeHuntTarget>().IsDead && Vector3.Distance(guest.transform.position,spot)<.25f);
                yield return Until("guest focus (no takeover)",()=>Application.isFocused);
                keys=InputSystem.AddDevice<Keyboard>();
                keys.MakeCurrent();
                InputSystem.QueueStateEvent(keys,new KeyboardState());
                Hook.use=FieldKeys.Label(FieldAction.Use);
                Hook.release=FieldKeys.Label(FieldAction.Release);
                Hook.secure=FieldKeys.Label(FieldAction.Secure);
                Hook.reel=FieldKeys.Label(FieldAction.Reel);
                Hook.drag=FieldKeys.Label(FieldAction.Drag);
                guest.DriverAim(Hook.plan.point-guest.ViewPosition);
                yield return new WaitForSecondsRealtime(.35f);
            }
            loadedRevision=ulong.Parse(Hook.plan.revision);
            Hook.species=cargo.SpeciesKey;
            Check(Hook.species=="Raptor" && !cargo.IsLarge && HookState(0),"Wrong loose load");
            rootCapsule=(CapsuleCollider)cargo.GetComponentsInChildren<Collider>().Single(c=>
                c.enabled && !c.isTrigger && !(c is CharacterController) && c.attachedRigidbody==cargo.Body);
            trackingHook=true;
            yield return ObserveHook("loose",0);
            if (!Hosting) yield return MappedEdge(FieldAction.Use);
            yield return ObserveHook("hooked",1);
            if (report.haulMode)
            {
                yield return HaulTrial();
                yield break;
            }
            if (Hosting) yield return Until("server cooldown",()=>guest.DriverActionReady);
            yield return Barrier("releaseReady");
            if (!Hosting) yield return MappedEdge(FieldAction.Release);
            yield return ObserveHook("unhooked",2);
            Check(HookState(2) && !cable.enabled,"Free state did not persist");
            trackingHook=false;
            RemoveKeys();
            yield return Barrier("hookEnd");
            if (Hosting)
            {
                NetworkServer.Destroy(cargo.gameObject);
                guest.RescuePlace(report.exit);
            }
            yield return Until("hook cleanup",()=>!NetworkClient.spawned.ContainsKey(Hook.plan.body) &&
                !cargo && !cable.enabled && State(false) && Vector3.Distance(guest.transform.position,report.exit)<.25f);
            Hook.removed=true;
            yield return new WaitForSecondsRealtime(.3f);
            yield return Barrier("hookClean");
        }

        private IEnumerator Trial()
        {
            report.phase = "start";
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Check(manager && manager == NetworkManager.singleton && manager.LobbyReady &&
                manager.mode == NetworkManagerMode.Offline && manager.SaveCheckClosed, "Expected slotless start");
            root = manager.CreateSaveCheckRoot();
            report.scope = Path.GetFileName(root);
            loop = gameObject.AddComponent<CampaignLoopback>();
            manager.transport = Transport.active = loop;
            Isolation(true);
            yield return null;
            if (Hosting)
            {
                NetworkServer.listen = true;
                manager.StartHost();
            }
            else { Check(Seen("listening"), "No host"); OpenGuest(); }
            NetworkDiagnostics.InMessageEvent += Incoming;
            yield return Until("owner", Ready, 40);
            report.endpoint = loop.VerifyEndpoint(Hosting);
            if (Hosting) Mark("listening");
            yield return Until("ship pair", () => NetworkClient.localPlayer.GetComponent<PrototypePlayer>()
                .PodRoster.Count == 2, 60);
            var local = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            var other = local.PodRoster.Single(p => p != local);
            host = Hosting ? local : other;
            guest = Hosting ? other : local;
            truck = FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            report.host = host.netId;
            report.guest = guest.netId;
            report.truck = truck.netId;
            report.day = Run.Day;
            Check(host.InShip && guest.InShip && host.IsAlive && guest.IsAlive && !Run.IsNightActive &&
                !truck.IsDriven && truck.isServer == Hosting && guest.isServer == Hosting &&
                new HashSet<uint>{report.host,report.guest,report.truck,0}.Count == 4, "Wrong starting pair");
            view = local.GetComponentInChildren<Camera>();
            ear = local.GetComponentInChildren<AudioListener>();
            report.footFov = view.fieldOfView;
            yield return Barrier("aboard");
            if (Hosting) manager.BeginOrEndNight(host);
            yield return Until("deployment",Deployed);
            watchHunt = true;
            yield return Barrier("deployed");
            if (report.hookMode || report.haulMode)
            {
                BuildDeck();
                yield return Barrier("sharedDeck");
            }
            if (Hosting) Stage();
            yield return Until("park", () => State(false) && Mathf.Abs(host.transform.position.y-Deck)<.25f &&
                Mathf.Abs(truck.transform.position.y-Deck)<3);
            if (!Hosting) report.exit = guest.transform.position;
            yield return new WaitForSecondsRealtime(.35f);
            yield return Sample("park",false,0);
            if (report.hookMode) yield return HookTrial();
            yield return Enter(1);
            yield return Walk();
            if (report.haulMode) yield return HookTrial();
            else if (Loaded) yield return SecureCargo();
            yield return Enter(2);
            yield return Disconnect();
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal bool DriverNotice => ExitBlockedNotice;
        internal void DriverAim(Vector3 direction)
        {
            var angles = Quaternion.LookRotation(direction).eulerAngles;
            _yaw = angles.y;
            _pitch = Mathf.Clamp(Mathf.DeltaAngle(0,angles.x),-80,80);
        }
        internal string DriverPrompt(Collider hit) => AimedPrompt(hit,hit,NearestHudWinch());
        internal double DriverUntil => _exitBlockedUntil;
        internal uint DriverId => truckId;
        internal uint DriverCameraId => _driverViewId;
        internal bool DriverHasViewTruck => ViewedTruck != null;
        internal bool DriverHasAuthorityTruck => _truck != null;
        internal int DriverSteps => _steps?.Played ?? -1;
        internal bool DriverActionReady => Time.time >= _actionTime;
        internal void DriverUnload() => RequestWinchAction(false);
        internal void DriverSteer(float pitch)
        {
            _sendTimer = .15f;
            CmdInput(new Vector2(.625f,.375f),0,pitch,false,false,false,false,true,false);
        }
    }
}
#endif
