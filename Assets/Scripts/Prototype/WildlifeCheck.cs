using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Explicit development-only host check. Runs on an alternate port.
    /// First observe spontaneous movement. Then isolate fixtures for controlled
    /// animal interactions, death handoffs, and the next night's player reset.</summary>
    internal static class WildlifeCheck
    {
        private static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        internal static IEnumerator Run(string folder)
        {
            var manager=UnityEngine.Object.FindAnyObjectByType<PrototypeSessionManager>();
            if (manager.transport is PortTransport transport) transport.Port=17984;
            manager.StartHost();
            float end=Time.realtimeSinceStartup+20;
            while (PrototypePlayer.Active.Count==0 && Time.realtimeSinceStartup<end) yield return null;
            Check(PrototypePlayer.Active.Count==1,"Host spawn");
            var viewer=PrototypePlayer.Active[0];
            manager.BeginOrEndNight(viewer);
            yield return new WaitForSeconds(.65f);
            var animals=UnityEngine.Object.FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            var starts=new Dictionary<PrototypeHuntTarget,Vector3>();
            var roster=new Dictionary<string,PrototypeHuntTarget>();
            foreach (var a in animals)
            {
                var body=a.GetComponent<PrototypeCarcass>();
                Check(a.Animal!=null && !a.IsDead && a.GetComponentInChildren<Animator>().isInitialized,"No living rig "+body.SpeciesKey);
                roster[body.SpeciesKey]=a;
                starts[a]=a.transform.position;
            }
            Check(roster.Count==6,"Spawned "+string.Join(", ",roster.Keys));
            Check(manager.Run.Offers.Count==3,"Missing sightings");
            foreach(string offer in manager.Run.Offers) Check(roster.ContainsKey(offer.Split('|')[0]),"Invalid flyer");
            viewer.CmdPickOffer(1);
            yield return new WaitForSeconds(.3f);
            Check(manager.Run.SelectedOffer==1,"Cannot take optional flyer");
            Check(ForestHabitat.TryPlants(new Vector3(-58,0,108),out var plant),"No real feeding sites");
            Check(ForestHabitat.TryWater(new Vector3(-75,0,50),out var water),"No real drinking sites");
            yield return new WaitForSeconds(9);
            int movers=0;
            foreach(var a in animals)
            {
                Debug.Log("Ecology "+a.name+" "+a.Animal.State+" travel "+Vector3.Distance(starts[a],a.transform.position));
                if (Vector3.Distance(starts[a],a.transform.position)>.6f) movers++;
            }
            Check(movers>=3,"Only "+movers+" animals moved");
            Debug.Log("Wildlife: "+movers+"/"+animals.Length+" moved, food "+plant+" water "+water);
            // Stage the two additions under neutral inspection light without redirecting production AI.
            RenderSettings.ambientLight=new Color(.55f,.58f,.62f);
            foreach(var lamp in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if(lamp.type==LightType.Directional) lamp.intensity=1;
            Check(viewer.ApplyDevelopmentAction(0),"Inspection flight unavailable");
            viewer.SetDevelopmentFlashlight(true,false);
            foreach (var a in animals) a.enabled=false;
            foreach (string species in new[]{"Compsognathus","Pachycephalosaurus"})
            {
                var a=roster[species];
                var body=a.GetComponent<PrototypeCarcass>();
                float length=body.BodyLengthMetres;
                var aim=a.transform.position+Vector3.up*body.FittedDimensionsMetres.y*.54f;
                var eye=aim+a.transform.right*length*1.08f+Vector3.up*length*.18f;
                Check(viewer.StageDevelopmentView(eye-Vector3.up*viewer.EyeHeight,aim),"Cannot stage "+species);
                yield return new WaitForSeconds(.45f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,species+".png"));
                yield return new WaitForSeconds(.4f);
            }
            // Exercise actual food/water destinations with the ordinary locomotion code.
            var grazer=roster["Parasaurolophus"];
            void Place(PrototypeHuntTarget animal, Vector3 point)
            {
                var c=animal.GetComponent<CharacterController>();
                c.enabled=false;
                animal.transform.position=point+Vector3.up*.08f;
                c.enabled=true;
                Physics.SyncTransforms();
            }
            Place(grazer,water+Vector3.back*2);
            grazer.Animal.ProbeNeeds(.1f,.1f);
            grazer.Animal.Move(.016f);
            Check(grazer.Animal.State!=Wildlife.Activity.Drink && grazer.Animal.State!=Wildlife.Activity.Graze,"Unneeded meal");
            grazer.Animal.ProbeNeeds(.1f,.9f);
            grazer.Animal.Move(.016f);
            Check(grazer.Animal.State==Wildlife.Activity.Drink,"No drinking decision: "+grazer.Animal.State);
            for(int i=0;i<180 && grazer.Animal.Thirst>.2f;i++) grazer.Animal.Move(.05f);
            Check(grazer.Animal.Thirst<.2f,"Could not drink at "+grazer.transform.position+" site "+water);
            Check(ForestHabitat.TryPlants(new Vector3(-91,0,28),out plant),"No herbivore patch");
            Place(grazer,plant);
            grazer.Animal.ProbeNeeds(.92f,.1f);
            grazer.Animal.Move(.016f);
            Check(grazer.Animal.State==Wildlife.Activity.Graze,"No grazing decision: "+grazer.Animal.State);
            for(int i=0;i<320 && grazer.Animal.Hunger>.2f;i++) grazer.Animal.Move(.05f);
            Check(grazer.Animal.Hunger<.2f,"Could not graze near "+plant);
            var kill=roster["Pachycephalosaurus"];
            var remains=kill.GetComponent<PrototypeCarcass>();
            int before=remains.Value;
            kill.WildBite(10000);
            int after=remains.Value;
            Check(after<before && remains.TryFeed() && remains.Value<after,"Predation or feeding did not lower value");
            foreach(var pair in roster)
            {
                var a=pair.Value;
                if(!a.IsDead) a.TakeDamage(10000);
            }
            yield return new WaitForSeconds(1.7f);
            foreach (var pair in roster)
            {
                var fall=pair.Value.GetComponent<PrototypeCreatureRagdoll>();
                Check(fall && fall.IsActive && fall.ArticulatedBodyCount>=8,"Ragdoll missing: "+pair.Key);
                foreach (var part in pair.Value.GetComponentsInChildren<Rigidbody>())
                    Check(!part.isKinematic && Vector3.Distance(part.position,pair.Value.transform.position)<16,"Detached "+pair.Key+"/"+part.name);
            }
            Check(viewer.StageDevelopmentView(new Vector3(0,.25f,12),new Vector3(0,1,18)),"Player setup");
            viewer.ApplyDevelopmentAction(0);
            yield return new WaitForSeconds(.4f);
            viewer.ReceiveImpact(999,new Vector3(1,0,2));
            yield return new WaitForSeconds(1.55f);
            Check(viewer.Fall!=null && viewer.Fall.Active && viewer.Fall.BodyCount==11,"No player ragdoll");
            Check(viewer.Fall.MaxJointError<.25f && Vector3.Distance(viewer.Fall.PelvisPosition,viewer.transform.position)<6,
                "Player joint separation "+viewer.Fall.MaxJointError);
            ScreenCapture.CaptureScreenshot(Path.Combine(folder,"crew-fall.png"));
            yield return new WaitForSeconds(2.2f);
            Check(viewer.IsAlive && viewer.InShip && !viewer.Fall.Active,"Crew reset");
        }
    }
}
