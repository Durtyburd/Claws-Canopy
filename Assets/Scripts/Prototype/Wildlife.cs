using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>One host-side decision maker per animal. Needs are normalized 0..1,
    /// times in seconds, distances in metres. Each expedition gets a new seed, and
    /// individual streams avoid coupling decisions to renderer or particle randomness.</summary>
    internal sealed class Wildlife
    {
        internal enum Diet { Herbivore, Carnivore, Omnivore, Scavenger }
        internal enum Activity { Rest, Roam, Graze, Drink, Hunt, Feed, Flee, Follow, Search }
        private static readonly List<Wildlife> Population = new();
        // Rebuild only on frames with decisions, so towed corpses and displaced
        // controllers stay discoverable without subscribing to every movement source.
        private const float CellSize=48;
        private static readonly Dictionary<Vector2Int,List<Wildlife>> Cells=new();
        private static readonly Stack<List<Wildlife>> Pool=new();
        private static int _indexedFrame=-1;
        private static int _seed;
        internal static int NightSeed => _seed;
        // Only the explicit overnight host probe subscribes. A confirmed lethal
        // transition is distinct from a despawn, crew kill or attempted attack.
        internal static event System.Action<Wildlife> Predation;
        internal bool Walking { get; private set; }
        private static Vector2Int Cell(Vector3 at) =>
            new(Mathf.FloorToInt(at.x/CellSize),Mathf.FloorToInt(at.z/CellSize));

        private static void ClearIndex()
        {
            foreach (var bucket in Cells.Values) { bucket.Clear(); Pool.Push(bucket); }
            Cells.Clear();
            _indexedFrame=-1;
        }

        private static void IndexPopulation()
        {
            if (_indexedFrame==Time.frameCount) return;
            ClearIndex();
            foreach (var animal in Population)
            {
                if (!animal._owner || animal._body.IsDelivered) continue;
                var key=Cell(animal.Feet);
                if (!Cells.TryGetValue(key,out var bucket))
                    Cells[key]=bucket=Pool.Count>0 ? Pool.Pop() : new List<Wildlife>();
                bucket.Add(animal);
            }
            _indexedFrame=Time.frameCount;
        }
        private readonly PrototypeHuntTarget _owner;
        private readonly PrototypeCarcass _body;
        private readonly CharacterController _motor;
        private readonly Transform _root;
        private readonly System.Random _dice;
        private readonly string _species;
        private readonly Diet _diet;
        private readonly float _reach;
        private Vector3 _goal, _heading;
        private Wildlife _food;
        private float _think, _steer, _until, _nextBite, _speed, _blocked, _mealTime;
        private int _avoid;
        private float _bankStrideLeft;
        private bool _underOverhang;
        private float _descentLeft, _descentCredit, _retryDescent;
        private bool _hungry, _thirsty;
        private Approach _bank, _plants;
        private MealAttempt _mealAttempt;
        private FailedMeal _latestMealFailure, _previousMealFailure;
        private readonly Dictionary<uint,float> _passiveUntil=new();

        // Count only attempted walking seconds, even across short steering retries.
        // Separate bank and plant failures so a blocked bank cannot veto food.
        private struct Approach
        {
            private Vector3 _site;
            private float _best, _elapsed;
            internal ForestHabitat.FailedSites Failed;

            internal bool Stalled(Vector3 site,float distance,float dt)
            {
                if (_elapsed==0 || (site-_site).sqrMagnitude>1 || distance<=_best-.5f)
                {
                    _site=site;
                    _best=distance;
                    _elapsed=0;
                }
                _elapsed+=dt;
                if (_elapsed<5) return false;
                Failed.Remember(site);
                _elapsed=0;
                return true;
            }
        }
        // A nearby second carcass is independent. A towed carcass can become
        // reachable at its new position before the old site cooldown expires.
        private struct FailedMeal
        {
            internal uint Id;
            internal Vector3 Site;
            internal float Until;
            internal bool Matches(Wildlife candidate) => Time.time<Until &&
                candidate._owner.netId==Id && (candidate.Feet-Site).sqrMagnitude<=1;
        }

        private struct MealAttempt
        {
            internal uint Id;
            internal Vector3 Site;
            internal float Best, Effort;
        }

        // Share the decision predicate with the host replay so it can distinguish
        // a real cooldown from simply losing sight of the carcass.
        internal bool IsMealDeferred(Wildlife candidate) =>
            _latestMealFailure.Matches(candidate) || _previousMealFailure.Matches(candidate);

        private bool MealStalled(float distance,float dt)
        {
            uint id=_food._owner.netId;
            var site=_food.Feet;
            if (_mealAttempt.Effort==0 || id!=_mealAttempt.Id ||
                (site-_mealAttempt.Site).sqrMagnitude>1 || distance<=_mealAttempt.Best-.5f)
                _mealAttempt=new MealAttempt { Id=id, Site=site, Best=distance };
            _mealAttempt.Effort+=dt;
            if (_mealAttempt.Effort<5) return false;
            _previousMealFailure=_latestMealFailure;
            _latestMealFailure=new FailedMeal { Id=id, Site=site, Until=Time.time+12 };
            return true;
        }

        internal float Hunger { get; private set; }
        internal float Thirst { get; private set; }
        internal Activity State { get; private set; }
        // The approach uses locomotion. Only the stationary consumption window drives the pose.
        internal Activity Meal => _mealTime > 0 ? State : Activity.Rest;
        internal bool NeedsAttention => _hungry || _thirsty || State==Activity.Flee;
        // Read-only diagnostics for the host night CSV. Goals are decision samples,
        // never live positions of hidden targets. Zero heading means no usable stride.
        internal Vector3? SampleGoal => Alive && State!=Activity.Rest ? _goal : (Vector3?)null;
        internal uint? SampleTargetId => Alive && _food!=null && _food._owner &&
            (State==Activity.Hunt && _food.Alive || State==Activity.Feed && _food._body.Edible)
            ? _food._owner.netId : (uint?)null;
        internal Vector3? SampleHeading => Alive && Walking ? _heading : (Vector3?)null;
        private bool Alive => _owner && !_owner.IsDead;
        private Vector3 Feet => _root.position;
        private bool Predator => _diet==Diet.Carnivore;
        private static Vector3 Flat(Vector3 v) { v.y=0; return v; }
        private float Roll(float min,float max) => Mathf.Lerp(min,max,(float)_dice.NextDouble());

        internal static void BeginNight(int seed)
        {
            Population.Clear();
            ClearIndex();
            ForestHabitat.Reset();
            _seed=seed;
        }

        internal static Diet DietFor(string key) => key switch
        {
            "Raptor" or "TRex" => Diet.Carnivore,
            "Compsognathus" => Diet.Scavenger,
            "Pachycephalosaurus" => Diet.Omnivore,
            _ => Diet.Herbivore
        };

        internal Wildlife(PrototypeHuntTarget owner,PrototypeCarcass body,CharacterController motor)
        {
            _owner=owner; _body=body; _motor=motor; _root=owner.transform;
            _species=body.SpeciesKey;
            _diet=DietFor(_species);
            _reach=Mathf.Clamp(body.BodyLengthMetres*.24f,.55f,2.65f);
            _dice=new System.Random(unchecked(_seed + Population.Count*7919 + (int)owner.netId*41));
            Hunger=Roll(.14f,.81f);
            Thirst=Roll(.08f,.79f);
            _avoid=Roll(0,1)<.5f ? -1 : 1;
            _think=Roll(.25f,1.25f);
            _until=Time.time+Roll(2,7);
            Population.Add(this);
            _indexedFrame=-1;
        }

        internal void Remove()
        {
            Population.Remove(this);
            ClearIndex();
        }

        // Replay sampled destinations without choosing a new random goal. Keep
        // the normal steering, avoidance and CharacterController integration.
        internal void StageRoam(Vector3 goal,int side,bool reset)
        {
            if(!Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled) return;
            if(reset)
            {
                Interrupt();
                _avoid=side;
                _blocked=0;
                _heading=Vector3.zero;
                _underOverhang=false;
                _retryDescent=0;
            }
            Choose(Activity.Roam,goal,15);
            _think=15;
        }

#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
        internal void StageStepRest() { Interrupt(); _think=15; }
        internal float TrialRemaining => _descentLeft;
        internal float TrialCredit => _descentCredit;
        internal int TrialSearches { get; private set; }
        internal int TrialSteps { get; private set; }
        internal struct CohortTick
        {
            internal int turnChecks,turnStops;
            internal int moves,rays,overlaps,shortSearch,shortAccepted,longSearch,longAccepted,steps,releases,cancels;
            internal long elapsed;
        }
        internal sealed class CohortProbe
        {
            internal readonly bool extended;
            internal bool checkTurn;
            internal CohortTick tick;
            internal CohortProbe(bool extended) { this.extended=extended; }
        }
        internal CohortProbe NightProbe { get; private set; }
        internal static CohortProbe QueryScope { get; private set; }
        internal void SetNightProbe(CohortProbe probe)
        {
            if(probe!=null && (_species!="Compsognathus" || NightProbe!=null || MaroonCheck.TrialActor!=null))
                throw new System.InvalidOperationException("Invalid Compy probe assignment");
            NightProbe=probe;
        }
        internal bool CohortExtension => NightProbe?.extended==true && _species=="Compsognathus";
        private bool InMaroonTrial => (MaroonCheck.TrialActor==this && _species=="Compsognathus") || CohortExtension;

        // Start at full flee speed to exercise momentum during a sudden turn.
        internal void ReplayBridgeTurn(Vector3 delta,int side,float dt,bool reset)
        {
            if(reset)
            {
                StageRoam(Feet+delta,side,true);
                State=Activity.Flee;
                _speed=5.6f;
                _steer=_descentLeft=_bankStrideLeft=0;
            }
            Walk(delta,dt);
        }
#endif

        // Thresholds latch until the animal has actually eaten or drunk. A starving
        // animal cannot replenish itself just by selecting a destination.
        internal void ProbeNeeds(float hunger,float thirst)
        {
            if (!Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled) return;
            Interrupt();
            _indexedFrame=-1;
            _bank=_plants=default;
            _latestMealFailure=_previousMealFailure=default;
            _passiveUntil.Clear();
            Hunger=hunger; Thirst=thirst;
            _hungry=_thirsty=false;
            Age(0);
        }

        internal void Age(float dt)
        {
            Hunger=Mathf.Min(1,Hunger+dt/(_diet==Diet.Scavenger ? 250 : 430));
            Thirst=Mathf.Min(1,Thirst+dt/300);
            if (Hunger>=.67f) _hungry=true;
            if (Thirst>=.72f) _thirsty=true;
        }

        // Cumulative calls distinguish repeated interruption from one long rest.
        internal int SampleInterrupts { get; private set; }

        internal void Interrupt() => ResetActivity(false);

        private void ResetActivity(bool retryMeal)
        {
#if DEVELOPMENT_BUILD
            SampleInterrupts++;
#endif
            if (!retryMeal) _mealAttempt=default;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if(NightProbe!=null && _descentLeft>0) NightProbe.tick.cancels++;
            if(InMaroonTrial) _descentCredit=0;
#endif
            _descentLeft=0;
            Walking=false;
            _think=0; _steer=0; _speed=0; _mealTime=0; _until=0; _food=null;
            State=Activity.Rest;
        }

        private bool Visible(Wildlife other)
        {
            Vector3 start=Feet+Vector3.up*Mathf.Min(_motor.height*.64f,2);
            Vector3 end=other.Feet+Vector3.up*(other.Alive ? Mathf.Min(other._motor.height*.55f,2) : .36f);
            if (ForestFog.Transmission(start,end)<=.35f) return false;
            return !Physics.Linecast(start,end,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.transform.IsChildOf(other._root);
        }

        // At close range peripheral cues count, but walls always block identification.
        private bool Detect(Wildlife other,float distance) =>
            (distance<6 || Vector3.Dot(_root.forward,Flat(other.Feet-Feet).normalized) >
                (Predator ? .15f : -.75f)) && Visible(other);

        private bool CanHunt(Wildlife prey) => Predator && prey._species!=_species &&
            (_species=="TRex" || !prey.Predator && prey._body.BodyLengthMetres<=_body.BodyLengthMetres*1.7f);

        private void Choose(Activity action,Vector3 destination,float seconds,Wildlife food=null)
        {
            if (action!=Activity.Feed) _mealAttempt=default;
            if (State!=action || food!=_food) _mealTime=0;
            State=action; _goal=destination; _food=food; _until=Time.time+seconds;
            _steer=0;
        }

        // Refresh familiarity on each nearby sighting, not the escape itself.
        // A short grace period bridges a missed sight tick. Hunting always overrides.
        private bool Threat(Wildlife other,float distance)
        {
            bool pursuing=other.State==Activity.Hunt;
            if ((!pursuing && distance>=6) || !Detect(other,distance)) return false;
            if (distance>=6) return true;
            uint id=other._owner.netId;
            bool familiar=_passiveUntil.TryGetValue(id,out float expiry) && Time.time<expiry;
            _passiveUntil[id]=Time.time+2;
            return pursuing || !familiar;
        }

        // Only nearby evidence matters. No predator tracks an unseen live target.
        private void Decide()
        {
            Wildlife danger=null, prey=null, meat=null, herd=null;
            float fear=15, chase=38, feed=_diet==Diet.Scavenger ? 48 : 26, social=24;
            IndexPopulation();
            var home=Cell(Feet);
            for(int x=-1;x<=1;x++)
            for(int z=-1;z<=1;z++)
            {
                if (!Cells.TryGetValue(home+new Vector2Int(x,z),out var neighbors)) continue;
                foreach(var other in neighbors)
                {
                    if (other==this || !other._owner || other._body.IsDelivered) continue;
                    float distance=Vector3.Distance(other.Feet,Feet);
                    if (distance>48 || (Feet.z-70)*(other.Feet.z-70)<0) continue;
                    if (!other.Alive)
                    {
                        if (_hungry && _diet!=Diet.Herbivore && other._body.Edible && distance<feed &&
                            !IsMealDeferred(other) &&
                            Detect(other,distance))
                        { meat=other; feed=distance; }
                        continue;
                    }
                    if (other._species==_species)
                    {
                        if (distance<social && other._owner.netId<_owner.netId && Detect(other,distance))
                        { herd=other; social=distance; }
                        continue;
                    }
                    if (distance<15 && other.CanHunt(this) && Threat(other,distance) && distance<fear)
                    { danger=other; fear=distance; }
                    if (_hungry && distance<chase && CanHunt(other) && Detect(other,distance))
                    { prey=other; chase=distance; }
                }
            }
            if (danger!=null)
            {
                Choose(Activity.Flee,Feet+Flat(Feet-danger.Feet).normalized*13,2.7f);
                return;
            }
            if (State==Activity.Flee && Time.time<_until) return;
            if (State==Activity.Search && Time.time>=_until) Interrupt();
            if ((Time.time<_until || _mealTime>0) && (State==Activity.Drink || State==Activity.Graze)) return;
            // Resolve actual food availability before comparing urgency. Keep the
            // existing carcass/prey preference and break equal needs by travel distance.
            Vector3 plant=default, water=default;
            bool canDrink=_thirsty && ForestHabitat.TryWater(Feet,out water,_bank.Failed,_motor);
            var target=meat??prey;
            bool canGraze=_hungry && target==null && _diet!=Diet.Carnivore &&
                ForestHabitat.TryPlants(Feet,out plant,_plants.Failed,_motor);
            if (canDrink && (target==null && !canGraze || Thirst>Hunger ||
                (Thirst==Hunger && (water-Feet).sqrMagnitude<=((target?.Feet??plant)-Feet).sqrMagnitude)))
            { Choose(Activity.Drink,water,60); return; }
            if (meat!=null) { Choose(Activity.Feed,meat.Feet,2,meat); return; }
            if (prey!=null) { Choose(Activity.Hunt,prey.Feet,2,prey); return; }
            if (canGraze) { Choose(Activity.Graze,plant,25); return; }
            // Search only the last sight sample. Release the prey reference immediately.
            if (State==Activity.Hunt)
            {
                Choose(Activity.Search,_goal,1.8f);
                return;
            }
            if (State==Activity.Feed) Interrupt();
            if (Time.time<_until) return;
            if (herd!=null && social>8 && _species!="TRex")
            { Choose(Activity.Follow,herd.Feet+Flat(Feet-herd.Feet).normalized*5,3); return; }
            if (State!=Activity.Rest && Roll(0,1)<.28f) { Choose(Activity.Rest,Feet,Roll(2,6)); return; }
            var heading=Quaternion.Euler(0,Roll(-105,105),0)*_root.forward;
            var next=Feet+heading*Roll(6,21);
            next.x=Mathf.Clamp(next.x,-141,141);
            next.z=Mathf.Clamp(next.z,-22,163);
            Choose(Activity.Roam,next,Roll(7,15));
        }

        internal void Move(float dt)
        {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            var probe=NightProbe;
            if(probe==null) { MoveCore(dt); return; }
            var previous=QueryScope;
            QueryScope=probe;
            long begin=System.Diagnostics.Stopwatch.GetTimestamp();
            try { MoveCore(dt); }
            finally
            {
                QueryScope=previous;
                probe.tick.elapsed+=System.Diagnostics.Stopwatch.GetTimestamp()-begin;
                probe.tick.moves++;
            }
        }

        private void MoveCore(float dt)
        {
#endif
            Walking=false;
            if (!_motor.enabled) return;
            _think-=dt;
            if (_think<=0)
            {
                Decide();
                _think=State==Activity.Hunt || State==Activity.Flee ? .26f : Roll(.52f,.95f);
            }
            if (State==Activity.Rest) { MoveController(Vector3.down*(dt*6)); return; }
            if ((State==Activity.Hunt || State==Activity.Feed) &&
                (_food==null || !_food._owner || (State==Activity.Hunt ? !_food.Alive : !_food._body.Edible)))
            { Interrupt(); return; }
            var delta=Flat(_goal-Feet);
            float stop=_food!=null ? _reach + _food._motor.radius+.35f :
                State==Activity.Drink ? Mathf.Max(.48f,_motor.radius*.65f) : Mathf.Max(.67f,_reach*.65f);
            // A running animal can outrun a sight sample between decisions.
            // Keep momentum towards the sample until contact or the next decision.
            bool atGoal=delta.sqrMagnitude<=stop*stop;
            if (State==Activity.Feed && _hungry)
            {
                float distance=Vector3.Distance(Feet,_food.Feet);
                if (atGoal && distance<=stop+.15f) _mealAttempt=default;
                else if (MealStalled(distance,dt)) { Interrupt(); return; }
                // Re-select as before when XZ arrival still leaves a vertical gap.
                // Retain effort only if the next decision retries this same meal.
                else if (atGoal) { ResetActivity(true); return; }
            }
            if (atGoal && State==Activity.Hunt && (Feet-_food.Feet).sqrMagnitude>stop*stop)
            {
                if (delta.sqrMagnitude<.04f) { _think=0; return; }
                atGoal=false;
            }
            if (atGoal)
            {
                _speed=0;
                if (State==Activity.Hunt || State==Activity.Feed)
                {
                    if (!_hungry || Vector3.Distance(_food.Feet,Feet)>stop+.15f)
                    { Interrupt(); return; }
                    if (State==Activity.Hunt)
                    {
                        if (Time.time<_nextBite) return;
                        if (!Visible(_food)) { Choose(Activity.Search,_goal,1.8f); return; }
                        var facing=Flat(_food.Feet-Feet);
                        if (facing.sqrMagnitude>.01f && Vector3.Dot(_root.forward,facing.normalized)<.85f)
                        {
                            _root.rotation=Quaternion.RotateTowards(_root.rotation,Quaternion.LookRotation(facing),120*dt);
                            return;
                        }
                        _nextBite=Time.time+1.35f;
                        _owner.AnimalAttack();
                        var victim=_food;
                        victim._owner.WildBite(_species=="TRex" ? 65 : 19);
                        if (victim._owner.IsDead) Predation?.Invoke(victim);
                        return;
                    }
                }
                if (State==Activity.Drink || State==Activity.Graze || State==Activity.Feed)
                {
                    if (State==Activity.Drink ? !_thirsty : !_hungry) { Interrupt(); return; }
                    if (delta.sqrMagnitude > .01f)
                        _root.rotation = Quaternion.RotateTowards(_root.rotation, Quaternion.LookRotation(delta),
                            (_body.IsLarge ? 80 : 145) * dt);
                    _mealTime+=dt;
                    if (_mealTime<2.4f) return;
                    if (State==Activity.Drink) { Thirst=.08f; _thirsty=false; _bank=default; }
                    else
                    {
                        if (State==Activity.Feed && (!Visible(_food) || !_food._body.TryFeed())) { Interrupt(); return; }
                        Hunger=.12f; _hungry=false; _plants=default;
                    }
                    Choose(Activity.Rest,Feet,Roll(2,4));
                    return;
                }
                if (State!=Activity.Flee) _until=0;
                return;
            }
            _mealTime=0;
            if ((State==Activity.Drink && _bank.Stalled(_goal,delta.magnitude,dt)) ||
                (State==Activity.Graze && _plants.Stalled(_goal,delta.magnitude,dt)))
            {
                Interrupt();
                return;
            }
            Walking=true;
            Walk(delta,dt);
        }

        private bool FindStride(Vector3 delta,float length,bool nearWater,bool underOverhang)
        {
            for(int i=0;i<=8;i++)
            {
                float angle=((i+1)/2)*32*_avoid*(i%2==0 ? -1 : 1);
                var d=Quaternion.Euler(0,angle,0)*delta.normalized;
                var probe=Feet+d*length;
                if (!ForestHabitat.CanStep(Feet,probe,_motor,underOverhang)) continue;
                if (nearWater || underOverhang) _bankStrideLeft=(probe-Feet).magnitude;
                _heading=d;
                return true;
            }
            return false;
        }

        // Reuse each steering probe between decisions. Sweep several candidate strides
        // in a consistent direction around obstacles rather than snapping to a waypoint.
        private void Walk(Vector3 delta,float dt)
        {
            _steer-=dt;
            bool fast=State==Activity.Flee || State==Activity.Hunt;
            bool nearWater=ForestHabitat.RequiresCheckedHeading(Feet);
            if (_descentLeft<=0 && (_steer<=0 || ((nearWater || _underOverhang) && _heading!=Vector3.zero && _bankStrideLeft<=0)))
            {
                _steer=.16f;
                _heading=Vector3.zero;
                _bankStrideLeft=0;
                _underOverhang=false;
                if (!FindStride(delta,Mathf.Min(delta.magnitude,fast ? 1.45f : .82f),nearWater,false) &&
                    _species=="Compsognathus" && ForestHabitat.UnderOverhang(Feet,_motor))
                    _underOverhang=FindStride(delta,Mathf.Min(delta.magnitude,.82f),false,true);
                if (_heading==Vector3.zero && Time.time>=_retryDescent)
                {
                    _retryDescent=Time.time+1.2f;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                    if(NightProbe!=null) NightProbe.tick.shortSearch++;
#endif
                    if (ForestHabitat.TryDescent(Feet,_motor,ForestHabitat.DescentRange,ref _heading,out _))
                    {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                        if(NightProbe!=null) NightProbe.tick.shortAccepted++;
#endif
                        _descentLeft=ForestHabitat.DescentRange;
                        _descentCredit=0;
                        _speed=0;
                    }
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                    else if (InMaroonTrial)
                    {
                        TrialSearches++;
                        if(NightProbe!=null) NightProbe.tick.longSearch++;
                        if (ForestHabitat.TrialDescent(this,Feet,_motor,ForestHabitat.TrialRange,ref _heading,out _))
                        {
                            if(NightProbe!=null) NightProbe.tick.longAccepted++;
                            _descentLeft=ForestHabitat.TrialRange;
                            _descentCredit=0;
                            _speed=0;
                        }
                    }
#endif
                }
            }
            if (_heading==Vector3.zero)
            {
                if ((_blocked+=dt)>1.2f) { _avoid=-_avoid; _blocked=0; ResetActivity(State==Activity.Feed); }
                return;
            }
            _blocked=0;
            _root.rotation=Quaternion.RotateTowards(_root.rotation,Quaternion.LookRotation(_heading),
                (_body.IsLarge ? 80 : 145)*dt);
            if (_descentLeft>0)
            {
                Descend(dt);
                return;
            }
            float speed=State==Activity.Hunt ? (_body.IsLarge ? 6.8f : 6.1f) :
                fast ? (_body.IsLarge ? 4.5f : 5.6f) : _species=="Compsognathus" ? 1.65f : 1.2f;
            _speed=Mathf.MoveTowards(_speed,speed*Mathf.Clamp01(Vector3.Dot(_root.forward,_heading)),dt*4);
            // During a bank turn the old forward vector can still point into
            // the river. Move only along the sampled heading and within its length.
            if (nearWater || _underOverhang)
            {
                if (Vector3.Dot(_root.forward,_heading)<.98f) { _speed=0; return; }
                float step=Mathf.Min(_bankStrideLeft,_speed*dt);
                _bankStrideLeft-=step;
                MoveController(_heading*step+Vector3.down*(7*dt));
                return;
            }
            // A Compy can cross a bank edge while rotating toward a safe bearing.
            // Check just the step it will take, and let rotation continue if blocked.
            bool checkTurn = _species=="Compsognathus";
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (NightProbe!=null) checkTurn=NightProbe.checkTurn; // Historical comparison arms
#endif
            if (checkTurn && _speed>0 && Vector3.Dot(_root.forward,_heading)<.99999f)
            {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                if (NightProbe!=null) NightProbe.tick.turnChecks++;
#endif
                if (!ForestHabitat.CanStep(Feet,Feet+_root.forward*(_speed*dt),_motor))
                {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                    if (NightProbe!=null) NightProbe.tick.turnStops++;
#endif
                    _speed=0;
                    return;
                }
            }
            MoveController((_root.forward*_speed+Vector3.down*7)*dt);
        }

        // Associate collision callbacks with this exact request. Rest uses only
        // gravity, so a heading from the previous action would be misleading.
        private void MoveController(Vector3 requested)
        {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            WildlifeContactRecorder.Move(_motor,requested,State==Activity.Rest ? (Vector3?)null : _heading);
#else
            _motor.Move(requested);
#endif
        }

        private void Descend(float dt)
        {
            if (Vector3.Dot(_root.forward,_heading)<.98f) return;
            // Spend ordinary walking distance in fixed increments so even a
            // slow frame never skips the first verified walkable sample.
            const float step=ForestHabitat.DescentStep, pace=1.2f;
            _descentCredit+=pace*dt;
            while (_descentCredit>=step)
            {
                var from=Feet;
                if (_descentLeft<step) { EndDescent(); return; }
                float drop;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                bool safe=InMaroonTrial && _descentLeft>ForestHabitat.DescentRange
                    ? ForestHabitat.TrialDescent(this,from,_motor,_descentLeft,ref _heading,out drop)
                    : ForestHabitat.TryDescent(from,_motor,_descentLeft,ref _heading,out drop);
#else
                bool safe=ForestHabitat.TryDescent(from,_motor,_descentLeft,ref _heading,out drop);
#endif
                if (!safe)
                {
                    EndDescent();
                    return;
                }
                MoveController(_heading*step+Vector3.down*(drop+_motor.skinWidth));
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                if(InMaroonTrial) TrialSteps++;
                if(NightProbe!=null) NightProbe.tick.steps++;
#endif
                _descentCredit-=step;
                _descentLeft-=step;
                if (Vector3.Dot(Feet-from,_heading)<=0)
                {
                    EndDescent();
                    return;
                }
            }
        }

        private void EndDescent()
        {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if(NightProbe!=null) NightProbe.tick.releases++;
            if(InMaroonTrial) _descentCredit=0;
#endif
            _descentLeft=0;
            _heading=Vector3.zero;
            _steer=0;
            _retryDescent=Time.time+1.2f;
        }
    }
}
