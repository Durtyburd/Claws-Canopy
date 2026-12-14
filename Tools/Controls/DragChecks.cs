// test_controls.py supplies the actual server drag methods and distance constants.
// A stationary player aims straight ahead at one unobstructed body. The ray hit,
// claim store and clock are fixtures. No Unity physics or network transport runs.
using System;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    partial class DragHost
    {
        bool isServer => true;
        bool IsAlive => true;
        const uint DragClaimId = 7;
        const float EyeHeight = 1.65f, _serverPitch = 0, _serverYaw = 0;
        object _truck => null;
        bool _dragHeld, _dragSuppressedUntilRelease;
        float _nextDragAttempt;
        uint _draggedCarcassNetId;
        string _dragStatus;
        PrototypeCarcass _draggedCarcass;
        DragHost transform => this;
        Vector3 position => default;

        readonly record struct Vector3(float Y, float Z)
        {
            public static Vector3 up => new(1, 0);
            public static Vector3 forward => new(0, 1);
            public static Vector3 operator *(Vector3 v, float s) => new(v.Y*s, v.Z*s);
            public static Vector3 operator *(float s, Vector3 v) => v*s;
            public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.Y+b.Y, a.Z+b.Z);
            public static float Distance(Vector3 a, Vector3 b) =>
                MathF.Sqrt((a.Y-b.Y)*(a.Y-b.Y) + (a.Z-b.Z)*(a.Z-b.Z));
        }

        static class Quaternion { public static float Euler(float x, float y, float z) => 1; }
        enum QueryTriggerInteraction { Ignore }
        record RaycastHit(Collider collider);
        class Collider
        {
            public readonly PrototypeCarcass target = new();
            public Collider transform => this;
            public bool IsChildOf(PrototypeCarcass parent) => parent == target;
            public T GetComponentInParent<T>() where T : class => target as T;
            public Vector3 ClosestPoint(Vector3 origin) => new(origin.Y, target.worldCenterOfMass.Z);
        }
        readonly Collider aim = new();
        DragHost Physics => this;
        int attempts;
        bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit,
                     float range, int mask, QueryTriggerInteraction query)
        {
            attempts++;
            hit = new RaycastHit(aim);
            return Vector3.Distance(origin, aim.ClosestPoint(origin)) <= range;
        }
        bool HasClearDragPath(Vector3 from, Vector3 to, PrototypeCarcass body) => true;
        Collider FindClosestBodyCollider(PrototypeCarcass body) => throw new Exception("Missing aim hit");

        class PrototypeCarcass
        {
            public uint netId => 42;
            public PrototypeCarcass transform => this;
            public PrototypeCarcass Body => this;
            public Vector3 worldCenterOfMass;
            public bool IsDelivered => false;
            public bool IsSecured => false;
            public bool IsLarge => false;
            public bool isKinematic => false;
            uint owner;
            public bool IsAttached => owner != 0;
            public bool IsClaimedBy(uint id) => owner == id;
            public bool TryClaim(uint id)
            {
                if (IsAttached) return false;
                owner = id;
                return true;
            }
            public void ReleaseClaim() => owner = 0;
        }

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
