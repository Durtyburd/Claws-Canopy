// test_controls.py supplies the entire crew carry partial, InteractionRay,
// OnStopServer, ReceiveImpact and eligibility properties. Supply network IDs,
// poses and physics hits here. No transport, controller or ragdoll simulation.
using System;
using System.Collections.Generic;

namespace ClawCanopy.Prototype.CrewFixture
{
    class SyncVarAttribute : Attribute {}
    public class ServerBehaviour { public virtual void OnStopServer() {} }

    public sealed partial class PrototypePlayer : ServerBehaviour
    {
        public static implicit operator bool(PrototypePlayer p) => p != null;
        static readonly List<PrototypePlayer> Players = new(), ViewRoster = new();
        static class NetworkClient
        {
            public static readonly Dictionary<uint,PrototypePlayer> spawned = new();
        }
        T GetComponent<T>() where T : class => this as T;
        uint netId;
        bool isServer = true, isLocalPlayer = true, _waitingForDeployment, Seated, debugFlight, IsDragging;
        float health = 100;
        bool low=false;
        bool DevelopmentCheatsEnabled => false;
        bool debugInvulnerable => false;
        int truckId => 0;
        class Truck
        {
            public static implicit operator bool(Truck truck) => truck != null;
            public void TakeDamage(float damage) {}
        }
        Truck _truck;
        void CancelDragging(string message) {}
        // This isolated carry fixture has no active attacker.
        object _rearSource => null;
        void ClearRear(object source) {}
        void LeaveTruck(bool force) {}

        public record struct Vector3(float x, float y, float z)
        {
            public static Vector3 up => new(0,1,0);
            public static Vector3 forward => new(0,0,1);
            public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
            public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
            public static Vector3 operator *(Vector3 a, float k) => new(a.x*k,a.y*k,a.z*k);
            public static Vector3 operator /(Vector3 a, float k) => a*(1/k);
            public static float Dot(Vector3 a, Vector3 b) => a.x*b.x + a.y*b.y + a.z*b.z;
            public float sqrMagnitude => Dot(this,this);
            public float magnitude => MathF.Sqrt(sqrMagnitude);
            public static Vector3 ClampMagnitude(Vector3 v, float max) => v.magnitude > max ? v/v.magnitude*max : v;
        }
        // Static checks face +Z. Turn checks keep render and server aim separate.
        float _serverPitch, _serverYaw;
        static class Quaternion
        {
            public static Rotation Euler(float x,float y,float z) => new(x,y);
        }
        record struct Rotation(float pitch,float yaw)
        {
            public static Vector3 operator *(Rotation q, Vector3 v)
            {
                if (v!=Vector3.forward) throw new Exception("expected forward aim");
                float p=q.pitch*MathF.PI/180, y=q.yaw*MathF.PI/180;
                return new(MathF.Sin(y)*MathF.Cos(p),-MathF.Sin(p),MathF.Cos(y)*MathF.Cos(p));
            }
        }
        Vector3 _impact, position;
        Rotation rotation;
        Vector3 forward => rotation*Vector3.forward;
        PrototypePlayer transform => this;
        PrototypePlayer _camera;
        internal class Collider
        {
            readonly object owner;
            public string name;
            public Collider(object p,string label="") { owner=p; name=label; }
            public static implicit operator bool(Collider c) => c != null;
            public Collider transform => this;
            public bool IsChildOf(PrototypePlayer p) => owner == p;
            public T GetComponentInParent<T>() where T : class => owner as T;
        }
        internal record struct RaycastHit(Collider collider, float distance);
        internal enum QueryTriggerInteraction { Ignore }
        PrototypePlayer Physics => this;
        RaycastHit[] hits = Array.Empty<RaycastHit>();
        bool obstructSideRay;
        int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] buffer, float range,
                            int mask, QueryTriggerInteraction triggers)
        {
            if (obstructSideRay && direction.x > 0)
            {
                buffer[0] = new RaycastHit(new Collider(null),.5f);
                return 1;
            }
            int count = 0;
            if (turnScene && direction.x<.99f) return 0;
            foreach (var hit in hits)
                if (hit.distance <= range && count < buffer.Length) buffer[count++] = hit;
            return count;
        }

        static PrototypePlayer Spawn(uint id, Vector3 point, bool dead = false)
        {
            var p = new PrototypePlayer { netId = id, position = point, health = dead ? 0 : 100 };
            Players.Add(p);
            ViewRoster.Add(p);
            NetworkClient.spawned.Add(id,p);
            return p;
        }

        internal static void CheckCarry(string mode)
        {
            void Require(bool ok,string reason)
            {
                if (!ok) throw new Exception(mode + " / " + reason);
            }
            var actor = Spawn(1,default);
            actor._camera = new PrototypePlayer { position = Vector3.up * actor.EyeHeight };
            // Place the fallback aim point (root + 0.5 m) level with the eye.
            Vector3 At(float z,float x=0) => new(x,actor.EyeHeight-.5f,z);
            var body = Spawn(2,At(2),true);
            bool Linked() => actor.CarryingCrew && body.IsCarriedByCrew && body.CrewCarrier == actor;
            bool Clear() => !actor.CarryingCrew && !body.IsCarriedByCrew &&
                            actor._crewPartner == null && body._crewPartner == null;
            void Denied(string reason)
            {
                Require(!actor.AimedCrewBody() && !actor.TryCrewUse() && Clear(),reason);
            }
            switch (mode)
            {
                case "collider":
                    // Offset the root outside fallback tolerance so only the ray can select it.
                    body.position = At(4,1);
                    actor.hits = new[]{new RaycastHit(new Collider(body),4.001f)};
                    Denied("accepted collider beyond four metres");
                    actor.hits = new[]{new RaycastHit(new Collider(body),4),new RaycastHit(new Collider(actor),.1f)};
                    break;
                case "fallback":
                    body.position = At(4.001f);
                    Denied("accepted fallback beyond four metres");
                    body.position = At(4,.1f);
                    Denied("used projected distance instead of eye distance");
                    body.position = At(4);
                    break;
                case "aim":
                    body.position = At(-1);
                    Denied("behind eye");
                    body.position = At(2,.651f);
                    Denied("outside aim radius");
                    body.position = At(2,.65f);
                    var nearer = Spawn(3,At(1),true);
                    Require(actor.AimedCrewBody() == nearer,"nearest valid fallback");
                    nearer.health = 100;
                    break;
                case "blocked":
                    actor.hits = new[]{new RaycastHit(new Collider(body),2),new RaycastHit(new Collider(null),1)};
                    Denied("through wall");
                    actor.hits = new RaycastHit[actor._dragPathHits.Length];
                    Array.Fill(actor.hits,new RaycastHit(new Collider(actor),.1f));
                    Denied("saturated buffer treated as clear");
                    actor.hits = Array.Empty<RaycastHit>();
                    body.position = At(2,.3f);
                    actor.obstructSideRay = true;
                    Denied("blocked fallback line of sight");
                    actor.obstructSideRay = false;
                    break;
                case "eligibility":
                    body.health = 1;
                    Denied("live teammate");
                    body.health = 0;
                    body._waitingForDeployment = true;
                    Denied("waiting spectator");
                    body._waitingForDeployment = false;
                    actor.Seated = true;
                    Denied("seated carrier");
                    actor.Seated = false;
                    actor._truck = new Truck();
                    Denied("truck driver");
                    actor._truck = null;
                    actor.debugFlight = true;
                    Denied("flying carrier");
                    actor.debugFlight = false;
                    actor.IsDragging = true;
                    Denied("carrier dragging cargo");
                    actor.IsDragging = false;
                    actor.isServer = false;
                    Require(actor.AimedCrewBody() == body && !actor.TryCrewUse() && Clear(),"client authority");
                    actor.isServer = true;
                    break;
            }
            Require(actor.AimedCrewBody() == body && actor.TryCrewUse() && Linked(),"pickup failed");
            Require(body.position == actor.position,"initial root alignment");
            actor.position = new Vector3(2,1,4);
            actor.TickCrewCarry();
            body.TickCrewCarry();
            Require(Linked() && body.position == actor.position,"carry follow");
            switch (mode)
            {
                case "claim":
                    var second = Spawn(3,actor.position - Vector3.forward*2);
                    second.hits = new[]{new RaycastHit(new Collider(body),2)};
                    Require(!second.TryCrewUse() && !second.CarryingCrew && Linked(),"second claimant stole body");
                    Require(actor.TryCrewUse() && Clear(),"first carrier drop");
                    Require(second.TryCrewUse() && body.CrewCarrier == second,"claim after release");
                    second.ClearCrewCarry();
                    Require(Clear() && !second.CarryingCrew,"second release");
                    return;
                case "carrier-disconnect":
                case "body-disconnect":
                    var gone = mode == "carrier-disconnect" ? actor : body;
                    NetworkClient.spawned.Remove(gone.netId);
                    gone.OnStopServer();
                    Require(Clear() && !Players.Contains(gone),"disconnect left stale link");
                    var replacement = Spawn(4,gone.position);
                    Require(!replacement.CarryingCrew && !replacement.IsCarriedByCrew,"reconnect inherited carry");
                    return;
                case "death":
                    actor.ReceiveImpact(1,default);
                    Require(Linked(),"nonlethal impact dropped body");
                    actor.ReceiveImpact(100,default);
                    Require(!actor.IsAlive && Clear(),"death did not immediately clear both links");
                    return;
                case "tick-death":
                    actor.health = 0;
                    body.TickCrewCarry();
                    Require(Clear(),"carried endpoint failed to notice dead carrier");
                    return;
            }
            actor.position = new Vector3(3,1,5);
            Require(actor.TryCrewUse() && Clear() && body.position == actor.position,"drop at current feet");
            var dropped = body.position;
            actor.position = default;
            actor.TickCrewCarry();
            Require(body.position == dropped,"released body followed carrier");
        }
    }
}
