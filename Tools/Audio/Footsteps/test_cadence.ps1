# Compile only these standalone sources into memory. Test doubles record requests, never play audio.
$ErrorActionPreference = 'Stop'
$tests = @'
namespace UnityEngine {
    internal class Object { public static implicit operator bool(Object obj) => obj != null; }
    internal struct Vector3 { public float x,y,z; }
    internal struct Bounds { public Vector3 center; }
    internal class Collider : Object {
        public string name; public Bounds bounds; public bool enabled=true, isTrigger=false;
    }
    internal class AudioClip : Object {}
    internal static class AudioListener { public static bool pause=false; }
    internal class AudioSource : Object {
        public bool playOnAwake, loop, ignoreListenerVolume, ignoreListenerPause, isActiveAndEnabled=true;
        public float spatialBlend, panStereo;
        public int count;
        public void PlayOneShot(AudioClip clip) { count++; }
        public void Stop() { count=0; }
    }
}
namespace ClawCanopy.Prototype {
    public static class FootstepChecks {
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        public static void Run(string[] files) {
            var clips = new Dictionary<string,AudioClip>();
            foreach (var file in files) clips[file] = new AudioClip();
            foreach (var fps in new[]{20,30,60,120}) foreach(var gait in new[]{StepGait.Walk,StepGait.Sprint,StepGait.Crouch}) {
                double speed = gait==StepGait.Walk ? 4 : gait==StepGait.Sprint ? 6 : 2;
                var model = new FootstepCadence(17);
                int count=0;
                string last=null;
                for(int i=0;i<=fps*12;i++) {
                    double d=speed*i/fps;
                    var key=model.Sample(.6*d,.8*d,1d/fps,true,gait,StepSurface.Leaves);
                    if(key==null) continue;
                    Check(key!=last && clips.ContainsKey(key),"Missing/repeated take");
                    count++;
                    last=key;
                }
                Check(count==(gait==StepGait.Walk?25:gait==StepGait.Sprint?37:16),"Distance cadence "+fps+" "+gait+" "+count);
            }
            var m=new FootstepCadence(12);
            string Walk(double x,bool grounded=true,StepSurface surface=StepSurface.Leaves) =>
                m.Sample(x,0,.1,grounded,StepGait.Walk,surface);
            for(int i=0;i<100;i++) Check(Walk(0)==null,"Stationary");
            Walk(.7); Walk(1.4);
            Check(Walk(2,false)==null && Walk(7)==null && Walk(7.7)==null,"Air/landing");
            Walk(8.4);
            Check(Walk(100)==null && Walk(100.7)==null,"Warp");
            Walk(101.4);
            Check(Walk(102,true,StepSurface.Unknown)==null && Walk(102.1)==null && Walk(102.8)==null,"Unsupported");
            Walk(103.5);
            Check(Walk(104.2,true,StepSurface.Timber).StartsWith("timber_walk_"),"Contact surface");
            m.Reset();
            Walk(0); Walk(.48); Walk(.96);
            Check(m.Sample(1.67,0,.1,true,StepGait.Crouch,StepSurface.Dirt).StartsWith("dirt_crouch_"),"Phase change");
            foreach(var side in new[]{"East","West"}) {
                string bridge="Dirt route - "+side+" bridge";
                Check(FootstepCadence.Surface(bridge,-6.5)==StepSurface.Timber,"Span");
                Check(FootstepCadence.Surface(bridge,6.6)==StepSurface.Unknown,"Shoulder");
            }
            Check(FootstepCadence.Surface("Dirt route - North bridge approach",0)==StepSurface.Dirt,"Approach");
            Check(FootstepCadence.Surface("Dirt route - unreviewed",0)==StepSurface.Unknown,"Unknown road");
            Check(FootstepCadence.Surface("South shaped forest terrain",0)==StepSurface.Leaves,"South");
            var source=new AudioSource { spatialBlend=1,panStereo=1,ignoreListenerVolume=true,ignoreListenerPause=true };
            var presenter=new LocalFootsteps(source,clips,77);
            Check(source.spatialBlend==0 && source.panStereo==0 && !source.ignoreListenerVolume && !source.ignoreListenerPause,"2D master");
            var floor=new Collider { name="North shaped forest terrain", bounds=new Bounds { center=new Vector3 { x=0 } } };
            void Move(bool local,bool ground,float z) {
                presenter.Tick(local,new Vector3{ x=0, y=z*3, z=z },.1f,StepGait.Walk,ground,floor);
            }
            for(int i=0;i<12;i++) Move(false,true,.4f*i);
            for(int i=0;i<12;i++) Move(true,false,.4f*i);
            Check(source.count==0,"Remote or airborne playback");
            for(int i=0;i<=5;i++) Move(true,true,.4f*i);
            Check(source.count==1,"Local XZ playback");
            presenter.Reset();
            for(int i=0;i<=10;i++) presenter.Tick(true,new Vector3{y=i},.1f,StepGait.Walk,true,floor);
            Check(source.count==0,"Vertical movement");
        }
    }
}
'@
$adapter = Get-Content -LiteralPath "$PSScriptRoot/../../../Assets/Scripts/Prototype/LocalFootsteps.cs" -Raw
$model = Get-Content -LiteralPath "$PSScriptRoot/../../../Assets/Scripts/Prototype/FootstepCadence.cs" -Raw
Add-Type -TypeDefinition ($adapter + [Environment]::NewLine + ($model -replace '^using System;', '') + [Environment]::NewLine + $tests)
$files = Get-ChildItem -LiteralPath "$PSScriptRoot/audition" -Filter '*.wav'
[ClawCanopy.Prototype.FootstepChecks]::Run($files.BaseName)
'PASS distance, cadence, resets, surface selection and local audio requests'
