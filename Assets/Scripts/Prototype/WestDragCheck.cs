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
    // Local, slotless diagnostic for RecoveryPlayValidation's held drag. Observe
    // after PrototypePlayer.FixedUpdate but before simulation, then sample again
    // after physics. Capture integrity and route outcomes are independent.
    [DefaultExecutionOrder(30000)]
    public sealed class WestDragCheck : MonoBehaviour
    {
        private const float Step=.02f;
        private readonly WaitForFixedUpdate tick=new();
        private readonly WaitForEndOfFrame end=new();
        private readonly List<StreamWriter> logs=new();
        private StreamWriter parts,ticks,hits,runs;
        private string folder,result,trial,phase,fault;
        private float oldDelta,deadline;
        private bool owns,finished,sampling;
        private PrototypeSessionManager manager;
        private PrototypePlayer player;
        private PrototypeCarcass cargo;
        private Rigidbody[] bodies;
        private Pose[] reference;
        private string[] names;
        private Vector3 refCom,axis,previousCom,previousPlayer;
        private Vector3 impulse,netApplied;
        private float impulseSum,peakLag;
        private int step,serial,fixedCount,hitCount,callbacks,completed,blocked;
        private string obstruction;
        private GameObject pad,prefab;

        private static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static string F(FormattableString s) => FormattableString.Invariant(s);
        private static string V(Vector3 v) => F($"{v.x:R},{v.y:R},{v.z:R}");
        private static string Q(Quaternion q) => F($"{q.x:R},{q.y:R},{q.z:R},{q.w:R}");
        private static string Text(string s) => (s??"").Replace(',',' ').Replace('\n',' ').Replace('\r',' ');
        private static string PathOf(Transform node)
        {
            if (!node) return "";
            string label=node.name;
            for (var t=node.parent;t;t=t.parent) label=t.name+"/"+label;
            return Text(label);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            string[] args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode ||
                args.Count(x=>x=="-csdev")!=1 || args.Count(x=>x=="-cs-west-drag-check")!=1 ||
                args.Any(x=>x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase) &&
                    x!="-csdev" && x!="-cs-west-drag-check")) return;
            var check=new GameObject("West drag capture").AddComponent<WestDragCheck>();
            check.StartCoroutine(check.Guard());
        }

        private StreamWriter Log(string name,string header)
        {
            var writer=new StreamWriter(Path.Combine(folder,name),false);
            logs.Add(writer);
            writer.WriteLine(header);
            return writer;
        }

        private IEnumerator Guard()
        {
            oldDelta=Time.captureDeltaTime;
            // Dedicated hidden player. Stay active through Unity's deferred quit.
            Application.runInBackground=true;
            deadline=Time.realtimeSinceStartup+180;
            var work=Run();
            while (!finished)
            {
                try
                {
                    Require(fault==null,fault);
                    Require(Time.realtimeSinceStartup<deadline,"Wall timeout");
                    Require(Mathf.Abs(Time.fixedDeltaTime-Step)<.000001f && Time.timeScale==1,"Expected 20 ms fixed steps");
                    if (manager) Require(manager.SaveCheckClosed && !NetworkServer.listen,"Slot or listener");
                    if (road) Require(road.enabled && lower.enabled==!restoring && upper.enabled==!restoring,"Lane state changed");
                    if (owns) Require(player && player.IsAlive && player.isLocalPlayer && player.isServer &&
                        !player.GripLatched && NetworkServer.connections.Count==1 && manager.Run.IsNightActive,"Lost solo host");
                    if (!work.MoveNext()) { Finish(completed==6?null:"Incomplete matrix"); yield break; }
                }
                catch (Exception e) { Finish(e.ToString()); yield break; }
                yield return work.Current;
            }
        }

        private void OnDestroy()
        {
            if (!finished && owns && player) player.SetFixtureMovement(false);
            RestoreGate();
        }

        private void Finish(string error)
        {
            if (finished) return;
            sampling=false;
            finished=true;
            try { RestoreGate(); } catch (Exception e) { error+=" Gate restoration "+e; }
            try
            {
                if (owns && player) player.StageDragWalk(false,0);
            }
            catch (Exception e) { error+=" Release "+e; }
            finally
            {
                if (owns && player) player.SetFixtureMovement(false);
                owns=false;
                Time.captureDeltaTime=oldDelta;
            }
            foreach (var writer in logs)
                try { writer.Dispose(); } catch (Exception e) { error+=" Flush "+e; }
            if (pad) Destroy(pad);
            string line=$"{(error==null?"PASS":"FAIL")} {completed}/6 {folder} capture only. See outcomes.csv. {error}";
            if (result!=null) File.WriteAllText(result,line);
            if (error==null) Debug.Log(line); else Debug.LogError(line);
            Application.runInBackground=true;
            Application.Quit(error==null?0:1);
        }

        private MeshCollider lower,upper,road;
        private bool restoring;

        private static MeshCollider Gate(string side,float z)
        {
            string path="Approved redwood and fern forest/West spur access tiers/Foot gate "+side+" cross-log";
            var node=FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Single(t=>t.name=="Foot gate "+side+" cross-log" && PathOf(t)==path);
            var shape=node.GetComponentsInChildren<Collider>(true).Single() as MeshCollider;
            Require(shape && shape.enabled && !shape.isTrigger && !shape.convex && shape.transform==node &&
                shape.sharedMesh && shape.sharedMesh.name=="Sawlog" && shape.sharedMesh.vertexCount==616 &&
                shape.sharedMesh.subMeshCount==4 && Vector3.Distance(node.position,new Vector3(-55,.8f,z))<.0001f &&
                Vector3.Distance(node.lossyScale,new Vector3(1.7f,1.7f,9.2f))<.0001f &&
                Quaternion.Angle(node.rotation,Quaternion.identity)<.01f,"Gate identity "+path);
            return shape;
        }

        private void VerifyRoad()
        {
            Require(road && road.enabled && !road.isTrigger && road.gameObject.activeInHierarchy,"Road lost");
            for (int x=-58;x<=-47;x++)
            for (int i=0;i<=10;i++)
                Require(road.Raycast(new Ray(new Vector3(x,3,35.5f+.5f*i),Vector3.down),out var hit,4) &&
                    Mathf.Abs(hit.point.y-.108f)<.001f,"West road top at "+x+"/"+i);
        }

        private void RestoreGate()
        {
            if (!restoring) return;
            lower.enabled=true;
            upper.enabled=true;
            Physics.SyncTransforms();
            Require(lower.enabled && upper.enabled,"Gate restoration");
            restoring=false;
            VerifyRoad();
            File.AppendAllText(Path.Combine(folder,"setup.txt"),trial+" restored both gate colliders and verified road\n");
        }

        private IEnumerator Lane(bool gate,int degrees)
        {
            Require(lower.enabled && upper.enabled && !restoring,"Prior control retained");
            VerifyRoad();
            try
            {
                if (!gate)
                {
                    restoring=true;
                    lower.enabled=upper.enabled=false;
                    Physics.SyncTransforms();
                    Require(!lower.enabled && !upper.enabled,"Control setup");
                }
                var work=Trial(degrees);
                while (work.MoveNext()) yield return work.Current;
            }
            finally { RestoreGate(); }
        }

        private IEnumerator Run()
        {
            var parent=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"WestDragChecks");
            folder=Path.Combine(parent,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
            Directory.CreateDirectory(folder);
            result=Path.Combine(parent,"result.txt");
            File.WriteAllText(result,"RUNNING "+folder);
            parts=Log("parts.csv","trial,phase,tick,body,x,y,z,qx,qy,qz,qw,vx,vy,vz,wx,wy,wz,sleep,com_x,com_y,com_z,position_error_m,angle_error_deg");
            ticks=Log("ticks.csv","trial,phase,tick,fixed_time,com_x,com_y,com_z,player_x,player_y,player_z,dcx,dcy,dcz,dpx,dpy,dpz,separation,dragging,status,path_hit,lower_z,upper_z,applied_x,applied_y,applied_z,collision_x,collision_y,collision_z,sum_magnitudes,callbacks");
            hits=Log("contacts.csv","trial,phase,tick,event,kind,limb,other,callback_ix,callback_iy,callback_iz,point,own_shape,other_shape,x,y,z,nx,ny,nz,separation,ix,iy,iz");
            runs=Log("outcomes.csv","trial,acquired,goal,drag_ticks,blocked,peak_lag,final_x,final_y,final_z,status,release,reacquire,timeout");
            Time.captureDeltaTime=Step;
            yield return null;
            manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.SaveCheckClosed && manager.mode==NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active,"Expected slotless offline session");
            NetworkServer.listen=false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            player=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(player && player.InShip && player.isServer && player.isOwned && player.isLocalPlayer &&
                NetworkServer.connections.Count==1 && manager.SaveCheckClosed && !NetworkServer.listen,"Expected solo host");
            manager.BeginOrEndNight(player);
            Require(manager.Run.IsNightActive,"Deployment failed");
            player.SetFixtureMovement(true);
            owns=true;
            player.StageDragWalk(false,0);
            foreach (var other in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                other.enabled=false;
            prefab=manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var item) &&
                item.SpeciesKey=="Raptor");
            pad=new GameObject("West drag idle reference pad");
            var floor=pad.AddComponent<BoxCollider>();
            floor.size=new Vector3(16,1,16);
            floor.center=new Vector3(60,149.5f,15);
            Physics.SyncTransforms();
            trial="reference";
            lower=Gate("lower",32.25f);
            upper=Gate("upper",43.75f);
            Require(lower.sharedMesh==upper.sharedMesh && lower.transform.parent==upper.transform.parent,"Gate pair");
            road=FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Single(x=>x.name=="Dirt route - Logging hunt spur" &&
                x.enabled && !x.isTrigger && x.Raycast(new Ray(new Vector3(-58,3,38),Vector3.down),out _,4));
            VerifyRoad();
            var referenceDeath=Death(true);
            while (referenceDeath.MoveNext()) yield return referenceDeath.Current;
            refCom=cargo.Body.worldCenterOfMass;
            names=bodies.Select(b=>b.name).ToArray();
            reference=bodies.Select(b=>new Pose(b.position,b.rotation)).ToArray();
            axis=Vector3.ProjectOnPlane(bodies.Single(b=>b.name=="Head_M").position-
                bodies.Single(b=>b.name=="Tail5_M").position,Vector3.up);
            Require(axis.sqrMagnitude>.01f,"Reference axis");
            Snapshot("sleep",refCom,Quaternion.identity);
            NetworkServer.Destroy(cargo.gameObject);
            yield return null;
            foreach (int yaw in new[]{0,90,-90})
            foreach (bool gate in new[]{false,true})
            {
                trial=(gate?"west":"open")+"_"+yaw;
                var run=Lane(gate,yaw);
                while (run.MoveNext()) yield return run.Current;
                foreach (var writer in logs) writer.Flush();
                NetworkServer.Destroy(cargo.gameObject);
                completed++;
                yield return null;
            }
        }

        private IEnumerator Death(bool settle)
        {
            var root=Instantiate(prefab,new Vector3(60,150.08f,15),Quaternion.identity);
            NetworkServer.Spawn(root);
            var animal=root.GetComponent<PrototypeHuntTarget>();
            animal.enabled=false;
            cargo=root.GetComponent<PrototypeCarcass>();
            var anim=root.GetComponentInChildren<Animator>();
            yield return null;
            yield return end;
            int idle=Animator.StringToHash("Base Layer.Velociraptor_Idle");
            Require(anim.isInitialized && anim.HasState(0,idle) && !animal.IsDead && cargo.netId!=0,"Idle source");
            anim.Play(idle,0,0);
            for (int i=0;i<26;i++) yield return end;
            var state=anim.GetCurrentAnimatorStateInfo(0);
            Require(!anim.IsInTransition(0) && state.fullPathHash==idle && Mathf.Abs(state.normalizedTime-.06f)<.001f &&
                anim.GetCurrentAnimatorClipInfo(0).Single().clip.name=="Velociraptor_New_Idle","Wrong death phase "+state.normalizedTime);
            animal.TakeDamage(10000);
            bodies=root.GetComponentsInChildren<Rigidbody>();
            Require(animal.IsDead && !anim.enabled && root.GetComponent<PrototypeCreatureRagdoll>().IsActive &&
                bodies.Length==15 && bodies[0]==cargo.Body && bodies.All(b=>!b.isKinematic),"Articulation");
            step=0;
            // Consume the real death impulse before applying a matched starting pose.
            do
            {
                yield return tick;
                step++;
            } while (settle && step<600 && bodies.Any(b=>!b.IsSleeping()));
            Require(!settle || bodies.All(b=>b.IsSleeping()),"Reference did not sleep");
            File.AppendAllText(Path.Combine(folder,"setup.txt"),F($"{trial} idle={state.normalizedTime:R} fall_ticks={step} sleeping={bodies.Count(b=>b.IsSleeping())}\n"));
        }

        private void Snapshot(string stage,Vector3 center,Quaternion yaw)
        {
            Vector3 com=cargo.Body.worldCenterOfMass;
            float worst=0,turn=0;
            for (int i=0;i<bodies.Length;i++)
            {
                var b=bodies[i];
                Require(b.name==names[i] && !b.isKinematic,"Unexpected part order");
                var expected=center+yaw*(reference[i].position-refCom);
                float diff=Vector3.Distance(b.position,expected);
                float angle=Quaternion.Angle(b.rotation,yaw*reference[i].rotation);
                worst=Mathf.Max(worst,diff);
                turn=Mathf.Max(turn,angle);
                parts.WriteLine(F($"{trial},{stage},{step},{b.name},{V(b.position)},{Q(b.rotation)},{V(b.linearVelocity)},{V(b.angularVelocity)},{b.IsSleeping()},{V(com)},{diff:R},{angle:R}"));
            }
            float error=Vector3.Distance(center,com);
            File.AppendAllText(Path.Combine(folder,"setup.txt"),
                F($"{trial} {stage} tick={step} com_error={error:R} max_part_error={worst:R} max_angle={turn:R}\n"));
            if (stage=="placed") Require(error<.001f && worst<.001f && turn<.1f,"Unmatched placement");
        }

        private void Place(Vector3 center,Quaternion yaw)
        {
            // Snapshot positions are all world space. Place the whole assembly
            // before the first lane step. Do not steer or correct it during drag.
            for (int i=0;i<bodies.Length;i++)
            {
                var b=bodies[i];
                b.position=center+yaw*(reference[i].position-refCom);
                b.rotation=yaw*reference[i].rotation;
                b.linearVelocity=Vector3.zero;
                b.angularVelocity=Vector3.zero;
                b.WakeUp();
                var relay=b.gameObject.AddComponent<WestDragContact>();
                relay.owner=this;
                relay.limb=b;
            }
            foreach (var b in bodies.OrderBy(x=>x.GetComponentsInParent<Transform>().Length))
                b.PublishTransform();
            Physics.SyncTransforms();
            step=0;
            Snapshot("placed",center,yaw);
            previousCom=cargo.Body.worldCenterOfMass;
            previousPlayer=player.transform.position;
        }

        private IEnumerator Trial(int degrees)
        {
            var spawn=Death(false);
            while (spawn.MoveNext()) yield return spawn.Current;
            Vector3 start=new Vector3(-58,.72f,38);
            Vector3 actor=new Vector3(-56.3f,.2f,38);
            player.RescuePlace(actor);
            player.StageDragWalk(false,0);
            var yaw=Quaternion.AngleAxis(Vector3.SignedAngle(axis,Vector3.right,Vector3.up)+degrees,Vector3.up);
            Place(start,yaw);
            // First 20 ms boundary at or after the smoke's .45 s drop.
            peakLag=0;
            blocked=0;
            for (int i=1;i<=23;i++)
            {
                Begin("settle",i);
                yield return tick;
                End();
            }
            Snapshot("ready",start,yaw);
            bool acquired=player.ServerTryBeginDrag(cargo);
            if (acquired)
            {
                Require(player.DraggedCarcass==cargo && cargo.IsClaimedBy(player.netId) &&
                    !cargo.TryClaim(99999),"Wrong claim or double claim");
            }
            int count=0;
            peakLag=Vector3.Distance(cargo.Body.worldCenterOfMass,player.transform.position);
            while (player.IsDragging && cargo.Body.worldCenterOfMass.x<start.x+5 && count<350)
            {
                Require(player.DraggedCarcass==cargo,"Unexpected drag target");
                player.StageDragWalk(true,1);
                Begin("pull",++count);
                yield return tick;
                End();
                if (player.DragStatus.StartsWith("Blocked",StringComparison.Ordinal)) blocked++;
            }
            Vector3 final=cargo.Body.worldCenterOfMass;
            bool goal=acquired && final.x>=start.x+5;
            string status=Text(player.DragStatus);
            Snapshot("stop",start,yaw);
            player.StageDragWalk(false,0);
            Begin("release",1);
            yield return tick;
            End();
            bool released=!cargo.IsAttached && !player.IsDragging;
            bool again=goal && released && player.ServerTryBeginDrag(cargo);
            if (again)
            {
                for (int i=1;i<=18;i++)
                {
                    Begin("stale",i);
                    yield return tick;
                    End();
                }
            }
            bool timeout=again && !player.IsDragging && !cargo.IsAttached;
            runs.WriteLine(F($"{trial},{acquired},{goal},{count},{blocked},{peakLag:R},{V(final)},{status},{released},{again},{timeout}"));
            player.StageDragWalk(false,0);
            Require(!player.IsDragging,"Unreleased claim prevents independent trial");
        }

        private void Begin(string name,int index)
        {
            phase=name;
            step=index;
            impulse=netApplied=Vector3.zero;
            impulseSum=0;
            obstruction="";
            callbacks=0;
            serial=fixedCount;
            sampling=true;
        }

        private void FixedUpdate()
        {
            fixedCount++;
            if (!sampling || finished) return;
            // External force accumulator before the solve. This excludes contact
            // impulses and is not an independent measurement of rope tension.
            foreach (var part in bodies)
                netApplied+=part.GetAccumulatedForce(Step)*Step;
            var from=cargo.Body.worldCenterOfMass;
            var ray=player.transform.position-from;
            ray.y=0;
            if (ray.magnitude<=.05f) return;
            foreach (var hit in Physics.RaycastAll(from,ray.normalized,ray.magnitude,~0,QueryTriggerInteraction.Ignore)
                .OrderBy(x=>x.distance))
            {
                var t=hit.collider.transform;
                if (t.IsChildOf(cargo.transform) || t.IsChildOf(player.transform) || hit.rigidbody==cargo.Body) continue;
                obstruction=PathOf(t);
                break;
            }
        }

        private void End()
        {
            sampling=false;
            Require(fixedCount==serial+1,"Unmatched fixed step");
            Vector3 com=cargo.Body.worldCenterOfMass;
            Vector3 actor=player.transform.position;
            float separation=Vector3.Distance(com,actor);
            if (phase=="pull") peakLag=Mathf.Max(peakLag,separation);
            var box=new Bounds(com,Vector3.zero);
            foreach (var shape in cargo.GetComponentsInChildren<Collider>())
                if (shape.enabled && !shape.isTrigger) box.Encapsulate(shape.bounds);
            Require(float.IsFinite(separation+netApplied.magnitude+impulseSum),"Nonfinite motion");
            ticks.WriteLine(F($"{trial},{phase},{step},{Time.fixedTime:R},{V(com)},{V(actor)},{V(com-previousCom)},{V(actor-previousPlayer)},{separation:R},{player.IsDragging},{Text(player.DragStatus)},{obstruction},{box.min.z:R},{box.max.z:R},{V(netApplied)},{V(impulse)},{impulseSum:R},{callbacks}"));
            previousPlayer=actor;
            previousCom=com;
        }

        internal void Contact(Rigidbody limb,Collision collision,string kind)
        {
            if (!sampling || finished || fault!=null) return;
            try
            {
                if (++hitCount>200000) throw new InvalidOperationException("Contact event budget");
                var total=collision.impulse;
                callbacks++;
                impulse+=total;
                impulseSum+=total.magnitude;
                string label=PathOf(collision.collider ? collision.collider.transform : null);
                int n=collision.contactCount;
                string common=$"{trial},{phase},{step},{hitCount},{kind},{limb.name},{label}";
                if (n==0) hits.WriteLine($"{common},{V(total)},-1,,,,,,,,,,,,");
                for (int i=0;i<n;i++)
                {
                    var p=collision.GetContact(i);
                    string own=PathOf(p.thisCollider?p.thisCollider.transform:null);
                    string other=PathOf(p.otherCollider?p.otherCollider.transform:null);
                    hits.WriteLine(F($"{common},{(i==0?V(total):",,")},{i},{own},{other},{V(p.point)},{V(p.normal)},{p.separation:R},{V(p.impulse)}"));
                }
            }
            catch (Exception e) { fault=e.ToString(); }
        }
    }

    internal sealed class WestDragContact : MonoBehaviour
    {
        internal WestDragCheck owner;
        internal Rigidbody limb;
        private void OnCollisionEnter(Collision hit) => owner.Contact(limb,hit,"enter");
        private void OnCollisionStay(Collision hit) => owner.Contact(limb,hit,"stay");
        private void OnCollisionExit(Collision hit) => owner.Contact(limb,hit,"exit");
    }
}
#endif
