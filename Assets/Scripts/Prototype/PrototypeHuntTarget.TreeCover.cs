using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Host perception supplies the only player position samples. The visual
    // driver needs just a network clock and animal-relative side after arrival.
    public sealed partial class PrototypeHuntTarget
    {
        private const float HideSeconds = 4f, ApproachSeconds = 9f, MaxApproach = 8f;
        private static readonly Collider[] CoverHits = new Collider[64];
        private static readonly RaycastHit[] TerrainScreens = new RaycastHit[16];
        private static readonly CapsuleCollider[] ClosestTrees = new CapsuleCollider[3];
        [SyncVar] private int _peekSide;
        [SyncVar] private bool _fogShelter;
        [SyncVar] private double _hideStart;
        private CapsuleCollider _tree;
        private PrototypePlayer _treeObserver;
        private Vector3 _treeGoal, _treeEye, _treeChest;
        private float _treeRetry, _approachDeadline, _coverStride;
        private bool _lostObserver;

        private bool CoverActive => !dead && _hideStart > 0 && NetworkTime.time - _hideStart < HideSeconds;
        internal bool TreeHiding => !_fogShelter && CoverActive;
        internal bool FogHiding => _fogShelter && CoverActive;
        internal float TreePeek
        {
            get
            {
                if (!TreeHiding) return 0;
                float phase = Mathf.Clamp01(((float)(NetworkTime.time - _hideStart) - 1.4f) / 1.2f);
                float pulse = Mathf.Sin(Mathf.PI * phase);
                return _peekSide * pulse * pulse;
            }
        }

        // The bark is narrower than the collision capsule. Tuck the snout
        // inwards at rest, then cross centre before the brief outward glance.
        internal float CoverLean => !TreeHiding ? 0 :
            _peekSide * Mathf.Clamp(Mathf.Abs(TreePeek)*2.5f-1f,-1f,1f);

        internal Vector3? TreeGoal => _fogShelter || _tree ? _treeGoal : (Vector3?)null;
        internal Collider CoverTrunk => _tree;

        // Only the first off-axis stalk decision can turn into a covered approach.
        private bool StartingStalk => _raptorAction == RaptorAction.Stalk &&
            _stalkDeadline == Time.time + RaptorCommitment;
        private bool TreeUnavailable => dead || _provoked || AmbushActive || _strikeVictim || Leaping ||
            (_raptorAction != RaptorAction.None && !StartingStalk) || HerdFleeing || Stampeding ||
            Animal == null || Animal.NeedsAttention || Animal.State is Wildlife.Activity.Hunt or Wildlife.Activity.Feed;

        private float CoverSpeed => _cargo.SpeciesKey == "Raptor" ? StalkSpeed :
            _cargo.SpeciesKey == "Compsognathus" ? 1.65f : 1.2f;

        // Fixed heights from the median idle, walk and run eye joints.
        // Keep perception independent of render timing and animation bob.
        internal float SightHeight => _cargo.SpeciesKey switch
        {
            "Compsognathus" => .4f,
            "Pachycephalosaurus" => 1.35f,
            "Iguanodon" => 3.7f,
            "Parasaurolophus" => 3.9f,
            "TRex" => 4f,
            _ => 1.2f
        };

        private bool FogScreens(Vector3 eye, Vector3 feet) =>
            ForestFog.Transmission(eye, feet + Vector3.up * SightHeight) <= .35f;

        private void LeaveTree()
        {
            _tree = null;
            _coverStride = 0;
            _fogShelter = false;
            _treeObserver = null;
            _hideStart = 0;
            _treeRetry = Time.time + 6f;
        }

        // Called after rear ambush acquisition, including when sight was missed.
        private void ObserveTreeCover(PrototypePlayer seen, float range)
        {
            if (!isServer || !(_cargo.SpeciesKey is "Iguanodon" or "Parasaurolophus" or "TRex" or
                "Compsognathus" or "Pachycephalosaurus" or "Raptor")) return;
            if (_treeObserver || TreeGoal.HasValue)
            {
                if (!seen) _lostObserver = true;
                if (TreeUnavailable || !_treeObserver || !_treeObserver.IsAlive ||
                    (!_fogShelter && (!_tree || !_tree.enabled)) ||
                    (seen && (seen != _treeObserver || _lostObserver || CoverActive ||
                        (_fogShelter ? !FogScreens(seen.ViewPosition, _treeGoal) :
                            !Screened(_tree, _treeGoal, seen.ViewPosition,
                                seen.transform.position + Vector3.up * (seen.EyeHeight * .55f))))))
                    LeaveTree();
                return;
            }
            if (!seen || !seen.IsAlive || Time.time < _treeRetry || range < 5 || range > 22 ||
                TreeUnavailable) return;
            _treeRetry = Time.time + 1.2f;
            _treeEye = seen.ViewPosition;
            _treeChest = seen.transform.position + Vector3.up * (seen.EyeHeight * .55f);
            if (!FindTree())
            {
                Vector3 feet = transform.position;
                if (!ForestFog.TryShelter(feet, _treeEye, _controller, SightHeight, out var fog)) return;
                Vector3 delta = Horizontal(fog - feet);
                bool standing = delta.sqrMagnitude <= .0001f;
                if (standing) fog = feet;
                else if (_cargo.SpeciesKey == "Raptor" && delta.sqrMagnitude > 4.5f * 4.5f)
                    fog = feet + delta.normalized * 4.5f;
                if (!FogScreens(_treeEye, fog) || (standing ? !SupportedHere(feet) : !Reachable(feet, fog))) return;
                _treeGoal = fog;
                _fogShelter = true;
                _peekSide = 0;
            }
            _treeObserver = seen;
            _lostObserver = false;
            _approachDeadline = Time.time + ApproachSeconds;
            if (StartingStalk)
            {
                _raptorAction = RaptorAction.None;
                _raptorObserver = null;
            }
            else Animal.Interrupt();
            _meal = Wildlife.Activity.Rest;
        }

        private static Vector3 Horizontal(Vector3 v) => new Vector3(v.x, 0, v.z);

        // CanStep rejects zero-length paths. End a short support probe at
        // the actual feet, without sending a displacement to the motor.
        private bool SupportedHere(Vector3 feet) => _controller.isGrounded &&
            ForestHabitat.CanStep(feet - transform.forward * .01f, feet, _controller);

        private bool Reachable(Vector3 feet, Vector3 goal)
        {
            float length = Horizontal(goal-feet).magnitude;
            return length > .01f && length <= Mathf.Min(MaxApproach, CoverSpeed * ApproachSeconds) &&
                ForestHabitat.CanStep(feet, goal, _controller);
        }

        private static bool UprightRedwood(CapsuleCollider trunk)
        {
            if (trunk.direction != 1 || trunk.transform.up.y < .999f || trunk.isTrigger) return false;
            string label = trunk.name;
            return label.StartsWith("Approved playable redwood ", System.StringComparison.Ordinal) ||
                label.StartsWith("Ridge redwood ", System.StringComparison.Ordinal) ||
                label.StartsWith("Trail-frame redwood ", System.StringComparison.Ordinal) ||
                label == "Framing redwood collision";
        }

        private bool FindTree()
        {
            Vector3 feet = transform.position;
            int count = Physics.OverlapSphereNonAlloc(feet, 12f, CoverHits,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == CoverHits.Length) return false;
            System.Array.Clear(ClosestTrees, 0, ClosestTrees.Length);
            for (int i = 0; i < count; i++)
            {
                if (!(CoverHits[i] is CapsuleCollider trunk) || !UprightRedwood(trunk)) continue;
                Vector3 offset = Horizontal(trunk.bounds.center - feet);
                if (Vector3.Dot(offset, Horizontal(_treeEye - trunk.bounds.center)) <= 0) continue;
                for (int j = 0; j < ClosestTrees.Length; j++)
                {
                    if (ClosestTrees[j] && Horizontal(ClosestTrees[j].bounds.center-feet).sqrMagnitude
                        <= offset.sqrMagnitude) continue;
                    for (int k = ClosestTrees.Length - 1; k > j; k--) ClosestTrees[k] = ClosestTrees[k-1];
                    ClosestTrees[j] = trunk;
                    break;
                }
            }
            foreach (var trunk in ClosestTrees)
                if (trunk && PlanBehind(trunk, feet)) return true;
            return false;
        }

        private static bool Intercepts(Collider trunk, Vector3 origin, Vector3 point)
        {
            Vector3 delta = point - origin;
            return trunk.Raycast(new Ray(origin, delta.normalized), out _, delta.magnitude);
        }

        private bool Screened(Collider trunk, Vector3 feet, Vector3 eye, Vector3 chest)
        {
            Vector3 sight = feet + Vector3.up * SightHeight;
            return Intercepts(trunk, eye, sight) && Intercepts(trunk, chest, sight) &&
                Intercepts(trunk, eye, feet + Vector3.up * (_controller.height * .5f));
        }

        // The selected trunk must screen the core. Only real bank terrain
        // can supplement it at the edges, never another actor or a trigger.
        private static bool EdgeScreened(Collider trunk, Vector3 eye, Vector3 point)
        {
            if (Intercepts(trunk, eye, point)) return true;
            Vector3 v = point - eye;
            int count = Physics.RaycastNonAlloc(eye, v.normalized, TerrainScreens, v.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == TerrainScreens.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = TerrainScreens[i];
                if (!hit.rigidbody && hit.collider is MeshCollider &&
                    hit.collider.name is "North shaped forest terrain" or "South shaped forest terrain")
                    return true;
            }
            return false;
        }

        private bool BodyFits(Collider trunk, Vector3 feet, Vector3 forward)
        {
            if (_cargo.SpeciesKey == "Iguanodon") return true;
            Vector3 size = _cargo.FittedDimensionsMetres;
            if (!(size.x > 0 && size.y > 0 && size.z > 0)) return false;
            Vector3 right = new Vector3(forward.z, 0, -forward.x) * (size.x * .5f);
            Vector3 end = forward * (size.z * .5f);
            // Sample both end faces and the widest mid-body section. Reject
            // exposed feet, shoulder edges and top even if the centre is hidden.
            for (int row = 1; row >= -1; row--)
            for (int side = -1; side <= 1; side++)
            {
                Vector3 p = feet + end * row + right * side;
                if (!EdgeScreened(trunk, _treeEye, p) ||
                    !EdgeScreened(trunk, _treeEye, p + Vector3.up * (size.y * .5f)) ||
                    !EdgeScreened(trunk, _treeEye, p + Vector3.up * size.y)) return false;
            }
            return true;
        }

        private bool PlanBehind(CapsuleCollider trunk, Vector3 feet)
        {
            // Collider bounds include the variant trunk's off-centre local pivot.
            var bounds = trunk.bounds;
            Vector3 center = bounds.center;
            center.y = feet.y;
            Vector3 away = Horizontal(center - _treeEye);
            float d = away.magnitude, radius = bounds.extents.x;
            if (d <= radius || radius <= _controller.radius) return false;
            away.Normalize();
            Vector3 side = new Vector3(away.z, 0, -away.x);
            int sign = Vector3.Dot(feet-center, side) < 0 ? -1 : 1;
            float depth = radius + Mathf.Max(_cargo.BodyLengthMetres, _cargo.FittedDimensionsMetres.z)
                * .5f + _controller.skinWidth;
            Vector3 back = center + away * depth;
            if (Mathf.Abs(Vector3.Dot(back-feet, away)) > MaxApproach ||
                !Screened(trunk, back, _treeEye, _treeChest)) return false;
            // Refine the near-side tangent against the actual rounded base.
            // A cylindrical estimate alone can expose the torso near the roots.
            float low = 0, high = Mathf.Min((d+depth)*radius/Mathf.Sqrt(d*d-radius*radius),
                Horizontal(feet-back).magnitude + MaxApproach);
            bool peek = _cargo.SpeciesKey == "Iguanodon";
            for (int i = 0; peek && i < 6; i++)
            {
                float mid = (low+high)*.5f;
                if (Screened(trunk, back+side*(mid*sign), _treeEye, _treeChest)) low = mid;
                else high = mid;
            }
            Vector3 goal = back + side * (sign * Mathf.Max(0, low-.35f));
            if (!Reachable(feet, goal) || !BodyFits(trunk, goal, Horizontal(_treeEye-goal).normalized))
                return false;
            _tree = trunk;
            _treeGoal = goal;
            _peekSide = peek ? -sign : 0; // Animal faces back toward the observer.
            return true;
        }

        private bool TickTreeCover(float dt)
        {
            if (!isServer || (!TreeGoal.HasValue && !_treeObserver && _hideStart == 0)) return false;
            if (TreeUnavailable || (!_fogShelter && (!_tree || !_tree.enabled)) || !_treeObserver || !_treeObserver.IsAlive ||
                (_hideStart > 0 ? !CoverActive : Time.time >= _approachDeadline))
            {
                LeaveTree();
                return false;
            }
            _watching = WaitingInCover = false;
            _watchUntil = 0;
            _stalkPoint = null;
            if (CoverActive)
            {
                if (_fogShelter && !FogScreens(_treeEye, transform.position)) { LeaveTree(); return false; }
                // The head starts tucked behind the narrower bark silhouette.
                // Share a small turn with the torso as it leans out to see.
                if (_peekSide!=0)
                {
                    Vector3 aim=Horizontal(_treeEye-transform.position);
                    float yaw=_peekSide*(10f+14f*Mathf.Abs(TreePeek));
                    transform.rotation=Quaternion.AngleAxis(yaw,Vector3.up)*Quaternion.LookRotation(aim);
                }
                RecordMovementMode(_fogShelter ? "FogHide" : "TreeHide");
                return true;
            }
            RecordMovementMode(_fogShelter ? "FogApproach" : "TreeApproach");
            Vector3 feet = transform.position;
            Vector3 delta = Horizontal(_treeGoal - feet);
            bool planted = delta.sqrMagnitude < .01f;
            Vector3 facing = planted ? Horizontal(_treeEye-feet) : delta;
            // The raised Iguanodon head sees the wider upper trunk. Turn the
            // planted body toward the peek side without translating the feet.
            if (planted && _peekSide != 0) facing = Quaternion.AngleAxis(10f * _peekSide, Vector3.up) * facing;
            if (facing.sqrMagnitude < .0001f) { LeaveTree(); return false; }
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(facing), (_cargo.IsLarge ? 80f : 145f) * dt);
            if (Vector3.Dot(transform.forward, facing.normalized) < (planted ? .999999f : .9999f)) return true;
            if (planted)
            {
                transform.rotation = Quaternion.LookRotation(facing);
                if (_fogShelter ? !FogScreens(_treeEye, feet) || !SupportedHere(feet) :
                    !Screened(_tree, feet, _treeEye, _treeChest) || !BodyFits(_tree, feet, transform.forward))
                { LeaveTree(); return false; }
                _hideStart = System.Math.Max(.000001, NetworkTime.time);
                RecordMovementMode(_fogShelter ? "FogHide" : "TreeHide");
                return true;
            }
            // Very short horizontal components can disappear in the controller
            // slide after ground contact. Keep distance until a 5 mm stride.
            _coverStride += CoverSpeed * dt;
            if (_coverStride < .005f) return true;
            float elapsed = _coverStride / CoverSpeed;
            Vector3 step = delta.normalized * Mathf.Min(delta.magnitude, _coverStride);
            _coverStride = 0;
            if (!ForestHabitat.CanStep(feet, feet+step, _controller)) { LeaveTree(); return false; }
            _controller.Move(step + Vector3.down * (7f * elapsed));
            return true;
        }
    }
}
