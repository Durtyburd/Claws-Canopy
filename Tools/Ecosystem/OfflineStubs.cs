// Minimal substitutes for straight-line host decisions only. No Unity or Mirror runtime.
// Stage fixed sites and freeze translation separately from rejecting steering probes.
using System;
using UnityEngine;

namespace UnityEngine
{
    public static class Time
    {
        public static int frameCount;
        public static float time;
    }

    public static class Debug
    {
        public const bool isDebugBuild = true;
    }

    // No scene is loaded. The tests seed the actual forest index through its
    // private Index method and return level ground except where explicitly blocked.
    public enum FindObjectsSortMode { None }
    public class Object
    {
        public static T[] FindObjectsByType<T>(FindObjectsSortMode mode) => Array.Empty<T>();
        public static implicit operator bool(Object instance) => instance!=null;
    }

    public class GameObject : Object
    {
        public static GameObject Find(string name) => null;
        public T GetComponent<T>() => default;
    }

    public class Collider : Object { public Transform transform=new(); }
    public class Mesh { public Vector3[] vertices=Array.Empty<Vector3>(); }
    public class MeshCollider : Collider
    {
        public Mesh sharedMesh=new();
        public bool Raycast(Ray ray,out RaycastHit hit,float range) { hit=default; return false; }
    }
    public struct Ray { public Ray(Vector3 start,Vector3 direction) {} }
    public struct RaycastHit
    {
        public Collider collider;
        public Transform transform => collider.transform;
        public bool rigidbody => false;
        public float distance;
        public Vector3 point, normal;
    }
    public class Transform : Object
    {
        public Vector3 TransformPoint(Vector3 point) => point;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 forward => rotation.dir;

        public bool IsChildOf(Transform other) => false;
    }

    public class CharacterController : Collider
    {
        public bool enabled = true;
        public float height = 2, radius, skinWidth=.015f;
        public static bool pinned;
        public static bool bounded;
        public bool immobilized;
        public void Move(Vector3 v)
        {
            if (pinned || immobilized)
                return;
            v.y = 0;
            var next=transform.position+v;
            if (!bounded || Physics.InBounds(next))
            {
                if (Physics.groundPoint!=null) next.y=Physics.groundPoint(next).y+skinWidth;
                transform.position=next;
            }
        }
    }

    public class Physics
    {
        public const int DefaultRaycastLayers = 0;
        public static bool blocked, noGround, blockPositive, openRiver;
        // Geometry fixtures can replace the flat plane without changing ForestHabitat.
        public static Func<Vector3, Vector3> groundPoint;
        public static Vector3 groundNormal=Vector3.up;
        public static Func<Vector3,float,bool> overhead;
        public static long rays, overlaps, lines;
        public static Func<Vector3,Vector3> normalAt;
        public static bool InBounds(Vector3 p) => Math.Abs(p.x)<=141 && p.z>=-22 && p.z<=163 &&
            (openRiver || Math.Abs(p.z-70)>=1);
        private static readonly Hit obstruction=new();
        public static float occupiedX;
        private static readonly Collider Ground=new();
        public static int RaycastNonAlloc(Vector3 p,Vector3 d,RaycastHit[] hits,float range,int mask,int q)
        {
            rays++;
            if ((CharacterController.bounded && !InBounds(p)) || noGround || (blockPositive && p.x>0)) return 0;
            hits[0]=new RaycastHit { collider=Ground, point=groundPoint==null ? new Vector3(p.x,0,p.z) : groundPoint(p),
                normal=normalAt==null ? groundNormal : normalAt(p), distance=p.y };
            return 1;
        }
        public static int OverlapCapsuleNonAlloc(Vector3 low,Vector3 high,float radius,Collider[] hits,int mask,int q)
        {
            overlaps++;
            if (low.x!=occupiedX && !(overhead?.Invoke(high,radius) ?? false)) return 0;
            hits[0]=Ground;
            return 1;
        }
        public static bool Linecast(Vector3 a, Vector3 b, out Hit hit, int mask, int q)
        {
            lines++;
            hit = obstruction;
            return blocked;
        }
    }

    public class Hit
    {
        public Transform transform = new();
    }

    public class QueryTriggerInteraction
    {
        public const int Ignore = 0;
    }

    public class Mathf
    {
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static int CeilToInt(float a)=>(int)Math.Ceiling(a);
        public static float Abs(float a)=>Math.Abs(a);
        public static float Sign(float a)=>Math.Sign(a);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
        public static float Clamp01(float v) => Clamp(v, 0, 1);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float MoveTowards(float v, float t, float d) => v + Clamp(t - v, -d, d);
    }

    public record struct Vector2Int(int x, int z)
    {
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new(a.x + b.x, a.z + b.z);
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static Vector3 forward => new(0,0,1);
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 down => new(0, -1, 0);
        public static Vector3 zero => default;
        public float sqrMagnitude => Dot(this, this);
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude < .00001f ? zero : this * (1 / magnitude);

        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => a + b * (-1);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
        public override bool Equals(object obj) => obj is Vector3 other && this == other;
        public override int GetHashCode() => 0;
        public static bool operator ==(Vector3 a, Vector3 b) => Distance(a, b) < .00001f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
    }

    public struct Quaternion
    {
        public Vector3 dir;
        // Production steering uses only yaw on a flat XZ plane.
        public static Quaternion Euler(float a, float b, float c)
        {
            float angle=b*MathF.PI/180;
            return new Quaternion { dir=new Vector3(MathF.Sin(angle),0,MathF.Cos(angle)) };
        }
        public static Quaternion LookRotation(Vector3 d) => new()
        {
            dir = d.normalized
        };
        public static Quaternion RotateTowards(Quaternion a, Quaternion b, float c)
        {
            float angle=MathF.Atan2(a.dir.z*b.dir.x-a.dir.x*b.dir.z,Vector3.Dot(a.dir,b.dir))*180/MathF.PI;
            return MathF.Abs(angle)<=c ? b : LookRotation(Euler(0,Math.Clamp(angle,-c,c),0)*a.dir);
        }
        public static Vector3 operator *(Quaternion q, Vector3 v) =>
            new(q.dir.z*v.x+q.dir.x*v.z,v.y,q.dir.z*v.z-q.dir.x*v.x);
    }
}

namespace ClawCanopy.Prototype
{
    // Clear air by default for the historical night benchmark. Host fixtures
    // inject finite-segment transmission and a candidate destination separately.
    internal static class ForestFog
    {
        internal static Func<Vector3,Vector3,float> sample=null;
        internal static Vector3? shelter=null;
        internal static int searches;
        internal static float Transmission(Vector3 from,Vector3 to)=>sample?.Invoke(from,to) ?? 1f;
        internal static bool TryShelter(Vector3 feet,Vector3 observerEye,CharacterController motor,float sightHeight,out Vector3 goal)
        {
            searches++;
            goal=shelter ?? feet;
            return shelter.HasValue;
        }
    }

    class PrototypePlayer
    {
        public static bool DevelopmentCheatsEnabled = true;
    }

    class ForestMeadow
    {
        public string name="";
        public Cell[] cells=Array.Empty<Cell>();
        public class Cell { public Vector3[] sites=Array.Empty<Vector3>(); }
    }

    class PrototypeCarcass
    {
        public string SpeciesKey;
        public bool IsLarge, Edible, IsDelivered = false;
        public float BodyLengthMetres;
        public int meals;
        public bool TryFeed()
        {
            if (!Edible) return false;
            meals++;
            if (meals>=4) Edible=false;
            return true;
        }
    }

    class PrototypeHuntTarget
    {
        public uint netId;
        public bool IsDead;
        public float health=60;
        public CharacterController motor;
        public Transform transform = new();
        public PrototypeCarcass cargo;
        public Wildlife animal;
        public static implicit operator bool (PrototypeHuntTarget t) => t != null;
        public void AnimalAttack()
        {
        }

        public void WildBite(float d)
        {
            if (IsDead) return;
            health-=d;
            if (health <= 0)
                IsDead = cargo.Edible = true;
        }

        public PrototypeHuntTarget(bool big, float x, float hunger, string species = null,
            uint id=0, float length=0, float radius=0, float height=2)
        {
            netId = id!=0 ? id : big ? 1u : 2u;
            transform.position = new(x, 0, 30);
            transform.rotation = Quaternion.LookRotation(new Vector3(1, 0, 0));
            cargo = new()
            {
                SpeciesKey = species ?? (big ? "TRex" : "Compsognathus"),
                BodyLengthMetres = length>0 ? length : big ? 12 : 1,
                IsLarge = big
            };
            motor=new CharacterController { transform=transform, radius=radius>0 ? radius : big ? 1.2f : .11f, height=height };
            animal=new(this,cargo,motor);
            if (float.IsFinite(hunger)) animal.ProbeNeeds(hunger,.1f);
        }

        public void Step(float dt)
        {
            if (!IsDead)
            {
                animal.Age(dt);
                animal.Move(dt);
            }
        }
    }
}
