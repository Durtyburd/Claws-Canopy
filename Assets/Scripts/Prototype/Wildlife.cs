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
        internal enum Activity { Rest, Roam, Graze, Drink, Hunt, Feed, Flee, Follow }
        private static readonly List<Wildlife> Population = new();
        private static int _seed;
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
        private bool _hungry, _thirsty;
        internal float Hunger { get; private set; }
        internal float Thirst { get; private set; }
        internal Activity State { get; private set; }
        internal bool NeedsAttention => _hungry || _thirsty || State==Activity.Flee;
        private bool Alive => _owner && !_owner.IsDead;
        private Vector3 Feet => _root.position;
        private bool Predator => _diet==Diet.Carnivore;
        private static Vector3 Flat(Vector3 v) { v.y=0; return v; }
        private float Roll(float min,float max) => Mathf.Lerp(min,max,(float)_dice.NextDouble());

        internal static void BeginNight(int seed)
        {
            Population.Clear();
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
        }

        internal void Remove() => Population.Remove(this);

        // Thresholds latch until the animal has actually eaten or drunk. A starving
        // animal cannot replenish itself just by selecting a destination.
        internal void ProbeNeeds(float hunger,float thirst)
        {
            if (!Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled) return;
            Interrupt();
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

        internal void Interrupt()
        {
            _think=0; _steer=0; _speed=0; _mealTime=0; _until=0; _food=null;
            State=Activity.Rest;
        }

        private bool Visible(Wildlife other)
        {
            Vector3 start=Feet+Vector3.up*Mathf.Min(_motor.height*.64f,2);
            Vector3 end=other.Feet+Vector3.up*(other.Alive ? Mathf.Min(other._motor.height*.55f,2) : .36f);
            return !Physics.Linecast(start,end,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.transform.IsChildOf(other._root);
        }

        private bool CanHunt(Wildlife prey) => Predator && prey._species!=_species &&
            (_species=="TRex" || !prey.Predator && prey._body.BodyLengthMetres<=_body.BodyLengthMetres*1.7f);

        private void Choose(Activity action,Vector3 destination,float seconds,Wildlife food=null)
        {
            if (State!=action || food!=_food) _mealTime=0;
            State=action; _goal=destination; _food=food; _until=Time.time+seconds;
            _steer=0;
        }

        // Only nearby evidence matters. No predator tracks an unseen live target.
        private void Decide()
        {
            Wildlife danger=null, prey=null, meat=null, herd=null;
            float fear=15, chase=38, feed=_diet==Diet.Scavenger ? 48 : 26, social=24;
            foreach(var other in Population)
            {
                if (other==this || !other._owner || other._body.IsDelivered) continue;
                float distance=Vector3.Distance(other.Feet,Feet);
                if (distance>48 || (Feet.z-70)*(other.Feet.z-70)<0) continue;
                if (!other.Alive)
                {
                    if (_hungry && _diet!=Diet.Herbivore && other._body.Edible && distance<feed && Visible(other))
                    { meat=other; feed=distance; }
                    continue;
                }
                if (other._species==_species)
                {
                    if (distance<social && other._owner.netId<_owner.netId && Visible(other))
                    { herd=other; social=distance; }
                    continue;
                }
                if (distance<fear && other.CanHunt(this) && (other._hungry || distance<6) && Visible(other))
                { danger=other; fear=distance; }
                if (_hungry && distance<chase && CanHunt(other) && Visible(other))
                { prey=other; chase=distance; }
            }
            if (danger!=null)
            {
                Choose(Activity.Flee,Feet+Flat(Feet-danger.Feet).normalized*13,2.7f);
                return;
            }
            if (State==Activity.Flee && Time.time<_until) return;
            if (Time.time<_until && (State==Activity.Drink || State==Activity.Graze)) return;
            if (_thirsty && (!_hungry || Thirst>=Hunger || meat==null && prey==null) &&
                ForestHabitat.TryWater(Feet,out var water))
            { Choose(Activity.Drink,water,60); return; }
            if (_hungry)
            {
                if (meat!=null) { Choose(Activity.Feed,meat.Feet,2,meat); return; }
                if (prey!=null) { Choose(Activity.Hunt,prey.Feet,2,prey); return; }
                if (_diet!=Diet.Carnivore && ForestHabitat.TryPlants(Feet,out var plant))
                { Choose(Activity.Graze,plant,25); return; }
            }
            if (_thirsty && ForestHabitat.TryWater(Feet,out water))
            { Choose(Activity.Drink,water,60); return; }
            if (State==Activity.Hunt || State==Activity.Feed) Interrupt();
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
            if (!_motor.enabled) return;
            _think-=dt;
            if (_think<=0)
            {
                Decide();
                _think=State==Activity.Hunt || State==Activity.Flee ? .26f : Roll(.52f,.95f);
            }
            if (State==Activity.Rest) { _motor.Move(Vector3.down*(dt*6)); return; }
            if ((State==Activity.Hunt || State==Activity.Feed) &&
                (_food==null || !_food._owner || (State==Activity.Hunt ? !_food.Alive : !_food._body.Edible)))
            { Interrupt(); return; }
            var delta=Flat(_goal-Feet);
            float stop=_food!=null ? _reach + _food._motor.radius+.35f :
                State==Activity.Drink ? Mathf.Max(.48f,_motor.radius*.65f) : Mathf.Max(.67f,_reach*.65f);
            if (delta.sqrMagnitude<=stop*stop)
            {
                _speed=0;
                if (State==Activity.Hunt || State==Activity.Feed)
                {
                    if (!_hungry || Vector3.Distance(_food.Feet,Feet)>stop+1 || !Visible(_food))
                    { Interrupt(); return; }
                    if (State==Activity.Hunt)
                    {
                        if (Time.time>=_nextBite)
                        {
                            _nextBite=Time.time+1.35f;
                            _owner.AnimalAttack();
                            _food._owner.WildBite(_species=="TRex" ? 65 : 19);
                        }
                        return;
                    }
                }
                if (State==Activity.Drink || State==Activity.Graze || State==Activity.Feed)
                {
                    if (State==Activity.Drink ? !_thirsty : !_hungry) { Interrupt(); return; }
                    _mealTime+=dt;
                    if (_mealTime<2.4f) return;
                    if (State==Activity.Drink) { Thirst=.08f; _thirsty=false; }
                    else
                    {
                        if (State==Activity.Feed && !_food._body.TryFeed()) { Interrupt(); return; }
                        Hunger=.12f; _hungry=false;
                    }
                    Choose(Activity.Rest,Feet,Roll(2,4));
                    return;
                }
                _until=0; return;
            }
            _mealTime=0;
            Walk(delta,dt);
        }

        // Reuse each steering probe between decisions. Sweep several candidate strides
        // in a consistent direction around obstacles rather than snapping to a waypoint.
        private void Walk(Vector3 delta,float dt)
        {
            _steer-=dt;
            bool fast=State==Activity.Flee || State==Activity.Hunt;
            if (_steer<=0)
            {
                _steer=.16f;
                _heading=Vector3.zero;
                for(int i=0;i<=8;i++)
                {
                    float angle=((i+1)/2)*32*_avoid*(i%2==0 ? -1 : 1);
                    var d=Quaternion.Euler(0,angle,0)*delta.normalized;
                    var probe=Feet+d*Mathf.Min(delta.magnitude,fast ? 1.45f : .82f);
                    if (!ForestHabitat.CanStep(Feet,probe,_motor.radius,_root)) continue;
                    _heading=d; break;
                }
            }
            if (_heading==Vector3.zero)
            {
                if ((_blocked+=dt)>1.2f) { _avoid=-_avoid; _blocked=0; Interrupt(); }
                return;
            }
            _blocked=0;
            _root.rotation=Quaternion.RotateTowards(_root.rotation,Quaternion.LookRotation(_heading),
                (_body.IsLarge ? 80 : 145)*dt);
            float speed=fast ? (_body.IsLarge ? 4.5f : 5.6f) : _species=="Compsognathus" ? 1.65f : 1.2f;
            _speed=Mathf.MoveTowards(_speed,speed*Mathf.Clamp01(Vector3.Dot(_root.forward,_heading)),dt*4);
            _motor.Move((_root.forward*_speed+Vector3.down*7)*dt);
        }
    }
}
