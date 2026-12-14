#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Passive forest collision survey. No scene component required. Runs after the delivery
    /// bay builds both banks in Awake and before menu interaction. No host, player or save.
    /// PASS certifies capture only. Horizontal clearance never certifies ground support.
    /// </summary>
    internal static class ForestEdgeCheck
    {
        private const float Length = 14f;
        private const QueryTriggerInteraction All = QueryTriggerInteraction.Collide;
        private static readonly Vector3 HalfBox = new Vector3(1.3f, 1.25f, 2.6f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Capture()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || args.Count(a => a == "-csdev") != 1 ||
                args.Count(a => a == "-cs-forest-edge-check") != 1 ||
                args.Any(a => a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) &&
                    a != "-csdev" && a != "-cs-forest-edge-check")) return;

            string parent = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ForestEdgeChecks");
            string folder = Path.Combine(parent, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-UTC");
            int code = 1;
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(parent, "result.txt"), "RUNNING " + folder);
                var manager = UnityEngine.Object.FindAnyObjectByType<PrototypeSessionManager>();
                Offline(manager);
                if (SceneManager.GetActiveScene().name != "LoggingForestBlockout" ||
                    SceneManager.sceneCount != 1 || !PrototypeDeliveryBay.Current ||
                    !GameObject.Find("South sloping riverbank") || !GameObject.Find("North sloping riverbank"))
                    throw new InvalidOperationException("Expected isolated forest with runtime riverbanks");

                Physics.SyncTransforms();
                var trucks = UnityEngine.Object.FindObjectsByType<PrototypeTruck>(FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
                if (trucks.Length != 1) throw new InvalidOperationException("Expected one scene truck");
                var truck = trucks[0];
                var p = truck.transform.position;
                File.WriteAllText(Path.Combine(folder, "context.txt"), FormattableString.Invariant(
                    $"offline=true slots=closed players=0 truck={p.x:R},{p.y:R},{p.z:R} active={truck.gameObject.activeInHierarchy} truckXZInCamp={Camp(p)}\n") +
                    "campXZ mirrors PrototypePlayer.IsAtBase on foot outside ship. All layers. Triggers logged separately.\n" +
                    "Horizontal fixed elevation +0.10m above first static support. Player r=.3 h=1.8, truck envelope 2.6x2.5x5.2m.\n");
                using (var log = new StreamWriter(Path.Combine(folder, "probes.csv"))) Survey(log);
                Offline(manager);
                File.WriteAllText(Path.Combine(folder, "result.txt"), "PASS " + folder);
                File.WriteAllText(Path.Combine(parent, "result.txt"), "PASS " + folder);
                code = 0;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (Directory.Exists(folder))
                {
                    File.WriteAllText(Path.Combine(folder, "result.txt"), "FAIL " + e);
                    File.WriteAllText(Path.Combine(parent, "result.txt"), "FAIL " + folder);
                }
            }
            finally { Application.Quit(code); }
        }

        internal static void Survey(StreamWriter log)
        {
            log.WriteLine("lane,query,index,x,y,z,dx,dz,range,campXZ,event,distance,hitY,normalY,layer,layerName,trigger,rigidbody,collider,path");
            Lane(log, "south", 0,-32, Vector3.back);
            Lane(log, "north", 0,170, Vector3.forward);
            Lane(log, "west", -150,69, Vector3.left);
            Lane(log, "east", 150,69, Vector3.right);
            Lane(log, "westDry", -150,38, Vector3.left);
            Lane(log, "eastDry", 150,38, Vector3.right);
            Lane(log, "bridgeWest", 0,70, Vector3.forward);
            Lane(log, "bridgeEast", 65,70, Vector3.forward);
            Lane(log, "river", 43,70, Vector3.right);
            Lane(log, "camp", 0,-18, Vector3.back);
        }

        private static void Offline(PrototypeSessionManager manager)
        {
            if (!manager || !manager.SaveCheckClosed || manager.mode != NetworkManagerMode.Offline ||
                NetworkServer.active || NetworkClient.active || PrototypePlayer.Active.Count != 0)
                throw new InvalidOperationException("Expected offline forest with closed slots and no crew");
        }

        // Equivalent to the on-foot XZ branch only. Do not instantiate an operator to query it.
        private static bool Camp(Vector3 p) => Mathf.Abs(p.x) <= 18 && p.z >= -18 && p.z <= 12;

        private static void Lane(StreamWriter log, string lane, float x, float z, Vector3 dir)
        {
            Vector3 start = new Vector3(x,0,z) - dir * (Length/2);
            float? support = null;
            for (int i=0; i<=56; i++)
            {
                Vector3 origin = start + dir * (i*.25f) + Vector3.up * 24;
                var hits = Physics.RaycastAll(origin, Vector3.down, 64, ~0, All);
                Record(log, lane, "down", i, origin, Vector3.down, 64, Array.Empty<Collider>(), hits);
                if (i != 0) continue;
                foreach (var h in hits)
                    if (!h.collider.isTrigger && !h.rigidbody && h.normal.y > 0 &&
                        (!support.HasValue || h.point.y > support.Value)) support = h.point.y;
            }
            if (!support.HasValue) throw new InvalidOperationException("No static start height for " + lane);

            // Approximate the whole vehicle, including space between wheel proxies. Neither
            // sweep steps, follows the grade or models controller skin or wheel dynamics.
            Vector3 feet = start + Vector3.up * (support.Value + .10f);
            Vector3 a = feet + Vector3.up * .3f, b = feet + Vector3.up * 1.5f;
            Record(log, lane, "capsule", 0, feet, dir, Length,
                Physics.OverlapCapsule(a,b,.3f,~0,All), Physics.CapsuleCastAll(a,b,.3f,dir,Length,~0,All));
            var rotation = Quaternion.LookRotation(dir);
            Vector3 center = feet + Vector3.up * HalfBox.y;
            Record(log, lane, "box", 0, feet, dir, Length,
                Physics.OverlapBox(center,HalfBox,rotation,~0,All),
                Physics.BoxCastAll(center,HalfBox,dir,rotation,Length,~0,All));
        }

        private static string Cell(string text) => text.Replace(',', ' ').Replace('\r',' ').Replace('\n',' ').Replace('"',' ');

        private static void Record(StreamWriter log, string lane, string query, int index, Vector3 p,
            Vector3 dir, float range, Collider[] overlaps, RaycastHit[] hits)
        {
            string prefix = FormattableString.Invariant(
                $"{lane},{query},{index},{p.x:R},{p.y:R},{p.z:R},{dir.x:R},{dir.z:R},{range:R},{Camp(p)},");
            void Detail(Collider c, string fields)
            {
                string path = c.name;
                for (var node=c.transform.parent; node; node=node.parent) path=node.name+"/"+path;
                int layer = c.gameObject.layer;
                log.WriteLine(prefix + fields + $",{layer},{Cell(LayerMask.LayerToName(layer))},{c.isTrigger},{(c.attachedRigidbody != null)},{c.GetType().Name},{Cell(path)}");
            }
            float free = range;
            foreach (var c in overlaps)
            {
                Detail(c,"overlap,0,,");
                if (!c.isTrigger) free = 0;
            }
            foreach (var h in hits.OrderBy(v => v.distance))
            {
                Detail(h.collider, FormattableString.Invariant($"hit,{h.distance:R},{h.point.y:R},{h.normal.y:R}"));
                if (!h.collider.isTrigger) free = Mathf.Min(free,h.distance);
            }
            log.WriteLine(prefix + FormattableString.Invariant($"free,{free:R},,,,,,,,"));
        }
    }

    // Fresh-process host comparison. Runs only with exactly one edge trial argument.
    // The passive command above never enters this class or opens a network session.
    internal sealed class ForestEdgeTrial : MonoBehaviour
    {
        private const float Step = .02f;
        private const string Wall = "Edge trial ";
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
        private readonly WaitForFixedUpdate _tick = new WaitForFixedUpdate();
        private PrototypeSessionManager _manager;
        private PrototypePlayer _player;
        private PrototypeTruck _truck;
        private CharacterController _motor;
        private BoxCollider _chassis;
        private GameObject _band;
        private bool _guarded, _owns;
        private string _folder;
        private StreamWriter _motion;
        private Action<Vector2,float,float,bool,bool,bool,bool,bool> _input;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            const string open = "-cs-forest-edge-open", band = "-cs-forest-edge-band";
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || args.Count(x => x == "-csdev") != 1 ||
                args.Count(x => x == open || x == band) != 1 ||
                args.Any(x => x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase) &&
                    x != "-csdev" && x != open && x != band)) return;
            var trial = new GameObject("Forest edge trial").AddComponent<ForestEdgeTrial>();
            trial._guarded = args.Contains(band);
            trial.StartCoroutine(trial.Guard());
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static string F(FormattableString line) => FormattableString.Invariant(line);

        private IEnumerator Guard()
        {
            string parent = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"ForestEdgeTrials");
            string arm = _guarded ? "band" : "open";
            _folder = Path.Combine(parent,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC-"+arm);
            Directory.CreateDirectory(_folder);
            string result = Path.Combine(parent,"result.txt");
            File.WriteAllText(result,"RUNNING "+_folder);
            float capture = Time.captureDeltaTime, deadline = Time.realtimeSinceStartup+90;
            string error = null;
            try
            {
                Time.captureDeltaTime = Step;
                var work = Run();
                while (true)
                {
                    try
                    {
                        Require(Time.realtimeSinceStartup < deadline, "Timed out");
                        Require(Mathf.Abs(Time.fixedDeltaTime-Step)<1e-6f && Time.timeScale == 1,"Timing");
                        if (_manager) Require(_manager.SaveCheckClosed && !NetworkServer.listen,"Slot or listener");
                        if (_owns) Require(_player && _player.IsAlive && _player.isServer && _player.isLocalPlayer &&
                            NetworkServer.connections.Count == 1 && _manager.Run.IsNightActive,"Lost solo host");
                        if (!work.MoveNext()) break;
                    }
                    catch (Exception ex) { error = ex.ToString(); break; }
                    yield return work.Current;
                }
            }
            finally
            {
                RemoveBand();
                Time.captureDeltaTime = capture;
                if (_owns && _player) _player.SetFixtureMovement(false);
                _owns = false;
                _motion?.Dispose();
            }
            try { Survey("restored"); }
            catch (Exception ex) { error += ex.ToString(); }
            string status = (error == null ? "PASS " : "FAIL ")+arm+" "+_folder+" capture only "+error;
            File.WriteAllText(Path.Combine(_folder,"result.txt"),status);
            File.WriteAllText(result,status);
            Application.Quit(error == null ? 0 : 1);
        }

        private void OnDestroy() => RemoveBand();

        private void RemoveBand()
        {
            if (!_band) return;
            _band.SetActive(false);
            Destroy(_band);
            _band = null;
            Physics.SyncTransforms();
        }

        private void BuildBand()
        {
            _band = new GameObject("Temporary forest perimeter");
            void Add(string side, Vector3 center, Vector3 size)
            {
                var go = new GameObject(Wall+side);
                go.transform.SetParent(_band.transform,false);
                go.transform.position = center;
                go.AddComponent<BoxCollider>().size = size;
            }
            Add("south",new Vector3(0,0,-34),new Vector3(308,40,4));
            Add("north",new Vector3(0,0,172),new Vector3(308,40,4));
            Add("west",new Vector3(-152,0,69),new Vector3(4,40,210));
            Add("east",new Vector3(152,0,69),new Vector3(4,40,210));
            Physics.SyncTransforms();
        }

        private void Survey(string phase)
        {
            Physics.SyncTransforms();
            using (var log = new StreamWriter(Path.Combine(_folder,phase+".csv")))
                ForestEdgeCheck.Survey(log);
        }

        private IEnumerator Run()
        {
            yield return null;
            _manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(_manager && _manager.SaveCheckClosed && _manager.mode == NetworkManagerMode.Offline &&
                !NetworkClient.active && !NetworkServer.active && SceneManager.sceneCount == 1 &&
                SceneManager.GetActiveScene().name == "LoggingForestBlockout" &&
                GameObject.Find("South sloping riverbank") && GameObject.Find("North sloping riverbank"),"Forest setup");
            NetworkServer.listen = false;
            _manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !_manager.Run) yield return null;
            _player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(_player && _player.isServer && _player.isOwned && _player.InShip &&
                NetworkServer.connections.Count == 1,"Expected solo crew");
            _manager.BeginOrEndNight(_player);
            Require(_manager.Run.IsNightActive,"Deployment failed");
            _player.SetFixtureMovement(true);
            _owns = true;
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                animal.enabled = false;
            _motor = _player.GetComponent<CharacterController>();
            _truck = FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            _chassis = _truck.GetComponentsInChildren<BoxCollider>().Single(c => c.name=="Chassis" && c.enabled);
            // Bind the existing server input receiver without adding a gameplay hook.
            var method = typeof(PrototypePlayer).GetMethod("ReceiveMovement",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Require(method != null,"Missing ReceiveMovement");
            _input = (Action<Vector2,float,float,bool,bool,bool,bool,bool>)Delegate.CreateDelegate(
                typeof(Action<Vector2,float,float,bool,bool,bool,bool,bool>),_player,method);
            Survey("before");
            if (_guarded) BuildBand();
            Survey("active");
            Sides();
            _motion = new StreamWriter(Path.Combine(_folder,"motion.csv"));
            _motion.WriteLine("actor,phase,tick,time,input,brake,x,y,z,vz,gap,grounded,support,contacts,firstWall,normalZ,baseXZ,attached,flags,exitGap,winchGap,unloadGap");
            _player.TreeStage(new Vector3(0,.08f,-25),new Vector3(0,1.7f,-30));
            Physics.SyncTransforms();
            var foot = Move(false);
            while (foot.MoveNext()) yield return foot.Current;
            // Stage only between independent cases. Remove the operator from the chassis footprint first.
            _player.TreeStage(new Vector3(5,.08f,-25),new Vector3(5,1.7f,-30));
            _truck.ResetAtBase(new Vector3(0,.22f,-25),Quaternion.Euler(0,180,0));
            Physics.SyncTransforms();
            _player.StageExitDriver(_truck);
            var drive = Move(true);
            while (drive.MoveNext()) yield return drive.Current;
            _motion.Flush();
        }

        private IEnumerator Move(bool driving)
        {
            var root = driving ? _truck.transform : _player.transform;
            var recorder = root.gameObject.AddComponent<ForestEdgeContact>();
            string actor = driving ? "truck" : "foot";
            string phase = "settle";
            float before = root.position.z;
            int count = 0, touch = 0;
            // At .16 throttle on the south verge the measured terminal speed is
            // .545 m/s. Allow the full 4.4 m approach, contact hold and return.
            // Keep the original walk limits and all early stop conditions.
            int approachLimit = driving ? 550 : 235;
            int retreatLimit = driving ? 500 : 180;
            int tickLimit = driving ? 40 + approachLimit + 24 + retreatLimit + 1 : 520;
            for (int i=0; i<tickLimit; i++)
            {
                bool brake = phase == "settle" || phase == "brake";
                float axis = brake ? 0 : (phase == "approach" ? 1 : -1)*(driving ? .16f : 1);
                recorder.Clear();
                _input(new Vector2(0,axis),180,0,false,false,false,false,brake);
                yield return _tick;
                Vector3 p = driving ? _truck.Body.position : root.position;
                float gap = (driving ? _chassis.bounds.min.z : _motor.bounds.min.z)+32;
                bool grounded = driving ? _truck.IsGroundedForDriving : _motor.isGrounded;
                string support = Support(p,out _);
                Require(driving ? _player.ExitCheckAttached && _truck.IsDriven && !_motor.enabled :
                    _motor.enabled && _motor.detectCollisions && !_player.ExitCheckAttached,"Movement mode changed");
                float vz = driving ? _truck.Body.linearVelocity.z : (p.z-before)/Step;
                string anchors = driving ? F($"{_truck.ExitPoint.position.z+32:R},{_truck.WinchPoint.position.z+32:R},{_truck.transform.TransformPoint(Unload).z+32:R}") : ",,";
                _motion.WriteLine(F($"{actor},{phase},{i},{Time.fixedTime:R},{axis:R},{brake},{p.x:R},{p.y:R},{p.z:R},{vz:R},{gap:R},{grounded},{support},{recorder.Count},{recorder.First},{recorder.NormalZ:R},{_player.IsAtBase},{_player.ExitCheckAttached},{(int)_motor.collisionFlags},{anchors}"));
                before = p.z;
                Require(p.z > -32 && p.y > -1 && Mathf.Abs(p.x)<2,"Unexpected departure from test lane");
                count++;
                if (phase == "settle" && count >= 40)
                {
                    Require(grounded && support!="none" && Mathf.Abs(p.z+25)<.15f &&
                        Mathf.Abs(vz)<.15f && recorder.Count==0 && gap>4,"Start mismatch");
                    if (driving) Project(p.y);
                    phase = "approach";
                    count = 0;
                }
                else if (phase == "approach")
                {
                    if (recorder.Count>0 || touch>0) touch++;
                    // The open arm crosses only the leading face. Abort both drives before
                    // a root can leave support even if the band is ineffective.
                    if (gap<=0 && !_guarded || gap<-.12f || touch>=20 || count>=approachLimit)
                    {
                        phase = "brake";
                        count = 0;
                    }
                }
                else if (phase == "brake" && count>=24)
                {
                    phase = "retreat";
                    count = 0;
                }
                else if (phase == "retreat" && (p.z>=-26 || count>=retreatLimit))
                {
                    _input(Vector2.zero,180,0,false,false,false,false,true);
                    Destroy(recorder);
                    yield break;
                }
            }
            throw new InvalidOperationException("Incomplete movement phases");
        }

        // Start below the top of the diagnostic band. Never count it, a trigger or an
        // actor as a foundation. Report the first upward static face and its height.
        private static string Support(Vector3 p, out float y)
        {
            y = float.NegativeInfinity;
            string label = "none";
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x,24,p.z),Vector3.down,64,~0,Ignore))
            {
                if (hit.rigidbody || hit.collider is CharacterController || hit.collider.name.StartsWith(Wall) ||
                    hit.normal.y<=0 || hit.point.y<=y) continue;
                y = hit.point.y;
                label = hit.collider.name.Replace(',',' ');
            }
            return label;
        }

        private string Names(Collider[] hits) => string.Join("|",hits.Where(c =>
            !c.transform.IsChildOf(_truck.transform) && !c.transform.IsChildOf(_player.transform)).Select(c =>
            c.name.Replace(',',' ')).OrderBy(s=>s));

        private void Sides()
        {
            using var log = new StreamWriter(Path.Combine(_folder,"sides.csv"));
            log.WriteLine("side,z,y,wallDistance,firstAny");
            using var trees = new StreamWriter(Path.Combine(_folder,"overlaps.csv"));
            trees.WriteLine("side,type,name,x,y,z");
            foreach (int side in new[]{-1,1})
            {
                foreach (float z in new[]{69f,70f,71f})
                foreach (float y in new[]{-20.1f,-19.9f,-2.85f,-2.65f,-.62f})
                {
                    var hits = Physics.RaycastAll(new Vector3(side*147,y,z),Vector3.right*side,9,~0,Ignore)
                        .OrderBy(h=>h.distance).ToArray();
                    var wall = hits.FirstOrDefault(h=>h.collider.name.StartsWith(Wall));
                    float distance = wall.collider ? wall.distance : -1;
                    string first = hits.Length==0 ? "none" : hits[0].collider.name.Replace(',',' ');
                    log.WriteLine(F($"{side},{z:R},{y:R},{distance:R},{first}"));
                }
                // Same virtual side volumes in open and band. Include existing bank seams,
                // rock and tree intersections separately from dynamic contact events.
                foreach (var c in Physics.OverlapBox(new Vector3(152*side,0,69),
                    new Vector3(2,20,105),Quaternion.identity,~0,Ignore))
                {
                    if (c.name.StartsWith(Wall)) continue;
                    var center = c.bounds.center;
                    trees.WriteLine(F($"{side},{c.GetType().Name},{c.name.Replace(',',' ')},{center.x:R},{center.y:R},{center.z:R}"));
                }
            }
        }

        // PrototypeWinch.Release small-load destination. A half-metre sphere at that
        // point is a placement proxy only, not the articulated pose or an ejection model.
        private static readonly Vector3 Unload = new Vector3(3.5f,.5f,-1);
        private void Project(float ride)
        {
            using var log = new StreamWriter(Path.Combine(_folder,"projected.csv"));
            log.WriteLine("corner,yaw,gap,kind,x,y,z,margin,thinPoint,bandPoint,support,supportY,ringSupported,legacyOverlap,standingOverlap,proxyOverlap,rootY,rootGround");
            var exit = _truck.transform.InverseTransformPoint(_truck.ExitPoint.position);
            var winch = _truck.transform.InverseTransformPoint(_truck.WinchPoint.position);
            foreach (int corner in new[]{0,-1,1})
            foreach (int yaw in new[]{90,-90,0})
            foreach (float gap in new[]{.1f,.5f,1f,2f,2.5f})
            {
                var q = Quaternion.Euler(0,yaw,0);
                var pos = new Vector3(corner*(150-(yaw==0?1.3f:2.6f)-gap),ride,-32+(yaw==0?2.6f:1.3f)+gap);
                // Horizontal envelope on local support, not a simulated park on sloped corner ground.
                string rootGround = Support(pos,out float ground);
                if (rootGround!="none") pos.y = ground + (ride + .05f);
                void Probe(string kind, Vector3 offset)
                {
                    Vector3 p = pos+q*offset;
                    float margin = Mathf.Min(150-Mathf.Abs(p.x),p.z+32);
                    string support = Support(p,out float height);
                    int ring = 0;
                    for (int k=0;k<8;k++)
                    {
                        Vector3 sample = p + Quaternion.Euler(0,k*45,0)*Vector3.forward*.3f;
                        if (Support(sample,out float h)!="none" && h<=sample.y+.08f && sample.y-h<=1) ring++;
                    }
                    string Capsule(float lo,float hi,float radius) => Names(Physics.OverlapCapsule(
                        p+Vector3.up*lo,p+Vector3.up*hi,radius,~0,Ignore));
                    // Legacy exit capsule and independent standing envelope at the raw
                    // anchor only. Neither calls TryDriverExit or predicts its floor snap.
                    string legacy = kind=="exit" ? Capsule(.35f,1.4f,.28f) : "";
                    string standing = kind=="exit" ? Capsule(.3f,1.5f,.3f) : "";
                    string proxy = kind=="unload" ? Names(Physics.OverlapSphere(p,.5f,~0,Ignore)) : "";
                    string y = support=="none" ? "" : F($"{height:R}");
                    log.WriteLine(F($"{corner},{yaw},{gap:R},{kind},{p.x:R},{p.y:R},{p.z:R},{margin:R},{(margin<=0 && margin>=-.25f)},{(margin<=0 && margin>=-4)},{support},{y},{ring},{legacy},{standing},{proxy},{pos.y:R},{rootGround}"));
                }
                Probe("exit",exit);
                Probe("winch",winch);
                Probe("unload",Unload);
            }
        }
    }

    // Attached only for a staged approach. Record real controller and rigidbody callbacks
    // independently of inferred proximity, including persistent truck contact.
    internal sealed class ForestEdgeContact : MonoBehaviour
    {
        internal int Count;
        internal string First;
        internal float NormalZ;
        internal void Clear() { Count=0; First=""; NormalZ=0; }
        private void Hit(Collider other,Vector3 normal)
        {
            if (!other || !other.name.StartsWith("Edge trial ")) return;
            if (Count++==0) { First=other.name; NormalZ=normal.z; }
        }
        private void OnControllerColliderHit(ControllerColliderHit hit) => Hit(hit.collider,hit.normal);
        private void OnCollisionEnter(Collision other) => Contacts(other);
        private void OnCollisionStay(Collision other) => Contacts(other);
        private void Contacts(Collision other)
        {
            for (int i=0;i<other.contactCount;i++)
            {
                var hit=other.GetContact(i);
                Hit(hit.otherCollider,hit.normal);
            }
        }
    }
}
#endif
