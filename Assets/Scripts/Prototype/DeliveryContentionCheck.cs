#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // One natural contention attempt. Only the go signal is shared. Mirror owns all packet timing.
    public sealed class DeliveryContentionCheck : MonoBehaviour
    {
        private const string Accepted="Launched 1 specimen", Busy="Launch in progress";
        private static readonly string[] Roles={"host","a","b"};

        [Serializable] private sealed class Attempt
        {
            public uint player, generation;
            public int frame, component, owner;
            public double time, previousStamp;
            public float range;
            public Vector3 eye, direction;
            public bool fresh, reliable;
        }

        [Serializable] private sealed class State
        {
            public string phase, hostNotice, aNotice, bNotice;
            public double stamp, timeline, aExpiry, bExpiry;
            public int cash, credit, listeners, frame;
            public bool absent, paid, outside, living;
            public string[] receipts;
        }

        [Serializable] private sealed class Evidence
        {
            public string token, role, phase, endpoint, scope, receipt, offer, error="";
            public uint host, a, b, body, local, winner;
            public int day, pid, value, percent, cash, credit, destroys, recipients;
            public bool suspended, restored, selectedAlive, slotless, cleaned, complete;
            public List<Attempt> attempts=new List<Attempt>();
            public List<State> states=new List<State>();
        }

        private readonly Evidence data=new Evidence();
        private readonly WaitForEndOfFrame rendered=new WaitForEndOfFrame();
        private readonly Dictionary<uint,Vector3> directions=new Dictionary<uint,Vector3>();
        private PrototypeSessionManager manager;
        private CampaignLoopback transport;
        private PrototypePlayer host,a,b,local;
        private PrototypeCarcass cargo;
        private PrototypeHuntTarget paused;
        private Collider button;
        private Camera view;
        private AudioListener ear;
        private string folder, scope, failure;
        private double deadline;
        private bool tracking, armed, watching;
        private Vector3 pad;
        private PrototypeRun Run=>manager.Run;
        private bool Hosting=>data.role=="host";
        private int Payout=>checked(data.value+data.value*data.percent/100);
        private static double Now=>Time.realtimeSinceStartupAsDouble;
        private string PathFor(string file)=>Path.Combine(folder,file);
        private static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-delivery-contention")) return;
            try
            {
                string[] flags={"-csdev","-cs-delivery-contention","-cs-contender","-cs-contention-run"};
                Require(!Application.isBatchMode && flags.All(f=>args.Count(x=>x==f)==1) &&
                    args.All(x=>!x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase) || flags.Contains(x)),
                    "Dedicated contention launcher required");
                string role=args[Array.IndexOf(args,flags[2])+1], token=args[Array.IndexOf(args,flags[3])+1];
                Require(Roles.Contains(role) && Guid.ParseExact(token,"N").ToString("N")==token &&
                    token[12]=='4' && "89ab".Contains(token[16]),"Bad arguments");
                var dir=Path.Combine(Path.GetTempPath(),"delivery-contention-"+token);
                Require((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0 &&
                    File.ReadAllText(Path.Combine(dir,"run.txt"))==token &&
                    !File.Exists(Path.Combine(dir,role+".json")),"Wrong evidence directory");
                Application.runInBackground=true;
                var test=new GameObject("Delivery contention").AddComponent<DeliveryContentionCheck>();
                test.folder=dir;
                test.data.token=token;
                test.data.role=role;
                test.data.pid=System.Diagnostics.Process.GetCurrentProcess().Id;
                test.deadline=Now+150;
                test.StartCoroutine(test.Guard());
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private void Isolation()
        {
            Require(manager && manager==NetworkManager.singleton && manager.SaveCheckPinned(scope) &&
                manager.SaveCheckClosed && transport && transport.Port==17985 &&
                manager.transport==transport && Transport.active==transport &&
                (File.GetAttributes(scope)&FileAttributes.ReparsePoint)==0 &&
                !Directory.EnumerateFileSystemEntries(scope).Any(),"Pinned empty scope or transport lost");
        }

        private bool Seen(string name)
        {
            if (!File.Exists(PathFor(name))) return false;
            Require(File.ReadAllText(PathFor(name))==data.token,"Stale marker "+name);
            return true;
        }

        private void Mark(string name)
        {
            File.WriteAllText(PathFor(name+".tmp"),data.token);
            File.Move(PathFor(name+".tmp"),PathFor(name));
        }

        private IEnumerator Until(string phase,Func<bool> test,double seconds=15)
        {
            data.phase=phase;
            double end=Now+seconds;
            while (!test())
            {
                Require(Now<end,"Timeout "+phase);
                yield return null;
            }
        }

        private IEnumerator Barrier(string name)
        {
            Isolation();
            Mark(data.role+"."+name);
            yield return Until(name,()=>Roles.All(r=>Seen(r+"."+name)),45);
        }

        private void Cleanup()
        {
            if (paused) paused.enabled=true;
            paused=null;
            NetworkDiagnostics.InMessageEvent-=Incoming;
            NetworkDiagnostics.OutMessageEvent-=Outgoing;
        }
        private void OnDestroy()=>Cleanup();
        private void Update()
        {
            if (Now>deadline) { Debug.LogError("Contention watchdog "+data.phase); Application.Quit(2); }
        }

        private IEnumerator Guard()
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(Trial());
            while (stack.Count>0)
            {
                object next;
                try
                {
                    Require(failure==null,failure);
                    Require(!File.Exists(PathFor("abort")),"Peer aborted");
                    if (watching) Require(Run.IsNightActive && Run.Day==data.day && !Run.BoardingWarning &&
                        Living() && Outside() && host.DeliveryNotice=="" && manager.SaveCheckPinned(scope) &&
                        manager.SaveCheckClosed,"Lost fresh night, isolation or crew");
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    next=stack.Peek().Current;
                    if (next is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception e) { data.error=data.phase+" "+e; Debug.LogError(data.error); break; }
                yield return next;
            }
            try
            {
                Cleanup();
                Isolation();
                data.slotless=true;
                data.complete=data.error=="" && data.cleaned;
                File.WriteAllText(PathFor(data.role+".json"),JsonUtility.ToJson(data,true));
                Mark(data.role+(data.complete?".done":".failure"));
                Application.Quit(data.complete?0:1);
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private bool OnPad(Vector3 point)
        {
            var d=point-pad;
            return Mathf.Abs(d.x)<=5 && Mathf.Abs(d.z)<=5 && d.y>=-.5f && d.y<5;
        }

        private bool ClearPad() => !Physics.OverlapBox(pad+Vector3.up*2.5f,new Vector3(5,2.6f,5),
            Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Any(c=>c.GetComponentInParent<PrototypeTruck>());

        private bool Living()=>host && a && b && host.IsAlive && a.IsAlive && b.IsAlive &&
            host.netId==data.host && a.netId==data.a && b.netId==data.b;
        private bool Outside()=>!OnPad(host.transform.position) && !OnPad(a.transform.position) &&
            !OnPad(b.transform.position);
        private bool Absent()=>!NetworkClient.spawned.ContainsKey(data.body) &&
            (!Hosting || !NetworkServer.spawned.ContainsKey(data.body));
        private Vector3 Spot(PrototypePlayer p)=>new Vector3(p==a?4.4f:6.2f,.35f,-6);
        private float Ray(PrototypePlayer p,Vector3 direction)
        {
            Require(p.InteractionRay(p.ViewPosition,direction,out var hit,4,~0,QueryTriggerInteraction.Ignore) &&
                hit.collider==button,"Switch missed by "+p.netId+" from "+p.ViewPosition+" dir "+direction+
                " first "+(hit.collider?hit.collider.name:"none"));
            return hit.distance;
        }

        private void Sample(string phase,bool paid)
        {
            string[] ids=Array.Empty<string>();
            if (Hosting)
            {
                var field=typeof(PrototypeRun).GetField("_ledger",BindingFlags.Instance|BindingFlags.NonPublic);
                var q=((QuotaLedger)field.GetValue(Run)).Capture();
                ids=q.DeliveryReceipts;
                Require(q.PurchaseReceipts.Length==0 && q.Cash==Run.Cash && q.QuotaCredit==Run.QuotaCredit &&
                    (paid ? ids.Length==1 && ids[0]==data.receipt : ids.Length==0),"Wrong ledger "+phase);
            }
            var s=new State {
                phase=phase, frame=Time.frameCount, timeline=NetworkTime.time, stamp=Run.LaunchTime,
                hostNotice=host.DeliveryNotice, aNotice=a.DeliveryNotice, bNotice=b.DeliveryNotice,
                aExpiry=Hosting?a.DeliveryExpiry:0, bExpiry=Hosting?b.DeliveryExpiry:0,
                cash=Run.Cash, credit=Run.QuotaCredit, paid=Run.OfferPaid, absent=Absent(),
                living=Living(), outside=Outside(), receipts=ids,
                listeners=FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(x=>x.isActiveAndEnabled)
            };
            data.states.Add(s);
            Require(s.living && s.outside && ClearPad() && s.hostNotice=="" && s.listeners==1 &&
                ear && ear.isActiveAndEnabled && view && view.isActiveAndEnabled && ear.transform==view.transform &&
                local.isLocalPlayer && local.isOwned && s.absent==paid && s.paid==paid &&
                s.cash==data.cash+(paid?Payout:0) && s.credit==data.credit+(paid?Payout:0) &&
                Run.SelectedOffer==0 && Run.Offers.Count==1 && Run.Offers[0]==data.offer &&
                (paid?s.stamp>0:s.stamp==0),"Crew or account mismatch "+phase);
            if (!paid) Require(cargo && cargo.CargoId==data.receipt && cargo.Value==data.value &&
                !cargo.IsDelivered && !cargo.IsAttached && !cargo.IsSecured && OnPad(cargo.transform.position) &&
                cargo.GetComponent<PrototypeHuntTarget>().IsDead && !cargo.isOwned && s.aNotice=="" &&
                s.bNotice=="" && Run.MatchesContract("Raptor"),"Expected one loose Raptor");
        }

        private void Incoming(NetworkDiagnostics.MessageInfo info)=>Observe(info,false);
        private void Outgoing(NetworkDiagnostics.MessageInfo info)=>Observe(info,true);
        private void Observe(NetworkDiagnostics.MessageInfo info,bool outgoing)
        {
            if (!tracking || failure!=null) return;
            try
            {
                if (info.message is ObjectDestroyMessage destroy && destroy.netId==data.body && outgoing==Hosting)
                {
                    Require(armed && info.channel==Channels.Reliable && ++data.destroys==1,
                        "Unexpected destruction");
                    data.recipients=info.count;
                }
                if (outgoing==Hosting || !(info.message is CommandMessage msg)) return;
                var method=Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(msg.functionHash)?.Method;
                if (method==null || method.DeclaringType!=typeof(PrototypePlayer)) return;
                bool input=method.Name.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal);
                bool action=method.Name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal);
                if (!input && !action) return;
                if (msg.netId==data.host && input) return;
                var p=msg.netId==data.a?a:msg.netId==data.b?b:null;
                Require(p && msg.componentIndex==p.ComponentIndex && info.channel==Channels.Reliable &&
                    (Hosting || (p==local && p.isLocalPlayer && p.isOwned)),"Wrong owner or channel");
                var r=new NetworkReader(msg.payload);
                if (input)
                {
                    var move=r.ReadVector2();
                    float yaw=r.ReadFloat(),pitch=r.ReadFloat();
                    bool sprint=r.ReadBool(), crouch=r.ReadBool(), reel=r.ReadBool(), drag=r.ReadBool();
                    bool brake=r.ReadBool(), use=r.ReadBool();
                    uint generation=r.ReadVarUInt();
                    if (!use) { directions.Remove(msg.netId); return; }
                    Require(armed && move==Vector2.zero && !sprint && !crouch && !reel && !drag && !brake &&
                        generation==p.RescueGeneration && r.Remaining==0 && float.IsFinite(yaw) &&
                        float.IsFinite(pitch) && !directions.ContainsKey(msg.netId),"Invalid held command");
                    directions[msg.netId]=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
                    return;
                }
                Require(armed && r.ReadVarInt()==0 && r.Remaining==0 &&
                    data.attempts.All(x=>x.player!=msg.netId) && directions.ContainsKey(msg.netId),
                    "Missing aim or repeated action");
                var direction=directions[msg.netId];
                directions.Remove(msg.netId);
                var attempt=new Attempt {
                    player=p.netId, component=msg.componentIndex, generation=p.RescueGeneration,
                    frame=Time.frameCount, time=NetworkTime.time, previousStamp=Run.LaunchTime,
                    eye=p.ViewPosition, direction=direction, range=Ray(p,direction), reliable=true,
                    fresh=p.IsAlive && !p.Seated && !p.IsDragging && !OnPad(p.transform.position) &&
                        !p.InShip && p.ExposedOnFoot && !p.IsSpectator
                };
                if (Hosting)
                {
                    var conn=p.connectionToClient;
                    Require(conn!=null && conn!=NetworkServer.localConnection && conn.identity==p.netIdentity &&
                        conn.isAuthenticated && conn.isReady && NetworkServer.connections[conn.connectionId]==conn,
                        "Missing authenticated remote owner");
                    attempt.owner=conn.connectionId;
                    attempt.fresh &= p.DeliveryReady && p.GripGrounded && p.DeliveryNotice=="" &&
                        Vector3.Angle(p.DeliveryDirection,direction)<.1f;
                    attempt.range=Ray(p,p.DeliveryDirection);
                }
                Require(attempt.fresh,"Invalid action gates");
                data.attempts.Add(attempt);
                if (!Hosting) return;
                // Called before Mirror dispatch. The second arrival sees the committed
                // state of the first handler, even before Unity's deferred Destroy.
                if (data.attempts.Count==1)
                {
                    data.winner=p.netId;
                    Sample("firstEntry",false);
                }
                else
                {
                    Sample("secondEntry",true);
                    Require(p.netId!=data.winner && attempt.owner!=data.attempts[0].owner &&
                        (p==a?b:a).DeliveryNotice==Accepted && data.destroys==1 &&
                        Run.LaunchTime==data.attempts[0].time,"First command did not commit once");
                }
            }
            catch (Exception e) { failure=e.ToString(); }
        }

        private void SendAim(bool use)
        {
            var angles=Quaternion.LookRotation(button.bounds.center-local.ViewPosition).eulerAngles;
            local.PodInput(Vector2.zero,angles.y,Mathf.DeltaAngle(0,angles.x),use);
            if (use) local.PodAction(0);
        }

        private uint Owner(string role)
        {
            var parts=File.ReadAllText(PathFor(role+".id")).Split('|');
            Require(parts.Length==2 && parts[0]==data.token,"Owner mismatch");
            return uint.Parse(parts[1]);
        }

        private IEnumerator Prepare()
        {
            var bay=PrototypeDeliveryBay.Current;
            pad=bay.transform.position;
            pad.y=.16f;
            button=GameObject.Find("OrbitalButton").GetComponent<Collider>();
            Require(button && button.GetComponentInParent<PrototypeDeliveryBay>()==bay && ClearPad() &&
                Run.LaunchTime==0 && Run.SelectedOffer<0 && !Run.OfferPaid,"Invalid console or pad");
            data.day=Run.Day;
            data.cash=Run.Cash;
            data.credit=Run.QuotaCredit;
            watching=true;
            if (Hosting)
            {
                var prefab=manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var c)
                    && c.SpeciesKey=="Raptor");
                var obj=Instantiate(prefab,pad+Vector3.up*.25f,Quaternion.identity);
                NetworkServer.Spawn(obj);
                paused=obj.GetComponent<PrototypeHuntTarget>();
                Require(paused && paused.enabled && !paused.IsDead,"Expected live Raptor");
                paused.enabled=false;
                data.suspended=true;
                Run.RollOffers(new List<GameObject>{obj},0);
            }
            yield return Until("single offer",()=>Run.Offers.Count==1 && Run.Offers[0].StartsWith("Raptor|") &&
                NetworkClient.spawned.Values.Count(id=>id && id.GetComponent<PrototypeHuntTarget>())==1);
            cargo=NetworkClient.spawned.Values.Select(id=>id.GetComponent<PrototypeCarcass>()).Single(c=>c);
            data.body=cargo.netId;
            data.receipt=cargo.CargoId;
            data.offer=Run.Offers[0];
            Require(cargo.SpeciesKey=="Raptor" && !cargo.GetComponent<PrototypeHuntTarget>().IsDead &&
                Guid.TryParseExact(data.receipt,"N",out _) && a.IsAtBase && b.IsAtBase,"Live setup");
            yield return Barrier("live");
            if (local==a) local.CmdPickOffer(0);
            yield return Until("contract",()=>Run.SelectedOffer==0 && Run.MatchesContract("Raptor"));
            data.selectedAlive=!cargo.GetComponent<PrototypeHuntTarget>().IsDead;
            Require(data.selectedAlive,"Died before selection");
            yield return Barrier("selected");
            if (Hosting)
            {
                Require(paused && !paused.enabled && !paused.IsDead && paused.netId==data.body,"Staging changed");
                var animal=paused;
                animal.enabled=true;
                data.restored=animal.enabled;
                paused=null;
                animal.TakeDamage(10000);
                a.RescuePlace(Spot(a));
                b.RescuePlace(Spot(b));
            }
            yield return Until("positions",()=>cargo.GetComponent<PrototypeHuntTarget>().IsDead &&
                Vector3.Distance(a.transform.position,Spot(a))<.55f &&
                Vector3.Distance(b.transform.position,Spot(b))<.55f &&
                (!Hosting || (a.GripGrounded && b.GripGrounded)));
            yield return new WaitForSecondsRealtime(2);
            data.value=cargo.Value;
            data.percent=Run.BonusPercent;
            Require(data.value>0 && Payout>data.value,"Expected contract bonus");
            tracking=true;
            if (!Hosting)
            {
                local.DeliveryAim(button.bounds.center);
                SendAim(false);
                yield return null;
                yield return rendered;
                Require(Vector3.Distance(view.transform.position,local.ViewPosition)<.01f,"Guest camera drift");
                Ray(local,view.transform.forward);
            }
            yield return Barrier("aimed");
            if (Hosting)
            {
                yield return Until("server aim",()=>a.DeliveryReady && b.DeliveryReady &&
                    Vector3.Angle(a.DeliveryDirection,button.bounds.center-a.ViewPosition)<.3f &&
                    Vector3.Angle(b.DeliveryDirection,button.bounds.center-b.ViewPosition)<.3f);
                Ray(a,a.DeliveryDirection);
                Ray(b,b.DeliveryDirection);
            }
            Sample("before",false);
            armed=true;
            yield return Barrier("armed");
        }
        private IEnumerator Trial()
        {
            data.phase="isolation";
            manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager==NetworkManager.singleton && manager.LobbyReady && manager.SaveCheckClosed &&
                manager.mode==NetworkManagerMode.Offline,"Expected original offline manager");
            scope=manager.CreateSaveCheckRoot();
            data.scope=Path.GetFileName(scope);
            transport=gameObject.AddComponent<CampaignLoopback>();
            manager.transport=Transport.active=transport;
            Isolation();
            yield return null;
            NetworkDiagnostics.InMessageEvent+=Incoming;
            NetworkDiagnostics.OutMessageEvent+=Outgoing;
            if (Hosting)
            {
                NetworkServer.listen=true;
                manager.StartHost();
            }
            else
            {
                Require(Seen("listening"),"Missing host");
                manager.networkAddress="127.0.0.1";
                manager.StartClient();
            }
            yield return Until("owner",()=>NetworkClient.ready && NetworkClient.localPlayer && Run,40);
            data.endpoint=transport.VerifyEndpoint(Hosting);
            if (Hosting) Mark("listening");
            local=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(local.isOwned && local.isLocalPlayer,"Not an owned player");
            data.local=local.netId;
            File.WriteAllText(PathFor(data.role+".id"),data.token+"|"+data.local);
            yield return Until("crew",()=>local.PodRoster.Count==3,60);
            yield return Barrier("aboard");
            data.host=Owner("host");
            data.a=Owner("a");
            data.b=Owner("b");
            Require(new HashSet<uint>{0,data.host,data.a,data.b}.Count==4,"Duplicate player");
            host=local.PodRoster.Single(p=>p.netId==data.host);
            a=local.PodRoster.Single(p=>p.netId==data.a);
            b=local.PodRoster.Single(p=>p.netId==data.b);
            view=local.GetComponentInChildren<Camera>();
            ear=local.GetComponentInChildren<AudioListener>();
            Require(local.PodRoster.Count(p=>p.isOwned)==1 && host.InShip && a.InShip && b.InShip &&
                !Run.IsNightActive,"Unexpected roster");
            yield return Barrier("roster");
            if (Hosting)
            {
                manager.BeginOrEndNight(host);
                foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                    NetworkServer.Destroy(animal.gameObject);
            }
            yield return Until("deployed",()=>Run.IsNightActive && !host.InShip && !a.InShip && !b.InShip &&
                !NetworkClient.spawned.Values.Any(id=>id && id.GetComponent<PrototypeHuntTarget>()));
            yield return Barrier("isolated");
            yield return Prepare();
            if (Hosting) Mark("go");
            else
            {
                yield return Until("go",()=>Seen("go"));
                SendAim(true);
                Require(data.attempts.Count==1,"Owner did not issue exactly one action");
            }
            yield return Until("paired notices",()=>Absent() && !cargo && data.destroys==1 &&
                data.attempts.Count==(Hosting?2:1) && Run.LaunchTime>0 && Run.OfferPaid &&
                Run.Cash==data.cash+Payout && Run.QuotaCredit==data.credit+Payout &&
                ((a.DeliveryNotice==Accepted && b.DeliveryNotice==Busy) ||
                 (b.DeliveryNotice==Accepted && a.DeliveryNotice==Busy)));
            if (!Hosting) data.winner=a.DeliveryNotice==Accepted?data.a:data.b;
            Require((data.winner==data.a?a:b).DeliveryNotice==Accepted,"Wrong arrival won");
            double stamp=Run.LaunchTime;
            Sample("both",true);
            yield return Barrier("both");
            yield return Until("notice clear",()=>NetworkTime.time-stamp>=4.05 &&
                a.DeliveryNotice=="" && b.DeliveryNotice=="");
            Sample("clear",true);
            Require(Run.LaunchTime==stamp && data.attempts.Count==(Hosting?2:1) && data.destroys==1,
                "Repeated launch or attempt");
            yield return Barrier("clear");
            // A peer writing .clear has not necessarily read the other two rows yet.
            // Acknowledge all three before any StopClient can invalidate Living().
            watching=false;
            yield return Barrier("clearConsumed");
            tracking=false;
            Cleanup();
            if (Hosting)
            {
                Require(NetworkServer.active && NetworkClient.activeHost && Run.IsNightActive,
                    "Host lost before departures");
                yield return Until("departures",()=>!a && !b && local.PodRoster.Count==1 &&
                    NetworkServer.connections.Count==1);
                Require(NetworkServer.active && NetworkClient.activeHost && Run.IsNightActive &&
                    Run.LaunchTime==stamp && Run.Cash==data.cash+Payout &&
                    Run.QuotaCredit==data.credit+Payout && Absent(),"Balance after departures");
            }
            else
            {
                manager.StopClient();
                yield return Until("offline",()=>!NetworkClient.active && manager.LobbyReady &&
                    manager.mode==NetworkManagerMode.Offline && !NetworkClient.localPlayer &&
                    NetworkClient.spawned.Count==0 && !ear && !view);
            }
            data.cleaned=true;
            yield return Barrier("clean");
        }
    }
}
#endif
