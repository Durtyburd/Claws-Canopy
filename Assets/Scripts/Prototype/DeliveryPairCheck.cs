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
    // Terminal two-player preview. No shop selection or checkpoint writes.
    public sealed class DeliveryPairCheck : MonoBehaviour
    {
        private const string Accepted="Launched 1 specimen";
        private const string Empty="Place a loose carcass or fallen crewmate on the pad";
        private static readonly Vector3 ConsoleSpot=new Vector3(5.30f,.35f,-6);
        [Serializable] private sealed class Row
        {
            public string phase, notice, hostNotice;
            public double timeline, realtime, stamp, expires;
            public int frame, cash, credit, listeners, attempts, selected;
            public bool paid, alive, offPad, absent, canopy, night, drag;
            public Vector3 feet;
            public float aim;
            public string[] receipts;
        }

        [Serializable] private sealed class Evidence
        {
            public string noticeFormat="delivery-singular-1";
            public string token, role, arm, phase, error="", scope, endpoint, receipt, species, offer, binding;
            public string renderError="";
            public int pid, day, cycle, value, percent, payout, cash, credit, picks, presses, commands;
            public uint host, guest, body;
            public Vector3 pad, loose;
            public bool suspended, livingAtSelection, restored, setup, accounting, duplicateTested, duplicateAccepted, cleaned, slotless, complete;
            public List<Row> rows=new List<Row>();
            public List<string> captures=new List<string>();
            public List<double> dispatch=new List<double>();
            public List<float> ranges=new List<float>();
            public Vector3 settledEye, buttonCenter, appliedDirection, receivedDirection;
            public int aimPackets;
            public bool heldDrag, keyboardRemoved;
            public string dragBinding="";
            public int dragDownFrame, useDownFrame, useUpFrame, dragUpFrame;
            public int dragPacket, combinedPacket, actionPacket, neutralPacket, retryPacket;
            public List<string> rays=new List<string>();
        }

        private readonly Evidence data=new Evidence();
        private readonly WaitForEndOfFrame rendered=new WaitForEndOfFrame();
        private PrototypeSessionManager manager;
        private CampaignLoopback transport;
        private PrototypePlayer host, guest;
        private PrototypeCarcass cargo;
        private PrototypeHuntTarget paused;
        private Collider button;
        private Camera view;
        private AudioListener ear;
        private Keyboard keyboard;
        private string folder, scope, failure;
        private bool watching, tracking, useHeld;
        private double deadline, stamp, expiry, successAt;
        private int armed;
        private int packet;
        private bool monitoringDrag, receivedDrag;
        private Vector3 aimDirection;
        private PrototypeRun Run => manager.Run;
        private bool Hosting => data.role=="host";
        private bool Contract => data.arm=="contract";
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private string PathFor(string file) => Path.Combine(folder,file);
        private static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-delivery-pair")) return;
            try
            {
                string[] flags={"-csdev","-cs-delivery-pair","-cs-delivery-role","-cs-delivery-run","-cs-delivery-arm"};
                bool heldDrag=args.Contains("-cs-delivery-held-drag");
                if (heldDrag) flags=flags.Concat(new[]{"-cs-delivery-held-drag"}).ToArray();
                Require(!Application.isBatchMode && flags.All(f=>args.Count(x=>x==f)==1) &&
                    args.All(x=>!x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase) || flags.Contains(x)),
                    "Dedicated delivery launcher required");
                string Arg(int i)=>args[Array.IndexOf(args,flags[i])+1];
                var role=Arg(2);
                var token=Arg(3);
                var arm=Arg(4);
                Require(!heldDrag || arm=="base","Held Drag requires base arm");
                Require((role=="host" || role=="guest") && (arm=="contract" || arm=="base") &&
                    Guid.ParseExact(token,"N").ToString("N")==token && token[12]=='4' && "89ab".Contains(token[16]),
                    "Bad delivery arguments");
                var dir=Path.Combine(Path.GetTempPath(),"delivery-pair-"+token);
                Require((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0 &&
                    File.ReadAllText(Path.Combine(dir,"run.txt"))==token &&
                    !File.Exists(Path.Combine(dir,role+".json")),"Wrong evidence directory");
                Application.runInBackground=true;
                var test=new GameObject("Delivery pair").AddComponent<DeliveryPairCheck>();
                test.folder=dir;
                test.data.token=token;
                test.data.role=role;
                test.data.arm=arm;
                test.data.heldDrag=heldDrag;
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
            yield return Until(name,()=>Seen((Hosting?"guest.":"host.")+name),45);
        }

        private void Cleanup()
        {
            if (paused) paused.enabled=true;
            paused=null;
            NetworkDiagnostics.InMessageEvent-=Incoming;
            if (keyboard!=null && keyboard.added)
            {
                InputSystem.RemoveDevice(keyboard);
                data.keyboardRemoved=!keyboard.added;
            }
            keyboard=null;
        }
        private void OnDestroy()=>Cleanup();
        private void Update()
        {
            if (Now>deadline) { Debug.LogError("Delivery watchdog "+data.phase); Application.Quit(2); }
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
                    if (monitoringDrag)
                    {
                        var drag=keyboard[FieldKeys.For(FieldAction.Drag)];
                        Require(Application.isFocused && keyboard==Keyboard.current && drag.isPressed &&
                            !drag.wasReleasedThisFrame && (!drag.wasPressedThisFrame || Time.frameCount==data.dragDownFrame) &&
                            !guest.IsDragging && guest.GripPendingBody==0,"Interrupted or claimed Drag");
                    }
                    Require(!File.Exists(PathFor("abort")),"Peer aborted");
                    if (watching)
                        Require(host && guest && Run.IsNightActive && !Run.BoardingWarning &&
                            Run.Day==data.day && Run.Cycle==data.cycle && host.IsAlive && guest.IsAlive &&
                            host.netId==data.host && guest.netId==data.guest &&
                            !OnPad(host.transform.position) && !OnPad(guest.transform.position) &&
                            host.DeliveryNotice=="" && manager.SaveCheckPinned(scope) && manager.SaveCheckClosed,
                            "Crew, night, host notice or isolation changed");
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
                data.complete=data.error=="" && data.cleaned && data.accounting;
                File.WriteAllText(PathFor(data.role+".json"),JsonUtility.ToJson(data,true));
                Mark(data.role+(data.complete?".done":".failure"));
                Application.Quit(data.complete?0:1);
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private bool OnPad(Vector3 point)
        {
            var d=point-data.pad;
            return Mathf.Abs(d.x)<=5 && Mathf.Abs(d.z)<=5 && d.y>=-.5f && d.y<5;
        }

        private bool ClearPad() => !Physics.OverlapBox(data.pad+Vector3.up*2.5f,new Vector3(5,2.6f,5),
            Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Any(c=>c.GetComponentInParent<PrototypeTruck>());

        private float SwitchRay(Vector3 eye,Vector3 direction)
        {
            bool found=guest.InteractionRay(eye,direction,out var hit,4,~0,QueryTriggerInteraction.Ignore);
            string first=found ? $"{hit.collider.name} {hit.collider.GetType().Name} #{hit.collider.GetInstanceID()} "+
                $"layer={hit.collider.gameObject.layer} range={hit.distance:F5} point={hit.point:F5}" :
                "no InteractionRay result (miss or saturated buffer)";
            string trace=$"{data.phase} frame={Time.frameCount} eye={eye:F5} direction={direction:F6} "+
                $"center={button.bounds.center:F5} first={first}";
            data.rays.Add(trace);
            Require(found && hit.collider==button &&
                button.GetComponentInParent<PrototypeDeliveryBay>()==PrototypeDeliveryBay.Current,
                "Switch is not first hit: "+trace);
            return hit.distance;
        }

        // Mirror diagnostics run before the command delegate. Read the prior reliable
        // aim and verify the server eye against the same switch without dispatching it.
        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if (!Hosting || !tracking || !(info.message is CommandMessage msg) ||
                msg.netId!=data.guest || msg.componentIndex!=guest.ComponentIndex) return;
            try
            {
                var method=Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(msg.functionHash)?.Method;
                if (method==null || method.DeclaringType!=typeof(PrototypePlayer)) return;
                string name=method.Name;
                var reader=new NetworkReader(msg.payload);
                bool reliable=info.channel==Channels.Reliable;
                if (name.StartsWith("InvokeUserCode_CmdPickOffer__",StringComparison.Ordinal))
                    Require(Contract && paused && !paused.enabled && !paused.IsDead && reliable && ++data.picks==1 && reader.ReadVarInt()==0 &&
                        reader.Remaining==0 && guest.IsAtBase && Run.SelectedOffer<0,"Offer request");
                if (name.StartsWith("InvokeUserCode_CmdBodyUse__",StringComparison.Ordinal))
                    throw new InvalidOperationException("Use diverted to body");
                if (name.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal))
                {
                    var move=reader.ReadVector2();
                    float yaw=reader.ReadFloat(),pitch=reader.ReadFloat();
                    bool sprint=reader.ReadBool(),crouch=reader.ReadBool(),reel=reader.ReadBool(),drag=reader.ReadBool();
                    reader.ReadBool();
                    useHeld=reader.ReadBool();
                    uint generation=reader.ReadVarUInt();
                    packet++;
                    if (data.heldDrag && (drag || receivedDrag))
                    {
                        Require(data.setup && reliable && move==Vector2.zero && !sprint && !crouch && !reel &&
                            generation==guest.RescueGeneration && reader.Remaining==0 && !guest.IsDragging &&
                            data.neutralPacket==0,"Invalid or repeated Drag");
                        if (!receivedDrag)
                        {
                            Require(!useHeld && armed==0,"Missing independent Drag");
                            data.dragPacket=packet;
                        }
                        else if (!drag)
                        {
                            Require(!useHeld && data.commands==1 && data.rows.Last().phase=="success","Early Drag release");
                            data.neutralPacket=packet;
                        }
                        else if (useHeld)
                        {
                            Require(armed==1 && data.combinedPacket==0,"Repeated held Use");
                            data.combinedPacket=packet;
                        }
                        receivedDrag=drag;
                    }
                    if (!data.setup && !useHeld && reliable && move==Vector2.zero && !sprint && !crouch &&
                        !reel && !drag && generation==guest.RescueGeneration && reader.Remaining==0 &&
                        float.IsFinite(pitch) && float.IsFinite(yaw))
                    {
                        data.receivedDirection=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
                        data.aimPackets++;
                    }
                    if (useHeld)
                    {
                        Require(reliable && move==Vector2.zero && !sprint && !crouch && !reel &&
                            drag==(data.heldDrag && armed==1) &&
                            generation==guest.RescueGeneration && reader.Remaining==0,"Invalid Use input");
                        aimDirection=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
                    }
                }
                if (!name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal)) return;
                if (data.heldDrag && armed==1)
                {
                    Require(receivedDrag && data.combinedPacket==packet,"Missing combined input before action");
                    data.actionPacket=++packet;
                }
                else if (data.heldDrag && armed==2)
                {
                    Require(!receivedDrag && data.neutralPacket>0,"Retry before release");
                    data.retryPacket=++packet;
                }
                Require(reliable && reader.ReadVarInt()==0 && reader.Remaining==0 &&
                    data.commands+1==armed && useHeld && guest.DeliveryReady && guest.GripGrounded &&
                    !guest.Seated && !guest.IsDragging && Vector3.Angle(aimDirection,guest.DeliveryDirection)<.1f,
                    "Unexpected dispatch, missing Use or cooldown");
                if (armed==1) CheckLoose();
                else Require(NetworkTime.time-stamp>=4.05 && Absent(),"Premature empty retry");
                Require(ClearPad(),"Truck obstruction");
                data.ranges.Add(SwitchRay(guest.ViewPosition,guest.DeliveryDirection));
                data.dispatch.Add(NetworkTime.time);
                data.commands++;
                useHeld=false;
            }
            catch (Exception e) { failure=e.ToString(); }
        }

        private bool Absent()=>!cargo && !NetworkClient.spawned.ContainsKey(data.body) &&
            (!Hosting || !NetworkServer.spawned.ContainsKey(data.body)) &&
            !FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None).Any(c=>c.CargoId==data.receipt);

        private void CheckLoose()
        {
            Require(cargo && cargo.netId==data.body && cargo.CargoId==data.receipt && cargo.Value==data.value &&
                !cargo.isOwned && !cargo.IsAttached && !cargo.IsSecured && !cargo.IsDelivered &&
                cargo.GetComponent<PrototypeHuntTarget>().IsDead && cargo.Body.isKinematic==!Hosting &&
                OnPad(cargo.transform.position) && Run.MatchesContract(data.species)==Contract &&
                FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None).Length==1 &&
                Run.Cash==data.cash && Run.QuotaCredit==data.credit && Run.LaunchTime==0,"Loose pad state");
        }

        private string[] Ledger(bool paid)
        {
            if (!Hosting) return Array.Empty<string>();
            // Shop snapshots intentionally reject an active night. Inspect only the detached ledger copy.
            var field=typeof(PrototypeRun).GetField("_ledger",BindingFlags.Instance|BindingFlags.NonPublic);
            var snapshot=((QuotaLedger)field.GetValue(Run)).Capture();
            var receipts=snapshot.DeliveryReceipts;
            Require(snapshot.Cash==Run.Cash && snapshot.QuotaCredit==Run.QuotaCredit &&
                snapshot.PurchaseReceipts.Length==0 && (paid ? receipts.Length==1 && receipts[0]==data.receipt :
                receipts.Length==0),"Unexpected host receipts");
            return receipts;
        }

        private void Frame(string phase,bool capture=false)
        {
            bool paid=phase!="before";
            var row=new Row {
                phase=phase, timeline=NetworkTime.time, realtime=Now, stamp=Run.LaunchTime,
                drag=data.heldDrag && (Hosting ? receivedDrag : keyboard[FieldKeys.For(FieldAction.Drag)].isPressed),
                expires=Hosting?guest.DeliveryExpiry:0, frame=Time.frameCount, notice=guest.DeliveryNotice,
                hostNotice=host.DeliveryNotice, cash=Run.Cash, credit=Run.QuotaCredit,
                selected=Run.SelectedOffer, paid=Run.OfferPaid, attempts=Hosting?data.commands:data.presses,
                listeners=FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a=>a.isActiveAndEnabled),
                canopy=view.GetComponents<AudioSource>().Any(a=>a.clip && a.clip.name=="ancient_canopy_loop" && a.isPlaying),
                alive=host.IsAlive && guest.IsAlive, feet=guest.transform.position,
                offPad=!OnPad(guest.transform.position) && !OnPad(host.transform.position),
                absent=Absent(), night=Run.IsNightActive, receipts=Ledger(paid)
            };
            data.rows.Add(row);
            if (data.heldDrag)
                Require(row.drag==(phase=="success" || (!Hosting && !paid)),"Unexpected Drag at "+phase);
            var local=Hosting?host:guest;
            Require(row.listeners==1 && view==Camera.main && view.isActiveAndEnabled && ear && ear.isActiveAndEnabled &&
                ear.transform==view.transform && local.isLocalPlayer && local.isOwned &&
                local.GetComponentInChildren<Camera>()==view && !guest.IsDragging && !guest.Seated &&
                guest.IsAtBase && row.offPad && row.alive && ClearPad() && row.hostNotice=="","Invalid camera or crew");
            row.aim=Hosting ? SwitchRay(guest.ViewPosition,guest.DeliveryDirection) :
                SwitchRay(view.transform.position,view.transform.forward);
            Require(row.stamp==stamp && row.cash==data.cash+(paid?data.payout:0) &&
                row.credit==data.credit+(paid?data.payout:0) && row.absent==paid &&
                row.selected==(Contract?0:-1) && row.paid==(paid && Contract) &&
                Run.Offers.Count==1 && Run.Offers[0]==data.offer,"Delivery state mismatch "+phase);
            if (!paid) CheckLoose();
            if (phase=="success") Require(row.timeline-row.stamp<4 && row.notice==Accepted,"Success expired");
            if (!Hosting && capture)
            {
                // Account separately for optical evidence. Never interpret a successful write as a HUD pass.
                try
                {
                    var image=ScreenCapture.CaptureScreenshotAsTexture();
                    Require(image && image.width==Screen.width && image.height==Screen.height,"Missing frame");
                    try { File.WriteAllBytes(PathFor("guest."+phase+".png"),image.EncodeToPNG()); }
                    finally { Destroy(image); }
                    data.captures.Add(phase);
                }
                catch (Exception e) { data.renderError+=phase+" "+e.Message+"\n"; }
            }
        }

        private IEnumerator Press(int index)
        {
            string name=index==1?"success":"empty"+(index-1);
            bool hold=data.heldDrag && index==1;
            if (Hosting)
            {
                if (hold) yield return Until("server observed Drag",()=>data.dragPacket>0);
                yield return Until("server action available",()=>guest.DeliveryReady && guest.GripGrounded);
                armed=index;
            }
            yield return Barrier("arm"+index);
            if (!Hosting)
            {
                var key=FieldKeys.For(FieldAction.Use);
                Require(keyboard==Keyboard.current && Application.isFocused && !keyboard[key].isPressed &&
                    guest.DeliveryNotice=="" && guest.GripPendingBody==0,"Use not rearmed");
                SwitchRay(view.transform.position,view.transform.forward);
                var drag=FieldKeys.For(FieldAction.Drag);
                InputSystem.QueueStateEvent(keyboard,hold?new KeyboardState(drag,key):new KeyboardState(key));
                yield return null;
                yield return rendered;
                Require(keyboard==Keyboard.current && keyboard[key].wasPressedThisFrame && keyboard[key].isPressed &&
                    Application.isFocused && guest.GripPendingBody==0,"Missing mapped Use edge");
                data.presses++;
                if (hold) data.useDownFrame=Time.frameCount;
                InputSystem.QueueStateEvent(keyboard,hold?new KeyboardState(drag):new KeyboardState());
                yield return null;
                yield return rendered;
                Require(keyboard[key].wasReleasedThisFrame && !keyboard[key].isPressed,"Missing Use release");
                if (hold) data.useUpFrame=Time.frameCount;
            }
            yield return Until(name+" response",()=>guest.DeliveryNotice==(index==1?Accepted:Empty) &&
                (!Hosting || (data.commands==index && guest.DeliveryExpiry>expiry)) &&
                Run.LaunchTime>0 && Run.Cash==data.cash+data.payout && Run.QuotaCredit==data.credit+data.payout &&
                Run.OfferPaid==Contract && Absent());
            if (Hosting) expiry=guest.DeliveryExpiry;
            if (index==1)
            {
                stamp=Run.LaunchTime;
                successAt=Now;
            }
            yield return null;
            yield return rendered;
            Frame(name,index!=3);
            yield return Barrier(name);
            if (!hold) yield break;
            if (Hosting) yield return Until("server observed release",()=>data.neutralPacket>0);
            else
            {
                monitoringDrag=false;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                yield return rendered;
                var drag=keyboard[FieldKeys.For(FieldAction.Drag)];
                Require(Application.isFocused && keyboard==Keyboard.current && drag.wasReleasedThisFrame &&
                    !drag.isPressed && !keyboard[FieldKeys.For(FieldAction.Use)].isPressed,"Missing Drag release");
                data.dragUpFrame=Time.frameCount;
            }
        }

        private IEnumerator SettleAim()
        {
            // Arrival near the teleport destination can precede the controller's
            // descent and the guest's interpolation of the final standing pose.
            if (!Hosting) yield return Until("host grounded",()=>Seen("host.settled"));
            data.phase="stable standing eye";
            double end=Now+10, since=Now;
            Vector3 reference=guest.ViewPosition;
            do
            {
                yield return rendered;
                Require(Now<end,"Standing eye did not settle");
                Vector3 eye=guest.ViewPosition;
                if (Vector3.Distance(reference,eye)>.001f ||
                    (Hosting ? !guest.GripGrounded : Vector3.Distance(view.transform.position,eye)>.001f))
                {
                    reference=eye;
                    since=Now;
                }
            } while (Now-since<.25);
            data.settledEye=guest.ViewPosition;
            data.buttonCenter=button.bounds.center;
            if (!Hosting)
            {
                Require(Application.isFocused && keyboard==Keyboard.current,"No guest input focus");
                guest.DeliveryAim(data.buttonCenter);
                yield return null;
                yield return rendered;
                data.appliedDirection=view.transform.forward;
                Require(Vector3.Distance(view.transform.position,data.settledEye)<.001f &&
                    Vector3.Angle(data.appliedDirection,data.buttonCenter-data.settledEye)<.1f,
                    "Guest camera did not apply settled aim");
            }
            yield return Barrier("settled");
            if (Hosting)
            {
                // Require a fresh regular aim packet after the guest camera is aligned.
                // Mirror's receive diagnostics precede the handler, so check applied
                // server look here in the coroutine after dispatch.
                int previous=data.aimPackets;
                yield return Until("server applied guest aim",()=>data.aimPackets>previous && guest.GripGrounded &&
                    Vector3.Distance(guest.ViewPosition,data.settledEye)<.001f &&
                    Vector3.Angle(data.receivedDirection,guest.DeliveryDirection)<.1f &&
                    Vector3.Angle(guest.DeliveryDirection,data.buttonCenter-guest.ViewPosition)<.25f);
                data.appliedDirection=guest.DeliveryDirection;
            }
            else yield return Until("server confirmed aim",()=>Seen("host.before"));
            yield return rendered;
            Vector3 actualEye=Hosting ? guest.ViewPosition : view.transform.position;
            Vector3 actualLook=Hosting ? guest.DeliveryDirection : view.transform.forward;
            Require(Vector3.Distance(actualEye,data.settledEye)<.001f &&
                Vector3.Angle(actualLook,data.appliedDirection)<.1f,"Pose changed after aim confirmation");
        }

        private IEnumerator PreparePad()
        {
            data.phase="pad staging";
            var bay=PrototypeDeliveryBay.Current;
            Require(bay,"Missing delivery bay");
            data.pad=bay.transform.position;
            data.pad.y=.16f;
            button=GameObject.Find("OrbitalButton").GetComponent<Collider>();
            Require(button && button.GetComponentInParent<PrototypeDeliveryBay>()==bay && ClearPad() &&
                Run.LaunchTime==0 && guest.DeliveryNotice=="" && Run.SelectedOffer<0 && !Run.OfferPaid,
                "Expected unobstructed idle pad");
            data.cash=Run.Cash;
            data.credit=Run.QuotaCredit;
            data.day=Run.Day;
            data.cycle=Run.Cycle;
            watching=tracking=true;
            if (Hosting)
            {
                var prefab=manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var c)
                    && c.SpeciesKey=="Raptor");
                var obj=Instantiate(prefab,data.pad+Vector3.up*.25f,Quaternion.identity);
                NetworkServer.Spawn(obj);
                paused=obj.GetComponent<PrototypeHuntTarget>();
                Require(paused && paused.enabled && !paused.IsDead,"Expected live Raptor");
                paused.enabled=false;
                data.suspended=true;
                Run.RollOffers(new List<GameObject>{obj},0);
            }
            yield return Until("one live offer",()=>Run.Offers.Count==1 && Run.Offers[0].StartsWith("Raptor|") &&
                NetworkClient.spawned.Values.Count(id=>id && id.GetComponent<PrototypeHuntTarget>())==1);
            cargo=NetworkClient.spawned.Values.Select(id=>id.GetComponent<PrototypeCarcass>()).Single(c=>c);
            data.body=cargo.netId;
            data.receipt=cargo.CargoId;
            data.species=cargo.SpeciesKey;
            data.offer=Run.Offers[0];
            Require(data.species=="Raptor" && Guid.TryParseExact(data.receipt,"N",out _) &&
                data.body!=0 && !cargo.isOwned && cargo.isServer==Hosting && !cargo.IsLarge &&
                !cargo.GetComponent<PrototypeHuntTarget>().IsDead && guest.IsAtBase && !guest.InShip,"Invalid live target");
            yield return Barrier("live");
            if (!Hosting && Contract) guest.CmdPickOffer(0);
            yield return Until("offer selection",()=>Run.SelectedOffer==(Contract?0:-1) &&
                Run.MatchesContract(data.species)==Contract && (!Hosting || data.picks==(Contract?1:0)));
            data.livingAtSelection=!cargo.GetComponent<PrototypeHuntTarget>().IsDead;
            Require(data.livingAtSelection && !Run.OfferPaid,"Raptor died before selection");
            yield return Barrier("selected");
            if (Hosting)
            {
                Require(paused && !paused.enabled && !paused.IsDead && paused.netId==data.body,"Lost live staged Raptor");
                var animal=paused;
                animal.enabled=true;
                paused=null;
                data.restored=animal.enabled;
                animal.TakeDamage(10000);
                guest.RescuePlace(ConsoleSpot);
            }
            yield return Until("settled console",()=>cargo && cargo.GetComponent<PrototypeHuntTarget>().IsDead &&
                Vector3.Distance(guest.transform.position,ConsoleSpot)<.55f && (!Hosting || guest.GripGrounded));
            if (!Hosting)
            {
                yield return Until("guest focus",()=>Application.isFocused,30);
                keyboard=InputSystem.AddDevice<Keyboard>();
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                data.binding=FieldKeys.Label(FieldAction.Use);
            }
            yield return new WaitForSecondsRealtime(2);
            data.value=cargo.Value;
            data.percent=Run.BonusPercent;
            data.payout=checked(data.value+(Contract?data.value*data.percent/100:0));
            data.loose=cargo.transform.position;
            CheckLoose();
            Require(data.value>0 && (!Contract || data.payout>data.value),"Missing base or bonus value");
            yield return SettleAim();
            // Host confirms neutral aim before the guest starts the hold.
            if (data.heldDrag && !Hosting)
            {
                var drag=FieldKeys.For(FieldAction.Drag);
                var use=FieldKeys.For(FieldAction.Use);
                Require(drag!=use && keyboard==Keyboard.current && Application.isFocused &&
                    !keyboard[drag].isPressed && !keyboard[use].isPressed && !guest.IsDragging &&
                    guest.GripPendingBody==0,"Expected neutral mapped controls");
                data.dragBinding=FieldKeys.Label(FieldAction.Drag);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(drag));
                yield return null;
                yield return rendered;
                Require(keyboard[drag].wasPressedThisFrame && !keyboard[use].isPressed,"Missing Drag edge");
                data.dragDownFrame=Time.frameCount;
                monitoringDrag=true;
                yield return null;
                yield return rendered;
            }
            Frame("before",true);
            data.setup=true;
            yield return Barrier("before");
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
            var local=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return Until("ship pair",()=>local.PodRoster.Count==2,60);
            var other=local.PodRoster.Single(p=>p!=local);
            host=Hosting?local:other;
            guest=Hosting?other:local;
            data.host=host.netId;
            data.guest=guest.netId;
            view=local.GetComponentInChildren<Camera>();
            ear=local.GetComponentInChildren<AudioListener>();
            Require(host.InShip && guest.InShip && !Run.IsNightActive && local.isOwned && !other.isOwned,
                "Expected fresh crew");
            yield return Barrier("aboard");
            if (Hosting)
            {
                manager.BeginOrEndNight(host);
                foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                    NetworkServer.Destroy(animal.gameObject);
            }
            yield return Until("deployed",()=>Run.IsNightActive && !host.InShip && !guest.InShip &&
                !NetworkClient.spawned.Values.Any(id=>id && id.GetComponent<PrototypeHuntTarget>()));
            yield return Barrier("isolated");
            yield return PreparePad();
            yield return Press(1);
            yield return Until("success expired",()=>guest.DeliveryNotice=="" &&
                NetworkTime.time-stamp>=4.05 && Now-successAt>=4.05);
            yield return rendered;
            Frame("cleared",true);
            yield return Barrier("cleared");
            yield return Press(2);
            // Wait for the replicated string to clear so a stale identical response cannot pass.
            yield return Until("first rejection cleared",()=>guest.DeliveryNotice=="");
            yield return rendered;
            Frame("rearmed");
            yield return Barrier("rearmed");
            yield return Press(3);
            if (Hosting)
            {
                data.duplicateTested=true;
                data.duplicateAccepted=Run.TryDeliver(data.receipt,data.value,Contract);
                Require(!data.duplicateAccepted,"Duplicate ledger delivery accepted");
            }
            yield return Barrier("duplicate");
            yield return new WaitForSecondsRealtime(.25f);
            yield return rendered;
            Frame("final");
            Require(Hosting ? data.commands==3 : data.presses==3,"Wrong number of requests");
            data.accounting=true;
            yield return Barrier("accounted");
            watching=tracking=false;
            Cleanup();
            if (Hosting)
            {
                yield return Until("server cleanup",()=>!guest && host.PodRoster.Count==1 &&
                    !NetworkServer.spawned.ContainsKey(data.guest) && NetworkServer.connections.Count==1);
                Require(Absent() && Run.LaunchTime==stamp && Run.Cash==data.cash+data.payout &&
                    Run.QuotaCredit==data.credit+data.payout,"Balance changed on guest departure");
                Ledger(true);
            }
            else
            {
                manager.StopClient();
                yield return Until("guest cleanup",()=>!NetworkClient.active && manager.LobbyReady &&
                    manager.mode==NetworkManagerMode.Offline && !NetworkClient.localPlayer &&
                    NetworkClient.spawned.Count==0 && !ear && !view);
            }
            data.cleaned=true;
            yield return Barrier("clean");
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal string DeliveryNotice=>_launchNotice ?? "";
        internal double DeliveryExpiry=>_noticeUntil;
        internal bool DeliveryReady=>Time.time>=_actionTime;
        internal Vector3 DeliveryDirection=>Quaternion.Euler(_serverPitch,_serverYaw,0)*Vector3.forward;
        internal void DeliveryAim(Vector3 point)
        {
            var angles=Quaternion.LookRotation(point-ViewPosition).eulerAngles;
            _yaw=angles.y;
            _pitch=Mathf.Clamp(Mathf.DeltaAngle(0,angles.x),-80,80);
        }
    }
}
#endif
