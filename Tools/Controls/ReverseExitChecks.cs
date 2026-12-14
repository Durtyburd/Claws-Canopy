// Fixed level pose. No Unity rendering, collision solver, or network timing.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Handle
    {
        public bool destroyed;
        public static implicit operator bool(Handle h) => h != null && !h.destroyed;
        protected static void Destroy(Handle h) => h.destroyed=true;
    }
    record struct Vector2(float x,float y)
    {
        public float sqrMagnitude => x*x+y*y;
        public static Vector2 zero => default;
        public static Vector2 ClampMagnitude(Vector2 v,float limit)
        {
            float scale = limit / MathF.Max(limit,MathF.Sqrt(v.sqrMagnitude));
            return new(v.x*scale,v.y*scale);
        }
    }
    record struct Vector3(float x,float y,float z)
    {
        public float sqrMagnitude => x*x+y*y+z*z;
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 up => new(0,1,0);
        public static Vector3 down => new(0,-1,0);
        public static Vector3 ProjectOnPlane(Vector3 v,Vector3 normal) => new(v.x,0,v.z);
        public static Vector3 zero => default;
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
    }
    struct Quaternion
    {
        float sin,cos;
        public static Quaternion LookRotation(Vector3 v)
        {
            float length=MathF.Sqrt(v.sqrMagnitude);
            return new Quaternion { sin=v.x/length,cos=v.z/length };
        }
        public static Quaternion identity => default;
        public static Quaternion Euler(float a,float b,float c) => default;
        public static Quaternion operator *(Quaternion a,Quaternion b) => default;
        public static Vector3 operator *(Quaternion a,Vector3 v) => a.sin==0 && a.cos==0 ? v :
            new(v.x*a.cos+v.z*a.sin,v.y,v.z*a.cos-v.x*a.sin);
    }
    static class Mathf
    {
        public static float Abs(float a) => MathF.Abs(a);
        public static float Max(float a,float b) => MathF.Max(a,b);
        public static float Min(float a,float b) => MathF.Min(a,b);
        public static float InverseLerp(float a,float b,float v) => Math.Clamp((v-a)/(b-a),0,1);
        public static float SmoothStep(float a,float b,float t) => a+(b-a)*t*t*(3-2*t);
        public const float Rad2Deg=180f/MathF.PI;
        public static float Clamp(float v,float min,float max) => Math.Clamp(v,min,max);
        public static float Atan2(float a,float b) => MathF.Atan2(a,b);
        public static float Asin(float a) => MathF.Asin(a);
        public static float Exp(float a) => MathF.Exp(a);
        public static float DeltaAngle(float a,float b) => b-a;
        public static float Lerp(float a,float b,float t) => a+(b-a)*t;
    }
    static class Time { public static float time=1, deltaTime=.016f, fixedDeltaTime=.02f; }
    enum QueryTriggerInteraction { Ignore }
    static class Physics
    {
        public static bool supported=true,solid;
        public static float floorY,normalY=1,ceiling=float.PositiveInfinity;
        public static float upperY=float.PositiveInfinity;
        public static Collider surface=new();
        public static string profile;
        public static int rimMask;
        static Vector3 center;
        static int cleared;
        public static bool Raycast(Vector3 origin,Vector3 direction,out RaycastHit hit,float max,int mask,QueryTriggerInteraction q)
        {
            float first=origin.y>=upperY ? upperY : floorY;
            float ny=normalY;
            Collider shape=surface;
            if (max==4.5f) { center=origin; cleared=checks; rimMask=0; }
            else
            {
                if (checks!=cleared+1 || blocked || top>=ceiling || max!=4.8f ||
                    mask!=-1 || direction!=Vector3.down || q!=QueryTriggerInteraction.Ignore)
                    throw new Exception("rim order, length, mask or direction");
                var offset=origin-center;
                float x=offset.x, z=offset.z;
                if (offset.y!=0 || MathF.Min(MathF.Abs(x),MathF.Abs(z))!=0 ||
                    MathF.Abs(MathF.Max(MathF.Abs(x),MathF.Abs(z))-.30f)>.00001f)
                    throw new Exception("expected world radius offset");
                int bit=x>0 ? 1 : x<0 ? 2 : z>0 ? 4 : 8;
                if ((rimMask&bit)!=0) throw new Exception("repeated rim");
                rimMask|=bit;
                if (profile=="rim-miss-"+bit) { hit=default; return false; }
                if (profile=="rim-oblique" && MathF.Abs((x+z)/MathF.Sqrt(2))>.155f) first-=1.11f;
                if (profile=="rim-slope") { first+=x; ny=.707107f; }
                if (bit==8)
                {
                    if (profile=="rim-ledge") first-=.301f;
                    if (profile=="rim-rise") first+=.30002f;
                    if (profile=="rim-tolerance") first+=.30001f;
                    if (profile=="rim-steep") ny=.707106f;
                    if (profile=="rim-dynamic") shape=new Collider { attachedRigidbody=new Handle() };
                    if (profile=="rim-controller") shape=new CharacterController();
                    if (profile=="rim-reach") first-=.30f;
                }
            }
            hit=new(new(origin.x,first,origin.z),new(0,ny,0),shape);
            return supported && direction==Vector3.down && origin.y>=first && origin.y-first<=max;
        }
        public static bool blocked;
        public static float bottom,top,radius;
        public static int checks;
        public static bool CheckCapsule(Vector3 a,Vector3 b,float r,int mask,QueryTriggerInteraction q)
        {
            checks++;
            bottom=a.y-r; top=b.y+r; radius=r;
            return blocked || top>=ceiling || (solid && bottom<floorY);
        }
    }
    class Transform : Handle
    {
        public float roll,yaw;
        public Vector3 InverseTransformPoint(Vector3 p)
        {
            var v=p-position;
            float x=v.x*MathF.Cos(yaw)-v.z*MathF.Sin(yaw);
            return new(x*MathF.Cos(roll)+v.y*MathF.Sin(roll),v.y*MathF.Cos(roll)-x*MathF.Sin(roll),
                       v.x*MathF.Sin(yaw)+v.z*MathF.Cos(yaw));
        }
        public Vector3 position, forward=new(0,0,1);
        public Quaternion rotation => default;
        public Vector3 TransformPoint(float x,float y,float z) => new(x,y,z);
        public void SetParent(Transform parent,bool keep) {}
        public void SetPositionAndRotation(Vector3 p,Quaternion q) => position=p;
    }
    enum CameraClearFlags { SolidColor }
    enum RenderTextureFormat { ARGB32 }
    class GameObject : Handle
    {
        public GameObject(string name) {}
        public T AddComponent<T>() where T : Camera,new() => new T { gameObject=this };
    }
    class Camera : Handle
    {
        public GameObject gameObject;
        public Transform transform=new();
        public bool enabled,allowHDR,allowMSAA;
        public float fieldOfView=63,nearClipPlane,farClipPlane,aspect;
        public int backgroundColor=0;
        public CameraClearFlags clearFlags;
        public RenderTexture targetTexture;
    }
    class RenderTexture : Handle
    {
        public string name;
        public bool released;
        public RenderTexture(int w,int h,int d,RenderTextureFormat f) {}
        public void Release() => released=true;
    }
    record struct Rect(int x,int y,int w,int h);
    static class GUI
    {
        public static int draws;
        public static void DrawTextureWithTexCoords(Rect r,RenderTexture t,Rect uv) => draws++;
    }
}

namespace ClawCanopy.Prototype
{
    static class ForestFogView { public static void Attach(Camera c) {} }
    class FieldMenu
    {
        public bool Open;
        public const int Panel=0, Amber=1, Paper=2;
        public static void Block(Rect r,int color) {}
        public static void Label(Rect r,string text,int color,int size) {}
    }
    partial class PrototypeTruck : Handle
    {
        public uint netId=7;
        public Transform transform=new(), ExitPoint=new() { position=new(3,0,0) };
        public T GetComponent<T>() where T:class => this as T;
        bool CanSimulate => true;
        bool _isDriven,_reverse,_headlights,_brake;
        float _throttle,_wheel,_steer,_lastInputTime;
        internal bool Parked => !_isDriven && !_reverse && _throttle==0 && _steer==0 && _wheel==0 && _brake;
    }
    public class Peer : Handle
    {
        public virtual void OnStopLocalPlayer() {}
        public virtual void OnStopServer() {}
        public void Restore() {}
    }
    static class NetworkClient { public static Dictionary<uint,PrototypeTruck> spawned=new(); }
    partial class PrototypePlayer : Peer
    {
        static List<PrototypePlayer> Players=new();
        Peer _weather=new();
        Camera _camera=new();
        Transform transform=new();
        FieldMenu _menu=new();
        PrototypeTruck _truck,_viewTruck,_winch;
        uint truckId,_driverViewId,winchId;
        int _chair;
        float _lastCabYaw,_cabGrade,_footFov,_yaw,_pitch,_sendTimer=.05f,_serverYaw,_serverPitch,
              viewPitch,_lastInput,health=100,stamina=100;
        bool _waitingForDeployment,_debugMenu,_sprintExhausted,_runningSteps,_sprint,_brake,_reel,low,isLocalPlayer=true;
        bool CarryingCrew => false;
        bool IsDragging => false;
        bool IsDraggingLarge => false;
        Vector2 _move;
        Camera _controller=new();
        void SetFollowing(object other) {}
        void SampleSteps() {}
        void ClearCrewCarry() {}
        void CancelDragging(string reason) {}
        void ReceiveDragInput(bool active) {}
        bool CanStand() => true;
        PrototypeTruck NearestWinch(float range) => null;
        void Prompt(float y,string text,bool warning=false) {}
        void Packet(Vector2 axes) => ReceiveMovement(axes,0,0,false,false,false,false,false);
        static void Require(bool ok,string note)
        {
            if (!ok) throw new Exception(note);
        }
        void View(bool visible,float fov)
        {
            GUI.draws=0;
            Frame();
            Hud();
            Require((_backup && _backup.enabled)==visible && GUI.draws==(visible ? 1 : 0),
                    $"expected visible={visible}, camera={_backup?.enabled} draws={GUI.draws}");
            Require(_camera.fieldOfView==fov,$"FOV {_camera.fieldOfView} expected {fov}");
        }
        void Run(string mode)
        {
            var truck=new PrototypeTruck();
            _truck=truck;
            truckId=truck.netId;
            truck.SetDriven(true);
            Packet(new Vector2(1,-1));
            Motion();
            truck.ReverseTick(0);
            Require(truck.Reversing,"reverse not engaged");
            if (mode=="guest")
            {
                NetworkClient.spawned.Add(truckId,truck);
                _truck=null;
            }
            View(true,70);
            Require(_sendTimer==0,"cab entry did not request fresh input");
            var cam=_backup;
            var texture=_mirror;
            if (mode.StartsWith("recovery/")) { CheckRecovery(mode.Substring(9),truck); return; }
            switch (mode)
            {
                case "exit":
                    Physics.blocked=true;
                    Use();
                    Require(_move==new Vector2(1,-1),"blocked exit reduced driver axes");
                    View(true,70);
                    Physics.blocked=false;
                    Use();
                    Require(truck.Parked && _controller.enabled && transform.position==new Vector3(3,.1f,0),
                            "exit did not restore control or stop truck");
                    View(false,63);
                    break;
                case "guest":
                    // Truck still reversing on the old snapshot while local truckId clears.
                    truckId=0;
                    View(false,63);
                    truckId=truck.netId;
                    View(true,70);
                    truck.SetDriven(false);
                    View(false,70);
                    truckId=0;
                    View(false,63);
                    break;
                case "menu":
                    _menu.Open=true;
                    View(false,70);
                    _menu.Open=false;
                    View(true,70);
                    _debugMenu=true;
                    View(false,70);
                    _debugMenu=false;
                    View(true,70);
                    Require(cam==_backup && texture==_mirror,"reallocated mirror");
                    _menu.Open=true;
                    Use();
                    View(false,63);
                    _menu.Open=false;
                    View(false,63);
                    break;
                case "seat":
                    Use();
                    _chair=1;
                    Require(Seated,"seat fixture");
                    View(false,63);
                    _chair=0;
                    View(false,63);
                    break;
                case "spectator":
                    health=0;
                    View(false,63);
                    health=100;
                    View(true,70);
                    _waitingForDeployment=true;
                    Frame();
                    Require(!cam.enabled,"spectator retained active mirror");
                    break;
                case "disconnect":
                    Physics.blocked=true;
                    OnStopServer();
                    Require(blockedNotices==0 && Physics.checks==0,"forced exit probed placement or notified");
                    OnStopLocalPlayer();
                    Require(truck.Parked && !cam.enabled && !cam.targetTexture && cam.gameObject.destroyed &&
                            texture.released && texture.destroyed,"disconnect leaked mirror or throttle");
                    break;
                case "motion":
                    Use();
                    Time.time+=Time.fixedDeltaTime;
                    var first=Motion();
                    Packet(new Vector2(1,-1));
                    var next=Motion();
                    Packet(default);
                    Require(Motion()==default,"neutral packet ignored");
                    float Speed(Vector3 v) => MathF.Sqrt(v.x*v.x+v.z*v.z);
                    Console.WriteLine($"Exit +20ms {Speed(first):F3} m/s, next foot packet {Speed(next):F3} m/s");
                    Require(MathF.Abs(Speed(next)-4)<.001f,"foot packet normalization");
                    Require(MathF.Abs(Speed(first)-4)<.001f && first.x>0 && first.z<0 &&
                            MathF.Abs(first.x-next.x)<.001f && MathF.Abs(first.z-next.z)<.001f,
                            "successful exit must retain held direction at normalized foot speed");
                    break;
                default: throw new Exception(mode);
            }
        }
        static int Main(string[] args)
        {
            try { new PrototypePlayer().Run(args[0]); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
