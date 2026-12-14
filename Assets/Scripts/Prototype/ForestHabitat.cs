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
                                    motor)) continue;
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
        private static bool StandingRoom(Vector3 feet, float radius, Transform self, CharacterController motor=null)
        {
            // All current wildlife controllers have their base at the root. Keep
            // the shared site filter for static indexing, but never project the
            // generic probe above a short animal when checking its own stride.
            float top=motor ? motor.height-radius+motor.skinWidth : radius*1.28f+.85f;
            float bottom=Mathf.Min(top,radius*1.28f+(motor ? motor.skinWidth : .13f));
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (MaroonCheck.TrialActor!=null) MaroonCheck.Overlaps++;
            if (Wildlife.QueryScope!=null) Wildlife.QueryScope.tick.overlaps++;
#endif
            int count = Physics.OverlapCapsuleNonAlloc(feet+Vector3.up*bottom,feet+Vector3.up*top,radius,Obstacles,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if (count == Obstacles.Length) return false;
            for (int i=0; i<count; i++)
                if (!self || !Obstacles[i].transform.IsChildOf(self)) return false;
            return true;
        }

        // The forest's shaped banks begin at z=62 and z=78. Include a margin
        // for controller skin and for the next horizontal stride on the approach.
        internal static bool NearWater(Vector3 feet) =>
            Mathf.Abs(feet.z-RiverCentre)<=9.5f && feet.y<WaterLevel+.45f;

        // Bridge shoulders sit above the bank recovery threshold. Constrain
        // turns before the controller can coast off a supported deck edge.
        internal static bool RequiresCheckedHeading(Vector3 feet) =>
            // Only the central gap lacks bank support. Include a fast stride
            // of lead-in on either side and keep ordinary outcrop steering.
            NearWater(feet) || (Mathf.Abs(feet.z-RiverCentre)<=2f && feet.y<=1f);

        private static bool TryGround(Vector3 p,Transform self,out RaycastHit ground,bool allowSteep=false,
            float lift=1.5f)
        {
            ground=default;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (MaroonCheck.TrialActor!=null) MaroonCheck.Rays++;
            if (Wildlife.QueryScope!=null) Wildlife.QueryScope.tick.rays++;
#endif
            int count=Physics.RaycastNonAlloc(p+Vector3.up*lift,Vector3.down,GroundHits,lift+1.5f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if (count==GroundHits.Length) return false;
            float distance=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                var hit=GroundHits[i];
                if (hit.distance>=distance || (self && hit.transform.IsChildOf(self))) continue;
                ground=hit;
                distance=hit.distance;
            }
            return ground.collider && !ground.rigidbody && !(ground.collider is CharacterController) &&
                (allowSteep ? ground.normal.y>0 : ground.normal.y>=MinimumUp);
        }

        internal const float DescentRange=.82f, DescentStep=.05f;
        // Preserve the original search order before trying shallow diagonals.
        private static readonly float[] DescentAngles={0,32,-32,64,-64,90,-90,77,-77};

        // A high support ray can land on the top of a log or rock over a
        // stranded Compy. Never treat the overhang itself as walkable ground.
        internal static bool UnderOverhang(Vector3 feet,CharacterController motor)
        {
            return !NearWater(feet) && motor.height<1.5f &&
                TryGround(feet,motor.transform,out var high,true) &&
                high.normal.y<MinimumUp && high.point.y>feet.y+motor.height &&
                TryGround(feet,motor.transform,out var low,false,motor.height) &&
                low.point.y>WaterLevel && Mathf.Abs(low.point.y-feet.y)<=motor.radius;
        }

        // Only the stranded-animal fallback may inspect unwalkable support.
        // A new search tests nine bearings. Subsequent moves check just the
        // selected corridor against the current terrain and other actors.
        internal static bool TryDescent(Vector3 feet,CharacterController motor,
            float remaining,ref Vector3 direction,out float firstDrop)
        {
            firstDrop=0;
            float radius=motor.radius;
            if (!(radius>0 && remaining>radius && remaining<=DescentRange) ||
                !TryGround(feet,motor.transform,out var start,true) ||
                start.normal.y>=MinimumUp || start.point.y<=WaterLevel ||
                Mathf.Abs(start.point.y-feet.y)>radius ||
                !StandingRoom(start.point,radius,motor.transform,motor)) return false;
            if (direction!=Vector3.zero)
                return ClearDescent(start,motor,remaining,direction,out firstDrop);
            var downhill=new Vector3(start.normal.x,0,start.normal.z).normalized;
            foreach(float angle in DescentAngles)
            {
                var d=Quaternion.Euler(0,angle,0)*downhill;
                if (!ClearDescent(start,motor,remaining,d,out firstDrop)) continue;
                direction=d;
                return true;
            }
            return false;
        }

#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
        // Only the isolated trial owns this additional pass. Keep the ordinary
        // range guard intact and reuse the complete existing corridor validator.
        internal const float TrialRange=1.64f;
        internal static bool TrialDescent(Wildlife actor,Vector3 feet,CharacterController motor,
            float remaining,ref Vector3 direction,out float firstDrop)
        {
            firstDrop=0;
            if (actor==null || (actor!=MaroonCheck.TrialActor && !actor.CohortExtension) || !(motor.radius>0 &&
                remaining>DescentRange && remaining<=TrialRange && remaining>motor.radius) ||
                !TryGround(feet,motor.transform,out var start,true) ||
                start.normal.y>=MinimumUp || start.point.y<=WaterLevel ||
                Mathf.Abs(start.point.y-feet.y)>motor.radius ||
                !StandingRoom(start.point,motor.radius,motor.transform,motor)) return false;
            if (direction!=Vector3.zero)
                return ClearDescent(start,motor,remaining,direction,out firstDrop);
            if (remaining!=TrialRange) return false;
            var downhill=new Vector3(start.normal.x,0,start.normal.z).normalized;
            for(int i=0;i<2;i++)
            {
                var d=Quaternion.Euler(0,i==0 ? 32 : -32,0)*downhill;
                if (!ClearDescent(start,motor,remaining,d,out firstDrop)) continue;
                direction=d;
                return true;
            }
            return false;
        }
#endif

        private static bool ClearDescent(RaycastHit start,CharacterController motor,
            float remaining,Vector3 d,out float firstDrop)
        {
            firstDrop=0;
            var previous=start;
            float landing=-1, distance=0;
            int count=Mathf.CeilToInt(remaining/DescentStep);
            for(int i=1;i<=count;i++)
            {
                float next=Mathf.Min(i*DescentStep,remaining);
                var probe=start.point+d*next;
                probe.y=previous.point.y;
                if (!TryGround(probe,motor.transform,out var hit,true) ||
                    hit.point.y<=WaterLevel) return false;
                float drop=previous.point.y-hit.point.y;
                if (i==1) firstDrop=drop;
                float grade=Vector3.Dot(previous.normal,d)/previous.normal.y;
                float limit=Mathf.Min(motor.radius,Mathf.Abs(grade)*(next-distance)+motor.skinWidth);
                if (Mathf.Abs(drop)>limit ||
                    !StandingRoom(hit.point,motor.radius,motor.transform,motor)) return false;
                if (landing<0)
                {
                    if (grade<=0 || drop<=0) return false;
                    if (hit.normal.y>=MinimumUp) landing=next;
                }
                else if (hit.normal.y<MinimumUp) return false;
                if (landing>=0 && next-landing>=motor.radius) return true;
                distance=next;
                previous=hit;
            }
            return false;
        }

        /// <summary>Validate a local XZ stride in metres. An animal already past
        /// the wading limit can only recover by climbing at every underwater sample.</summary>
        internal static bool CanStep(Vector3 from,Vector3 to,CharacterController motor,bool underOverhang=false)
        {
            Vector3 delta=to-from;
            delta.y=0;
            float length=delta.magnitude;
            float radius=motor.radius;
            if (!float.IsFinite(length) || !float.IsFinite(radius) || radius<=0 || length<=0 || length>350) return false;
            Transform self=motor.transform;
            float previous=from.y;
            bool climbing=false;
            if (NearWater(from))
            {
                // Feet include the controller skin. Compare support heights instead.
                if (!TryGround(from,self,out var origin)) return false;
                previous=origin.point.y;
                climbing=previous<WaterLevel;
            }
            int steps=Mathf.Max(1,Mathf.CeilToInt(length/(climbing ? .05f : Mathf.Min(radius,.8f))));
            for(int step=1;step<=steps;step++)
            {
                Vector3 p=from+delta*(step/(float)steps);
                p.y=previous;
                if (!TryGround(p,self,out var ground,false,underOverhang ? motor.height : 1.5f)) return false;
                float y=ground.point.y;
                if (underOverhang && (NearWater(ground.point) || y<=WaterLevel)) return false;
                if (climbing)
                {
                    if (previous<WaterLevel ? y<=previous : y<WaterLevel) return false;
                }
                else if (y<WaterLevel-.3f) return false;
                if (Mathf.Abs(y-previous)>.35f+.79f*length/steps ||
                    !StandingRoom(ground.point,radius,self,motor)) return false;
                previous=y;
            }
            return true;
        }
    }
}
