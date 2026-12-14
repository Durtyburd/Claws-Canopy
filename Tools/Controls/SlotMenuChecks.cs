// No System.IO or transport calls. Simulate IMGUI events and inject faults at
// the boundaries of the extracted lobby, slot and Mirror startup methods.
using System;
using static KeyCode;
using UnityEngine.InputSystem;

namespace UnityEngine.InputSystem
{
    class Keyboard
    {
        public static Keyboard current=new();
        public class Key { public bool isPressed; }
        public Key enterKey=new(), numpadEnterKey=new();
    }
}
static class Time { public static int frameCount; }

enum KeyCode { None, Return, KeypadEnter, UpArrow, DownArrow, Escape }
enum EventType { KeyDown, KeyUp, MouseDown, MouseUp, Repaint, Used }
class Event
{
    public static Event current;
    public EventType type;
    public KeyCode keyCode;
    public int mousePosition;
    public void Use() => type=EventType.Used;
}
record struct Rect(int x,int y,int width,int height)
{
    public bool Contains(int point) => point>=y && point<y+height;
}
enum TextAnchor { MiddleLeft }
class RectOffset { public RectOffset(int a,int b,int c,int d) {} }
class GUIStyle
{
    public GUIStyle(object other) {}
    public object font;
    public int fontSize;
    public TextAnchor alignment;
    public RectOffset padding;
}
static class GUI
{
    public static (object textField,int unused) skin => default;
    public static void SetNextControlName(string name) {}
    public static void FocusControl(string name) {}
    public static string TextField(Rect r,string s,int n,GUIStyle style) => s;
}
static class Application { public static void Quit() => throw new Exception("unexpected quit"); }
static class Debug { public static void LogWarning(string text) {} }
enum NetworkManagerMode { Offline, Host, ClientOnly }
enum Fault { None, Read, Bind, Partial, Late }
class NetworkConnectionToClient
{
    public object identity;
    public void DestroyOwnedObjects() {}
    public void RemoveFromObservingsObservers() {}
}
static class NetworkClient
{
    public static bool active, isConnected;
    public static Action interrupted;
    public static void Disconnect()
    {
        active=isConnected=false;
        if (Transport.failure==Fault.Late) interrupted();
    }
}
class Transport
{
    public static Transport active=new();
    public static Fault failure;
    public int starts;
    public void ServerStart()
    {
        starts++;
        if (failure==Fault.Bind) throw new IOException("simulated bind failure");
    }
}
static partial class NetworkServer
{
    public static bool active, initialized, listen=true;
    public static NetworkConnectionToClient localConnection;
    static int maxConnections;
    static void Initialize() => initialized=true;
    static void RegisterMessageHandlers()
    {
        if (Transport.failure==Fault.Partial) throw new IOException("before local connection");
    }
    public static void Shutdown()
    {
        initialized=active=false;
        localConnection=null;
    }
}

// Deliberately shadow all file APIs. A "file" is an immutable fixture string.
enum FileMode { OpenOrCreate }
enum FileAccess { ReadWrite }
enum FileShare { None }
class IOException : Exception { public IOException(string message):base(message) {} }
static class File { public static bool Exists(string path) => true; }
static class Path { public static string GetDirectoryName(string path) => "memory"; }
static class Directory { public static void CreateDirectory(string name) {} }
class FileStream
{
    public static bool locked;
    public FileStream(string path,FileMode mode,FileAccess access,FileShare share)
    {
        if (locked) throw new IOException("duplicate lock");
        locked=true;
    }
    public void Dispose() => locked=false;
}
partial class PrototypeSessionManager
{
    static PrototypeSessionManager singleton;
    readonly Lobby _lobby;
    public PrototypeSessionManager(Lobby lobby) { singleton=this; _lobby=lobby; }
    public void Focus(bool focused) => OnApplicationFocus(focused);
    public static implicit operator bool(PrototypeSessionManager value) => value!=null;
    public NetworkManagerMode mode;
    public string networkAddress="localhost", SaveError;
    string _campPath,_loaded;
    int _slot;
    FileStream _slotLock;
    byte[] _pendingCheckpoint;
    float _retryAfter;
    internal int labels, opens, selected;
    internal string SlotLabel(int slot)
    {
        if (slot!=labels%3+1) throw new Exception("preview order");
        labels++;
        return "slot "+slot;
    }
    string SlotPath(int slot)
    {
        if (slot<1 || slot>3) throw new Exception("slot range");
        opens++;
        selected=slot;
        return SlotLabelText(slot);
    }
    static string SlotLabelText(int slot) => "memory-"+slot;
    string ReadCamp(string path,int slot) => Transport.failure==Fault.Read ?
        throw new IOException("simulated read failure") : SlotLabelText(slot);
    public void StartClient() => throw new Exception("unexpected client");
    void SetupServer() => NetworkServer.Listen(4);
    void FinishStartHost()
    {
        NetworkServer.localConnection=new();
        NetworkClient.active=NetworkClient.isConnected=true;
        if (Transport.failure==Fault.Late) throw new IOException("after local connection");
    }
    void OnStopHost() {}
    public void StopServer()
    {
        if (!NetworkServer.active) return;
        CloseSlot();
        if (_pendingCheckpoint!=null || _retryAfter!=0) throw new Exception("pending retry after slot close");
        NetworkServer.Shutdown();
        mode=NetworkManagerMode.Offline;
    }
}

partial class Lobby
{
    const int Paper=1, Muted=2, _body=3;
    void Label(Rect area,string text,int color,int size=0,bool align=false,int font=0) {}
    bool Button(Rect area,string text,bool primary=false) =>
        Event.current.type==EventType.MouseUp && area.Contains(Event.current.mousePosition);
    readonly PrototypeSessionManager host;
    public Lobby() => host=new PrototypeSessionManager(this);
    int starts => Transport.active.starts;
    static void Check(bool ok,string note)
    {
        if (!ok) throw new Exception(note);
    }
    void Send(KeyCode key=None,EventType type=EventType.KeyDown,int y=0)
    {
        Event.current=new Event { type=type, keyCode=key, mousePosition=y };
        Render(host);
    }
    void Up(KeyCode key=Return) => Send(key,EventType.KeyUp);
    void Click(int y)
    {
        Send(None,EventType.MouseDown,y);
        Send(None,EventType.MouseUp,y);
    }
    void Repeat(KeyCode key=Return)
    {
        for (int i=0;i<8;i++)
        {
            Send(key);
            Send(None,EventType.Repaint);
        }
    }
    void Picker(KeyCode key=Return)
    {
        Repeat(key);
        Check(_choosingSlot && host.labels==3 && host.opens==0 && starts==0,"held key confirmed slot");
        Up(key);
    }
    void Started(int slot,int attempts=1)
    {
        Check(host.selected==slot && starts==attempts && NetworkServer.active &&
              FileStream.locked && !_choosingSlot,"incorrect host launch");
        Repeat();
        Check(starts==attempts,"repeat launched active host");
        host.StopHost();
        Check(!FileStream.locked,"lock after stop");
    }
    void FocusGap(string mode)
    {
        var first=mode.EndsWith("keypad") ? KeypadEnter : Return;
        var other=first==Return ? KeypadEnter : Return;
        bool failed=mode=="failed", back=mode=="back";
        if (failed || back)
        {
            Picker();
            if (back) Send(UpArrow);
            else { Send(DownArrow); Transport.failure=Fault.Bind; }
        }
        Send(first);
        if (mode=="both" || mode=="held-both") Send(other);
        if (mode=="released") Up(first);
        Transport.failure=Fault.None;
        int before=failed ? 1 : 0;
        Check(starts==before && _choosingSlot==!back,"wrong state before focus gap");

        host.Focus(false);
        Send(None,EventType.Repaint);
        Time.frameCount++;
        host.Focus(true);
        // A reset keyboard can look neutral in the first frame back.
        Send(None,EventType.Repaint);
        Send(None,EventType.Repaint);
        Check(starts==before && _choosingSlot==!back,"refocus alone activated the menu");
        if (mode=="missing" || mode=="mouse") Keyboard.current=null;
        if (mode.StartsWith("held"))
        {
            Send(first);
            Check(starts==0,"first-frame device reset accepted held key");
            Keyboard.current.enterKey.isPressed=first==Return;
            Keyboard.current.numpadEnterKey.isPressed=first==KeypadEnter || mode=="held-both" || mode=="held-new";
        }
        Time.frameCount++;
        Send(None,EventType.Repaint);
        if (mode=="mouse")
        {
            Click(470);
            Started(3);
            return;
        }
        if (mode=="missing")
        {
            Repeat(first);
            Check(starts==0,"missing keyboard treated as released");
            Up(first);
            Send(first);
            Started(1);
            return;
        }
        if (mode.StartsWith("held"))
        {
            Repeat(first);
            Check(starts==0 && _choosingSlot,"held repeat launched on refocus");
            if (first==Return) Keyboard.current.enterKey.isPressed=false;
            else Keyboard.current.numpadEnterKey.isPressed=false;
            Up(first);
            if (mode=="held-both" || mode=="held-new")
            {
                Repeat(other);
                Check(starts==0,"released only one of two held keys");
                Keyboard.current.numpadEnterKey.isPressed=false;
                Up(other);
            }
            Send(first);
            Started(1);
            return;
        }
        // Physically released off-window. The first new press must work.
        Send(mode.StartsWith("same") ? first : other);
        if (back) Check(_choosingSlot && starts==0,"Back did not reopen cleanly");
        else Started(failed ? 2 : 1,before+1);
    }
    void Run(string mode)
    {
        NetworkClient.interrupted=Disconnected;
        if (mode.StartsWith("focus-"))
        {
            FocusGap(mode.Substring(6));
            return;
        }
        if (mode=="mouse")
        {
            Click(340);
            Check(_choosingSlot && starts==0,"mouse entry");
            Click(470);
            Started(3);
            return;
        }
        if (mode.StartsWith("mixed"))
        {
            bool back=mode=="mixed-back";
            bool fault=mode=="mixed-bind" || mode=="mixed-late";
            if (fault || back) Picker();
            if (back) Send(UpArrow);
            if (fault) Transport.failure=mode=="mixed-bind" ? Fault.Bind : Fault.Late;
            var first=mode=="mixed-keypad" ? KeypadEnter : Return;
            var second=first==Return ? KeypadEnter : Return;
            Send(first);
            Send(second);
            Up(second);
            Repeat(first);
            Check(host.labels==3 && starts==(fault ? 1 : 0) && _choosingSlot==!back,
                  "releasing second key unlocked held first key");
            Send(second);
            Up(first);
            Repeat(second);
            Check(host.labels==3 && starts==(fault ? 1 : 0) && _choosingSlot==!back,
                  "releasing first key unlocked held second key");
            Up(second);
            Transport.failure=Fault.None;
            if (back) { Send(first); Up(first); }
            Send(second);
            Started(1,fault ? 2 : 1);
            return;
        }
        Picker(mode=="slot2" ? KeypadEnter : Return);
        if (mode.StartsWith("slot"))
        {
            int slot=mode[4]-'0';
            for (int i=1;i<slot;i++) Send(DownArrow);
            Repeat(slot==2 ? KeypadEnter : Return);
            Started(slot);
            return;
        }
        if (mode=="back" || mode=="escape")
        {
            Send(UpArrow);
            if (mode=="escape") Send(Escape);
            else { Repeat(); Up(); }
            Check(!_choosingSlot && starts==0 && host.labels==3,"back reopened picker");
            return;
        }
        if (mode=="busy" || mode=="disconnect" || mode=="unrecovered")
        {
            host.mode=mode=="unrecovered" ? NetworkManagerMode.Host : NetworkManagerMode.ClientOnly;
            NetworkClient.active=mode=="busy";
            Repeat();
            Check(!host.LobbyReady && !host.TryHostSlot(1) && host.opens==0 && starts==0,
                  "started while connection pending");
            NetworkClient.Disconnect();
            host.mode=NetworkManagerMode.Offline;
            Disconnected();
            Repeat();
            Check(starts==0 && _choosingSlot,"disconnect caused auto-launch");
            Up();
            Send(Return);
            Started(1);
            return;
        }
        Send(DownArrow);
        Transport.failure=mode=="quit" ? Fault.Bind : Enum.Parse<Fault>(mode,true);
        Repeat();
        Check(host.opens==1 && starts==(mode=="read" ? 0 : 1) && !FileStream.locked &&
              _choosingSlot && !string.IsNullOrEmpty(_notice) && _notice==host.SaveError,
              "failed open repeated or lost error");
        Check(host.LobbyReady && !NetworkServer.initialized && NetworkServer.localConnection==null,
              "startup failure left transport or mode blocking retry");
        if (mode=="quit")
        {
            host.OnApplicationQuit();
            Check(!FileStream.locked && !NetworkServer.active,"shutdown after bind failure");
            return;
        }
        if (mode=="bind")
        {
            NetworkClient.active=true;
            Check(!host.LobbyReady && !host.TryHostSlot(2),"recovery bypassed client guard");
            NetworkClient.active=false;
            NetworkServer.active=true;
            Check(!host.LobbyReady && !host.TryHostSlot(2),"recovery bypassed server guard");
            NetworkServer.active=false;
        }
        Transport.failure=Fault.None;
        Up();
        Repeat();
        Started(2,mode=="read" ? 1 : 2);
    }
    static int Main(string[] args)
    {
        try { new Lobby().Run(args[0]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
