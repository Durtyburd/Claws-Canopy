using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Standalone only. Simulate fixed update order, synthetic level ground and
    // indexed resources. CPU includes sampling, excludes compilation and setup.
    static class NightBenchmark
    {
        const int Hz=30, Seconds=1200;
        const float Dt=1f/Hz;

        // Six authored start XZs, rounded from LoggingForestBlockout. Group offsets
        // use the host ranges without rejecting terrain or overlap. IDs are local.
        static PrototypeHuntTarget[] Spawn(int seed)
        {
            var actors=new List<PrototypeHuntTarget>();
            var rng=new Random(seed);
            void Add(string species,float x,float z,bool large,float length,float radius,float height)
            {
                var actor=new PrototypeHuntTarget(large,x,float.NaN,species,(uint)actors.Count+1,length,radius,height);
                actor.transform.position=new Vector3(x,0,z);
                actor.transform.rotation=Quaternion.LookRotation(Vector3.forward);
                actors.Add(actor);
            }
            void Group(bool compy,int count,int x,int z)
            {
                x+=rng.Next(-8,9);
                z+=rng.Next(-6,7);
                for(int i=0;i<count;i++)
                {
                    float px=x+rng.Next(-11,12), pz=z+rng.Next(-10,11);
                    if (compy) Add("Compsognathus",px,pz,false,1,.11f,.43246f);
                    else Add("Pachycephalosaurus",px,pz,false,3,.45f,1.70848f);
                }
            }
            Add("Raptor",-65,31,false,3,.42035f,1.497f);
            Add("Raptor",-66.55f,110.95f,false,3,.42035f,1.497f);
            Add("Raptor",80,102,false,3,.42035f,1.497f);
            Add("Iguanodon",-48,123,true,10,.75f,4.364f);
            Add("Parasaurolophus",-64,121,true,9,.6816f,3.575f);
            Add("TRex",-57.17f,45.83f,true,12,1.2f,5.659f);
            Group(true,5,-39,39);
            Group(false,2,34,108);
            return actors.ToArray();
        }

        sealed class Sample
        {
            public Vector3 anchor;
            public int edge, bank, walking, longest, stalls, hungry, thirsty, alive, flee, follow, hunt;
            public void Tick(PrototypeHuntTarget actor)
            {
                if (actor.IsDead) return;
                var brain=actor.animal;
                alive++;
                if (brain.Hunger>=.67f) hungry++;
                if (brain.Thirst>=.72f) thirsty++;
                if (brain.State==Wildlife.Activity.Flee) flee++;
                if (brain.State==Wildlife.Activity.Follow) follow++;
                if (brain.State==Wildlife.Activity.Hunt) hunt++;
                if (!brain.Walking || (actor.transform.position-anchor).sqrMagnitude>=.25f)
                {
                    anchor=actor.transform.position;
                    walking=0;
                }
                else if (++walking==5*Hz)
                {
                    stalls++;
                    var p=actor.transform.position;
                    if (Math.Abs(p.z-70)<3) bank++;
                    else if (Math.Abs(p.x)>139 || p.z>161 || p.z< -20) edge++;
                }
                longest=Math.Max(longest,walking);
            }
        }

        static string Night(int seed,string scenario,bool print)
        {
            bool pinned=scenario=="pin90";
            Physics.openRiver=scenario=="open";
            Wildlife.BeginNight(seed);
            Time.time=0;
            Time.frameCount=0;
            Physics.blocked=Physics.blockPositive=Physics.noGround=false;
            Physics.occupiedX=float.NaN;
            CharacterController.pinned=false;
            CharacterController.bounded=true;
            for(int x=-132;x<=132;x+=12)
            {
                WildlifeTests.Site("Banks",x,68);
                WildlifeTests.Site("Banks",x,72);
                if (x%24==0)
                    for(int z=-12;z<163;z+=24) WildlifeTests.Site("Plants",x,z);
            }
            var actors=Spawn(seed);
            var samples=new Sample[actors.Length];
            for(int i=0;i<actors.Length;i++) samples[i]=new Sample { anchor=actors[i].transform.position };
            var victims=new HashSet<Wildlife>();
            int duplicates=0;
            void Killed(Wildlife victim) { if (!victims.Add(victim)) duplicates++; }
            Wildlife.Predation+=Killed;
            Physics.rays=Physics.lines=Physics.overlaps=0;
            using var process=Process.GetCurrentProcess();
            var start=process.TotalProcessorTime;
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            // Compare one-second fingerprints and final counts on an independent replay.
            ulong hash=14695981039346656037UL;
            void Mix(int n) { hash=unchecked((hash^(uint)n)*1099511628211UL); }
            try
            {
                for(int frame=1;frame<=Seconds*Hz;frame++)
                {
                    Time.frameCount=frame;
                    Time.time=frame/(float)Hz;
                    actors[4].motor.immobilized=pinned && frame<=90*Hz;
                    for(int i=0;i<actors.Length;i++)
                    {
                        var a=actors[i];
                        a.Step(Dt);
                        samples[i].Tick(a);
                        if (frame%Hz!=0) continue;
                        Mix((int)a.animal.State);
                        Mix(BitConverter.SingleToInt32Bits(a.transform.position.x));
                        Mix(BitConverter.SingleToInt32Bits(a.transform.position.z));
                        Mix(BitConverter.SingleToInt32Bits(a.animal.Hunger));
                        Mix(BitConverter.SingleToInt32Bits(a.animal.Thirst));
                        Mix(BitConverter.SingleToInt32Bits(a.health));
                        Mix(a.cargo.meals);
                    }
                }
            }
            finally { Wildlife.Predation-=Killed; CharacterController.bounded=false; Physics.openRiver=false; }
            allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            double cpu=(process.TotalProcessorTime-start).TotalMilliseconds;
            int bank=0,edge=0;
            int live=0,hungry=0,thirsty=0,stalls=0,longest=0,h=0,t=0,total=0,flee=0,follow=0,hunt=0;
            var survivors=new Dictionary<string,int>();
            for(int i=0;i<actors.Length;i++)
            {
                var a=actors[i];
                var s=samples[i];
                string key=a.cargo.SpeciesKey;
                survivors.TryAdd(key,0);
                if (!a.IsDead)
                {
                    live++;
                    survivors[key]++;
                    if (a.animal.Hunger>=.67f) hungry++;
                    if (a.animal.Thirst>=.72f) thirsty++;
                }
                h+=s.hungry; t+=s.thirsty; total+=s.alive;
                bank+=s.bank; edge+=s.edge; stalls+=s.stalls; longest=Math.Max(longest,s.longest);
                flee+=s.flee; follow+=s.follow; hunt+=s.hunt;
                if (print && scenario=="flat" && (s.hungry>600*Hz || s.thirsty>300*Hz))
                    Console.WriteLine($"  {key} #{a.netId} hungry={s.hungry/Hz}s thirsty={s.thirsty/Hz}s hunt={s.hunt/Hz}s stalls={s.stalls} end=({a.transform.position.x:F1},{a.transform.position.z:F1})");
            }
            string result=$"{seed} {scenario} {hash:X16} {string.Join("/",survivors.Values)} {victims.Count}/{duplicates} {hungry}/{thirsty} {100.0*h/total:F2}/{100.0*t/total:F2} {stalls}/{bank}/{edge}/{(longest>=5*Hz?longest*Dt:0):F1} {flee/Hz}/{follow/Hz}/{hunt/Hz} {Physics.lines}/{Physics.rays}/{Physics.overlaps}";
            if (print) Console.WriteLine($"{result} {cpu:F1} {allocated}");
            if (live+victims.Count!=actors.Length || duplicates!=0) throw new Exception("Death accounting failed");
            return result;
        }

        internal static void Run()
        {
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            Night(0,"flat",false); // warm up the same code paths
            Console.WriteLine("seed case hash R/I/P/T/C/Pach kills/duplicate finalH/T alive%H/T stalls/bank/edge/maxSec flee/follow/huntSec sight/rays/overlaps CPUms bytes");
            foreach(int seed in new[]{19,41,73,101,211,503})
            foreach(string scenario in new[]{"flat","pin90","open"})
            {
                string first=Night(seed,scenario,true);
                if (first!=Night(seed,scenario,false)) throw new Exception($"Replay mismatch {seed}/{scenario}");
            }
            Console.WriteLine("PASS 18 nights plus independent replays");
        }
    }
}
