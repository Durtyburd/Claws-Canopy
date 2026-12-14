            if(name.StartsWith("shelf"))
            {
                foreach(int fps in new[]{30,50,60,120})
                    foreach(string mode in new[]{"extended","interrupt","blocker","off","species"})
                        Replay(name,start,fps,mode);
            }
            else Replay(name,start,50,name.StartsWith("control")?"short":"invalid");
        }

        static void Replay(string name,Vector3 start,int fps,string mode)
        {
            Wildlife.BeginNight(19);
            Time.time=0;
            obstruction=false;
            var actor=new PrototypeHuntTarget(false,start.x,.1f,mode=="species"?"Raptor":"Compsognathus",26,1,.11f,.43246284f);
            actor.transform.position=start;
            actor.transform.rotation=Quaternion.LookRotation(Vector3.forward*(-1));
            var brain=actor.animal;
            MaroonCheck.TrialActor=mode=="off"?null:brain;
            MaroonCheck.Rays=MaroonCheck.Overlaps=0;
            brain.StageRoam(start+Vector3.forward*5,1,true);
            int first=-1,land=-1;
            Vector3 landing=start,stop=start;
            float dt=1f/fps;
            bool ok=false;
            for(int i=0;i<5*fps;i++)
            {
                Time.time+=dt;
                Time.frameCount++;
                if(brain.TrialSteps==4 && mode=="interrupt")
                {
                    brain.Interrupt();
                    ok=brain.TrialRemaining==0 && brain.TrialCredit==0 && !brain.Walking && brain.State==Wildlife.Activity.Rest;
                    break;
                }
                if(brain.TrialSteps==4 && mode=="blocker" && !obstruction)
                {
                    stop=actor.transform.position;
                    obstruction=true;
                }
                actor.Step(dt);
                var p=actor.transform.position;
                if(mode is "off" or "species" or "invalid")
                {
                    Expect(p==start && brain.TrialRemaining==0 && brain.TrialSteps==0,name+" unsafe movement");
                    if(Time.time>=1.1f) { ok=brain.TrialSearches==(mode=="invalid"?1:0); break; }
                    continue;
                }
                if(obstruction)
                {
                    Expect(p==stop && brain.TrialSteps==4,"moved after obstruction");
                    if(brain.TrialRemaining==0) { ok=brain.TrialCredit==0; break; }
                    continue;
                }
                if(brain.TrialSteps>0 && first<0) first=i;
                if(first>=0 && land<0 && brain.TrialRemaining==0)
                {
                    landing=p;
                    land=i;
                    Expect(At(p).n.y>=MathF.Cos(38*MathF.PI/180),"unsafe landing");
                    if(mode=="short") { ok=brain.TrialSearches==0; break; }
                }
                var delta=p-landing;
                delta.y=0;
                if(land>=0 && delta.magnitude>.5f)
                {
                    ok=brain.TrialSteps==27 && brain.TrialSearches==1 && first>0 &&
                        brain.State==Wildlife.Activity.Roam && At(p).n.y>=MathF.Cos(38*MathF.PI/180);
                    break;
                }
            }
            string label=$"{name} {fps} {mode} first={first} landing={land} steps={brain.TrialSteps} searches={brain.TrialSearches} queries={MaroonCheck.Rays}/{MaroonCheck.Overlaps}";
            Expect(ok,label);
            Console.WriteLine("PASS "+label);
            obstruction=false;
        }
    }
    static class MaroonCheck
    {
        public static Wildlife TrialActor;
        public static int Rays,Overlaps;
    }
    static class WildlifeContactRecorder
    {
        public static void Move(CharacterController motor,Vector3 v,Vector3? heading)=>motor.Move(v);
    }
    public static partial class Maroon
    {
