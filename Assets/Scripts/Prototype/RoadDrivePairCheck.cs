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
            public uint winch;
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
            public bool dock;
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
                bool dock=args.Contains("-cs-road-dock");
                if (dock) flags=flags.Concat(new[]{"-cs-road-dock"}).ToArray();
                Require(!Application.isBatchMode && flags.All(f=>args.Count(x=>x==f)==1) &&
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
                test.data.dock=dock;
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
            tracking=testing=watching=false;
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
                    if (watching) Require(Run.IsNightActive && Run.Day==data.day && !Run.BoardingWarning &&
                        host && guest && host.IsAlive && guest.IsAlive && local.PodRoster.Count==2 &&
                        !guest.DriverNotice && !host.DriverNotice && !guest.Jumping &&
                        (!testing || (data.unloads==0 ? Retained() : SameCargo())) && (keys==null || (Application.isFocused &&
                        keys==Keyboard.current && guest.ReturnInputReady)) && manager.SaveCheckPinned(scope) &&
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
                animalTarget.TakeDamage(10000);
                yield return new WaitForSeconds(2);
                var rig=obj.GetComponent<PrototypeCreatureRagdoll>();
                Require(animalTarget.IsDead && rig && rig.IsActive && truck.IsGroundedForDriving,"Death or road setup");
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
                Physics.SyncTransforms();
                yield return Until("entry ground",()=>guest.GripGrounded && host.GripGrounded);
                File.WriteAllText(PathFor("load.txt"),data.token+"|"+cargo.netId+"|"+cargo.CargoId);
                Mark("loaded");
            }
            else
            {
                yield return Until("host loading",()=>Seen("loaded"),35);
                var plan=File.ReadAllText(PathFor("load.txt")).Split('|');
                Require(plan.Length==3 && plan[0]==data.token,"Stale load");
                var id=uint.Parse(plan[1]);
                yield return Until("replication",()=>NetworkClient.spawned.TryGetValue(id,out var identity) &&
                    (cargo=identity.GetComponent<PrototypeCarcass>()) && cargo.CargoId==plan[2] &&
                    cargo.IsSecured && winch.SecuredCount==1 && Vector3.Distance(guest.transform.position,
                    truck.ExitPoint.position)<2 && Mathf.Abs(truck.transform.position.x-20)<.25f);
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
                if (data.dock)
                {
                    left=FieldKeys.For(FieldAction.Left);
                    right=FieldKeys.For(FieldAction.Right);
                    release=FieldKeys.For(FieldAction.Release);
                    Require(new HashSet<Key>{use,forward,brake,left,right,release}.Count==6,"Dock bindings");
                    data.bindings+="|"+left+"|"+right+"|"+release;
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
            Require(Guid.TryParseExact(data.receipt,"N",out _) && winch.OperationRevision>0 &&
                Retained() && !truck.IsDriven,"Initial ownership or capacity");
            if (!Hosting) guest.DriverAim(truck.transform.position+Vector3.up*.55f-guest.ViewPosition);
            yield return new WaitForSecondsRealtime(.25f);
            yield return Barrier("ready");
        }

        private void Queue(params Key[] held) =>
            InputSystem.QueueStateEvent(keys,new KeyboardState(held));

        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if (Hosting) Observe(info);
        }
        private void Outgoing(NetworkDiagnostics.MessageInfo info)
        {
            if (!Hosting) Observe(info);
        }

        private void Observe(NetworkDiagnostics.MessageInfo info)
        {
            if (!tracking || failure!=null || !(info.message is CommandMessage m)) return;
            try
            {
                var method=Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(m.functionHash)?.Method;
                if (method==null || method.DeclaringType!=typeof(PrototypePlayer)) return;
                bool input=method.Name.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal);
                if (m.netId==data.host && input) return;
                Require(m.netId==data.guest && m.componentIndex==guest.ComponentIndex &&
                    info.channel==Channels.Reliable && guest.RescueGeneration==data.generation &&
                    (Hosting ? guest.connectionToClient!=null && guest.connectionToClient.identity==guest.netIdentity &&
                    guest.connectionToClient.connectionId==data.owner && guest.connectionToClient.isAuthenticated &&
                    guest.connectionToClient.isReady : guest.isOwned && guest.isLocalPlayer),"Wrong driver owner");
                var r=new NetworkReader(m.payload);
                var p=new Packet {frame=Time.frameCount,time=NetworkTime.time,scaled=Time.time,
                    player=m.netId,component=m.componentIndex,generation=data.generation};
                if (input)
                {
                    var move=r.ReadVector2();
                    p.yaw=r.ReadFloat(); p.pitch=r.ReadFloat();
                    bool sprint=r.ReadBool(),low=r.ReadBool(),reel=r.ReadBool(),drag=r.ReadBool();
                    p.brake=r.ReadBool(); p.use=r.ReadBool();
                    Require(r.ReadVarUInt()==data.generation && r.Remaining==0 && !sprint && !low && !reel &&
                        !drag && float.IsFinite(p.yaw) && float.IsFinite(p.pitch) &&
                        (move.x==0 || (data.dock && Mathf.Abs(move.x)==1 && actions==1 && !p.use)) &&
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
            if (!Hosting || !testing || failure!=null) return;
            try
            {
                tick++;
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
            if (leave) Queue(brake,use); else Queue(use);
            yield return null;
            yield return rendered;
            Require(actions==(leave?2:1) && keys[use].wasPressedThisFrame,"No mapped Use command");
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

        private void Steer(Row row)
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
            float leftX=Route[End].x-row.pos.x;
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
            yield return Barrier("clear");
            tracking=testing=watching=false;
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
            yield return Drive();
            if (Hosting)
            {
                yield return Until("departures",()=>!guest && host.PodRoster.Count==1 &&
                    NetworkServer.connections.Count==1);
                Require(NetworkClient.activeHost && Run.IsNightActive && (data.dock?Loose() && OnPad(cargo.transform.position):Retained()) && !truck.IsDriven &&
                    Control<bool>("_brake") && Control<float>("_throttle")==0,"Lost load after departure");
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
