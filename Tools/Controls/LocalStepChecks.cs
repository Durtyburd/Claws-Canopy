// Exercise the local LateUpdate dispatch, SampleSteps and InteractionRay.
// Fake physics supplies unordered hits. Stop at the audio Tick/Reset boundary.
using System;

namespace ClawCanopy.Prototype
{
    partial class FootstepChecks
    {
        internal record struct Vector3(float x, float y, float z)
        {
            public static Vector3 up => new(0,1,0);
            public static Vector3 down => new(0,-1,0);
            public float sqrMagnitude => x*x+y*y+z*z;
            public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
            public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
            public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
            public static Vector3 operator /(Vector3 a,float b) => new(a.x/b,a.y/b,a.z/b);
        }
        static class PrototypeDeliveryBay { public static Vector3 Ship => new(800,0,0); }
        class Night
        {
            public bool IsNightActive = true;
            public static implicit operator bool(Night value) => value != null;
        }
        class Room
        {
            public Night Run = new();
            public static implicit operator bool(Room value) => value != null;
        }
        Room Session = new();
        FootstepChecks transform => this;
        Vector3 position = new(3,2,7), _stepOrigin;
        bool _runningSteps, _stepping, _jumping, isLocalPlayer = true;
        float _stepElapsed;
        void UpdateBackupView() {}

        internal enum QueryTriggerInteraction { UseGlobal, Ignore }
        internal class Collider
        {
            public FootstepChecks owner;
            public Collider transform => this;
            public bool IsChildOf(FootstepChecks parent) => owner == parent;
            public static implicit operator bool(Collider value) => value != null;
        }
        internal record struct RaycastHit(Collider collider, float distance, Vector3 normal);
        FootstepChecks Physics => this;
        int DefaultRaycastLayers => -5;
        int probes;
        RaycastHit[] scene;
        int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] hits,
                            float range, int mask, QueryTriggerInteraction triggers)
        {
            probes++;
            if (origin != position + Vector3.up*.32f || direction != Vector3.down ||
                range != .56f || mask != DefaultRaycastLayers || triggers != QueryTriggerInteraction.Ignore)
                throw new Exception("Unexpected foot support probe");
            int count = 0;
            foreach (var hit in scene)
                if (hit.distance <= range && count < hits.Length) hits[count++] = hit;
            return count;
        }

        enum StepGait { Crouch, Walk, Sprint }
        class Recorder
        {
            public int samples, resets;
            public bool floor;
            public Collider support;
            public Vector3 root;
            public StepGait gait;
            public void Reset() => resets++;
            public void Tick(bool local, Vector3 point, float seconds, StepGait mode, bool grounded, Collider hit)
            {
                if (!local || seconds <= 0) throw new Exception("Invalid local step sample");
                samples++;
                (root,gait,floor,support) = (point,mode,grounded,hit);
            }
        }
        Recorder _steps = new();

        internal static void CheckLocal(string peer)
        {
            var p = new FootstepChecks();
            bool host = peer == "host";
            p._controller.enabled = host;
            p._controller.isGrounded = host;
            var deck = new Collider();
            var slope = new Collider();
            var self = new Collider { owner = p };
            var hull = new RaycastHit(self,.02f,Vector3.up);
            var ground = new RaycastHit(deck,.32f,Vector3.up);
            p.scene = new[] { ground, hull };
            var audio = p._steps;

            void Frame(string state, bool? floor, Collider support = null, int resets = 0)
            {
                int samples = audio.samples, stops = audio.resets, rays = p.probes;
                p.LateUpdate();
                int count = floor.HasValue ? 1 : 0;
                if (p.probes-rays != count || audio.samples-samples != count || audio.resets-stops != resets ||
                    (floor.HasValue && (audio.floor != floor.Value || audio.support != support ||
                                        audio.root != p.position || audio.gait != (p._runningSteps ? StepGait.Sprint : StepGait.Walk))))
                    throw new Exception($"{peer} {state}: probes={p.probes-rays}, ticks={audio.samples-samples}, " +
                                        $"resets={audio.resets-stops}, floor={audio.floor}, gait={audio.gait}");
            }

            p.isLocalPlayer = false;
            Frame("remote",null);
            p.isLocalPlayer = true;
            Frame("self plus floor",true,deck);
            p.position = new Vector3(3,2,7.32f);
            Frame("fast snapshot while walking",true,deck);
            p._runningSteps = true;
            Frame("server sprint",true,deck);
            p._runningSteps = false;
            p._controller.isGrounded = false;
            p.scene = new[] { hull, new RaycastHit(deck,.561f,Vector3.up) };
            Frame("no support in range",false);
            p.scene = new[] { ground, hull, new RaycastHit(slope,.2f,new Vector3(.835f,.55f,0)) };
            Frame("nearest hit too steep",false,slope);
            p.scene = new[] { new RaycastHit(deck,.56f,new Vector3(.834f,.551f,0)) };
            Frame("support at probe limit",true,deck);
            p.scene = new[] { ground, hull };
            p._jumping = true;
            Frame("jump over nearby floor",null,resets:1);
            p._jumping = false;
            p._controller.isGrounded = host;
            Frame("landing",true,deck);

            void Transition(string state, Action<bool> change)
            {
                change(true);
                Frame(state,null,resets:1);
                Frame(state+" held",null);
                change(false);
                // A stale origin would interpret relocation as a sprint.
                p.position += new Vector3(8,0,0);
                Frame(state+" exit",true,deck);
            }
            Transition("spectator",v => p._waitingForDeployment = v);
            Transition("truck",v => p.truckId = v ? 1 : 0);
            Transition("seated",v => p._chair = v ? 1 : 0);
            Transition("flight",v => p.debugFlight = v);
            Transition("dead",v => p.health = v ? 0 : 100);
            Transition("ship",v => p.position = v ? PrototypeDeliveryBay.Ship : default);
            Transition("day",v => p.Session.Run.IsNightActive = !v);
            Transition("missing run",v => p.Session.Run = v ? null : new Night());
            Transition("missing session",v => p.Session = v ? null : new Room());
        }
    }
}
