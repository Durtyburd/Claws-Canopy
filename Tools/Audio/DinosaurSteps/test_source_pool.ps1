$ErrorActionPreference='Stop'
# Exercise the exact guarded helper against deterministic, silent test doubles.
# No Unity assemblies, audio devices, executable output or project build.
$root=Resolve-Path "$PSScriptRoot/../../.."
$helper=Get-Content -Raw "$root/Assets/Scripts/Prototype/DinosaurSteps.cs"
$stubs=@'
namespace UnityEngine {
 public class Object {
  public bool destroyed; public static implicit operator bool(Object o)=>o!=null && !o.destroyed;
  public static void Destroy(Object point,float t){throw new Exception("unexpected delayed source destruction");}
 }
 public struct Vector3 {public float x,y,z; public float sqrMagnitude=>x*x+y*y+z*z; public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3{x=a.x-b.x,y=a.y-b.y,z=a.z-b.z};}
 public class Animator : Object {
  public static int StringToHash(string s)=>s.GetHashCode();
  public bool isActiveAndEnabled=true,isInitialized=true,transition;
  public int layerCount=1; public float speed=1; public AnimatorStateInfo state;
  public bool IsInTransition(int l)=>transition;
  public AnimatorStateInfo GetCurrentAnimatorStateInfo(int l)=>state;
 }
 public struct AnimatorStateInfo {public int fullPathHash; public float normalizedTime;}
 public static class Time {public static float unscaledTime; public static float deltaTime=.02f,timeScale=1;public static double timeAsDouble;}
 public class AudioListener:Object {
  public static bool pause;
  public static float volume=1f;
  public bool isActiveAndEnabled=true;
  public GameObject transform=new GameObject("listener");
 }
 public class Camera:Object {
  public static int lookups;
  public static Camera current=new Camera();
  public static Camera main {get{lookups++;return current;}}
  public AudioListener ear=new AudioListener();
  public T GetComponent<T>() where T:class=>ear as T;
 }
 public class AudioClip:Object {public float length=.5f;public string name;}
 public static class Resources {
  public static HashSet<string> keys;
  public static T Load<T>(string s) where T:class =>keys.Contains(s)?new AudioClip{name=s.Split('/')[1]} as T:null;
 }
 public class GameObject:Object {
  public GameObject(string s){} public GameObject transform=>this;
  public Vector3 position;
  public T AddComponent<T>() where T:new(){
   T component=new T();
   if(component is AudioSource s){s.transform=this; AudioSource.created.Add(s);}
   return component;
  }
 }
 public enum AudioRolloffMode {Logarithmic,Linear}
 public class AudioSource:Object {
  public static readonly List<AudioSource> created=new List<AudioSource>();
  public GameObject transform;
  public bool ignoreListenerVolume,ignoreListenerPause,loop;
  public bool isActiveAndEnabled=true;
  public void Stop(){started=false;}
  public bool playOnAwake=true,started;
  public bool isPlaying=>started && !AudioListener.pause;
  public AudioClip clip;
  public float spatialBlend,dopplerLevel=1,minDistance,maxDistance;
  public AudioRolloffMode rolloffMode;
  public void Play(){if(ignoreListenerVolume||ignoreListenerPause||loop||!clip||playOnAwake||spatialBlend!=1||dopplerLevel!=0||minDistance!=1||maxDistance!=30||rolloffMode!=AudioRolloffMode.Linear)throw new Exception("settings");started=true;}
 }
 public static class Debug {public static void LogError(string message)=>throw new Exception(message);public static void Log(string message){}}
}
namespace ClawCanopy.Prototype {
 public class Offline {
  static void Check(bool ok,string m){if(!ok)throw new Exception(m);}
  public static void Test(string[] csv,string[] names) {
   Resources.keys=new HashSet<string>(); foreach(var n in names) Resources.keys.Add("DinosaurSteps/"+n);
   var a=new Animator(); var d=new DinosaurSteps(); var p=new Vector3();
   var codes=new int[5];
   foreach(var line in csv){
    var r=line.Replace("\"","").Split(',');
    Time.timeAsDouble=double.Parse(r[2],System.Globalization.CultureInfo.InvariantCulture);
    a.state.normalizedTime=float.Parse(r[3],System.Globalization.CultureInfo.InvariantCulture);
    a.state.fullPathHash=Animator.StringToHash("Base Layer.Velociraptor_"+r[1]);
    p.x=float.Parse(r[5],System.Globalization.CultureInfo.InvariantCulture);
    p.z=float.Parse(r[6],System.Globalization.CultureInfo.InvariantCulture);
    var c=d.Sample(a,p,r[4]=="1"); codes[c]++;
    if(c>0)Check(r[1]==(c<=2?"Walk":"Run"),"mode");
   }
   for(int i=1;i<=4;i++) Check(codes[i]==2,"sweep "+i+"="+codes[i]);
   foreach(string family in new[]{"T-Rex","Velociraptor","Pachycephalosaurus","Iguanodon"}) {
    a.state.fullPathHash=Animator.StringToHash("Base Layer."+family+"_Walk");
    byte Tick(float phase,float distance,bool ok=true){
     p.z+=distance; a.state.normalizedTime=phase;Time.timeAsDouble+=.02;return d.Sample(a,p,ok);
    }
    Check(Tick(.46f,.05f)==0&&Tick(.51f,.05f,false)==0&&Tick(.55f,.05f)==0,"excluded");
    Check(Tick(.99f,.05f)==0&&Tick(1.01f,12)==0,"jump");
    Check(Tick(1.49f,.05f)==0&&Tick(1.51f,0)==0,"idle");
    a.transition=true;Check(Tick(1.99f,.05f)==0,"blend");a.transition=false;
    Check(Tick(2.01f,.05f)==0,"reentry");
    Tick(2.49f,.05f);AudioListener.pause=true;Check(Tick(2.51f,.05f)==2,"local audio pause blocked server sampling");AudioListener.pause=false;
    Tick(2.99f,.05f);Check(Tick(3.01f,.05f)==1,"resumption");
   }
   Action<uint,float> play=(id,x)=>DinosaurSteps.Play(id,"Raptor",new Vector3{x=x},1);
   var sources=AudioSource.created;
   play(0,1); play(1,30); play(2,44);
   Check(sources.Count==0 && Camera.lookups==1,"zero, range or listener caching");
   play(1,1); play(2,2); play(1,3); play(1,4); play(1,5);
   Check(sources.Count==4 && DinosaurSteps.ActiveCount(1)==3 && DinosaurSteps.ActiveCount(2)==1,"per-owner cap");
   Check(sources[0].transform.position.x==1 && sources[2].transform.position.x==3,"fixed points");
   DinosaurSteps.Stop(0); DinosaurSteps.Stop(77);
   Check(DinosaurSteps.ActiveCount(2)==1 && DinosaurSteps.ActiveCount(1)==3,"unrelated stop");
   AudioListener.pause=true;
   DinosaurSteps.Stop(1); DinosaurSteps.Stop(1); play(3,1);
   AudioListener.pause=false;
   Check(DinosaurSteps.ActiveCount(1)==0 && DinosaurSteps.ActiveCount(2)==1 &&
         DinosaurSteps.ActiveCount(3)==0 && sources[0].clip==null,"paused interruption");
   play(3,10);
   Check(sources.Count==4 && sources[0].transform.position.x==10,"reuse after cancellation");
   DinosaurSteps.Stop(1);
   Check(DinosaurSteps.ActiveCount(3)==1,"stale stop after reassignment");
   sources[0].started=false;
   play(4,12);
   Check(DinosaurSteps.ActiveCount(3)==0 && DinosaurSteps.ActiveCount(4)==1 &&
         sources.Count==4 && sources[0].transform.position.x==12,"natural completion and reuse");
   for(uint id=5;id<=14;id++) play(id,id);
   int full=DinosaurSteps.PlaybackStarts;
   play(15,15);
   Check(full==DinosaurSteps.PlaybackStarts && sources.Count==12 && DinosaurSteps.ActiveCount(15)==0,
         "global cap");
   for(uint id=4;id<=14;id++) Check(DinosaurSteps.ActiveCount(id)==1,"stolen voice");
   Check(DinosaurSteps.ActiveCount(2)==1 && Camera.lookups==1,"isolated long tail or listener cache");
   for(uint id=1;id<=15;id++) DinosaurSteps.Stop(id);
   Camera.current.ear.transform.position=new Vector3{x=100};
   play(42,1); play(42,101);
   Check(DinosaurSteps.ActiveCount(42)==1 && sources[0].transform.position.x==101,"moving listener");
   sources[0].destroyed=true;
   Camera.current.ear.destroyed=true;
   Camera.current=new Camera(); Time.unscaledTime=2;
   play(42,99); play(42,1);
   Check(DinosaurSteps.ActiveCount(42)==1 && sources.Count==13 && Camera.lookups==2,"scene replacement");
   DinosaurSteps.Stop(42);
   Time.timeScale=0; play(2,1); Time.timeScale=1;
   Check(DinosaurSteps.ActiveCount(2)==0,"simulation pause");
   int prior=DinosaurSteps.PlaybackStarts;
   p=new Vector3();
   foreach(string key in new[]{"Compsognathus","Raptor","Pachycephalosaurus","Iguanodon","Parasaurolophus","TRex"})
    for(byte b=1;b<=4;b++){
     DinosaurSteps.Play(21,key,p,b); DinosaurSteps.Stop(21);
     Check(DinosaurSteps.LastClip==key+(b<=2?"_walk_":"_run_")+((b-1)%2+1),"mapping");
    }
   DinosaurSteps.Play("Raptor",p,0); DinosaurSteps.Play("TRex",p,5); DinosaurSteps.Play("?",p,1);
   Check(DinosaurSteps.PlaybackStarts==prior+24,"diagnostics");
   DinosaurSteps.Play("Raptor",p,1);
   Check(DinosaurSteps.PlaybackStarts==prior+25 && DinosaurSteps.ActiveCount(0)==0,"test overload");
   Console.WriteLine("PASS caps 12/3, paused cancellation, owner isolation, reuse, range, listener cache and scene replacement.");
   Console.WriteLine("PASS 212 sweep observations, 8 contacts, four controller families, exclusion, pause, warp, re-entry, all 24 mappings and spatial settings via doubles.");
  }
 }
}
'@
Add-Type -TypeDefinition ("#define UNITY_STANDALONE_WIN"+[Environment]::NewLine+"#define DEVELOPMENT_BUILD"+[Environment]::NewLine+$helper+[Environment]::NewLine+$stubs)
$csv=Get-Content "$PSScriptRoot/sweep_observations.csv" | Select-Object -Skip 1
$clips=Get-ChildItem "$root/Assets/Art/Audio/Resources/DinosaurSteps" -Filter '*.wav'
[ClawCanopy.Prototype.Offline]::Test($csv,$clips.BaseName)
