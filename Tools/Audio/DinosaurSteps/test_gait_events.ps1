# Pure C# in memory. No executable, game libraries, device access or project build.
$ErrorActionPreference = 'Stop'
$checks = @'
namespace DinosaurStepStudy
{
    public static class Replay
    {
        static void Require(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
        }

        static double Number(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        static void Controls()
        {
            var clock = new GaitEvents();
            Contact Frame(double t, double phase, double z, Block b=Block.None,
                          Permission p=Permission.OrdinaryTravel, Gait g=Gait.Walk, bool ground=true)
                => clock.Observe(t,phase,0,z,g,ground,p,b);
            foreach (Block block in Enum.GetValues(typeof(Block)))
            {
                if (block==Block.None) continue;
                clock.Reset();
                Require(Frame(0,.45,0)==Contact.None,"join");
                Require(Frame(.05,.51,.1,block)==Contact.None,block.ToString());
                Require(Frame(.1,1.01,.2)==Contact.None,"catch-up after "+block);
            }
            foreach (Permission p in new[]{ Permission.Denied, Permission.Unknown, (Permission)99 })
            {
                clock.Reset();
                Frame(0,.45,0);
                Require(Frame(.05,.51,.1,p:p)==Contact.None,"permission");
                Require(Frame(.1,.54,.2)==Contact.None,"grant anchor");
            }
            void Reject(double t,double phase,double z,Gait g=Gait.Walk,bool ground=true)
            {
                clock.Reset();
                Frame(0,.49,0);
                Require(Frame(t,phase,z,g:g,ground:ground)==Contact.None,"discontinuity");
            }
            Reject(.02,.51,0);
            Reject(.02,.51,.001);
            Reject(.02,.51,12);
            Reject(.02,.51,.02,Gait.Idle);
            Reject(.02,.51,.02,Gait.Run);
            Reject(.02,.51,.02,ground:false);
            Reject(.02,.51,double.NaN);
            Reject(.02,double.PositiveInfinity,.02);
            Reject(.02,.49,.02);
            Reject(.02,.81,.02);
            Reject(.19,1.01,.02);
            Reject(0,.51,.02);
            Reject(.4,.51,.02);
            clock.Reset();
            Frame(0,.49,0);
            Require(Frame(.02,.50,.02)==Contact.Second,"boundary");
            Require(Frame(.04,.49,.04)==Contact.None && Frame(.06,.51,.06)==Contact.None,"rewind");
            Require(Frame(.08,.52,.08)==Contact.None,"duplicate");
            clock.Reset();
            clock.Observe(0,.99,0,0,Gait.Run,true,Permission.OrdinaryTravel,Block.None);
            Require(clock.Observe(.02,1.01,-.1,0,Gait.Run,true,Permission.OrdinaryTravel,Block.None)
                ==Contact.First,"XZ crossing");
        }

        public static void Run(string[] sweep, string[] fog)
        {
            Controls();
            var clock = new GaitEvents();
            var counts = new System.Collections.Generic.Dictionary<string,int>();
            string last = "";
            int excluded=0;
            foreach (string line in sweep)
            {
                var r = line.Replace("\"","").Split(',');
                string group = r[0]+" "+r[1];
                if (group!=last) clock.Reset();
                last=group;
                Gait gait = r[1]=="Walk" ? Gait.Walk : r[1]=="Run" ? Gait.Run : Gait.Idle;
                var hit = clock.Observe(Number(r[2]),Number(r[3]),Number(r[5]),Number(r[6]),
                    gait,r[4]=="1",Permission.OrdinaryTravel,gait==Gait.Idle ? Block.Airborne : Block.None);
                if (gait==Gait.Idle)
                {
                    Require(hit==Contact.None,"leap/landing/recovery");
                    excluded++;
                    continue;
                }
                if (!counts.ContainsKey(group)) counts[group]=0;
                if (hit!=Contact.None) counts[group]++;
            }
            Require(counts.Count==4 && sweep.Length==212 && excluded==74,"sweep coverage");
            foreach (var row in counts)
            {
                Require(row.Value==2,row.Key+" count "+row.Value);
                Console.WriteLine(row.Key+": "+row.Value+" illustrative crossings");
            }

            foreach (string role in new[]{"host","client"})
            {
                var control = new GaitEvents();
                clock.Reset();
                int observed=0, eligible=0;
                foreach (string line in fog)
                {
                    var r = line.Split(',');
                    if (r[0]!=role) continue;
                    bool host = role=="host";
                    Require(r[1]==(host ? "FogApproach" : "replica"),"fog mode");
                    double t=Number(r[3]), phase=Number(r[4]), x=Number(r[5]), z=Number(r[6]);
                    // Even granting ground support to both observers cannot authorize these steps.
                    Require(clock.Observe(t,phase,x,z,Gait.Walk,true,
                        host ? Permission.Denied : Permission.Unknown,host ? Block.CoverApproach : Block.None)
                        ==Contact.None,"fog leak");
                    if (control.Observe(t,phase,x,z,Gait.Walk,true,Permission.OrdinaryTravel,Block.None)
                        !=Contact.None) eligible++;
                    observed++;
                }
                Require(observed==(role=="host" ? 18 : 19) && eligible==1,"fog control");
                Console.WriteLine(role+" fog: 0 events, "+eligible+" counterfactual crossing");
            }
        }
    }
}
'@
$model = Get-Content -LiteralPath "$PSScriptRoot/GaitEvents.cs" -Raw
Add-Type -TypeDefinition ($model + [Environment]::NewLine + $checks)
$sweep = Get-Content -LiteralPath "$PSScriptRoot/sweep_observations.csv" | Select-Object -Skip 1
$fog = Get-Content -LiteralPath "$PSScriptRoot/fog_observations.csv" | Select-Object -Skip 1
[DinosaurStepStudy.Replay]::Run($sweep,$fog)
'PASS gait replay and suppression controls'
