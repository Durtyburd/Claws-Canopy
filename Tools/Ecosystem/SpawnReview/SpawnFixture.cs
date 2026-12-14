// Used in memory by test_spawn.py. No Unity, Mirror, or asset loading.
using System;
using System.Collections.Generic;
using System.Linq;

public class SpawnFixture
{
    record struct Vector3(float x, float y, float z)
    {
        public static Vector3 up => new(0,1,0);
        public static Vector3 down => new(0,-1,0);
        public static Vector3 forward => new(0,0,1);
        public float sqrMagnitude => x*x+y*y+z*z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);
    }
    record struct Quaternion(float yaw)
    {
        public static Quaternion Euler(float x,float y,float z)=>new(y);
        public static Vector3 operator *(Quaternion q,Vector3 forward)
        {
            float a=q.yaw*MathF.PI/180;
            return new(MathF.Sin(a),0,MathF.Cos(a));
        }
    }
    static class Mathf
    {
        public static float Max(params float[] values)=>values.Max();
        public static float Abs(float value)=>MathF.Abs(value);
    }
    record CharacterController(float height,float radius);
    record PrototypeCarcass(Vector3 FittedDimensionsMetres);
    class GameObject
    {
        public Vector3 position;
        public GameObject transform=>this;
        public CharacterController motor;
        public PrototypeCarcass cargo;
        public T GetComponent<T>() where T:class => (motor as T) ?? (cargo as T);
        public static implicit operator bool(GameObject obj)=>obj!=null;
    }
    enum QueryTriggerInteraction { Ignore }
    record Collider(string name);
    record Hit(Vector3 point,Vector3 normal,Collider collider);
    static class Physics
    {
        public static int rays,capsules;
        public static Func<Vector3,string> obstacle;
        public static bool Raycast(Vector3 p,Vector3 dir,out Hit hit,float distance,int mask,QueryTriggerInteraction triggers)
        {
            rays++;
            string o=obstacle(p);
            hit=new(new(p.x,1,p.z),new(0,o=="steep"?.89f:1,0),
                new(o=="roof"?"shed":"North shaped forest terrain"));
            return o!="missing";
        }
        public static bool CheckCapsule(Vector3 bottom,Vector3 top,float radius,int mask,QueryTriggerInteraction triggers)
        {
            capsules++;
            Check(MathF.Abs(radius-expectedRadius)<.001f &&
                  MathF.Abs(bottom.y-1.08f-radius)<.001f &&
                  MathF.Abs(top.y-bottom.y-expectedHeight)<.001f,"capsule dimensions");
            return obstacle(bottom)=="blocked";
        }
    }
    static class ForestHabitat
    {
        public static int strides;
        public static Vector3? previous;
        public static bool CanStep(Vector3 at,Vector3 end,CharacterController motor)
        {
            strides++;
            string o=Physics.obstacle(at);
            var d=end-at;
            if(previous is Vector3 f)
            {
                previous=null;
                Check(d.x*f.x+d.z*f.z<0 && Math.Abs(MathF.Sqrt(d.sqrMagnitude)-rear)<.001f,"rear extent");
                return o!="rear";
            }
            Check(Math.Abs(MathF.Sqrt(d.sqrMagnitude)-front)<.001f,"front extent");
            if(o=="front") return false;
            previous=d;
            return true;
        }
    }

    readonly List<GameObject> _spawnedTargets=new();
    readonly Random _nightRandom=new(189);
    static readonly Vector3 fallback=new(-39,0,39);
    static readonly GameObject compy=new(){motor=new(.43246284f,.11f),cargo=new(new(.29156f,.43246f,1))};
    void SpawnTarget(GameObject prefab,Vector3 at,Quaternion? facing=null) =>
        _spawnedTargets.Add(new(){position=at,motor=prefab.motor,cargo=prefab.cargo});
    static float front=1,rear=.5f,expectedRadius=.55f,expectedHeight=.43246284f;
    static readonly Vector3[] offsets =
        (from x in new[]{0,-5,5,-10,10} from z in new[]{0,-5,5,-10,10}
         orderby x*x+z*z select new Vector3(x,0,z)).ToArray();
    int probes,recovered,lostHomes,omitted,skipped;
    // PRODUCTION
    static SpawnFixture Setup(Func<Vector3,string> obstacle)
    {
        Physics.obstacle=obstacle;
        ForestHabitat.previous=null;
        Physics.rays=Physics.capsules=ForestHabitat.strides=0;
        return new();
    }
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
    }
    public static void Run()
    {
        var blocked=Setup(_=>"blocked");
        blocked.SpawnForest(compy,fallback,5);
        Check(blocked._spawnedTargets.Count==1 && blocked._spawnedTargets[0].position==fallback &&
              Physics.capsules>0,"expected unchecked leader and four missing followers");
        Console.WriteLine($"Baseline obstructed: 1/5, unchecked {fallback}, rays={Physics.rays}, capsules={Physics.capsules}");
        var isolated=Setup(_=>Physics.rays==1?"clear":"blocked");
        isolated.SpawnForest(compy,fallback,5);
        Check(isolated._spawnedTargets.Count==1 && isolated._spawnedTargets[0].position.y==1.08f &&
              ForestHabitat.strides==2 && Physics.rays>400,"expected safe leader and four missing followers");
        Console.WriteLine($"Baseline isolated: 1/5, valid leader, rays={Physics.rays}, capsules={Physics.capsules}");
        var allBlocked=Setup(_=>"blocked");
        allBlocked.Relocate(compy,fallback,5);
        Check(allBlocked.probes==25 && allBlocked.lostHomes==1 && allBlocked.skipped==4 &&
            allBlocked.omitted==0 && allBlocked._spawnedTargets.Count==0,"fail closed");
        Console.WriteLine($"Blocked trial: lost homes=1, skipped dependents=4, rays={Physics.rays}, capsules={Physics.capsules}");
        var stranded=Setup(_=>Physics.rays==1?"clear":"blocked");
        stranded.Relocate(compy,fallback,5);
        Check(stranded.probes==100 && stranded.omitted==4 && stranded.lostHomes==0 &&
            stranded._spawnedTargets.Count==1,"count omissions");
        Console.WriteLine($"Isolated trial: omitted=4, rays={Physics.rays}, capsules={Physics.capsules}");

        // Integer normal draws cannot reach this fractional test island.
        var anchor=new Vector3(-60.25f,0,40);
        bool Island(Vector3 p)=>p.x!=MathF.Truncate(p.x);
        foreach(string fail in new[]{"blocked","steep","roof","missing","front","rear"})
        {
            var denied=Setup(p=>Island(p)?fail:"blocked");
            denied.Relocate(compy,anchor,5);
            Check(denied.probes==25 && denied.lostHomes==1 && !denied._spawnedTargets.Any(),fail);
            if(fail=="front" || fail=="rear")
                Check(ForestHabitat.strides==(fail=="front"?25:50),"travel probes");
        }
        // Occupied by another animal, even though the physics stub is clear.
        var occupied=Setup(p=>Island(p)?"clear":"blocked");
        occupied.SpawnTarget(compy,anchor);
        occupied.Relocate(compy,anchor,5);
        Check(occupied.lostHomes==1 && occupied._spawnedTargets.Count==1,"24 m home clearance");
        foreach(var p in new[]{new Vector3(0.25f,0,10),new Vector3(-60.25f,0,69),
                                new Vector3(-60.25f,0,71),new Vector3(129.25f,0,30)})
        {
            var invalid=Setup(q=>Island(q)?"clear":"blocked");
            invalid.Relocate(compy,p);
            Check(invalid.lostHomes==1 && invalid.probes==25,"camp, river or X bounds");
        }

        // Reject center. Accept only five sites in a 20 x 10 m rectangle.
        // Dimensions from the six forest target prefabs at 04f8297.
        var species = new[]{
            ("Compy",.29156017f,.43246284f,1f,.11f,5),
            ("Pachy",1.9197755f,1.7084844f,3f,.45f,2),
            ("Para",2.2720118f,3.5752115f,9f,.68160355f,3),
            ("Raptor",1.050879f,1.4970057f,2.9999998f,.4203516f,1),
            ("Iguanodon",2.9547582f,4.3640556f,9.999999f,.75f,1),
            ("Rex",5.0017757f,5.6593394f,12f,1.2f,1)};
        foreach(var (name,width,height,length,radius,count) in species)
        {
            front=Math.Max(1,length*.5f);
            rear=Math.Max(.5f,length*.45f);
            expectedRadius=Math.Max(.55f,Math.Max(radius,width/2));
            expectedHeight=height;
            var prefab=new GameObject{motor=new(height,radius),cargo=new(new(width,height,length))};
            if(name=="Para")
            {
                // Rex is 24.04 m from home and 9.90 m from the sole follower site.
                // The 10.71 m mixed-species rule rejects that follower.
                var mixed=Setup(p=>p.x==anchor.x && p.z==anchor.z ||
                    p.x==anchor.x+10 && p.z==anchor.z+10 ? "clear":"blocked");
                mixed.SpawnTarget(new GameObject{cargo=new(new(5,5,12))},anchor+new Vector3(17,0,17));
                mixed.Relocate(prefab,anchor,2);
                Check(mixed.recovered==1 && mixed.omitted==1 && mixed._spawnedTargets.Count==2 &&
                      mixed.probes==26,"mixed species follower clearance");
            }
            foreach(float z in new[]{40,105})
            {
                var home=new Vector3(-60.25f,0,z);
                string Sparse(Vector3 p)
                {
                    float dx=p.x-home.x,dz=p.z-home.z;
                    return Island(p) && (dx==0 && dz==10 || MathF.Abs(dx)==10 && (dz==10 || dz==0))
                        ?"clear":"blocked";
                }
                var test=Setup(Sparse);
                test.Relocate(prefab,home,count);
                var group=test._spawnedTargets;
                Check(group.Count==count && test.recovered>=1 && test.probes<=25*count &&
                      test.lostHomes+test.omitted+test.skipped==0,name+" incomplete");
                foreach(var animal in group)
                {
                    var p=animal.position;
                    var delta=p-group[0].position;
                    Check(p.y==1.08f && Sparse(p)=="clear" && (p.z-70)*(z-70)>0 &&
                          Math.Abs(delta.x)<=10 && Math.Abs(delta.z)<=10,name+" invalid site");
                    foreach(var other in group.Where(o=>o!=animal))
                        Check((p-other.position).sqrMagnitude>=MathF.Pow(Math.Max(2,length*1.02f),2),name+" gap");
                }
                Console.WriteLine($"{name} z={z}: {count}/{count}, rescues={test.recovered}, probes={test.probes}");
            }
        }
        front=1; rear=.5f; expectedRadius=.55f; expectedHeight=.43246284f;
        var normal=Setup(_=>"clear");
        normal.SpawnForest(compy,fallback,5);
        var same=Setup(_=>"clear");
        same.Relocate(compy,fallback,5);
        Check(same.probes==0 && same._spawnedTargets.Count==5 &&
             same._spawnedTargets.Select(a=>a.position).SequenceEqual(normal._spawnedTargets.Select(a=>a.position)) &&
             same._nightRandom.Next()==normal._nightRandom.Next(),"ordinary placement or RNG changed");
        Console.WriteLine("PASS relocation");
    }
}
