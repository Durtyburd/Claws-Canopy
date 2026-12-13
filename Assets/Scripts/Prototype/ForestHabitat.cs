using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Host-only destinations and local movement checks. Build the shared index on the
    /// first animal decision after ForestRiverBanks.Build. The host resets it on unload.
    /// Resource positions come from authored geometry, independently of camera culling.
    /// </summary>
    internal static class ForestHabitat
    {
        private const float WaterLevel = -0.62f;
        private const float RiverCentre = 70f;
        private const float CellSize = 10f;
        private const float MinimumUp = 0.788f; // 38 degree maximum walking slope
        private static readonly Dictionary<Vector2Int,List<Vector3>> Plants = new();
        private static readonly Dictionary<Vector2Int,List<Vector3>> Banks = new();
        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];
        private static readonly Collider[] Obstacles = new Collider[24];
        private static bool _ready;

        internal static void Reset()
        {
            _ready = false;
            Plants.Clear();
            Banks.Clear();
            System.Array.Clear(GroundHits,0,GroundHits.Length);
            System.Array.Clear(Obstacles,0,Obstacles.Length);
        }

        private static int Cell(float coordinate) => Mathf.FloorToInt(coordinate / CellSize);

        private static void Index(Dictionary<Vector2Int,List<Vector3>> map, Vector3 point)
        {
            var key = new Vector2Int(Cell(point.x),Cell(point.z));
            if (!map.TryGetValue(key,out var sites)) map[key] = sites = new List<Vector3>();
            sites.Add(point);
        }

        private static float AxisGap(float value, int cell) =>
            Mathf.Max(0f,Mathf.Abs(value - (cell+0.5f)*CellSize) - CellSize*0.5f);

        private static void EnsureIndex()
        {
            if (_ready) return;
            _ready = true;
            foreach (var meadow in Object.FindObjectsByType<ForestMeadow>(FindObjectsSortMode.None))
            {
                if (meadow.cells == null || (meadow.name != "Sorrel colonies" && meadow.name != "Fern drifts")) continue;
                foreach (var cell in meadow.cells)
                {
                    // A few feeding spots per colony suffice. Never index leaf litter.
                    int stride = Mathf.Max(1,cell.sites.Length / 12);
                    for (int i = 0; i < cell.sites.Length; i += stride)
                    {
                        var site = cell.sites[i];
                        Index(Plants,new Vector3(site.x,site.y + 0.025f,site.z));
                    }
                }
            }
            foreach (string side in new[] { "South", "North" })
            {
                var bank = GameObject.Find(side + " sloping riverbank");
                if (!bank) continue;
                var surface = bank.GetComponent<MeshCollider>();
                foreach (var local in surface.sharedMesh.vertices)
                {
                    Vector3 p = surface.transform.TransformPoint(local);
                    if (Mathf.Abs(p.y-WaterLevel)>0.01f) continue;
                    // Decks and their shoulders cover the water at both bridges.
                    if (Mathf.Abs(p.x)<9 || Mathf.Abs(p.x-65)<9 || Mathf.Abs(p.x)>146) continue;
                    float inland = Mathf.Sign(p.z-RiverCentre);
                    p.z += inland * 0.45f;
                    if (!surface.Raycast(new Ray(p+Vector3.up*2,Vector3.down),out var hit,3)) continue;
                    if (StandingRoom(hit.point,1.05f,null) &&
                        StandingRoom(hit.point+Vector3.forward*(inland*1.6f)+Vector3.up*0.4f,1.05f,null))
                        Index(Banks,hit.point);
                }
            }
        }

        // Per-animal, per-resource exclusions. Keep both failed approaches so
        // a second stall cannot immediately bounce the animal back to the first.
        internal struct FailedSites
        {
            private Vector3 _latest, _previous;
            private float _until, _previousUntil;

            internal void Remember(Vector3 site)
            {
                _previous=_latest;
                _previousUntil=_until;
                _latest=site;
                _until=Time.time+12;
            }

            internal bool Active => Time.time<_until;
            internal bool Contains(Vector3 candidate) =>
                (candidate-_latest).sqrMagnitude<=1 ||
                (Time.time<_previousUntil && (candidate-_previous).sqrMagnitude<=1);
        }

        /// <summary>Return a dry drinking position on this side of the real river.</summary>
        internal static bool TryWater(Vector3 from, out Vector3 point,
            FailedSites failed=default, CharacterController motor=null)
        {
            EnsureIndex();
            int row = from.z < RiverCentre ? Cell(RiverCentre)-1 : Cell(RiverCentre);
            return Nearest(Banks,from,row,row,16,out point,failed,motor);
        }

        /// <summary>Search up to three surrounding cells for a reachable feeding patch.</summary>
        internal static bool TryPlants(Vector3 from, out Vector3 point,
            FailedSites failed=default, CharacterController motor=null)
        {
            EnsureIndex();
            return Nearest(Plants,from,Cell(from.z)-3,Cell(from.z)+3,3,out point,failed,motor);
        }

        private static bool Nearest(Dictionary<Vector2Int,List<Vector3>> map, Vector3 from,
            int firstRow, int lastRow, int reach, out Vector3 point, FailedSites failed, CharacterController motor)
        {
            point = default;
            float best = float.PositiveInfinity;
            int home = Cell(from.x);
            bool fallback=failed.Active;
            // Nearest columns first. Expensive clearance tests run only for better candidates.
            for (int i=0; i<=reach*2; i++)
            {
                int column = home + ((i & 1)==0 ? i/2 : -(i+1)/2);
                float dx = AxisGap(from.x,column);
                for (int row=firstRow; row<=lastRow; row++)
                {
                    float dz = AxisGap(from.z,row);
                    if (dx*dx+dz*dz >= best) continue;
                    if (!map.TryGetValue(new Vector2Int(column,row),out var sites)) continue;
                    foreach (var p in sites)
                    {
                        float distance = (p-from).sqrMagnitude;
                        if (distance >= best || (p.z-RiverCentre)*(from.z-RiverCentre)<0) continue;
                        if (fallback && failed.Contains(p)) continue;
                        if (!StandingRoom(p,0.82f,null)) continue;
                        // Only probe the first stride of improving alternatives on
                        // decision ticks. Later obstacles remain the motor's job.
                        if (fallback && motor)
                        {
                            var delta=p-from;
                            delta.y=0;
                            if (delta.sqrMagnitude>.45f &&
                                !CanStep(from,from+delta.normalized*Mathf.Min(.82f,delta.magnitude),
                                    motor.radius,motor.transform)) continue;
                        }
                        best = distance;
                        point = p;
                    }
                }
            }
            return best < float.PositiveInfinity;
        }

        // Ignore the requester's own hierarchy and non-solid foliage triggers. Keep a
        // little ankle clearance so the forward edge of the body can climb a slope.
        private static bool StandingRoom(Vector3 feet, float radius, Transform self)
        {
            Vector3 low = feet+Vector3.up*(radius*1.28f+0.13f);
            int count = Physics.OverlapCapsuleNonAlloc(low,low+Vector3.up*0.72f,radius,Obstacles,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if (count == Obstacles.Length) return false;
            for (int i=0; i<count; i++)
                if (!self || !Obstacles[i].transform.IsChildOf(self)) return false;
            return true;
        }

        /// <summary>Validate a local stride in metres. Only XZ controls the destination.
        /// Ground is sampled along the sweep so a long probe cannot skip deep water.</summary>
        internal static bool CanStep(Vector3 from, Vector3 to, float radius, Transform self)
        {
            Vector3 delta = to-from;
            delta.y = 0;
            float length = delta.magnitude;
            if (!float.IsFinite(length) || !float.IsFinite(radius) || length>350) return false;
            radius = Mathf.Max(0.15f,radius);
            int steps = Mathf.Max(1,Mathf.CeilToInt(length/Mathf.Min(radius,0.8f)));
            float previous = from.y;
            for (int step=1; step<=steps; step++)
            {
                Vector3 p = from + delta*(step/(float)steps);
                p.y = previous + 1.5f;
                int count = Physics.RaycastNonAlloc(p,Vector3.down,GroundHits,3f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if (count==GroundHits.Length) return false;
                float distance = float.PositiveInfinity;
                RaycastHit ground = default;
                for (int i=0;i<count;i++)
                {
                    var hit = GroundHits[i];
                    if (hit.distance >= distance || (self && hit.transform.IsChildOf(self))) continue;
                    ground = hit;
                    distance = hit.distance;
                }
                if (!ground.collider || ground.rigidbody || ground.collider is CharacterController ||
                    ground.normal.y < MinimumUp ||
                    ground.point.y < WaterLevel-0.3f ||
                    Mathf.Abs(ground.point.y-previous) > 0.35f + 0.79f*length/steps ||
                    !StandingRoom(ground.point,radius,self)) return false;
                previous = ground.point.y;
            }
            return true;
        }
    }
}
