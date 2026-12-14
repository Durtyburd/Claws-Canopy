            if(name=="28" || name=="29")
            {
                bool west=name=="29";
                Vector3 goal=west ? new(54,-.508f,64.645f) : new(129,-.5f,62.943f);
                float yaw=west ? 28.29f : -7.85f;
                foreach(int fps in new[]{30,50,60,120})
                foreach(int side in new[]{1,-1})
                foreach(float angle in new[]{yaw,0,30,60,90,120,150,180,210,240,270,300,330})
                    RunTurn(name,start,goal,angle,side,fps,false);
            }
        }

        public static bool precise,checkedTurn;
        static void RunTurn(string name,Vector3 start,Vector3 goal,float yaw,int side,int fps,bool reverse)
        {
            Wildlife.BeginNight(19);
            Time.time=0;
            float dt=1f/fps;
            var actor=new PrototypeHuntTarget(false,start.x,.1f,"Compsognathus",26,1,.11f,.43246284f);
            actor.transform.position=start;
            actor.transform.rotation=Quaternion.Euler(0,yaw,0);
            var brain=actor.animal;
            brain.ProbeNeeds(.1f,1);
            brain.StageRoam(goal,side,true);
            long rays=Physics.rays, overlaps=Physics.overlaps;
            int first=-1;
            float maxZ=start.z,dist=0,gain=0,path=0,maxError=0;
            int holds=0,longest=0,changes=0;
            Vector3 previous=Vector3.zero;
            string outcome="timeout";
            int i=0;
            for(;i<6*fps;i++)
            {
                if(reverse && i>0 && i%(fps*2/5)==0)
                {
                    goal=start-(goal-start);
                    brain.Redirect(goal);
                }
                Time.time+=dt;
                Time.frameCount++;
                var before=actor.transform.position;
                actor.Step(dt);
                var end=actor.transform.position;
                if(fps==50 && side==1 && (yaw==28.29f || yaw==-7.85f))
                {
                    var recorded=name=="29" ? Route29 : Route28;
                    if(i<recorded.Length)
                    {
                        var err=end-recorded[i];
                        err.y=0;
                        maxError=Math.Max(maxError,err.magnitude);
                    }
                }
                maxZ=Math.Max(maxZ,end.z);
                var motion=end-before;
                motion.y=0;
                path+=motion.magnitude;
                if(first<0 && motion.magnitude>.0001f) first=i;
                var heading=brain.SampleHeading??Vector3.zero;
                if(heading!=Vector3.zero && previous!=Vector3.zero && Vector3.Dot(heading,previous)<.99f)
                    changes++;
                previous=heading;
                holds=heading!=Vector3.zero && motion.magnitude<.0001f ? holds+1 : 0;
                longest=Math.Max(longest,holds);
                var d=end-start;
                d.y=0;
                dist=d.magnitude;
                var toward=goal-start;
                toward.y=0;
                gain=toward.magnitude-(toward-d).magnitude;
                if(Physics.normalAt(end).y<.788f) { outcome="edge"; break; }
                if(brain.State!=Wildlife.Activity.Drink) { outcome="reset"; break; }
                if(dist>=1.45f) { outcome="displaced"; break; }
            }
            Console.WriteLine(FormattableString.Invariant($"{name},{checkedTurn},{precise},{fps},{side},{yaw},{outcome},{first},{i},{maxZ:F5},{dist:F4},{gain:F4},{path:F4},{Physics.rays-rays},{Physics.overlaps-overlaps},{longest},{changes},{maxError:F6}"));
        }
        public static void Run()
        {
            foreach(bool check in new[]{false,true})
            foreach(bool fine in new[]{false,true})
            {
                checkedTurn=check; precise=fine;
                // CASES
                Physics.normalAt=p=>Vector3.up;
                Physics.groundPoint=p=>new Vector3(p.x,0,p.z);
                var start=new Vector3(40,.015f,40);
                foreach(int fps in new[]{30,50,60,120})
                {
                    RunTurn("uturn",start,start-Vector3.forward*8,0,1,fps,false);
                    RunTurn("straight",start,start+Vector3.forward*8,0,1,fps,false);
                    RunTurn("flip",start,start+Vector3.forward*8,90,1,fps,true);
                }
            }
        }
    }
}
