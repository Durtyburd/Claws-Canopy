using System;
using UnityEngine;
using static ClawCanopy.Prototype.Wildlife.Activity;

namespace ClawCanopy.Prototype
{
    // Compile outside Assets via run_wildlife.py. Real decision ticks, no Unity physics.
    static class WildlifeTests
    {
        static float dt;
        static int checks;
        static void Expect(bool ok, string note)
        {
            if (!ok)
                throw new Exception($"{note} at {Time.time:F2}s, dt={dt}");
            checks++;
        }

        static void Reset()
        {
            Wildlife.BeginNight(19);
            Time.time = 0;
            CharacterController.pinned = true;
            Physics.blocked = Physics.noGround = Physics.blockPositive = false;
            Physics.occupiedX = float.NaN;
        }

        // Populate the real spatial buckets without adding a gameplay test hook.
        static void Site(string name,float x,float z=69)
        {
            if (!float.IsFinite(x)) return;
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic;
            var habitat=typeof(ForestHabitat);
            var map=habitat.GetField(name,flags).GetValue(null);
            habitat.GetMethod("Index",flags).Invoke(null,new object[]{map,new Vector3(x,0,z)});
        }

        static PrototypeHuntTarget Grazer(float hunger, float thirst, float food, float water)
        {
            Reset();
            Site("Plants",food);
            Site("Banks",water);
            var actor = new PrototypeHuntTarget(false, 0, hunger, "Parasaurolophus");
            actor.transform.position=new Vector3(0,0,69);
            actor.animal.ProbeNeeds(hunger, thirst);
            return actor;
        }

        static void Advance(PrototypeHuntTarget actor, float seconds)
        {
            int count = (int)Math.Round(seconds / dt);
            for (int i = 0; i < count; i++)
            {
                Time.time += dt;
                Time.frameCount++;
                actor.Step(dt);
            }
        }

        static void Needs()
        {
            foreach (bool blocked in new[]
            {
                false,
                true
            }

            )
            {
                // A clear probe with a pinned motor and repeated failed probes must
                // both release the commitment. The alternate site is at the feet.
                var actor = Grazer(.78f, 1, 0, 8);
                Physics.noGround = blocked;
                Advance(actor, 6);
                Expect(actor.animal.Meal == Graze && actor.animal.Hunger > .75f, "early relief or no fallback");
                Advance(actor, 3);
                Expect(actor.animal.Hunger < .2f && actor.animal.Thirst == 1, "blocked bank");
                Physics.noGround = false;
                Advance(actor, 6);
                Expect(actor.animal.State != Drink, "bank retried too early");
                Advance(actor, 4);
                Expect(actor.animal.State == Drink, "bank cooldown never expired");
                actor = Grazer(1, .8f, 8, 0);
                Physics.noGround = blocked;
                Advance(actor, 1);
                Expect(actor.animal.State == Graze, "hunger priority");
                Advance(actor, 8);
                Expect(actor.animal.Thirst < .2f && actor.animal.Hunger == 1, "blocked plant");
            }

            foreach (var pair in new[]
            {
                (2, 8, Graze),
                (8, 2, Drink),
                (2, 2, Drink)
            }

            )
            {
                var actor = Grazer(1, 1, pair.Item1, pair.Item2);
                Advance(actor, 1);
                Expect(actor.animal.State == pair.Item3, "saturated tie");
            }

            var pinned = Grazer(1, 1, 7, 8);
            Advance(pinned, 12);
            Expect(pinned.animal.Hunger == 1 && pinned.animal.Thirst == 1 && pinned.animal.State != Drink && pinned.animal.State != Graze, "both sites unavailable");
            Site("Banks",0);
            Advance(pinned, 4);
            Expect(pinned.animal.Thirst < .2f, "different bank incorrectly excluded");
            var walker = Grazer(.1f, 1, float.NaN, 15);
            CharacterController.pinned = false;
            Advance(walker, 15);
            Expect(walker.animal.Thirst < .2f, "progress mistaken for stall");
        }

        static void Alternatives()
        {
            foreach (bool water in new[]{true,false})
            {
                string map=water ? "Banks" : "Plants";
                var actor=water ? Grazer(.1f,1,float.NaN,2) : Grazer(1,.1f,2,float.NaN);
                Site(map,2.4f);   // Same blocked patch.
                Site(map,0,71);   // Closer across river.
                Site(map,4);      // No ground on first stride.
                Site(map,-5);     // Occupied endpoint.
                Site(map,-7);     // First usable alternative.
                Site(map,-12);
                Physics.blockPositive=true;
                Physics.occupiedX=-5;
                Advance(actor,5.5f);
                Vector3 nearest;
                bool available=water ? ForestHabitat.TryWater(actor.transform.position,out nearest)
                    : ForestHabitat.TryPlants(actor.transform.position,out nearest);
                Expect(available && nearest.x==2,map+" failure leaked to another animal");
                CharacterController.pinned=false;
                Advance(actor,9);
                Expect(actor.transform.position.x < -6 && actor.transform.position.x > -8,
                    map+" chose wrong fallback");
                Expect((water ? actor.animal.Thirst : actor.animal.Hunger)<.2f,map+" alternate consumption");
            }

            var alone=Grazer(1,.1f,2,float.NaN);
            Site("Plants",0,71);
            Site("Plants",2.5f);
            Advance(alone,8);
            Expect(alone.animal.State!=Graze && alone.animal.Hunger==1,"invalid fallback without valid site");
            var pinned=Grazer(1,.1f,2,float.NaN);
            Site("Plants",-5);
            Advance(pinned,12);
            Expect(pinned.animal.State!=Graze && pinned.animal.Hunger==1,"two failures bounced");
            Advance(pinned,7);
            Expect(pinned.animal.State==Graze,"first failed site did not reopen");
        }

        static void Danger()
        {
            var grazer = Grazer(.9f, .1f, 0, float.NaN);
            var rex = new PrototypeHuntTarget(true, -4, .1f);
            rex.transform.position=new Vector3(-4,0,69);
            Advance(grazer, 1);
            Expect(grazer.animal.State == Flee, "initial approach");
            Advance(grazer, 7);
            Expect(grazer.animal.Hunger < .2f, "passive threat kept renewing");
            Physics.blocked = true;
            Advance(grazer, .4f);
            Physics.blocked = false;
            Advance(grazer, 1);
            Expect(grazer.animal.State != Flee, "brief lost sight renewed flight");
            rex.animal.ProbeNeeds(1, .1f);
            rex.Step(dt);
            Advance(grazer, 1);
            Expect(grazer.animal.State == Flee, "hunt must override familiarity");
            rex.animal.ProbeNeeds(.1f, .1f);
            rex.transform.position = new Vector3(-12, 0, 69);
            Advance(grazer, 4);
            rex.transform.position = new Vector3(-4, 0, 69);
            Advance(grazer, 1);
            Expect(grazer.animal.State == Flee, "return after separation");
        }

        static void Hunt(bool reverse)
        {
            Reset();
            CharacterController.pinned = false;
            var rex = new PrototypeHuntTarget(true, -4, .95f);
            var compy = new PrototypeHuntTarget(false, 1.4f, .1f);
            float feeding = 0;
            bool fled = false;
            while (Time.time < 20 && compy.cargo.meals == 0)
            {
                Time.frameCount++;
                Time.time += dt;
                if (reverse)
                    compy.Step(dt);
                rex.Step(dt);
                if (!reverse)
                    compy.Step(dt);
                fled |= compy.animal.State == Flee;
                if (rex.animal.Meal == Feed && feeding == 0)
                    feeding = Time.time;
            }

            Expect(fled && compy.IsDead && compy.cargo.meals == 1 && rex.animal.Hunger < .2f, "hunt");
            Expect(feeding > 0 && Math.Abs(Time.time - feeding - 2.4f) < dt * 1.1f, "meal timing");
        }

        static int Main()
        {
            try
            {
                RunAll();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        static void RunAll()
        {
            foreach (int fps in new[]
            {
                15,
                30,
                60,
                120
            }

            )
            {
                dt = 1f / fps;
                Needs();
                Alternatives();
                Danger();
                Hunt(false);
                Hunt(true);
            }

            Console.WriteLine($"PASS {checks} offline assertions across four frame rates");
        }
    }
}
