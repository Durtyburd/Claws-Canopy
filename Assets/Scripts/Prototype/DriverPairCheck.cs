#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Two rendered development peers. Only the server has the deck and obstruction.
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

        private void OnDestroy() => NetworkDiagnostics.InMessageEvent -= Incoming;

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

        private void Stage()
        {
            Check(!Physics.CheckBox(Vector3.up*Deck,new Vector3(16,12,16),Quaternion.identity,~0,
                QueryTriggerInteraction.Ignore), "Occupied test area");
            var deck = new GameObject("Driver pair deck").AddComponent<BoxCollider>();
            deck.size = new Vector3(32,6,32);
            deck.transform.position = Vector3.up * (Deck - 3);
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
            report.cargoStage = "retention";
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
            if (Hosting) Stage();
            yield return Until("park", () => State(false) && Mathf.Abs(host.transform.position.y-Deck)<.25f &&
                Mathf.Abs(truck.transform.position.y-Deck)<3);
            if (!Hosting) report.exit = guest.transform.position;
            yield return new WaitForSecondsRealtime(.35f);
            yield return Sample("park",false,0);
            yield return Enter(1);
            yield return Walk();
            if (Loaded) yield return SecureCargo();
            yield return Enter(2);
            yield return Disconnect();
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal bool DriverNotice => ExitBlockedNotice;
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
