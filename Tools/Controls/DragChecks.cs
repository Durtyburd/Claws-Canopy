// test_controls.py supplies the actual server drag methods and distance constants.
// A player aims at a scripted target along one horizontal axis. The ray hit,
// claim store and clock are fixtures. No Unity physics or network transport runs.
using System;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    partial class DragHost : JumpState
    {
        bool isServer => true;
        public bool IsAlive = true, Seated;
        int truckId => _truck != null ? 1 : 0;
        bool _gripLatched;
        const uint DragClaimId = 7;
        const float EyeHeight = 1.65f;
        bool _dragHeld, _dragSuppressedUntilRelease;
        float _nextDragAttempt;
        uint _draggedCarcassNetId;
        string _dragStatus;
        PrototypeCarcass _draggedCarcass;
        DragHost transform => this;
        Vector3 position => default;

        internal record struct Vector3(float x, float y, float z)
        {
            public Vector3(float height,float distance) : this(0,height,distance) {}
            public float magnitude => MathF.Sqrt(sqrMagnitude);
            public static Vector3 ClampMagnitude(Vector3 v,float limit) =>
                v.magnitude>limit ? v*(limit/v.magnitude) : v;
            public float sqrMagnitude => x*x + y*y + z*z;
            public static Vector3 ProjectOnPlane(Vector3 delta, Vector3 normal) =>
                normal == up ? new(delta.x,0,delta.z) : throw new Exception("expected horizontal pull");
            public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
            public static Vector3 up => new(1, 0);
            public static Vector3 zero => default;
            public static Vector3 forward => new(0, 1);
            public static Vector3 operator *(Vector3 v, float s) => new(v.x*s,v.y*s,v.z*s);
            public static Vector3 operator *(float s, Vector3 v) => v*s;
            public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
            public static float Distance(Vector3 a, Vector3 b) => (a-b).magnitude;
        }

        record struct Quaternion(float pitch, float yaw, float roll)
        {
            public static Quaternion Euler(float x,float y,float z) => new(x,y,z);
            public static Vector3 operator *(Quaternion q, Vector3 v)
            {
                if (v == Vector3.zero) return Vector3.zero;
                if (v != Vector3.forward || q.roll != 0) throw new Exception("expected forward look");
                float p = q.pitch / Mathf.Rad2Deg, a = q.yaw / Mathf.Rad2Deg;
                return new(MathF.Sin(a)*MathF.Cos(p),-MathF.Sin(p),MathF.Cos(a)*MathF.Cos(p));
            }
        }
        internal enum QueryTriggerInteraction { Ignore }
        internal record struct RaycastHit(Collider collider, float distance);
        internal class Collider
        {
            public PrototypeCarcass target;
            public DragHost owner;
            public static implicit operator bool(Collider c) => c != null;
            public Collider transform => this;
            public bool IsChildOf(DragHost parent) => parent == owner;
            public bool IsChildOf(PrototypeCarcass parent) => parent == target;
            public T GetComponentInParent<T>() where T : class => target as T;
            public Vector3 ClosestPoint(Vector3 origin) => new(origin.y, target.worldCenterOfMass.z);
        }
        readonly Collider aim = new() { target = new() }, other = new() { target = new() };
        bool miss, changed;
        DragHost Physics => this;
        int attempts;
        RaycastHit[] scripted;
        int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] hits,
                            float range, int mask, QueryTriggerInteraction query)
        {
            attempts++;
            if (scripted != null)
            {
                int count = 0;
                foreach (var hit in scripted)
                    if (hit.distance <= range && count < hits.Length) hits[count++] = hit;
                return count;
            }
            var target = changed ? other : aim;
            float distance = Vector3.Distance(origin, target.ClosestPoint(origin));
            if (miss || distance > range) return 0;
            hits[0] = new RaycastHit(target,distance);
            return 1;
        }
        bool HasClearDragPath(Vector3 from, Vector3 to, PrototypeCarcass body) => true;
        Collider FindClosestBodyCollider(PrototypeCarcass body) => throw new Exception("Missing aim hit");

        internal class PrototypeCarcass
        {
            public uint netId = 42;
            public static implicit operator bool(PrototypeCarcass body) => body != null;
            public T GetComponent<T>() where T : class => null;
            public PrototypeCarcass transform => this;
            public PrototypeCarcass Body => this;
            public Vector3 worldCenterOfMass;
            public bool IsDelivered => false;
            public bool IsSecured => false;
            public bool IsLarge => false;
            public bool isKinematic => false;
            uint owner;
            public int claims;
            public int pulls;
            public Vector3 lastHand;
            public void PullTowards(Vector3 hand,float anchor,float speed,float acceleration,bool reel)
            {
                lastHand = hand;
                pulls++;
            }
            public bool IsAttached => owner != 0;
            public bool IsClaimedBy(uint id) => IsAttached && owner == id;
            public bool TryTransferClaim(uint expectedOwner,uint newOwner)
            {
                if (!IsClaimedBy(expectedOwner) || newOwner==0 || newOwner==expectedOwner) return false;
                owner=newOwner;
                return true;
            }
            public bool TryClaim(uint id)
            {
                if (IsAttached) return false;
                claims++;
                owner = id;
                return true;
            }
            public void ReleaseClaim() => owner = 0;
        }

        public void AimAtCargo() => aim.target.worldCenterOfMass = Vector3.forward * 2;
        public void SampleGrip(bool held) => ReceiveDragInput(held);
        public bool HasGrip => _dragHeld && _draggedCarcass == aim.target &&
                               _draggedCarcassNetId == aim.target.netId &&
                               aim.target.IsClaimedBy(DragClaimId) && aim.target.claims == 1;
        public bool GripReleased => !_dragHeld && _draggedCarcass == null &&
                                    _draggedCarcassNetId == 0 && !aim.target.IsAttached;

        public void CheckRange()
        {
            var body = aim.target;
            void Sample(bool held, float distance)
            {
                Time.unscaledTime += DragAcquireInterval + .01f;
                body.worldCenterOfMass = Vector3.forward * distance;
                ReceiveDragInput(held);
                UpdateDragging(true);
            }
            bool Claimed() => _draggedCarcass == body && _draggedCarcassNetId == body.netId
                              && body.IsClaimedBy(DragClaimId);
            bool Free() => _draggedCarcass == null && _draggedCarcassNetId == 0 && !body.IsAttached;
            void Require(bool ok, string why)
            {
                if (!ok) throw new Exception(why + " / " + _dragStatus);
            }

            Sample(true, 2);
            Require(Claimed(), "Initial claim failed");
            Sample(true, DragMaximumLag);
            Require(Claimed(), "Dropped at inclusive lag limit");
            Sample(true, DragMaximumLag + .01f);
            Require(Free(), "Range loss left an active claim");
            int before = attempts;
            for (int i = 0; i < 3; i++)
            {
                Sample(true, 2);
                Require(Free() && attempts == before && !_dragHeld && _dragSuppressedUntilRelease,
                        "Held drag retried after range loss");
            }
            Sample(false, 2);
            Require(Free() && !_dragSuppressedUntilRelease && attempts == before, "Release failed to rearm");
            Sample(true, 2);
            Require(Claimed() && attempts == before + 1, "Fresh press failed to reclaim");
        }
    }
}
