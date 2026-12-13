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
        public float height = 2, radius;
        public static bool pinned;
        public void Move(Vector3 v)
        {
            if (pinned)
                return;
            v.y = 0;
            transform.position += v;
        }
    }

    public class Physics
    {
        public const int DefaultRaycastLayers = 0;
        public static bool blocked, noGround, blockPositive;
        public static float occupiedX;
        private static readonly Collider Ground=new();
        public static int RaycastNonAlloc(Vector3 p,Vector3 d,RaycastHit[] hits,float range,int mask,int q)
        {
            if (noGround || (blockPositive && p.x>0)) return 0;
            hits[0]=new RaycastHit { collider=Ground, point=new Vector3(p.x,0,p.z),
                normal=Vector3.up, distance=p.y };
            return 1;
        }
        public static int OverlapCapsuleNonAlloc(Vector3 low,Vector3 high,float radius,Collider[] hits,int mask,int q)
        {
            if (low.x!=occupiedX) return 0;
            hits[0]=Ground;
            return 1;
        }
        public static bool Linecast(Vector3 a, Vector3 b, out Hit hit, int mask, int q)
        {
            hit = new Hit();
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
        public static Quaternion Euler(float a, float b, float c) => default;
        public static Quaternion LookRotation(Vector3 d) => new()
        {
            dir = d.normalized
        };
        public static Quaternion RotateTowards(Quaternion a, Quaternion b, float c) => b;
        public static Vector3 operator *(Quaternion q, Vector3 v) => v;
    }
}

namespace ClawCanopy.Prototype
{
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
            meals++;
            return true;
        }
    }

    class PrototypeHuntTarget
    {
        public uint netId;
        public bool IsDead;
        public Transform transform = new();
        public PrototypeCarcass cargo;
        public Wildlife animal;
        public static implicit operator bool (PrototypeHuntTarget t) => t != null;
        public void AnimalAttack()
        {
        }

        public void WildBite(float d)
        {
            if (d >= 60)
                IsDead = cargo.Edible = true;
        }

        public PrototypeHuntTarget(bool big, float x, float hunger, string species = null)
        {
            netId = big ? 1u : 2u;
            transform.position = new(x, 0, 30);
            transform.rotation = Quaternion.LookRotation(new Vector3(1, 0, 0));
            cargo = new()
            {
                SpeciesKey = species ?? (big ? "TRex" : "Compsognathus"),
                BodyLengthMetres = big ? 12 : 1,
                IsLarge = big
            };
            animal = new(this, cargo, new CharacterController() { transform = transform, radius = big ? 1.2f : .11f });
            animal.ProbeNeeds(hunger, .1f);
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
