$ErrorActionPreference='Stop'
# Replay the real solo listener waveform through the recorder in memory.
# Stub Unity's rolling stereo histories and redirect the sole output stream
# to memory. No Unity assemblies, devices, launches or files produced.
$root=Resolve-Path "$PSScriptRoot/../../.."
$source=Get-Content -Raw "$root/Assets/Scripts/Prototype/GuestCoverRecorder.cs"
$recording="$root/Builds/CrewPreview/CoverAudioChecks/20261214-084904-925-UTC/listener.wav"
$doubles=@'
namespace UnityEngine {
 public class Object { public static implicit operator bool(Object x)=>x!=null; }
 public class Clip:Object { public string name="ancient_canopy_loop"; }
 public class AudioSource:Object {
  public bool isPlaying=true, loop=true, mute=false;
  public float volume=1;
  public Clip clip=new Clip();
 }
 public static class Application { public static bool isBatchMode=false; }
 public enum AudioSpeakerMode { Mono,Stereo }
 public class AudioSettings {
  public static double dspTime=>AudioListener.end/48000d;
  public static int outputSampleRate=48000;
  public AudioSpeakerMode speakerMode=AudioSpeakerMode.Stereo;
  public static AudioSettings GetConfiguration()=>new AudioSettings();
 }
 public static class Time { public static double realtimeSinceStartupAsDouble=0; }
 public class AudioListener:Object {
  public static bool pause=false, split=false;
  public static float volume=1;
  public bool isActiveAndEnabled=true;
  public AudioSource bed=new AudioSource();
  public T[] GetComponents<T>()=>new[]{(T)(object)bed};
  public static int end,reads;
  public static byte[] raw;
  public static void GetOutputData(float[] x,int channel){
   for(int i=0;i<x.Length;i++)
    x[i]=BitConverter.ToInt16(raw,44+(end-x.Length+i)*4+channel*2)/32767f;
   if (++reads%3==0 && split) x[0]+=.01f;
  }
 }
}
namespace ClawCanopy.Prototype {
 internal class FileStream:MemoryStream {
  internal static FileStream Last;
  public FileStream(string path,FileMode mode,FileAccess access,FileShare share) {
   if (path!="client.listener.wav" || mode!=FileMode.CreateNew) throw new Exception("Unsafe export");
   Last=this;
  }
 }
 public static class RecorderReplay {
  static void Expect(bool ok,string why){if(!ok)throw new Exception(why);}
  static void Reject(Action action){
   try { action(); } catch(InvalidOperationException) {return;}
   throw new Exception("Unexpected acceptance");
  }
  static bool Feed(GuestCoverRecorder r,int frame) {
   AudioListener.end=frame;
   Time.realtimeSinceStartupAsDouble=frame/48000d;
   return r.Sample();
  }
  public static void Test(byte[] wav) {
   AudioListener.raw=wav;
   var ear=new AudioListener();
   var r=new GuestCoverRecorder(ear);
   Reject(r.MarkMute);
   int frames=(wav.Length-44)/4;
   for(int i=8192;i<=frames;i+=1024) {
    Expect(Feed(r,i)==(i>=48000) && r.Cursor==i,"Readiness or history mismatch");
    if(i==137216) {
     r.MarkMute();
     Reject(r.MarkMute);
     Reject(()=>r.Export(""));
     AudioListener.split=true;
     Feed(r,i);
     Expect(r.CursorAfter==-1,"Split observation closed mute");
     AudioListener.split=false;
     Feed(r,i);
     Expect(r.CursorBefore==i && r.CursorAfter==i && r.DspBefore==r.DspAfter,"Repeated cursor");
    }
   }
   Expect(r.Cursor==frames && r.CursorAfter==137216,"Wrong final cursor or moved bracket");
   string digest=r.Export("");
   using var sha=SHA256.Create();
   Expect(digest==BitConverter.ToString(sha.ComputeHash(wav)).Replace("-","").ToLowerInvariant(),
          "WAV hash mismatch");
   Expect(Convert.ToBase64String(wav)==Convert.ToBase64String(FileStream.Last.ToArray()),"PCM changed");
   Reject(()=>r.Export(""));
   Reject(()=>r.Sample());
   Time.realtimeSinceStartupAsDouble=0;
   r=new GuestCoverRecorder(ear);
   for(int i=8192;i<=49152;i+=1024) Feed(r,i);
   r.MarkMute();
   AudioListener.split=true;
   Feed(r,50176);
   AudioListener.split=false;
   Feed(r,51200);
   Expect(r.CursorBefore==49152 && r.CursorAfter==51200 && r.DspAfter>r.DspBefore,"Advanced cursor");
   Feed(r,70000);
   Expect(r.Cursor==51200,"Fabricated gap");
   Reject(()=>Feed(r,80000));
   AudioListener.pause=true;
   Reject(()=>new GuestCoverRecorder(ear));
   AudioListener.pause=false;
   AudioListener.volume=0;
   Reject(()=>new GuestCoverRecorder(ear));
   AudioListener.volume=1;
   ear.bed.mute=true;
   Reject(()=>new GuestCoverRecorder(ear));
   Console.WriteLine($"PASS {frames} exact stereo frames, SHA256 {digest}, equal and advanced mute brackets, split retry, gap and output controls");
  }
 }
}
'@
Add-Type -TypeDefinition ("#define UNITY_STANDALONE_WIN"+[Environment]::NewLine+"#define DEVELOPMENT_BUILD"+[Environment]::NewLine+$source+[Environment]::NewLine+$doubles)
[ClawCanopy.Prototype.RecorderReplay]::Test([System.IO.File]::ReadAllBytes($recording))
