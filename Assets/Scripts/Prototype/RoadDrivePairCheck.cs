#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ClawCanopy.Prototype
{
    // Dynamic Return road. Only the guest drives, via mapped keys and the normal player Update.
    [DefaultExecutionOrder(500)]
    public sealed class RoadDrivePairCheck : MonoBehaviour
    {
        private static readonly string[] Roles={"host","guest"};
        [Serializable] private sealed class Packet
        {
            public string kind;
            public uint player,generation;
            public int component,frame;
            public double time;
            public float scaled,yaw,pitch,range,axis;
            public int keyAxis;
            public string revision;
            public uint winch,target;
            public string limb;
            public Vector3 eye,direction,point;
            public string hit;
            public bool brake,use;
        }

        [Serializable] private sealed class Row
        {
            public string phase;
            public int frame,tick;
            public double time,real;
            public Vector3 pos,bed,center,feet;
            public float yaw,gap,speed,inputAge,truckAge,gas,move,viewGap;
            public bool driven,ground,brake,playerBrake,supported,valid,finalBrake;
            public int leg,requestTurn,requestPedal;
            public float pathError,aim,estimate,yawRate,stopLead,steer,wheel,receivedTurn;
        }

        [Serializable] private sealed class Evidence
        {
            public string token,role,phase,endpoint,scope,receipt,revision,bindings,error="";
            public uint host,guest,truck,body,generation;
            public int pid,day,cash,credit,owner,parts,paused;
            public bool slotless,cleaned,complete,retained;
            public Vector3 exit,pad,beforeRoot,beforeRb;
            public bool dock,delivery,pickup,disconnect;
            public LossReport loss;
            public PickupReport pick;
            public int value,destroys,recipients;
            public Vector3 clearExit;
            public List<Packet> after=new List<Packet>();
            public List<FinishRow> finish=new List<FinishRow>();
            public int unloads,dispatchTick;
            public List<Drop> drops=new List<Drop>();
            public List<Row> rows=new List<Row>();
            public List<Packet> packets=new List<Packet>();
        }

        private readonly Evidence data=new Evidence();
        private readonly WaitForEndOfFrame rendered=new WaitForEndOfFrame();
        private readonly List<PrototypeHuntTarget> paused=new List<PrototypeHuntTarget>();
        private PrototypeSessionManager manager;
        private CampaignLoopback transport;
        private PrototypePlayer host,guest,local;
        private PrototypeCarcass cargo;
        private PrototypeTruck truck;
        private PrototypeWinch winch;
        private Rigidbody[] parts;
        private Camera view;
        private AudioListener ear;
        private string folder,scope,failure;
        private double deadline;
        private bool tracking,watching,testing,braking;
        private int tick,stopped,landed,actions,forwardPackets,brakePackets;
        private Keyboard keys;
        private Mouse pointer;
        private Key use,forward,brake;
        private Packet previous;
        private string segment="loaded";
        private PrototypeRun Run=>manager.Run;
        private bool Hosting=>data.role=="host";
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
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-road-drive-pair")) return;
            try
            {
                string[] flags={"-csdev","-cs-road-drive-pair","-cs-road-role","-cs-road-drive-run"};
                bool disconnect=args.Contains("-cs-road-pickup-disconnect");
                if (disconnect) flags=flags.Concat(new[]{"-cs-road-pickup-disconnect"}).ToArray();
                bool pickup=args.Contains("-cs-road-pickup-delivery");
                if (pickup) flags=flags.Concat(new[]{"-cs-road-pickup-delivery"}).ToArray();
                bool delivery=args.Contains("-cs-road-delivery");
                if (delivery) flags=flags.Concat(new[]{"-cs-road-delivery"}).ToArray();
                bool dock=args.Contains("-cs-road-dock");
                if (dock) flags=flags.Concat(new[]{"-cs-road-dock"}).ToArray();
                Require(!(disconnect && (pickup || delivery || dock)) && !(pickup && (delivery || dock)) && !(delivery && dock) && !Application.isBatchMode && flags.All(f=>args.Count(x=>x==f)==1) &&
                    args.All(x=>!x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase) || flags.Contains(x)),
                    "Dedicated road-drive launcher required");
                string role=args[Array.IndexOf(args,flags[2])+1], token=args[Array.IndexOf(args,flags[3])+1];
                Require(Roles.Contains(role) && Guid.ParseExact(token,"N").ToString("N")==token &&
                    token[12]=='4' && "89ab".Contains(token[16]),"Bad arguments");
                var dir=Path.Combine(Path.GetTempPath(),"road-drive-pair-"+token);
                Require((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0 &&
                    File.ReadAllText(Path.Combine(dir,"run.txt"))==token &&
                    !File.Exists(Path.Combine(dir,role+".json")),"Wrong evidence directory");
                Application.runInBackground=true;
                var test=new GameObject("Road drive").AddComponent<RoadDrivePairCheck>();
                test.folder=dir;
                test.data.token=token;
                test.data.role=role;
                test.data.dock=dock || delivery || pickup;
                test.data.delivery=delivery || pickup;
                test.data.disconnect=disconnect;
                if (disconnect) test.data.loss=new LossReport();
                test.data.pickup=pickup || disconnect;
                if (test.data.pickup) test.data.pick=new PickupReport();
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
            tracking=testing=watching=acquiring=recordingLoss=takingOver=false;
            if (warming) warming.enabled=true;
            warming=null;
            NetworkDiagnostics.InMessageEvent-=Incoming;
            NetworkDiagnostics.OutMessageEvent-=Outgoing;
            if (keys!=null && keys.added) InputSystem.RemoveDevice(keys);
            if (pointer!=null && pointer.added) InputSystem.RemoveDevice(pointer);
            keys=null;
            pointer=null;
            foreach (var animal in paused) if (animal) animal.enabled=true;
            paused.Clear();
        }
        private void OnDestroy()=>Cleanup();
        private void Update()
        {
            if (Now>deadline) { Debug.LogError("Road drive watchdog "+data.phase); Application.Quit(2); }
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
                    if (recordingLoss && keys!=null)
                        Require(Application.isFocused && keys==Keyboard.current && host.ReturnInputReady,
                            "INCONCLUSIVE survivor input focus lost");
                    if (watching) Require(Run.IsNightActive && Run.Day==data.day && !Run.BoardingWarning &&
                        host && guest && host.IsAlive && guest.IsAlive && local.PodRoster.Count==2 &&
                        !guest.DriverNotice && !host.DriverNotice && !guest.Jumping &&
                        (!testing || finishing || (data.unloads==0 ? Retained() : SameCargo())) && (keys==null || (Application.isFocused &&
                        keys==Keyboard.current && guest.ReturnInputReady)) && manager.SaveCheckPinned(scope) &&
                        manager.SaveCheckClosed,"Lost fresh night, isolation or crew");
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    next=stack.Peek().Current;
                    if (next is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception e) { data.error=(data.pickup?(Pickup.staged?"trial ":"setup ")+Pickup.phase+" ":"")+data.phase+" "+e; Debug.LogError(data.error); break; }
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


        private bool SameCargo() => cargo && truck && winch && truck.netId==data.truck &&
            winch.netId==data.truck && cargo.netId==data.body && cargo.CargoId==data.receipt &&
            NetworkClient.spawned.TryGetValue(data.body,out var body) && body==cargo.netIdentity &&
            NetworkClient.spawned.TryGetValue(data.truck,out var vehicle) && vehicle==truck.netIdentity &&
            cargo.isServer==Hosting && !cargo.isOwned && !truck.isOwned && truck.Body.isKinematic!=Hosting &&
            (!Hosting || (NetworkServer.spawned[data.body]==body && NetworkServer.spawned[data.truck]==vehicle &&
                cargo.connectionToClient==null && truck.connectionToClient==null)) &&
            cargo.GetComponent<PrototypeHuntTarget>().IsDead && !cargo.IsDelivered &&
            !cargo.IsLarge && cargo.SpeciesKey=="Raptor" && !winch.HasHookTargetId && !winch.Target &&
            Run.Cash==data.cash && Run.QuotaCredit==data.credit && Run.LaunchTime==0;

        private bool Retained() => SameCargo() && cargo.IsSecured && cargo.IsAttached &&
            cargo.IsClaimedBy(data.truck) && winch.SecuredCount==1 && winch.CanFit(false) &&
            !winch.CanFit(true) && winch.OperationRevision.ToString()==data.revision &&
            parts.Length>1 && parts.All(b=>b && b.isKinematic);

        [Serializable] private sealed class PickupReport
        {
            public string phase="staging",initialRevision,reelKey,secureKey;
            public uint body;
            public bool staged,pinned,released,walked,pressed,neutral,secured,approached;
            public int placements,uses,reels,neutrals,secures,cross;
            public float held;
            public Vector3 guestStart,hostStart;
            public List<Packet> wire=new List<Packet>();
            public List<PullSample> samples=new List<PullSample>();
        }

        [Serializable] private sealed class PullSample
        {
            public string phase,status,revision;
            public double time,real;
            public int frame,tick,reels,neutrals;
            public Vector3 feet,center,mount;
            public float range,reach,gap,speed,clearance,refresh,age,startError,endError;
            public bool hooked,secured,cable,active,held;
        }

        private PickupReport Pickup=>data.pick;
        private Key reelKey,secureKey;
        private bool acquiring,allowReel,allowSecure;
        private int pullTick;
        private LineRenderer cable;
        private ulong initialRevision;
        private PrototypeHuntTarget warming;

        private bool Hooked()=>winch.Target==cargo && winch.HasHookTargetId && cargo.IsAttached &&
            cargo.IsClaimedBy(data.truck) && !cargo.IsSecured && winch.SecuredCount==0 &&
            winch.OperationRevision==initialRevision+1;
        private float CableGap=>Vector3.Distance(cargo.RecoveryCenter,truck.WinchPoint.position);
        private float Reach=>Vector3.Distance(guest.transform.position,cargo.RecoveryCenter);
        private float OperatorRange=>Vector3.Distance(guest.transform.position,truck.transform.position);
        private bool Free()=>!cargo.IsAttached && !cargo.IsSecured && !winch.Target && !winch.HasHookTargetId &&
            winch.SecuredCount==0 && winch.OperationRevision==initialRevision;

        private bool BodyRay(Vector3 eye,Vector3 direction,out RaycastHit hit) =>
            guest.InteractionRay(eye,direction,out hit,4,~0,QueryTriggerInteraction.Ignore) &&
            hit.collider.GetComponentInParent<PrototypeCarcass>()==cargo;

        private void PickupMessage(string method,NetworkReader r,Packet p)
        {
            p.revision=winch.OperationRevision.ToString();
            Pickup.wire.Add(p);
            if (method.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal))
            {
                var move=r.ReadVector2();
                p.yaw=r.ReadFloat();
                p.pitch=r.ReadFloat();
                bool sprint=r.ReadBool(),low=r.ReadBool(),reel=r.ReadBool(),drag=r.ReadBool();
                p.brake=r.ReadBool();
                p.use=r.ReadBool();
                p.kind=reel?"reel":move.y==1?"walk":p.use?"hold":"neutral";
                Require(r.ReadVarUInt()==data.generation && r.Remaining==0 &&
                    float.IsFinite(p.yaw) && float.IsFinite(p.pitch) && !sprint && !low && !drag && !p.brake &&
                    move.x==0 && (move.y==0 || (move.y==1 && !reel && !p.use)) && !(reel && p.use),
                    "Invalid pickup input");
                if (!Hosting) Require(keys[forward].isPressed==(move.y==1) &&
                    keys[reelKey].isPressed==reel && keys[use].isPressed==p.use,"Wrong pickup keys");
                if (reel)
                {
                    Require(allowReel && Pickup.neutrals==0 && Hooked() && OperatorRange<5 &&
                        (Pickup.reels>0 || CableGap>3.5f),"Invalid Reel order");
                    Pickup.reels++;
                }
                else if (Pickup.reels>0 && Pickup.secures==0)
                {
                    Require(p.kind=="neutral","Expected neutral after Reel");
                    Pickup.neutrals++;
                }
                if (p.kind=="walk") Require(Hooked() || Retained(),"Walk without claim");
                return;
            }
            if (method.StartsWith("InvokeUserCode_CmdBodyUse__",StringComparison.Ordinal))
            {
                p.kind="hook";
                uint id=r.ReadVarUInt();
                bool hook=r.ReadBool(),drop=r.ReadBool();
                p.yaw=r.ReadFloat();
                p.pitch=r.ReadFloat();
                p.eye=guest.ViewPosition;
                p.direction=Quaternion.Euler(Mathf.Clamp(p.pitch,-80,80),p.yaw%360,0)*Vector3.forward;
                bool valid=BodyRay(p.eye,p.direction,out var hit);
                p.hit=hit.collider?hit.collider.name:"none";
                p.point=hit.point;
                p.range=hit.distance;
                p.target=id;
                p.limb=hit.collider && hit.rigidbody?hit.rigidbody.name:"none";
                Require(++Pickup.uses==1 && hook && !drop && id==data.body && valid && r.Remaining==0 &&
                    Free() && Reach<=4 && OperatorRange>5 && CableGap>3.5f && CableGap<=30 &&
                    (Hosting?guest.GripGrounded && winch.HasClearHookPath(cargo,guest.transform):
                    keys[use].isPressed && Pickup.pinned),"Hold Use hit "+p.hit+" at "+p.range);
                return;
            }
            Require(method.StartsWith("InvokeUserCode_CmdWinchAction__",StringComparison.Ordinal),
                "Unexpected pickup command "+method);
            p.kind="secure";
            p.winch=r.ReadVarUInt();
            byte intent=r.ReadByte();
            p.revision=r.ReadVarULong().ToString();
            p.range=CableGap;
            Require(allowSecure && ++Pickup.secures==1 && p.winch==data.truck &&
                p.revision==(initialRevision+1).ToString() && intent==(byte)PrototypeWinch.Intent.Secure &&
                r.Remaining==0 && Hooked() && p.range<=3.5f && OperatorRange<5 && !winch.MotionBlocked &&
                Pickup.reels>=2 && Pickup.neutrals>0 && (Hosting?guest.DriverActionReady &&
                !guest.ReturnReel && guest.GripGrounded:keys[secureKey].wasPressedThisFrame),
                "Invalid mapped Secure");
        }

        private T ReelField<T>(string name)=>(T)typeof(PrototypeWinch)
            .GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(winch);

        private PullSample PullFrame(bool physics)
        {
            var s=new PullSample {
                phase=Pickup.phase,time=NetworkTime.time,real=Now,frame=Time.frameCount,
                tick=physics?++pullTick:0,status=winch.Status,revision=winch.OperationRevision.ToString(),
                feet=guest.transform.position,center=cargo.RecoveryCenter,mount=truck.WinchPoint.position,
                range=OperatorRange,reach=Reach,gap=CableGap,hooked=Hooked(),secured=cargo.IsSecured,
                reels=Pickup.reels,neutrals=Pickup.neutrals,cable=cable.enabled
            };
            Pickup.samples.Add(s);
            Require(Pickup.samples.Count<=12000 && cargo.netId==data.body && cargo.CargoId==data.receipt &&
                !cargo.IsDelivered && !cargo.isOwned && !truck.isOwned && !truck.IsDriven && !winch.MotionBlocked &&
                !guest.IsDragging && !guest.GripLatched && Run.Cash==data.cash && Run.QuotaCredit==data.credit &&
                Run.LaunchTime==0 && !Run.OfferPaid && Run.SelectedOffer<0,"Pickup identity, hand or balance");
            if (!physics)
            {
                if (s.cable)
                {
                    s.startError=Vector3.Distance(s.mount,cable.GetPosition(0));
                    s.endError=Vector3.Distance(s.center,cable.GetPosition(1));
                }
                return s;
            }
            s.speed=cargo.Body.linearVelocity.magnitude;
            s.refresh=Time.time-ReelField<float>("_lastReelRequest");
            s.held=guest.ReturnReel;
            s.active=ReelField<bool>("_reeling") && s.refresh<.5f;
            s.age=Time.time-guest.RescueLastInput;
            Require(guest.GripGrounded && truck.IsGroundedForDriving && truck.SpeedMetresPerSecond<=1 &&
                (Pickup.secures>0?Retained():Pickup.uses>0?s.hooked:Free()),"Unexpected authoritative pickup state");
            if (Pickup.secures>0) return s;
            var cc=guest.GetComponent<CharacterController>();
            var radius=cc.radius*Mathf.Max(Mathf.Abs(cc.transform.lossyScale.x),Mathf.Abs(cc.transform.lossyScale.z));
            Vector3 axis=Flat(s.mount-s.center),op=Flat(cc.transform.TransformPoint(cc.center)-s.center);
            s.clearance=(op-axis*Mathf.Clamp01(Vector3.Dot(op,axis)/Mathf.Max(1e-8f,axis.sqrMagnitude))).magnitude-radius;
            Require(s.clearance>0 && !cc.Raycast(new Ray(s.center,s.mount-s.center),out _,s.gap) &&
                !cargo.Body.isKinematic && (s.reels==0 || s.range<5),"Cable interference or range loss");
            if (s.gap<=3.5f && Pickup.cross==0)
            {
                Require(s.reels>0 && s.active && s.held && s.age<.3f && s.hooked,"Passive crossing");
                Pickup.cross=s.tick;
            }
            return s;
        }

        private IEnumerator FacePickup(Vector3 direction)
        {
            if (Hosting) yield break;
            double end=Now+8;
            while (Vector3.Angle(direction,view.transform.forward)>.3f)
            {
                Require(Now<end,"Pickup aim timeout");
                Look(direction);
                yield return null;
                yield return rendered;
            }
        }

        private IEnumerator WalkPickup(bool cab)
        {
            string label=cab?"approach":"operate";
            Pickup.phase=label;
            if (!Hosting)
            {
                var goal=cab?truck.transform.TransformPoint(new Vector3(2.8f,0,1)):
                    new Vector3(truck.transform.position.x+2.3f,0,guest.transform.position.z);
                var dir=Flat(goal-guest.transform.position);
                Require(dir.magnitude>1,"No pickup walk");
                yield return FacePickup(dir);
                Queue(forward);
                double end=Now+10;
                while (Vector3.Dot(Flat(goal-guest.transform.position),dir.normalized)>.4f)
                {
                    yield return null;
                    yield return rendered;
                    var s=PullFrame(false);
                    Require(Now<end && keys[forward].isPressed && (cab?Retained():s.hooked && s.cable),
                        "Lost mapped "+label);
                }
                Queue();
                yield return new WaitForSecondsRealtime(.35f);
            }
            yield return Until(label,()=>OperatorRange<5 && (cab?Retained():Hooked() && CableGap>3.5f) &&
                (!Hosting || guest.GripGrounded && guest.ReturnMove==Vector2.zero &&
                Pickup.wire.Any(p=>p.kind=="walk" && p.revision==(cab?data.revision:
                (initialRevision+1).ToString()))),20);
            yield return rendered;
            var row=PullFrame(false);
            Require(row.cable!=cab && row.range<5 && (cab || row.gap>3.5f),"Invalid arrival "+label);
            if (cab) Pickup.approached=true;
            else Pickup.walked=true;
            yield return Barrier(label);
        }

        [Serializable] private sealed class LossReport
        {
            public bool held,offline,focused,alreadyInside,closing,neutral,secured,unloaded;
            public uint generation;
            public int signal,placements,reels,neutrals,secures,releases,emptyReceipts=-1;
            public float armGap,startGap,finishGap;
            public string keys;
            public List<Packet> wire=new List<Packet>();
            public List<LossTick> ticks=new List<LossTick>();
        }

        [Serializable] private sealed class LossTick
        {
            public int index,frame,reels;
            public float at,last,gap,speed,bed,range;
            public bool removed,active,held,hooked,secured,loose;
            public string revision;
            public uint target;
        }

        private LossReport Loss=>data.loss;
        private bool recordingLoss,takingOver;
        private int idleTicks,bedTicks,looseTicks;
        private float? departedRefresh;
        private float SurvivorRange=>Vector3.Distance(host.transform.position,truck.transform.position);
        private bool Removed()=>!guest && !NetworkServer.connections.ContainsKey(data.owner) &&
            !NetworkServer.spawned.ContainsKey(data.guest) && !NetworkClient.spawned.ContainsKey(data.guest) &&
            host.PodRoster.Count==1 && NetworkServer.connections.Count==1;

        private void LossStep()
        {
            float last=ReelField<float>("_lastReelRequest");
            var row=new LossTick {
                index=Loss.ticks.Count+1,frame=Time.frameCount,at=Time.time,last=last,
                removed=Removed(),held=host.ReturnReel,active=ReelField<bool>("_reeling") && Time.time-last<.5f,
                gap=CableGap,speed=cargo.Body.linearVelocity.magnitude,range=SurvivorRange,
                bed=Vector3.Distance(cargo.RecoveryCenter,truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f))),
                revision=winch.OperationRevision.ToString(),target=winch.Target?winch.Target.netId:0,
                hooked=Hooked(),secured=Retained(),loose=Loose(),reels=Loss.reels
            };
            Loss.ticks.Add(row);
            Require(row.index<=5000 && Run.IsNightActive && Run.Day==data.day && !Run.BoardingWarning &&
                host && host.IsAlive && host.isOwned && host.GripGrounded && !host.IsDragging &&
                !truck.IsDriven && truck.IsGroundedForDriving && !winch.MotionBlocked && row.range<5 &&
                !cargo.isOwned && !truck.isOwned && cargo.connectionToClient==null && truck.connectionToClient==null &&
                cargo.netId==data.body && cargo.CargoId==data.receipt && !cargo.IsDelivered &&
                NetworkServer.spawned[data.body]==cargo.netIdentity && NetworkServer.spawned[data.truck]==truck.netIdentity &&
                Run.Cash==data.cash && Run.QuotaCredit==data.credit && Run.LaunchTime==0 &&
                !Run.OfferPaid && Run.SelectedOffer<0 && manager.SaveCheckPinned(scope) && manager.SaveCheckClosed &&
                (Loss.releases>0?row.loose:Loss.secures>0?row.secured:row.hooked && !cargo.Body.isKinematic),
                "Lost survivor, hook, ownership or accounting");
            if (departedRefresh.HasValue) Require(row.removed,"Guest returned");
            if (!row.removed) return;
            if (!departedRefresh.HasValue)
            {
                Require(row.active && last>=Loss.ticks[0].last,"No active refresh at observed removal");
                departedRefresh=last;
            }
            if (row.reels==0)
            {
                Require(!row.held && last==departedRefresh.Value,"Refresh after removal without survivor");
                if (row.at-last>=.5f && !row.active) idleTicks++;
            }
            else if (row.held && row.active && last>departedRefresh.Value && row.gap<Loss.startGap)
                Loss.closing=true;
            if (row.secured && row.bed<=.01f) bedTicks++; else bedTicks=0;
            if (row.loose) looseTicks++;
        }

        private void SurvivorCommand(CommandMessage m,string method,bool input,int channel)
        {
            Require(channel==Channels.Reliable && m.componentIndex==host.ComponentIndex &&
                host.isLocalPlayer && host.isOwned && host.connectionToClient==NetworkServer.localConnection &&
                host.RescueGeneration==Loss.generation,"Wrong survivor authority");
            var r=new NetworkReader(m.payload);
            var p=new Packet {player=m.netId,component=m.componentIndex,generation=host.RescueGeneration,
                frame=Time.frameCount,time=NetworkTime.time,scaled=Time.time,range=SurvivorRange,
                revision=winch.OperationRevision.ToString()};
            Loss.wire.Add(p);
            if (input)
            {
                var move=r.ReadVector2();
                p.yaw=r.ReadFloat(); p.pitch=r.ReadFloat();
                bool sprint=r.ReadBool(),low=r.ReadBool(),reel=r.ReadBool(),drag=r.ReadBool();
                p.brake=r.ReadBool(); p.use=r.ReadBool();
                p.kind=reel?"reel":"neutral";
                Require(r.ReadVarUInt()==host.RescueGeneration && r.Remaining==0 &&
                    move==Vector2.zero && !sprint && !low && !drag && !p.use,"Unexpected survivor movement");
                if (reel)
                {
                    Require(takingOver && Hooked() && Loss.neutrals==0 && !p.brake,"Early or renewed survivor Reel");
                    Loss.reels++;
                }
                else if (Loss.reels>0 && Loss.secures==0) Loss.neutrals++;
                return;
            }
            Require(takingOver && method.StartsWith("InvokeUserCode_CmdWinchAction__",StringComparison.Ordinal) &&
                p.range<5 && host.DriverActionReady,"Unexpected survivor action");
            p.winch=r.ReadVarUInt();
            byte intent=r.ReadByte();
            p.revision=r.ReadVarULong().ToString();
            Require(p.winch==data.truck && r.Remaining==0 && p.revision==winch.OperationRevision.ToString(),
                "Survivor truck or revision mismatch");
            if (intent==(byte)PrototypeWinch.Intent.Secure)
            {
                p.kind="secure";
                Require(++Loss.secures==1 && Hooked() && Loss.neutrals>0 && !host.ReturnReel &&
                    CableGap<=3.5f && Time.time-ReelField<float>("_lastReelRequest")>=.5f,"Invalid survivor Secure");
            }
            else
            {
                p.kind="unload";
                Require(intent==(byte)PrototypeWinch.Intent.Unload && ++Loss.releases==1 &&
                    Loss.secures==1 && bedTicks>=3 && Retained(),"Invalid survivor Release");
            }
        }

        private IEnumerator SurvivorEdge(Key key)
        {
            Queue(key);
            yield return null;
            yield return rendered;
            Require(keys[key].wasPressedThisFrame,"Missing survivor press "+key);
            Queue();
            yield return null;
            yield return rendered;
            Require(keys[key].wasReleasedThisFrame,"Missing survivor release "+key);
        }

        private IEnumerator DisconnectTrial()
        {
            Pickup.phase="departure";
            if (!Hosting)
            {
                Queue(reelKey);
                double end=Now+10;
                do
                {
                    yield return null;
                    yield return rendered;
                    Pickup.pressed|=keys[reelKey].wasPressedThisFrame;
                    var row=PullFrame(false);
                    Require(Now<end && Pickup.pressed && keys[reelKey].isPressed && row.hooked &&
                        row.cable && row.range<5,"Lost Reel before StopClient");
                } while (!Seen("stopHeld"));
                Require(Pickup.reels>=2 && Pickup.neutrals==0 && Pickup.secures==0,"Guest not holding Reel");
                Loss.held=true;
                watching=tracking=acquiring=false;
                manager.StopClient();
                Cleanup();
                yield return Until("offline",()=>!NetworkClient.active && manager.LobbyReady &&
                    manager.mode==NetworkManagerMode.Offline && !NetworkClient.localPlayer &&
                    NetworkClient.spawned.Count==0 && !ear && !view);
                Isolation();
                Loss.offline=true;
                yield break;
            }
            yield return Until("early pull",()=>Pickup.samples.Any(s=>s.tick>0 && s.reels>=2 && s.active &&
                s.held && s.age<.3f && s.gap<Loss.armGap && s.speed>0),8);
            var signal=Pickup.samples.Last(s=>s.tick>0);
            Loss.signal=signal.tick;
            Require(signal.gap>3.5f && signal.active && signal.held && signal.age<.3f &&
                signal.gap<Loss.armGap && signal.speed>0 && signal.hooked && Pickup.neutrals==0,
                "Missed active departure window");
            Loss.generation=host.RescueGeneration;
            watching=acquiring=false;
            recordingLoss=true;
            Isolation();
            Receipts(false);
            Mark("stopHeld");
            yield return Until("removal and expiry",()=>idleTicks>=5 && Seen("guest.done"),20);
            Require(Removed() && Hooked() && Pickup.neutrals==0 && Pickup.secures==0 && !host.ReturnReel,
                "Guest did not leave an active hook");
            Isolation();
            Receipts(false);
            Pickup.phase="focus";
            double focusLimit=Now+12;
            while (!Application.isFocused || !host.ReturnInputReady)
            {
                Require(Now<focusLimit,Application.isFocused?"Survivor input unavailable":
                    "INCONCLUSIVE natural host focus unavailable");
                yield return null;
            }
            Loss.focused=true;
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            reelKey=FieldKeys.For(FieldAction.Reel);
            secureKey=FieldKeys.For(FieldAction.Secure);
            release=FieldKeys.For(FieldAction.Release);
            Require(new HashSet<Key>{reelKey,secureKey,release}.Count==3,"Ambiguous survivor keys");
            Loss.keys=reelKey+"|"+secureKey+"|"+release;
            Queue();
            yield return new WaitForSecondsRealtime(.25f);
            yield return rendered;
            Require(Hooked() && cable.enabled && !host.ReturnReel && host.GripGrounded &&
                host.DriverActionReady && SurvivorRange<5 && Removed(),"Bad survivor setup");
            Pickup.phase="survivor";
            Loss.startGap=CableGap;
            Loss.alreadyInside=Loss.startGap<=3.5f;
            takingOver=true;
            Queue(reelKey);
            double limit=Now+12;
            do
            {
                yield return null;
                yield return rendered;
                Loss.held|=keys[reelKey].wasPressedThisFrame;
                Require(Now<limit && Loss.held && keys[reelKey].isPressed && Hooked(),"Survivor Reel failed");
            } while (Loss.reels<2 || CableGap>3.5f || !Loss.ticks.Any(s=>s.reels>0 && s.active && s.held &&
                s.last>departedRefresh.Value && s.gap<=3.5f));
            Loss.finishGap=CableGap;
            Require(Loss.alreadyInside || Loss.closing,"No active survivor closing");
            Queue();
            yield return null;
            yield return rendered;
            Loss.neutral=keys[reelKey].wasReleasedThisFrame && !keys[reelKey].isPressed;
            Require(Loss.neutral,"No survivor neutral edge");
            yield return Until("survivor ready",()=>Loss.neutrals>0 && !host.ReturnReel &&
                Time.time-ReelField<float>("_lastReelRequest")>=.5f &&
                Hooked() && CableGap<=3.5f && winch.Status=="Ready to secure" && host.DriverActionReady);
            yield return SurvivorEdge(secureKey);
            yield return Until("survivor bed",()=>Loss.secures==1 && bedTicks>=3 && host.DriverActionReady);
            yield return rendered;
            Require(Retained() && !cable.enabled,"Bed or cable lost");
            Loss.secured=true;
            yield return SurvivorEdge(release);
            yield return Until("survivor unload",()=>Loss.releases==1 && looseTicks>=10);
            yield return rendered;
            Require(Loose() && !cable.enabled && Removed() && NetworkClient.activeHost,"Lost final loose body");
            Loss.unloaded=true;
            Loss.emptyReceipts=Receipts(false).Length;
            Isolation();
            recordingLoss=tracking=takingOver=false;
            Pickup.phase="unloaded";
        }

        private IEnumerator PickupTrial()
        {
            initialRevision=winch.OperationRevision;
            Pickup.initialRevision=data.revision;
            Pickup.body=data.body;
            data.revision=(initialRevision+3).ToString();
            Pickup.guestStart=guest.transform.position;
            Pickup.hostStart=host.transform.position;
            cable=winch.transform.Find("Winch cable").GetComponent<LineRenderer>();
            Require(cable && cable.positionCount==2 && cable.useWorldSpace && Free() && !truck.IsDriven &&
                Reach<=4 && CableGap>3.5f && CableGap<=30 && OperatorRange>5 &&
                Flat(truck.transform.position-new Vector3(20,0,40)).magnitude<=.25f &&
                !winch.MotionBlocked && !OnPickupLine() && !guest.IsDragging,"Invalid loose staging");
            if (Hosting)
                Require((!data.disconnect || (SurvivorRange<5 &&
                    Vector3.Distance(host.transform.position,truck.transform.TransformPoint(new Vector3(3.5f,.5f,-1)))>4)) &&
                    host.GripGrounded && guest.GripGrounded && truck.IsGroundedForDriving &&
                    !cargo.Body.isKinematic && winch.HasClearHookPath(cargo,guest.transform) &&
                    !Physics.RaycastAll(cargo.RecoveryCenter,(truck.WinchPoint.position-cargo.RecoveryCenter).normalized,
                        CableGap,~0,QueryTriggerInteraction.Ignore).Any(h=>
                        !h.collider.transform.IsChildOf(cargo.transform) && !h.collider.transform.IsChildOf(truck.transform)),
                    "Unsupported crew or obstructed pickup");
            yield return FacePickup(cargo.RecoveryCenter-guest.ViewPosition);
            yield return new WaitForSecondsRealtime(.25f);
            yield return rendered;
            var dir=Hosting?guest.DeliveryDirection:view.transform.forward;
            var eye=Hosting?guest.ViewPosition:view.transform.position;
            if (!Hosting)
                Require(BodyRay(eye,dir,out var sight),"Loose guest aim missed "+
                    (sight.collider?sight.collider.name:"none")+" eye "+eye+" dir "+dir);
            Require(!PullFrame(false).cable,"Loose cable visible");
            yield return Barrier("looseAim");
            if (Hosting)
                yield return Until("guest aim",()=>BodyRay(guest.ViewPosition,guest.DeliveryDirection,out _));
            tracking=acquiring=true;
            yield return Barrier("pinnedReady");
            Pickup.staged=true;
            Pickup.phase="hook";
            if (!Hosting)
            {
                Queue(use);
                yield return null;
                yield return rendered;
                Pickup.pinned=keys[use].wasPressedThisFrame && guest.GripPendingBody==data.body;
                Require(Pickup.pinned,"Use did not pin staged cargo");
                float down=Time.unscaledTime;
                while (Pickup.uses==0)
                {
                    Require(keys[use].isPressed && Time.unscaledTime-down<3,"Lost mapped hold");
                    yield return null;
                    yield return rendered;
                }
                Pickup.held=Time.unscaledTime-down;
                Require(Pickup.held>=PrototypePlayer.GripHoldSeconds && guest.GripPendingBody==0,"Short hold");
                Queue();
                yield return null;
                yield return rendered;
                Pickup.released=keys[use].wasReleasedThisFrame;
                Require(Pickup.released,"Use release");
            }
            yield return Until("hook reply",()=>Pickup.uses==1 && Hooked() && guest.GripWinchId==data.truck);
            yield return rendered;
            var attached=PullFrame(false);
            Require(attached.cable && attached.gap>3.5f && attached.range>5 &&
                attached.startError<=.0001f && attached.endError<=.0001f,"Hook cable mismatch");
            yield return Barrier("hooked");
            yield return WalkPickup(false);
            Pickup.phase="reel";
            allowReel=true;
            if (data.disconnect) Loss.armGap=CableGap;
            yield return Barrier("reelReady");
            if (data.disconnect)
            {
                yield return DisconnectTrial();
                yield break;
            }
            if (!Hosting) Queue(reelKey);
            double limit=Now+14;
            bool crossing=false;
            while (true)
            {
                yield return null;
                yield return rendered;
                var s=PullFrame(false);
                Require(s.hooked && s.cable && s.range<5 && Now<limit,"Reel timeout "+s.status);
                if (Hosting)
                {
                    if (!crossing && Pickup.cross!=0 && Pickup.reels>=2 && s.gap<=3.5f)
                    {
                        Mark("crossed");
                        crossing=true;
                    }
                    if (crossing && Pickup.neutrals>0 && !guest.ReturnReel &&
                        Time.time-ReelField<float>("_lastReelRequest")>=.5f &&
                        s.gap<=3.5f && winch.Status=="Ready to secure" && guest.DriverActionReady)
                    {
                        Mark("reelExpired");
                        break;
                    }
                }
                else if (!crossing)
                {
                    Pickup.pressed|=keys[reelKey].wasPressedThisFrame;
                    Require(Pickup.pressed && keys[reelKey].isPressed,"Reel edge lost");
                    if (s.gap<=3.5f && Seen("crossed"))
                    {
                        Queue();
                        crossing=true;
                    }
                }
                else
                {
                    Pickup.neutral|=keys[reelKey].wasReleasedThisFrame;
                    Require(Pickup.neutral && !keys[reelKey].isPressed,"Reel did not release");
                    if (Seen("reelExpired") && s.gap<=3.5f && winch.Status=="Ready to secure") break;
                }
            }
            allowReel=false;
            allowSecure=true;
            Pickup.phase="secure";
            yield return Barrier("secureReady");
            if (!Hosting)
            {
                Queue(secureKey);
                yield return null;
                yield return rendered;
                Require(Pickup.secures==1 && keys[secureKey].wasPressedThisFrame,"No mapped Secure");
                Queue();
                yield return null;
                yield return rendered;
                Require(keys[secureKey].wasReleasedThisFrame,"Secure release");
            }
            yield return Until("bed replication",()=>Pickup.secures==1 && Retained());
            yield return new WaitForSecondsRealtime(.5f);
            yield return rendered;
            var bed=PullFrame(false);
            Require(!bed.cable && bed.secured && Retained(),"Secure lost");
            Pickup.secured=true;
            yield return Barrier("pickupBed");
            yield return WalkPickup(true);
            Pickup.phase="cab";
            yield return FacePickup(truck.transform.TransformPoint(new Vector3(0,1.3f,0))-guest.ViewPosition);
            yield return new WaitForSecondsRealtime(.25f);
            yield return Barrier("pickupEnd");
            acquiring=false;
            tracking=false;
        }

        private bool OnPickupLine()
        {
            var a=cargo.RecoveryCenter;
            var b=truck.WinchPoint.position;
            var v=b-a;
            var delta=host.transform.position-a;
            return (delta-v*Mathf.Clamp01(Vector3.Dot(delta,v)/v.sqrMagnitude)).magnitude<2 ||
                Vector3.Distance(host.transform.position,guest.transform.position)<2;
        }

        private IEnumerator Stage()
        {
            if (Hosting)
            {
                foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                    if (animal.enabled) { paused.Add(animal); animal.enabled=false; }
                data.paused=paused.Count;
                var rot=Quaternion.Euler(0,270,0);
                truck.ResetAtBase(new Vector3(20,.4656f,40),rot);
                var prefab=manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var c)
                    && c.SpeciesKey=="Raptor");
                var obj=Instantiate(prefab,new Vector3(28,.2356f,40),rot);
                NetworkServer.Spawn(obj);
                cargo=obj.GetComponent<PrototypeCarcass>();
                var animalTarget=obj.GetComponent<PrototypeHuntTarget>();
                Physics.SyncTransforms();
                if (data.pickup)
                {
                    Require(animalTarget.enabled && !animalTarget.IsDead,"Invalid live pickup");
                    warming=animalTarget;
                    warming.enabled=false;
                    obj.GetComponentInChildren<SkinnedMeshRenderer>().updateWhenOffscreen=true;
                    yield return new WaitForSeconds(.6f);
                    yield return rendered;
                    warming.enabled=true;
                    warming=null;
                }
                animalTarget.TakeDamage(10000);
                yield return new WaitForSeconds(2);
                var rig=obj.GetComponent<PrototypeCreatureRagdoll>();
                Require(animalTarget.IsDead && rig && rig.IsActive && truck.IsGroundedForDriving,"Death or road setup");
                if (data.pickup)
                {
                    var center=cargo.Body.worldCenterOfMass;
                    guest.RescuePlace(new Vector3(center.x,.24f,Mathf.Max(42,center.z+2.4f)));
                    Pickup.placements++;
                    if (data.disconnect)
                    {
                        host.RescuePlace(new Vector3(21,.24f,37.2f));
                        Loss.placements++;
                    }
                }
                else
                {
                    var pickup=truck.WinchPoint.position-truck.transform.forward*2.4f;
                    rig.Relocate(cargo.Body.position+(pickup-cargo.Body.worldCenterOfMass),cargo.Body.rotation);
                    host.RescuePlace(pickup-truck.transform.forward*2);
                    Physics.SyncTransforms();
                    Require(winch.TryAttach(cargo,host.transform) && winch.Target==cargo &&
                        winch.TrySecure(),"Secure setup "+winch.Status);
                    host.RescuePlace(new Vector3(25,.35f,40));
                    Physics.SyncTransforms();
                    yield return new WaitForSeconds(.5f);
                    Require(truck.TryDriverExit(out var beside),"No supported entry");
                    guest.RescuePlace(beside);
                    host.DriverAim(truck.DriverViewPosition-host.ViewPosition);
                }
                Physics.SyncTransforms();
                yield return Until("entry ground",()=>guest.GripGrounded && host.GripGrounded);
                File.WriteAllText(PathFor("load.txt"),data.token+"|"+cargo.netId+"|"+cargo.CargoId);
                Mark(data.pickup?"looseSpawn":"loaded");
            }
            else
            {
                yield return Until("host loading",()=>Seen(data.pickup?"looseSpawn":"loaded"),35);
                var plan=File.ReadAllText(PathFor("load.txt")).Split('|');
                Require(plan.Length==3 && plan[0]==data.token,"Stale load");
                var id=uint.Parse(plan[1]);
                yield return Until("replication",()=>NetworkClient.spawned.TryGetValue(id,out var identity) &&
                    (cargo=identity.GetComponent<PrototypeCarcass>()) && cargo.CargoId==plan[2] &&
                    (data.pickup ? cargo.GetComponent<PrototypeHuntTarget>().IsDead && !cargo.IsAttached &&
                    !cargo.IsSecured && Reach<4 && OperatorRange>5 :
                    cargo.IsSecured && winch.SecuredCount==1 && Vector3.Distance(guest.transform.position,
                    truck.ExitPoint.position)<2) && Mathf.Abs(truck.transform.position.x-20)<.25f);
                yield return Until("focus",()=>Application.isFocused && guest.ReturnInputReady);
                keys=InputSystem.AddDevice<Keyboard>();
                pointer=InputSystem.AddDevice<Mouse>();
                keys.MakeCurrent();
                pointer.MakeCurrent();
                use=FieldKeys.For(FieldAction.Use);
                forward=FieldKeys.For(FieldAction.Forward);
                brake=FieldKeys.For(FieldAction.Brake);
                Require(new HashSet<Key>{use,forward,brake}.Count==3,"Ambiguous keys");
                data.bindings=use+"|"+forward+"|"+brake;
                if (data.disconnect)
                {
                    reelKey=FieldKeys.For(FieldAction.Reel);
                    Require(new HashSet<Key>{use,forward,brake,reelKey}.Count==4,"Disconnect bindings");
                    Pickup.reelKey=reelKey.ToString();
                }
                if (data.dock)
                {
                    left=FieldKeys.For(FieldAction.Left);
                    right=FieldKeys.For(FieldAction.Right);
                    release=FieldKeys.For(FieldAction.Release);
                    Require(new HashSet<Key>{use,forward,brake,left,right,release}.Count==6,"Dock bindings");
                    data.bindings+="|"+left+"|"+right+"|"+release;
                    if (data.pickup)
                    {
                        reelKey=FieldKeys.For(FieldAction.Reel);
                        secureKey=FieldKeys.For(FieldAction.Secure);
                        Require(new HashSet<Key>{use,forward,brake,left,right,release,reelKey,secureKey}.Count==8,
                            "Pickup bindings");
                        Pickup.reelKey=reelKey.ToString();
                        Pickup.secureKey=secureKey.ToString();
                    }
                }
                Queue();
            }
            yield return new WaitForSecondsRealtime(.5f);
            data.body=cargo.netId;
            data.receipt=cargo.CargoId;
            data.revision=winch.OperationRevision.ToString();
            data.generation=guest.RescueGeneration;
            parts=cargo.GetComponentsInChildren<Rigidbody>();
            data.parts=parts.Length;
            if (data.pickup) yield return PickupTrial();
            if (data.disconnect) yield break;
            Require(Guid.TryParseExact(data.receipt,"N",out _) && winch.OperationRevision>0 &&
                Retained() && !truck.IsDriven,"Initial ownership or capacity");
            if (!Hosting && data.delivery)
            {
                var aim=(data.pickup?truck.transform.TransformPoint(new Vector3(0,1.3f,0)):
                    truck.transform.position+Vector3.up*.55f)-guest.ViewPosition;
                double end=Now+8;
                while (Vector3.Angle(aim,view.transform.forward)>.3f)
                {
                    Require(Now<end,"Initial entry aim timeout");
                    Look(aim);
                    yield return null;
                    yield return rendered;
                }
            }
            else if (!Hosting) guest.DriverAim(truck.transform.position+Vector3.up*.55f-guest.ViewPosition);
            yield return new WaitForSecondsRealtime(.25f);
            yield return Barrier("ready");
        }

        private void Queue(params Key[] held) =>
            InputSystem.QueueStateEvent(keys,new KeyboardState(held));

        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if (Hosting) Observe(info);
            else Destroyed(info);
        }
        private void Outgoing(NetworkDiagnostics.MessageInfo info)
        {
            if (!Hosting) Observe(info);
            else Destroyed(info);
        }

        private void Observe(NetworkDiagnostics.MessageInfo info)
        {
            if (!tracking || failure!=null || !(info.message is CommandMessage m)) return;
            try
            {
                var method=Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(m.functionHash)?.Method;
                if (method==null || method.DeclaringType!=typeof(PrototypePlayer)) return;
                bool input=method.Name.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal);
                if (m.netId==data.host && recordingLoss)
                {
                    SurvivorCommand(m,method.Name,input,info.channel);
                    return;
                }
                if (m.netId==data.host && input) return;
                Require(m.netId==data.guest && m.componentIndex==guest.ComponentIndex &&
                    info.channel==Channels.Reliable && guest.RescueGeneration==data.generation &&
                    (Hosting ? guest.connectionToClient!=null && guest.connectionToClient.identity==guest.netIdentity &&
                    guest.connectionToClient.connectionId==data.owner && guest.connectionToClient.isAuthenticated &&
                    guest.connectionToClient.isReady : guest.isOwned && guest.isLocalPlayer),"Wrong driver owner");
                var r=new NetworkReader(m.payload);
                var p=new Packet {frame=Time.frameCount,time=NetworkTime.time,scaled=Time.time,
                    player=m.netId,component=m.componentIndex,generation=data.generation};
                if (acquiring || recordingLoss)
                {
                    PickupMessage(method.Name,r,p);
                    return;
                }
                if (input)
                {
                    var move=r.ReadVector2();
                    p.yaw=r.ReadFloat(); p.pitch=r.ReadFloat();
                    bool sprint=r.ReadBool(),low=r.ReadBool(),reel=r.ReadBool(),drag=r.ReadBool();
                    p.brake=r.ReadBool(); p.use=r.ReadBool();
                    Require(r.ReadVarUInt()==data.generation && r.Remaining==0 && !sprint && !low && !reel &&
                        !drag && float.IsFinite(p.yaw) && float.IsFinite(p.pitch) &&
                        (move.x==0 || (data.dock && Mathf.Abs(move.x)==1 && (actions==1 || actions==3) && !p.use)) &&
                        (move.y==0 || (move.y==1 && !p.brake && !p.use)),"Unexpected field input");
                    p.axis=move.x;
                    if (data.dock && !Hosting)
                    {
                        p.keyAxis=(keys[right].isPressed?1:0)-(keys[left].isPressed?1:0);
                        Require(p.keyAxis==p.axis,"Steering binding mismatch");
                    }
                    p.kind=move.y==1?"forward":p.brake?"brake":"neutral";
                    if (!Hosting) Require(keys[forward].isPressed==(move.y==1) && keys[brake].isPressed==p.brake &&
                        keys[use].isPressed==p.use,"Mapped key mismatch");
                    if (finishing)
                    {
                        Require(move.y==0 || actions==3 || actions==4,"Unexpected movement in delivery");
                        if (actions==4 && move.y==1) p.kind="walk";
                        previous=p;
                        data.after.Add(p);
                        return;
                    }
                    if (move.y==1)
                    {
                        Require(actions==1 && truck.IsDriven && guest.DriverId==data.truck && (data.dock || !braking),
                            "Throttle outside cab");
                        forwardPackets++;
                    }
                    if (p.brake && actions==1)
                    {
                        Require(forwardPackets>=2,"Brake before sustained drive");
                        braking=true;
                        brakePackets++;
                    }
                    previous=p;
                }
                else if (finishing)
                {
                    Require(method.Name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal) &&
                        r.ReadVarInt()==0 && r.Remaining==0,"Unexpected delivery command "+method.Name);
                    FinishUse(p);
                    return;
                }
                else if (data.dock && method.Name.StartsWith("InvokeUserCode_CmdWinchAction__",StringComparison.Ordinal))
                {
                    p.kind="unload";
                    p.winch=r.ReadVarUInt();
                    byte intent=r.ReadByte();
                    p.revision=r.ReadVarULong().ToString();
                    p.range=Vector3.Distance(guest.transform.position,truck.transform.position);
                    data.dispatchTick=tick;
                    data.beforeRoot=cargo.transform.position;
                    data.beforeRb=cargo.Body.position;
                    Require(releaseArmed && actions==2 && ++data.unloads==1 && p.winch==data.truck &&
                        p.revision==data.revision && intent==(byte)PrototypeWinch.Intent.Unload &&
                        r.Remaining==0 && OperatorReady() && Retained() &&
                        (Hosting ? landed>=10 && guest.DockReleaseReady(winch) : keys[release].wasPressedThisFrame),
                        "Stale or incorrect Unload");
                }
                else
                {
                    Require(method.Name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal) &&
                        r.ReadVarInt()==0 && r.Remaining==0 && previous!=null && previous.use &&
                        previous.frame==p.frame && actions<2 && (!Hosting || guest.DriverActionReady) &&
                        (Hosting || keys[use].wasPressedThisFrame),"Invalid or extra action "+method.Name);
                    p.kind=actions==0?"enter":"exit";
                    if (actions==0)
                    {
                        var dir=Quaternion.Euler(previous.pitch,previous.yaw,0)*Vector3.forward;
                        RaycastHit hit=default;
                        Require(!previous.brake && !truck.IsDriven && guest.DriverId==0 &&
                            (!Hosting || (guest.GripGrounded && Vector3.Angle(guest.DeliveryDirection,dir)<.1f)) &&
                            guest.InteractionRay(guest.ViewPosition,dir,out hit,4,~0,QueryTriggerInteraction.Ignore)
                            && hit.collider.GetComponentInParent<PrototypeTruck>()==truck,"Entry ray or state");
                        p.range=hit.distance;
                    }
                    else Require(previous.brake && truck.IsDriven && guest.DriverId==data.truck &&
                        brakePackets>=2 && (!Hosting || (stopped>=15 && truck.TryDriverExit(out data.exit))),
                        "Exit before supported stop");
                    actions++;
                    previous=null;
                }
                data.packets.Add(p);
            }
            catch (Exception e) { failure=e.ToString(); }
        }

        private T Control<T>(string field) => (T)typeof(PrototypeTruck)
            .GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(truck);

        private Row Measure(string phase,bool physics)
        {
            var center=cargo.RecoveryCenter;
            var bed=truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f));
            var r=new Row {
                frame=Time.frameCount, tick=physics?tick:0, phase=phase, time=NetworkTime.time, real=Now,
                pos=physics?truck.Body.position:truck.transform.position, yaw=truck.transform.eulerAngles.y,
                center=center, bed=bed, gap=Vector3.Distance(center,bed), feet=guest.transform.position,
                valid=Retained(), driven=truck.IsDriven
            };
            data.rows.Add(r);
            if (data.dock)
            {
                if (physics) Track(r,ref fixedLeg);
                else Track(r,ref renderLeg);
            }
            Require(data.rows.Count<(data.dock?40000:12000) && r.valid &&
                (data.dock?r.pathError<=3:r.pos.x>10 && Mathf.Abs(r.pos.z-40)<=.5f) &&
                float.IsFinite(r.gap),"Road bounds or load changed "+phase+" leg="+r.leg+" error="+r.pathError);
            if (physics)
            {
                r.ground=truck.IsGroundedForDriving;
                r.speed=truck.SpeedMetresPerSecond;
                r.inputAge=Time.time-guest.RescueLastInput;
                r.truckAge=truck.IsDriven?Time.time-Control<float>("_lastInputTime"):0;
                r.move=guest.ReturnMove.y;
                r.playerBrake=guest.ReturnBrake;
                r.gas=Control<float>("_throttle");
                r.brake=Control<bool>("_brake");
                r.steer=Control<float>("_steer");
                r.wheel=Control<float>("_wheel");
                r.receivedTurn=guest.ReturnMove.x;
                Require(r.ground,"Lost road support");
                if (r.driven && forwardPackets>0)
                    Require(guest.ReturnDriver==data.truck && guest.DriverId==data.truck &&
                        r.inputAge<.3f && r.truckAge<.5f && r.move==r.gas && r.playerBrake==r.brake &&
                        r.receivedTurn==r.steer && (data.dock || r.steer==0),"Stale or unapplied control");
            }
            else
            {
                bool cab=!Hosting && guest.DriverId==data.truck;
                r.viewGap=Vector3.Distance(view.transform.position,cab?truck.DriverViewPosition:
                    local.transform.position+Vector3.up*local.EyeHeight);
                Require(view && view.isActiveAndEnabled && Camera.main==view && ear && ear.isActiveAndEnabled &&
                    ear.transform==view.transform && local.DriverCameraId==(cab?data.truck:0u) &&
                    r.viewGap<.02f && FindObjectsByType<AudioListener>(FindObjectsSortMode.None)
                    .Count(x=>x.isActiveAndEnabled)==1,"Camera/ear mismatch "+phase);
            }
            return r;
        }

        private void FixedUpdate()
        {
            if (!Hosting || (!testing && !acquiring && !recordingLoss) || failure!=null) return;
            try
            {
                if (recordingLoss) { LossStep(); return; }
                if (acquiring) { PullFrame(true); return; }
                tick++;
                if (finishing)
                {
                    Record(data.phase,true);
                    return;
                }
                if (data.unloads>0)
                {
                    if (data.drops.Count<100) MeasureDrop();
                    else Require(Loose() && OperatorReady() && OnPad(cargo.transform.position),"Post-window state changed");
                    return;
                }
                var s=Measure(segment,true);
                if (actions==1 && braking)
                    stopped=s.driven && s.move==0 && s.playerBrake && s.brake && s.speed<.15f &&
                        (!data.dock || (s.leg==End && s.steer==0 && AtDock()))?stopped+1:0;
                if (actions==2)
                {
                    Require(!s.driven && guest.DriverId==0 && guest.ReturnDriver==0 && s.brake &&
                        s.gas==0 && Control<float>("_steer")==0 && Control<float>("_wheel")==0 &&
                        !truck.Reversing && !truck.HeadlightsOn,"Exit did not release controls");
                    var delta=s.feet-data.exit;
                    s.supported=guest.GripGrounded && guest.ExposedOnFoot &&
                        Physics.Raycast(s.feet+Vector3.up*.2f,Vector3.down,out var h,.45f,~0,
                            QueryTriggerInteraction.Ignore) && !h.rigidbody && h.normal.y>=.707107f &&
                        !(h.collider is CharacterController) && Mathf.Abs(delta.y)<.25f &&
                        new Vector2(delta.x,delta.z).magnitude<.25f;
                    landed=s.supported?landed+1:0;
                }
            }
            catch (Exception e) { failure=e.ToString(); }
        }

        private bool Seat(bool cab) => truck.IsDriven==cab && guest.DriverId==(cab?data.truck:0u) &&
            host.DriverId==0 && guest.DriverHasViewTruck==cab && guest.DriverHasAuthorityTruck==(Hosting && cab) &&
            guest.GetComponent<CharacterController>().enabled==(Hosting && !cab);

        private IEnumerator Stable(string label,bool cab)
        {
            segment=label;
            yield return Until(label+" seat",()=>Seat(cab));
            yield return new WaitForSecondsRealtime(.35f);
            for (int i=0;i<3;i++)
            {
                yield return rendered;
                var row=Measure(label,false);
                Require(Seat(cab) && row.gap<(Hosting ? .01f : .05f) &&
                    (!cab || Vector3.Distance(row.feet,truck.Seat.position)<.15f) &&
                    (!Hosting || truck.SpeedMetresPerSecond<.15f),"Unsettled "+label+" gap="+row.gap);
                yield return null;
            }
            yield return Barrier(label);
        }

        private IEnumerator UseEdge(bool leave)
        {
            if (Hosting) yield break;
            Require(!keys[use].isPressed && keys[brake].isPressed==leave,"Wrong Use precondition");
            int expected=actions+1;
            if (leave) Queue(brake,use); else Queue(use);
            yield return null;
            yield return rendered;
            Require(actions==expected && keys[use].wasPressedThisFrame,"No mapped Use command");
            if (leave) Queue(brake); else Queue();
            yield return null;
            yield return rendered;
            Require(keys[use].wasReleasedThisFrame,"Use release missing");
        }

        // Identical Return road polyline through the dock. The guest has no simulated wheel velocity.
        private static readonly Vector3[] Route = {
            new Vector3(20,0,40), new Vector3(10,0,40), new Vector3(6.1732f,0,39.2388f),
            new Vector3(2.9289f,0,37.0711f), new Vector3(.7612f,0,33.8268f), new Vector3(0,0,30),
            new Vector3(0,0,12), new Vector3(.609f,0,8.9385f), new Vector3(2.3431f,0,5.8431f),
            new Vector3(4.9385f,0,4.109f), new Vector3(8,0,3.5f), new Vector3(12,0,3.5f)
        };
        private const int End=11;
        private int fixedLeg=1,renderLeg=1,pedal,turn;
        private bool finalBrake,releaseArmed,guestLoose;
        private Key left,right,release;
        private readonly Queue<Row> history=new Queue<Row>();
        private static Vector3 Flat(Vector3 v)=>new Vector3(v.x,0,v.z);
        private static void Track(Row row,ref int leg)
        {
            Vector3 p=Flat(row.pos);
            while (leg<End && (Vector3.Dot(p-Route[leg],Route[leg]-Route[leg-1])>=0 ||
                Vector3.Distance(p,Route[leg])<.35f)) leg++;
            row.leg=leg;
            var line=Route[leg]-Route[leg-1];
            var aim=Route[leg-1]+line.normalized*Mathf.Clamp(
                Vector3.Dot(p-Route[leg-1],line.normalized),0,line.magnitude);
            row.pathError=Vector3.Distance(p,aim);
            float look=3.3f;
            for (int i=leg;i<=End && look>0;i++)
            {
                float distance=Vector3.Distance(aim,Route[i]);
                aim=Vector3.MoveTowards(aim,Route[i],look);
                look-=distance;
            }
            row.aim=Vector3.SignedAngle(Quaternion.Euler(0,row.yaw,0)*Vector3.forward,aim-p,Vector3.up);
        }

        private bool AtDock() => Flat(truck.transform.position-Route[End]).magnitude<=1 &&
            Mathf.Abs(Mathf.DeltaAngle(truck.transform.eulerAngles.y,90))<=15;

        private void Steer(Row row,bool departure=false)
        {
            // Estimate motion over recent playback, smoothing centimetre-quantized samples.
            while (history.Count>1 && row.time-history.Peek().time>.11) history.Dequeue();
            if (history.Count>0)
            {
                var last=history.Peek();
                float dt=(float)(row.time-last.time);
                if (dt>.001f)
                {
                    row.estimate=Flat(row.pos-last.pos).magnitude/dt;
                    row.yawRate=Mathf.DeltaAngle(last.yaw,row.yaw)/dt;
                }
            }
            history.Enqueue(row);
            float speed=row.estimate;
            // Include the ordinary 50 ms field input cadence and playback delay in the stop lead.
            float leftX=(departure?ClearGoal.x:Route[End].x)-row.pos.x;
            float horizon=.10f+Mathf.Clamp((float)NetworkTime.rtt,0,.15f);
            row.stopLead=Mathf.Max(.2f+speed*horizon+speed*speed/32.4f,1.5f*speed*speed/12.25f);
            if (row.leg==End && leftX<=row.stopLead) finalBrake=true;
            float target=(row.leg==1 && row.pos.x>13 || row.leg==6 && row.pos.z>15)?3f:2.2f;
            if (row.leg==End) target=Mathf.Clamp(leftX*.82f,.9f,2.2f);
            float angle=row.aim-.21f*row.yawRate;
            int nextTurn=finalBrake || Mathf.Abs(angle)<=1.5f?0:angle>0?1:-1;
            int nextPedal=finalBrake || speed>target+.65f?-1:speed<target-.28f?1:0;
            row.finalBrake=finalBrake;
            row.requestTurn=nextTurn;
            row.requestPedal=nextPedal;
            if (nextTurn==turn && nextPedal==pedal) return;
            turn=nextTurn;
            pedal=nextPedal;
            Key wheel=turn>0?right:left;
            Key drive=pedal>0?forward:brake;
            if (turn!=0 && pedal!=0) Queue(wheel,drive);
            else if (turn!=0) Queue(wheel);
            else if (pedal!=0) Queue(drive);
            else Queue();
        }

        [Serializable] private sealed class Drop
        {
            public int tick,frame,count,cash,credit;
            public double time,real;
            public string revision,receipt;
            public uint body;
            public Vector3 root,rb,truck,feet;
            public float yaw,speed;
            public bool loose,onPad;
        }
        private bool OnPad(Vector3 position)
        {
            Vector3 d=position-data.pad;
            return Mathf.Abs(d.x)<=5 && Mathf.Abs(d.z)<=5 && d.y>=-.5f && d.y<5;
        }
        private bool Loose() => SameCargo() && !cargo.IsSecured && !cargo.IsAttached &&
            !cargo.IsClaimedBy(data.truck) && cargo.Body.isKinematic!=Hosting &&
            winch.SecuredCount==0 && winch.CanFit(true) && winch.CanFit(false) &&
            winch.OperationRevision==ulong.Parse(data.revision)+1;
        private bool OperatorReady()=>Seat(false) && AtDock() && !OnPad(guest.transform.position) &&
            Vector3.Distance(guest.transform.position,truck.transform.position)<5 &&
            (!Hosting || (guest.GripGrounded && truck.SpeedMetresPerSecond<.15f && truck.IsGroundedForDriving));

        private void MeasureDrop()
        {
            var d=new Drop {
                frame=Time.frameCount, tick=Hosting?tick:0, time=NetworkTime.time, real=Now,
                count=winch.SecuredCount, cash=Run.Cash, credit=Run.QuotaCredit,
                body=cargo.netId, receipt=cargo.CargoId, revision=winch.OperationRevision.ToString(),
                root=cargo.transform.position,rb=cargo.Body.position,truck=truck.transform.position,
                yaw=truck.transform.eulerAngles.y,speed=Hosting?truck.SpeedMetresPerSecond:0,
                feet=guest.transform.position,loose=Loose(),onPad=OnPad(cargo.transform.position)
            };
            data.drops.Add(d);
            Require(data.drops.Count<=5000 && OperatorReady() && SameCargo(),"Unload identity or operator");
            if (Hosting) Require(d.loose && d.onPad,"Lost loose pad root at tick "+tick+" root "+d.root);
            else
            {
                Require(!guestLoose || d.loose,"Lost replicated release");
                guestLoose|=d.loose;
            }
        }

        private IEnumerator Unload()
        {
            var bay=PrototypeDeliveryBay.Current;
            Require(bay && Retained(),"Dock or crew moved");
            data.pad=bay.transform.position;
            data.pad.y=.16f;
            Require(Vector3.Distance(data.pad,new Vector3(11,.16f,0))<.001f && OperatorReady(),"Pad changed");
            yield return Until("fresh release",()=>winch.ObservedIntent(false)==PrototypeWinch.Intent.Unload &&
                (Hosting?guest.DockReleaseReady(winch):!keys[release].isPressed && !keys[brake].isPressed));
            releaseArmed=true;
            yield return Barrier("releaseReady");
            if (Hosting)
            {
                yield return Until("100 loose ticks",()=>data.drops.Count==100);
                Mark("observed");
            }
            else
            {
                Queue(release);
                yield return null;
                yield return rendered;
                Require(keys[release].wasPressedThisFrame && data.unloads==1,"No mapped Release");
                MeasureDrop();
                Queue();
                double end=Now+12;
                int good=0;
                while (true)
                {
                    yield return null;
                    yield return rendered;
                    MeasureDrop();
                    Require(!keys[release].isPressed && Now<end,"Release or replication timeout");
                    good=Seen("observed") && Loose() && OnPad(cargo.transform.position)?good+1:0;
                    if (good>=3) break;
                }
            }
            Require(data.unloads==1 && Loose() && OnPad(cargo.transform.position) && OperatorReady(),
                "Release did not converge");
            yield return Barrier("loose");
        }

        // The dock-only trace ends at the acknowledged loose load. This continuation owns
        // separate packet and pose streams so the original observations stay verifiable.
        private const string Accepted="Launched 1 specimen";
        private const string Empty="Place a loose carcass or fallen crewmate on the pad";
        private static readonly Vector3 ClearGoal=new Vector3(21,0,3.5f);
        private static readonly Vector3[] WalkTo={new Vector3(4,0,7),new Vector3(4,0,-6),new Vector3(5.3f,0,-6)};
        private bool finishing;
        private Collider button;
        private int stopTicks,landTicks;
        private double launch;
        [Serializable] private sealed class FinishRow
        {
            public int frame,tick,actions,cash,credit;
            public string phase,notice,hostNotice;
            public double time,real,stamp,expiry;
            public float speed,yaw,inputAge,gas,turn,wheel;
            public Vector3 truck,feet,root;
            public bool clear,offPad,driven,ground,brake,support,loose,absent;
            public string[] receipts;
        }

        private bool ClearPad() => !Physics.OverlapBox(data.pad+Vector3.up*2.5f,new Vector3(5,2.6f,5),
            Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Any(c=>c.GetComponentInParent<PrototypeTruck>());
        private bool SafeFeet() => !OnPad(host.transform.position) && !OnPad(guest.transform.position);
        private bool Missing() => !NetworkClient.spawned.ContainsKey(data.body) &&
            (!Hosting || !NetworkServer.spawned.ContainsKey(data.body));
        private bool Credited() => Missing() && data.destroys==1 && Run.LaunchTime>0 &&
            Run.Cash==data.cash+data.value && Run.QuotaCredit==data.credit+data.value &&
            Run.SelectedOffer<0 && !Run.OfferPaid && (launch==0 || Run.LaunchTime==launch);
        private bool ClearStop() => Flat(truck.transform.position-ClearGoal).magnitude<=1 &&
            Mathf.Abs(Mathf.DeltaAngle(truck.transform.eulerAngles.y,90))<=15 && ClearPad();

        private void Destroyed(NetworkDiagnostics.MessageInfo info)
        {
            if (!finishing || failure!=null || !(info.message is ObjectDestroyMessage msg) ||
                msg.netId!=data.body) return;
            data.destroys++;
            data.recipients=info.count;
            if (actions!=5 || data.destroys!=1 || info.channel!=Channels.Reliable ||
                info.count!=(Hosting?2:1)) failure="Unexpected delivery destruction";
        }

        private string[] Receipts(bool paid)
        {
            if (!Hosting) return Array.Empty<string>();
            var field=typeof(PrototypeRun).GetField("_ledger",BindingFlags.Instance|BindingFlags.NonPublic);
            var ledger=((QuotaLedger)field.GetValue(Run)).Capture();
            var ids=ledger.DeliveryReceipts;
            Require(ledger.Cash==Run.Cash && ledger.QuotaCredit==Run.QuotaCredit &&
                ledger.PurchaseReceipts.Length==0 && (paid?ids.Length==1 && ids[0]==data.receipt:ids.Length==0),
                "Unexpected delivery receipt");
            return ids;
        }

        private FinishRow Record(string label,bool physics=false,bool checkpoint=false)
        {
            var row=new FinishRow {
                frame=Time.frameCount,tick=physics?tick:0,time=NetworkTime.time,real=Now,phase=label,
                actions=actions,truck=physics?truck.Body.position:truck.transform.position,
                yaw=truck.transform.eulerAngles.y,feet=guest.transform.position,
                root=cargo?cargo.transform.position:Vector3.zero,
                notice=guest.DeliveryNotice,hostNotice=host.DeliveryNotice,expiry=Hosting?guest.DeliveryExpiry:0,
                stamp=Run.LaunchTime,cash=Run.Cash,credit=Run.QuotaCredit,driven=truck.IsDriven,
                offPad=SafeFeet(),clear=ClearPad(),absent=Missing(),loose=cargo && Loose() && OnPad(cargo.transform.position)
            };
            data.finish.Add(row);
            Require(data.finish.Count<18000 && host.DeliveryNotice=="" && Run.SelectedOffer<0 && !Run.OfferPaid &&
                winch.OperationRevision==ulong.Parse(data.revision)+1 && !winch.Target && !winch.HasHookTargetId &&
                winch.SecuredCount==0 && !truck.isOwned && host.DriverId==0,"Delivery state changed");
            if (actions<5) Require(row.loose && Run.LaunchTime==0,"Lost loose cargo before launch");
            else if (Hosting || launch!=0) Require(Credited(),"Lost delivery");
            if ((actions==2 || actions>=4) && (Hosting || !row.driven))
                Require(row.offPad && (actions==2 || row.clear),"Crew or vehicle on pad");
            if (checkpoint)
            {
                row.receipts=Receipts(actions>=5);
                Require(view && ear && ear.isActiveAndEnabled && view.isActiveAndEnabled &&
                    ear.transform==view.transform && Camera.main==view &&
                    FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(x=>x.isActiveAndEnabled)==1 &&
                    local.DriverCameraId==(!Hosting && row.driven?data.truck:0u),"Lost eye or ear");
            }
            if (!physics) return row;
            row.speed=truck.SpeedMetresPerSecond;
            row.ground=truck.IsGroundedForDriving;
            row.inputAge=Time.time-guest.RescueLastInput;
            row.gas=Control<float>("_throttle");
            row.turn=Control<float>("_steer");
            row.wheel=Control<float>("_wheel");
            row.brake=Control<bool>("_brake");
            Require(row.ground && row.speed<=5 && Mathf.Abs(row.truck.z-3.5f)<=3,"Clear drive lane or speed");
            if (actions==3)
            {
                Require(row.driven && guest.ReturnDriver==data.truck && row.inputAge<.3f &&
                    Time.time-Control<float>("_lastInputTime")<.5f && row.gas==guest.ReturnMove.y &&
                    row.turn==guest.ReturnMove.x && row.brake==guest.ReturnBrake,"Stale clear controls");
                stopTicks=row.brake && row.gas==0 && row.turn==0 && row.speed<.15f &&
                    row.clear && ClearStop()?stopTicks+1:0;
            }
            if (actions>=4)
            {
                Require(!row.driven && guest.DriverId==0 && row.gas==0 && row.brake &&
                    row.speed<.15f && ClearStop(),"Truck did not stay clear");
                var delta=row.feet-data.clearExit;
                row.support=guest.ExposedOnFoot && guest.GripGrounded &&
                    Physics.Raycast(row.feet+Vector3.up*.2f,Vector3.down,out var h,.45f,~0,
                        QueryTriggerInteraction.Ignore) && !h.rigidbody && h.normal.y>=.707107f &&
                    !(h.collider is CharacterController);
                landTicks=row.support && Flat(delta).magnitude<.25f && Mathf.Abs(delta.y)<.25f?landTicks+1:0;
            }
            return row;
        }

        private void FinishUse(Packet p)
        {
            Require(previous!=null && previous.use && previous.frame==p.frame && previous.axis==0 &&
                previous.brake==(actions==3) && actions>=2 && actions<=5 &&
                (!Hosting || guest.DriverActionReady) && (Hosting || keys[use].wasPressedThisFrame),
                "Missing fresh delivery Use");
            p.kind=actions==2?"reenter":actions==3?"leave":actions==4?"launch":"retry";
            data.after.Add(p);
            if (actions==3)
            {
                Require(Seat(true) && ClearStop() && (!Hosting ||
                    (stopTicks>=15 && truck.TryDriverExit(out data.clearExit))),"Premature second exit");
            }
            else
            {
                p.eye=guest.ViewPosition;
                p.direction=Hosting?guest.DeliveryDirection:Quaternion.Euler(previous.pitch,previous.yaw,0)*Vector3.forward;
                bool found=guest.InteractionRay(p.eye,p.direction,out var hit,4,~0,QueryTriggerInteraction.Ignore);
                p.hit=found?hit.collider.name:"none";
                p.range=hit.distance;
                p.point=hit.point;
                Require(found && Seat(false) && SafeFeet() && (!Hosting || (guest.GripGrounded &&
                    guest.ReturnMove.sqrMagnitude==0 && Vector3.Angle(p.direction,
                    Quaternion.Euler(previous.pitch,previous.yaw,0)*Vector3.forward)<.1f)) &&
                    (actions==2?hit.collider.GetComponentInParent<PrototypeTruck>()==truck:hit.collider==button),
                    "First hit "+p.hit+" eye "+p.eye+" dir "+p.direction+" "+p.kind);
                if (actions>=4)
                    Require(ClearStop() && guest.DeliveryNotice=="" && (actions==4?
                        Loose() && OnPad(cargo.transform.position):Credited() && NetworkTime.time-launch>=4.05),
                        "Unsafe or premature switch");
            }
            Record("before-"+p.kind,false,true);
            actions++;
            previous=null;
        }

        private IEnumerator FinishWait(string label,Func<bool> ready,double seconds=12)
        {
            data.phase=label;
            double end=Now+seconds;
            while (!ready())
            {
                Record(label);
                Require(Now<end,"Timeout "+label);
                yield return null;
            }
        }

        private void Look(Vector3 direction)
        {
            var angles=Quaternion.LookRotation(direction).eulerAngles;
            var look=guest.ReturnLook;
            Vector2 delta=new Vector2(Mathf.DeltaAngle(look.x,angles.y),-Mathf.DeltaAngle(look.y,angles.x));
            Require(pointer==Mouse.current && guest.ReturnSensitivity>0,"Missing guest look input");
            InputSystem.QueueStateEvent(pointer,new MouseState {
                delta=Vector2.ClampMagnitude(delta,15)/guest.ReturnSensitivity });
        }

        private bool Aimed(bool chassis)
        {
            var dir=Hosting?guest.DeliveryDirection:view.transform.forward;
            var eye=Hosting?guest.ViewPosition:view.transform.position;
            var target=chassis?truck.transform.TransformPoint(new Vector3(0,1.3f,0)):button.bounds.center;
            return Seat(false) && SafeFeet() && guest.DeliveryNotice=="" && previous!=null &&
                !previous.use && !previous.brake && previous.axis==0 && previous.kind=="neutral" &&
                (!Hosting || (guest.DriverActionReady && guest.GripGrounded && guest.ReturnMove==Vector2.zero)) &&
                Vector3.Angle(target-eye,dir)<.3f &&
                Vector3.Angle(Quaternion.Euler(previous.pitch,previous.yaw,0)*Vector3.forward,dir)<.3f &&
                guest.InteractionRay(eye,dir,out var hit,4,~0,QueryTriggerInteraction.Ignore) &&
                (chassis?hit.collider.GetComponentInParent<PrototypeTruck>()==truck:hit.collider==button);
        }

        private IEnumerator FaceUse(string label,bool chassis)
        {
            data.phase=label;
            previous=null;
            double end=Now+10;
            while (!Aimed(chassis))
            {
                Record(label);
                Require(Now<end,"Aim timeout "+label+" feet "+guest.transform.position+" dir "+
                    (Hosting?guest.DeliveryDirection:view.transform.forward));
                if (!Hosting) Look((chassis?truck.transform.TransformPoint(new Vector3(0,1.3f,0)):
                    button.bounds.center)-guest.ViewPosition);
                yield return null;
                yield return rendered;
            }
            yield return Barrier(label);
            yield return UseEdge(false);
        }

        private IEnumerator DriveClear()
        {
            yield return FaceUse("faceCab",true);
            yield return FinishWait("cab replication",()=>actions==3 && Seat(true) &&
                (Hosting || guest.DriverCameraId==data.truck));
            Record("recab",false,true);
            yield return Barrier("recab");
            data.phase="depart";
            history.Clear();
            turn=pedal=0;
            finalBrake=false;
            double end=Now+18;
            while (true)
            {
                yield return rendered;
                var r=Record("depart");
                Require(Seat(true) && Now<end,"Clear drive timeout");
                if (Hosting)
                {
                    if (stopTicks>=15)
                    {
                        Require(truck.TryDriverExit(out _),"No clear exit");
                        Mark("park2");
                        break;
                    }
                }
                else
                {
                    Vector3 p=Flat(r.truck);
                    var target=new Vector3(Mathf.Min(21,p.x+3.3f),0,3.5f);
                    var sample=new Row {time=r.time,pos=p,yaw=r.yaw,leg=End,
                        aim=Vector3.SignedAngle(Flat(truck.transform.forward),target-p,Vector3.up)};
                    Steer(sample,true);
                    if (finalBrake && Seen("park2") && ClearStop()) break;
                }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.35f);
            Require(Seat(true) && ClearStop(),"Missed clear stop");
            Record("parked",false,true);
            yield return Barrier("parked");
            yield return UseEdge(true);
            yield return FinishWait("landing2",()=>actions==4 && Seat(false) &&
                (Hosting?landTicks>=10:guest.DriverCameraId==0));
            if (!Hosting) Queue();
            yield return new WaitForSecondsRealtime(.25f);
            Record("landed",false,true);
            yield return Barrier("landed");
        }

        private IEnumerator WalkRound()
        {
            for (int i=0;i<WalkTo.Length;i++)
            {
                string label="walk"+i;
                data.phase=label;
                var goal=WalkTo[i];
                double end=Now+18;
                if (!Hosting)
                {
                    for (int pass=0;pass<3;pass++)
                    {
                        var dir=goal-Flat(guest.transform.position);
                        if (dir.magnitude<=.45f) break;
                        while (Vector3.Angle(view.transform.forward,dir)>.3f)
                        {
                            Require(Now<end,"Walk aim "+i);
                            Look(dir);
                            yield return null;
                            yield return rendered;
                        }
                        Queue(forward);
                        // Stop ahead of the waypoint for the queued input and the replicated pose delay.
                        while (Vector3.Dot(goal-Flat(guest.transform.position),dir.normalized)>.40f)
                        {
                            Require(Now<end,"Walk stalled "+i+" "+guest.transform.position);
                            Record(label);
                            yield return null;
                        }
                        Queue();
                        yield return new WaitForSecondsRealtime(.35f);
                    }
                }
                yield return FinishWait(label,()=>Flat(guest.transform.position-goal).magnitude<=.45f &&
                    (!Hosting || (guest.GripGrounded && guest.ReturnMove==Vector2.zero)),20);
                Record(label+"End",false,true);
                yield return Barrier(label+"End");
            }
        }

        private IEnumerator Deliver()
        {
            button=GameObject.Find("OrbitalButton").GetComponent<Collider>();
            data.value=cargo.Value;
            Require(data.value>0 && button && button.GetComponentInParent<PrototypeDeliveryBay>()==
                PrototypeDeliveryBay.Current && Run.SelectedOffer<0 && !Run.OfferPaid &&
                OperatorReady() && Loose() && OnPad(cargo.transform.position),"Delivery setup");
            finishing=true;
            yield return Barrier("continue");
            yield return DriveClear();
            yield return WalkRound();
            yield return FaceUse("faceButton",false);
            yield return FinishWait("launch replication",()=>actions==5 && Credited() && !cargo &&
                guest.DeliveryNotice==Accepted);
            launch=Run.LaunchTime;
            Record("success",false,true);
            yield return Barrier("success");
            yield return FinishWait("expiry",()=>guest.DeliveryNotice=="" && NetworkTime.time-launch>=4.05);
            Record("expired",false,true);
            yield return Barrier("expired");
            yield return FaceUse("faceRetry",false);
            yield return FinishWait("empty replication",()=>actions==6 && guest.DeliveryNotice==Empty);
            Record("empty",false,true);
            yield return Barrier("empty");
            yield return FinishWait("empty expiry",()=>guest.DeliveryNotice=="");
            Record("settled",false,true);
            yield return Barrier("settled");
        }

        private IEnumerator Drive()
        {
            testing=tracking=true;
            yield return Stable("start",false);
            yield return UseEdge(false);
            yield return Stable("cab",true);
            segment="motion";
            if (!Hosting) { Queue(forward); pedal=1; }
            double end=Now+(data.dock?75:15);
            bool requested=false;
            while (true)
            {
                yield return rendered;
                var sample=Measure(segment,false);
                Require(Seat(true) && Now<end,"Driving timeout or lost seat, leg "+sample.leg);
                if (data.dock && !Hosting)
                {
                    Steer(sample);
                    requested=finalBrake;
                }
                else if (!Hosting && !requested && sample.pos.x<=15)
                {
                    Require(keys[forward].isPressed && forwardPackets>=2,"No real forward motion");
                    requested=true;
                    Queue(brake);
                }
                if (Hosting ? stopped>=15 : requested && Seen("park")) break;
                yield return null;
            }
            if (Hosting)
            {
                Require(truck.TryDriverExit(out _) && guest.DriverActionReady && brakePackets>=2,"Unsafe exit");
                Mark("park");
            }
            yield return Stable("stop",true);
            yield return UseEdge(true);
            segment="landing";
            yield return Until("supported exit",()=>Seat(false) && (!Hosting || landed>=10));
            if (!Hosting) Queue();
            yield return Stable("foot",false);
            Require(actions==2 && forwardPackets>=2 && brakePackets>=2 &&
                (!Hosting || landed>=10),"Incomplete drive");
            if (data.dock) yield return Unload();
            if (data.delivery) yield return Deliver();
            yield return Barrier("clear");
            tracking=testing=watching=finishing=false;
            yield return Barrier("clearConsumed");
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
            yield return Until("aboard",()=>local.PodRoster.Count==2 && local.PodRoster.All(p=>p && p.InShip),60);
            var remote=local.PodRoster.Single(p=>p!=local);
            host=Hosting?local:remote;
            guest=Hosting?remote:local;
            data.host=host.netId;
            data.guest=guest.netId;
            view=local.GetComponentInChildren<Camera>();
            ear=local.GetComponentInChildren<AudioListener>();
            truck=FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            winch=truck.GetComponent<PrototypeWinch>();
            data.truck=truck.netId;
            Require(!Run.IsNightActive && !remote.isOwned && !truck.IsDriven && winch &&
                winch.SecuredCount==0 && !winch.HasHookTargetId,"Fresh ship required");
            if (Hosting)
            {
                data.owner=guest.connectionToClient.connectionId;
                Require(data.owner!=0 && NetworkServer.connections[data.owner]==guest.connectionToClient,
                    "Remote connection missing");
            }
            yield return Barrier("aboard");
            if (Hosting) manager.BeginOrEndNight(host);
            yield return Until("field",()=>Run.IsNightActive && !guest.InShip && !host.InShip &&
                guest.IsAlive && host.IsAlive);
            data.day=Run.Day;
            data.cash=Run.Cash;
            data.credit=Run.QuotaCredit;
            watching=true;
            yield return Barrier("deployed");
            yield return Stage();
            if (data.disconnect)
            {
                Require(failure==null && (Hosting?Loss.unloaded:Loss.offline),"Incomplete disconnect trial");
                data.cleaned=true;
                data.phase="clean";
                Mark(data.role+".clean");
                yield break;
            }
            yield return Drive();
            if (Hosting)
            {
                yield return Until("departures",()=>!guest && host.PodRoster.Count==1 &&
                    NetworkServer.connections.Count==1);
                Require(NetworkClient.activeHost && Run.IsNightActive && (data.delivery?Credited() && ClearStop():data.dock?Loose() && OnPad(cargo.transform.position):Retained()) && !truck.IsDriven &&
                    Control<bool>("_brake") && Control<float>("_throttle")==0,"Lost load after departure");
                if (data.delivery) Receipts(true);
                data.retained=!data.dock;
            }
            else
            {
                Cleanup();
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
