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
    [DefaultExecutionOrder(30000)]
    public sealed class UnloadCheck : MonoBehaviour
    {
        const float Deck=250f, Step=.02f;
        readonly WaitForFixedUpdate tick=new();
        readonly WaitForEndOfFrame end=new();
        readonly List<StreamWriter> logs=new();
        PrototypeSessionManager manager;
        PrototypePlayer player;
        PrototypeTruck truck;
        PrototypeWinch winch;
        PrototypeCarcass cargo;
        Rigidbody[] parts;
        Collider[] shapes;
        GameObject stage;
        BoxCollider deck,catcher,wall;
        StreamWriter states,limbs,hits,support;
        string folder,result,label;
        Vector3 parked;
        float delta;
        bool hosting,owned,done,listen;
        int completed,fixedCount;

        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }
        static string F(FormattableString f)=>FormattableString.Invariant(f);
        static string V(Vector3 v)=>F($"{v.x:R},{v.y:R},{v.z:R}");
        static string Q(Quaternion q)=>F($"{q.x:R},{q.y:R},{q.z:R},{q.w:R}");
        static string Text(string s)=>(s??"").Replace(',',' ').Replace('\r',' ').Replace('\n',' ');
        static string PathOf(Collider c)
        {
            if (!c) return "none";
            string path=c.name;
            for (var p=c.transform.parent;p;p=p.parent) path=p.name+"/"+path;
            return Text(path);
        }
        StreamWriter Log(string file,string header)
        {
            var stream=new StreamWriter(Path.Combine(folder,file+".csv"),false);
            logs.Add(stream);
            stream.WriteLine("trial,phase,tick,"+header);
            return stream;
        }
        void Note(string text)=>File.AppendAllText(Path.Combine(folder,"setup.txt"),text+"\n");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Requested()
        {
            var args=Environment.GetCommandLineArgs().Where(x=>x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!Debug.isDebugBuild || Application.isBatchMode || args.Length!=2 ||
                !args.Contains("-csdev") || !args.Contains("-cs-unload-check")) return;
            var check=new GameObject("Unload diagnostic").AddComponent<UnloadCheck>();
            check.StartCoroutine(check.Guard());
        }

        void FixedUpdate()=>fixedCount++;
        IEnumerator Guard()
        {
            delta=Time.captureDeltaTime;
            listen=NetworkServer.listen;
            Application.runInBackground=true;
            Time.captureDeltaTime=Step;
            float deadline=Time.realtimeSinceStartup+240;
            var flow=Run();
            while (!done)
            {
                try
                {
                    Check(Time.realtimeSinceStartup<deadline,"Timeout");
                    Check(Mathf.Abs(Time.fixedDeltaTime-Step)<.000001f && Time.timeScale==1,"Physics cadence");
                    if (hosting) Check(manager && manager.SaveCheckClosed && !NetworkServer.listen,"Session changed");
                    if (owned) Check(player && player.isServer && player.isLocalPlayer && player.IsAlive &&
                        manager.Run.IsNightActive && NetworkServer.connections.Count==1,"Solo host lost");
                    if (!flow.MoveNext()) { Finish(completed==6?null:"Missing trials"); yield break; }
                }
                catch (Exception ex) { Finish(ex.ToString()); yield break; }
                yield return flow.Current;
            }
        }

        void Finish(string error)
        {
            if (done) return;
            done=true;
            void Clean(Action action)
            {
                try { action(); } catch (Exception ex) { error+=" cleanup "+ex; }
            }
            foreach (var log in logs) Clean(log.Dispose);
            if (owned && player) Clean(()=>player.SetFixtureMovement(false));
            if (cargo && NetworkServer.active) Clean(()=>NetworkServer.Destroy(cargo.gameObject));
            if (truck && truck.Body) Clean(()=>truck.Body.isKinematic=false);
            if (stage) Clean(()=>Destroy(stage));
            if (hosting && manager) Clean(()=>manager.StopHost());
            if (hosting && !NetworkServer.active) NetworkServer.listen=listen;
            Time.captureDeltaTime=delta;
            Application.runInBackground=true;
            if (result!=null) Clean(()=>File.WriteAllText(result,$"{(error==null?"PASS":"FAIL")} {completed}/6 {folder} capture only {label} {error}"));
            if (error!=null) Debug.LogError(error);
            Application.Quit(error==null?0:1);
        }

        BoxCollider Box(string title,Vector3 center,Vector3 size)
        {
            var go=new GameObject(title);
            go.transform.SetParent(stage.transform,false);
            go.transform.position=center;
            var box=go.AddComponent<BoxCollider>();
            box.size=size;
            return box;
        }

        void Park()
        {
            stage=new GameObject("Unload fixture");
            deck=Box("Deck",new Vector3(0,Deck-.25f,0),new Vector3(32,.5f,36));
            catcher=Box("Catch",new Vector3(0,Deck-3.25f,0),new Vector3(60,.5f,60));
            wall=Box("Wall",Vector3.zero,new Vector3(.36f,4,6));
            wall.enabled=false;
            truck.ResetAtBase(Vector3.up*(Deck+6),Quaternion.identity);
            truck.Body.isKinematic=true;
            truck.Body.PublishTransform();
            Physics.SyncTransforms();
            var hull=truck.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger &&
                c.attachedRigidbody==truck.Body).ToArray();
            Check(hull.All(c=>c is SphereCollider || c is BoxCollider),"Unknown truck shape");
            float wheel=hull.OfType<SphereCollider>().Max(c=>truck.Body.position.y-c.bounds.min.y);
            float chassis=hull.OfType<BoxCollider>().Max(c=>truck.Body.position.y-c.bounds.min.y);
            Check(wheel>=chassis && hull.All(c=>c.bounds.max.x<2),"Truck support or ledge clearance");
            parked=Vector3.up*(Deck+wheel);
            truck.Body.position=parked;
            truck.Body.PublishTransform();
            Physics.SyncTransforms();
            Check(Mathf.Abs(hull.Min(c=>c.bounds.min.y)-Deck)<.001f,"Park height");
            Note(F($"truck={V(parked)} wheel={wheel:R} chassis={chassis:R} deck={Deck} catch={catcher.bounds.max.y}"));
        }

        IEnumerator Run()
        {
            var parent=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"UnloadChecks");
            folder=Path.Combine(parent,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
            Directory.CreateDirectory(folder);
            result=Path.Combine(parent,"result.txt");
            File.WriteAllText(result,"RUNNING "+folder);
            states=Log("states","id,revision,bed,hook,claimed,attached,secured,kinematic,accepted,status,x,y,z,com_x,com_y,com_z");
            limbs=Log("limbs","body,x,y,z,qx,qy,qz,qw,vx,vy,vz,wx,wy,wz,kinematic,sleep,radius,ax,ay,az,bx,by,bz");
            hits=Log("overlaps","body,object,ignored,penetrating,depth,nx,ny,nz");
            support=Log("support","body,sample,object,gap,nx,ny,nz");
            yield return null;
            manager=FindAnyObjectByType<PrototypeSessionManager>();
            Check(manager && manager.SaveCheckClosed && manager.mode==NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active,"Offline slotless host required");
            NetworkServer.listen=false;
            hosting=true;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            player=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Check(player && player.InShip && player.isLocalPlayer && player.isServer &&
                NetworkServer.connections.Count==1,"Expected local player");
            manager.BeginOrEndNight(player);
            player.SetFixtureMovement(true);
            owned=true;
            player.StageDragWalk(false,0);
            winch=NetworkServer.spawned.Values.Select(x=>x.GetComponent<PrototypeWinch>()).Single(w=>w);
            truck=winch.GetComponent<PrototypeTruck>();
            Check(truck && winch.netId!=0 && winch.SecuredCount==0 && !winch.Target,"Empty truck required");
            Park();
            foreach (string species in new[]{"Raptor","Compy"})
            foreach (string mode in new[]{"flat","wall","ledge"})
            {
                label=species+"_"+mode;
                var job=Trial(species,mode);
                while (job.MoveNext()) yield return job.Current;
                foreach (var log in logs) log.Flush();
                NetworkServer.Destroy(cargo.gameObject);
                cargo=null;
                wall.enabled=false;
                deck.center=Vector3.zero;
                Physics.SyncTransforms();
                yield return tick;
                yield return tick;
                Check(!winch.Target && !winch.HasHookTargetId && winch.SecuredCount==0,"Winch not pruned");
                completed++;
            }
        }

        IEnumerator Trial(string species,string mode)
        {
            player.RescuePlace(new Vector3(-4,Deck+.1f,0));
            string key=species=="Compy"?"Compsognathus":species;
            var prefab=manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var c) &&
                c.SpeciesKey==key);
            var root=Instantiate(prefab,new Vector3(0,Deck+.08f,-10),Quaternion.identity);
            NetworkServer.Spawn(root);
            cargo=root.GetComponent<PrototypeCarcass>();
            var animal=root.GetComponent<PrototypeHuntTarget>();
            animal.enabled=false;
            var rig=root.GetComponent<PrototypeCreatureRagdoll>();
            var anim=root.GetComponentInChildren<Animator>();
            yield return null;
            yield return end;
            int idle=Animator.StringToHash("Base Layer.Velociraptor_Idle");
            Check(anim.isInitialized && anim.HasState(0,idle) && !animal.IsDead && !cargo.IsLarge &&
                cargo.netId!=0 && !cargo.IsAttached && !cargo.IsSecured,"Idle small cargo");
            anim.Play(idle,0,0);
            for (int i=0;i<26;i++) yield return end;
            var state=anim.GetCurrentAnimatorStateInfo(0);
            Check(!anim.IsInTransition(0) && state.fullPathHash==idle &&
                anim.GetCurrentAnimatorClipInfo(0).Single().clip.name=="Velociraptor_New_Idle","Idle handoff");
            animal.TakeDamage(10000);
            parts=root.GetComponentsInChildren<Rigidbody>();
            Check(animal.IsDead && !anim.enabled && rig.IsActive && parts.Length==15 &&
                parts[0]==cargo.Body && parts.All(b=>!b.isKinematic),"Active ragdoll");
            var solid=root.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger).ToArray();
            Check(solid.Length==15,"Unexpected cargo shapes");
            shapes=parts.Select(b=>solid.Single(c=>c.attachedRigidbody==b)).ToArray();
            int fall=0;
            do { yield return tick; fall++; } while (fall<900 && parts.Any(b=>!b.IsSleeping()));
            Note(F($"{label} id={cargo.netId} idle={state.normalizedTime:R} fall={fall} asleep={parts.Count(b=>b.IsSleeping())}"));
            Check(parts.All(b=>b.IsSleeping()),"Death did not settle");
            Record("sleep",fall);

            Vector3 pickup=truck.WinchPoint.position+Vector3.back*2.4f;
            rig.Relocate(cargo.Body.position+(pickup-cargo.Body.worldCenterOfMass),cargo.Body.rotation);
            player.RescuePlace(pickup+Vector3.back*2);
            Physics.SyncTransforms();
            Record("pickup",0);
            bool hooked=winch.TryAttach(cargo,player.transform);
            Record("hook",0,hooked.ToString());
            Check(hooked && winch.Target==cargo && cargo.IsClaimedBy(winch.netId),"Attach "+winch.Status);
            bool secured=winch.TrySecure();
            Record("secure",0,secured.ToString());
            Check(secured && cargo.IsSecured && cargo.IsClaimedBy(winch.netId) && !winch.Target &&
                winch.SecuredCount==1,"Secure "+winch.Status);
            player.RescuePlace(new Vector3(-3,Deck+.1f,0));
            int first=fixedCount;
            for (int i=1;i<=25;i++)
            {
                yield return tick;
                Check(fixedCount==first+i,"Bed cadence");
                Record("bed",i);
            }
            Vector3 slot=truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f));
            float gap=Vector3.Distance(slot,cargo.Body.worldCenterOfMass);
            Note(F($"{label} slot={V(slot)} gap={gap:R}"));
            Check(gap<.01f && parts.All(b=>b.isKinematic) && cargo.IsClaimedBy(winch.netId) &&
                cargo.IsSecured && Vector3.Distance(player.transform.position,parked)<5,"Bed or player");
            Vector3 destination=truck.transform.TransformPoint(new Vector3(3.5f,.5f,-1));
            Vector3 shift=destination-cargo.Body.position;
            Vector3 projected=cargo.Body.worldCenterOfMass+shift;
            if (mode=="wall")
            {
                wall.transform.position=new Vector3(projected.x,Deck+1.5f,projected.z);
                wall.enabled=true;
            }
            if (mode=="ledge") deck.center=Vector3.left*14;
            Physics.SyncTransforms();
            Note(F($"{label} deck_edge={deck.bounds.max.x:R} wall={wall.enabled} destination={V(destination)} projected_com={V(projected)}"));
            Record("before",0);
            Record("projected",0,"",shift);
            ulong revision=winch.OperationRevision;
            bool accepted=winch.TryOperate((byte)PrototypeWinch.Intent.Unload,revision);
            Record("immediate",0,accepted.ToString());
            first=fixedCount;
            for (int i=1;i<=150;i++)
            {
                yield return tick;
                Check(fixedCount==first+i,"Follow cadence");
                Record("follow",i);
            }
        }

        void Record(string phase,int index,string accepted="",Vector3 shift=default)
        {
            Check(truck.Body.isKinematic && Vector3.Distance(truck.Body.position,parked)<.001f &&
                Quaternion.Angle(truck.Body.rotation,Quaternion.identity)<.1f,"Truck drift");
            string key=$"{label},{phase},{index}";
            var root=cargo.Body;
            states.WriteLine(F($"{key},{cargo.netId},{winch.OperationRevision},{winch.SecuredCount},{winch.HasHookTargetId},{cargo.IsClaimedBy(winch.netId)},{cargo.IsAttached},{cargo.IsSecured},{root.isKinematic},{accepted},{Text(winch.Status)},{V(root.position+shift)},{V(root.worldCenterOfMass+shift)}"));
            for (int i=0;i<parts.Length;i++)
            {
                var b=parts[i];
                var shape=shapes[i];
                Check(shape.enabled && shape.attachedRigidbody==b,"Lost hull");
                var t=shape.transform;
                // Transform interpolation may lag Relocate. Reconstruct each collider
                // from its local offset and current physics body, including Root_M.
                Quaternion deltaPose=b.rotation*Quaternion.Inverse(b.transform.rotation);
                Quaternion rotation=deltaPose*t.rotation;
                Vector3 position=b.position+shift+deltaPose*(t.position-b.transform.position);
                Vector3 scale=t.lossyScale;
                float s=Mathf.Abs(scale.x);
                Check(s>0 && Mathf.Abs(Mathf.Abs(scale.y)-s)<.001f && Mathf.Abs(Mathf.Abs(scale.z)-s)<.001f,"Hull scale");
                Vector3 local,half=Vector3.zero;
                float radius;
                if (shape is CapsuleCollider capsule)
                {
                    local=capsule.center;
                    radius=capsule.radius*s;
                    half[capsule.direction]=Mathf.Max(0,capsule.height*s*.5f-radius);
                }
                else if (shape is SphereCollider sphere)
                {
                    local=sphere.center;
                    radius=sphere.radius*s;
                }
                else throw new InvalidOperationException("Unexpected hull "+shape.name);
                Vector3 center=position+rotation*Vector3.Scale(local,scale);
                Vector3 a=center-rotation*half,bp=center+rotation*half;
                string row=key+","+b.name;
                limbs.WriteLine(F($"{row},{V(b.position+shift)},{Q(b.rotation)},{V(b.linearVelocity)},{V(b.angularVelocity)},{b.isKinematic},{b.IsSleeping()},{radius:R},{V(a)},{V(bp)}"));
                var nearby=half==Vector3.zero?
                    Physics.OverlapSphere(center,radius,~0,QueryTriggerInteraction.Ignore):
                    Physics.OverlapCapsule(a,bp,radius,~0,QueryTriggerInteraction.Ignore);
                foreach (var other in nearby)
                {
                    if (other.transform.IsChildOf(cargo.transform)) continue;
                    bool penetrates=Physics.ComputePenetration(shape,position,rotation,other,
                        other.transform.position,other.transform.rotation,out var normal,out float depth);
                    hits.WriteLine(F($"{row},{PathOf(other)},{Physics.GetIgnoreCollision(shape,other)},{penetrates},{(penetrates?depth:0):R},{V(penetrates?normal:Vector3.zero)}"));
                }
                Probe(row,"a",a,radius);
                Probe(row,"center",center,radius);
                Probe(row,"b",bp,radius);
            }
        }

        void Probe(string row,string sample,Vector3 point,float radius)
        {
            // Start above all constructed solids so a penetration yields a signed
            // gap. The wall top is recorded separately from the supporting deck.
            var origin=new Vector3(point.x,Mathf.Max(Deck+6,point.y+1),point.z);
            var hit=Physics.RaycastAll(origin,Vector3.down,origin.y-(Deck-5),~0,QueryTriggerInteraction.Ignore)
                .Where(h=>!h.collider.transform.IsChildOf(cargo.transform))
                .OrderBy(h=>h.distance).FirstOrDefault();
            if (!hit.collider) support.WriteLine($"{row},{sample},none,,,,");
            else support.WriteLine(F($"{row},{sample},{PathOf(hit.collider)},{point.y-radius-hit.point.y:R},{V(hit.normal)}"));
        }
    }
}
#endif
