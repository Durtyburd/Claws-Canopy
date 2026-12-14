#requires -Version 7.0
# pwsh -NoProfile -File Tools/Build/CheckSlotLayout.ps1
# Run the slot picker against simulated IMGUI events and manager results.
# No Unity, transport, or save access. Windows font measurements are estimates.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
$menu = Get-Content -LiteralPath (Join-Path $root 'SessionMenus.cs') -Raw
$saves = Get-Content -LiteralPath (Join-Path $root 'PrototypeSessionManager.Saves.cs') -Raw
function Get-SlotMatch($source,$pattern) {
    $hits = [regex]::Matches($source,$pattern)
    if ($hits.Count -ne 1) { throw "Check slot source for $pattern" }
    $hits[0]
}
$errors = Get-SlotMatch $saves 'SaveError\s*=\s*starting\s*\?\s*"([^"]+)"\s*:\s*"([^"]+)"'
$network = $errors.Groups[1].Value
$read = $errors.Groups[2].Value
if ($network -notmatch 'network port' -or $read -notmatch 'open slot') { throw 'Review error routing' }
$ready = (Get-SlotMatch $saves '(?s)internal bool LobbyReady\s*=>[^;]+;').Value
$fields = (Get-SlotMatch $menu '(?s)private bool _joining,.*?private string _notice="";').Value
$focus = (Get-SlotMatch $menu '(?s)internal void FocusChanged\(bool focused\).*?\n            \}').Value
$reset = (Get-SlotMatch $menu '(?s)internal void Disconnected\(\).*?\n            \}').Value
$inputCode = (Get-SlotMatch $menu '(?s)private void DrawActions\(.*?(?=\s*if \(_joining\))').Value
$picker = (Get-SlotMatch $menu '(?s)private void DrawSlots\(.*?\n            \}').Value
$row = Get-SlotMatch $picker 'new Rect\((\d+),(\d+)\+i\*(\d+),(\d+),(\d+)\)'
$x,$y,$pitch,$width,$height = 1..5 | ForEach-Object { [int]$row.Groups[$_].Value }
$notice = Get-SlotMatch $menu 'DrawActions\(manager\);\s*Label\(new Rect\((\d+),(\d+),(\d+),(\d+)\),_notice,Coral,(\d+),false,_body\)'
$nx,$ny,$nw,$nh,$fontSize = 1..5 | ForEach-Object { [int]$notice.Groups[$_].Value }
$footer = Get-SlotMatch $menu '(?s)Label\(new Rect\((\d+),(\d+),(\d+),(\d+)\),NetworkClient.active.*?_choosingSlot \? "([^"]+)"'
$fx,$fy,$fw,$fh = 1..4 | ForEach-Object { [int]$footer.Groups[$_].Value }
$keys = $footer.Groups[5].Value

# Exercise the original key mask, lobby readiness gate and DrawSlots method.
# A failed bind can synchronously clear lobby state through Disconnected().
Add-Type -TypeDefinition @"
using System;
namespace UnityEngine.InputSystem {
    internal class Keyboard {
        internal class Key { public bool isPressed; }
        public static Keyboard current;
        public Key enterKey=new Key(), numpadEnterKey=new Key();
    }
}
public class SlotLayoutProbe {
    static class Time { public static int frameCount; }
    enum KeyCode { None, Return, KeypadEnter, UpArrow, DownArrow, Escape }
    enum EventType { KeyDown, KeyUp, MouseDown, MouseUp, Repaint, Used }
    class Event {
        public static Event current;
        public KeyCode keyCode;
        public EventType type;
        public int mousePosition;
        public void Use() => type=EventType.Used;
    }
    class Rect {
        int top,bottom;
        public Rect(int x,int y,int w,int h){top=y;bottom=y+h;}
        public bool Contains(int y)=>y>=top && y<bottom;
    }
    const int Paper=0,Muted=0,_body=0;
    void Label(Rect area,string text,int color,int size=14,bool right=false,int font=0){}
    int visible;
    bool Button(Rect area,string text,bool selected=false) {
        var e=Event.current;
        if(e.type==EventType.Repaint) visible++;
        return e.type==EventType.MouseUp && area.Contains(e.mousePosition);
    }
    enum NetworkManagerMode { Offline,Host,ServerOnly,ClientOnly }
    static class NetworkServer { public static bool active; }
    static class NetworkClient { public static bool active; }
    class PrototypeSessionManager {
        public bool _hostStartRecovered,success;
        public NetworkManagerMode mode=NetworkManagerMode.Offline;
        public string networkAddress="",SaveError;
        public int attempts,slot;
        public Action onFailure;
        public void StopClient(){}
        $ready
        public bool TryHostSlot(int i) {
            attempts++; slot=i;
            if(!success) onFailure?.Invoke();
            return success;
        }
    }
    $fields
    $focus
    $reset
    $inputCode
    }
    $picker
    public void Run(string network,string read) {
        var m=new PrototypeSessionManager {SaveError=network,onFailure=Disconnected};
        void Send(EventType type,KeyCode key=KeyCode.None,int mouse=0) {
            visible=0;
            Event.current=new Event{type=type,keyCode=key,mousePosition=mouse};
            DrawActions(m);
        }
        void Click(int row) {
            int y=$y+row*$pitch+$height/2;
            Send(EventType.MouseDown,KeyCode.None,y);
            Send(EventType.MouseUp,KeyCode.None,y);
        }
        void Check(bool ok,string reason){if(!ok) throw new Exception(reason);}
        foreach(NetworkManagerMode mode in Enum.GetValues(typeof(NetworkManagerMode)))
        for(int flags=0;flags<8;flags++) {
            m.mode=mode;
            NetworkServer.active=(flags&1)!=0;
            NetworkClient.active=(flags&2)!=0;
            m._hostStartRecovered=(flags&4)!=0;
            bool allowed=(flags&3)==0 && (mode==NetworkManagerMode.Offline ||
                (mode==NetworkManagerMode.Host && flags==4));
            Check(m.LobbyReady==allowed,"Unexpected retry gate: "+mode+" "+flags);
        }
        NetworkClient.active=NetworkServer.active=m._hostStartRecovered=false;
        _choosingSlot=true;
        Check(_slots.Length==3 && !_joining && !_focusAddress,"Unexpected initial page");
        m.mode=NetworkManagerMode.Host;
        Send(EventType.Repaint);
        Check(visible==0,"Retry during shutdown");
        m._hostStartRecovered=true;
        Send(EventType.KeyDown,KeyCode.DownArrow);
        Send(EventType.KeyDown,KeyCode.Return);
        Send(EventType.Repaint);
        Check(visible==4 && _slotRow==1 && m.slot==2 && _notice==network,"Network failure lost selection or error");
        Send(EventType.KeyDown,KeyCode.Return);
        Send(EventType.KeyDown,KeyCode.KeypadEnter);
        Send(EventType.KeyUp,KeyCode.Return);
        Send(EventType.KeyDown,KeyCode.KeypadEnter);
        Check(m.attempts==1,"Held Return retried");
        Send(EventType.KeyUp,KeyCode.KeypadEnter);
        m.onFailure=null; m.SaveError=read;
        Send(EventType.KeyDown,KeyCode.KeypadEnter);
        Send(EventType.KeyUp,KeyCode.KeypadEnter);
        Send(EventType.Repaint);
        Check(visible==4 && m.attempts==2 && m.slot==2 && _notice==read,"Read failure not retryable");
        Click(2);
        Check(m.slot==3 && _slotRow==2 && _notice==read,"Mouse selection");
        Click(3);
        Check(!_choosingSlot && _notice=="" && m.attempts==3,"Back attempted host");
        _choosingSlot=true; Click(0);
        Send(EventType.KeyDown,KeyCode.Escape);
        Check(!_choosingSlot && _notice=="" && m.attempts==4,"Escape failed");
        _choosingSlot=true; m.success=true; Click(0);
        Check(!_choosingSlot && m.slot==1 && m.attempts==5 && _notice=="","Mouse retry");

        // Simulate a lost KeyUp, then a device resync after the first frame back.
        _choosingSlot=true;
        var keyboard=UnityEngine.InputSystem.Keyboard.current=new UnityEngine.InputSystem.Keyboard();
        FocusChanged(false);
        Send(EventType.KeyDown,KeyCode.Return);
        FocusChanged(true);
        Send(EventType.Repaint);
        Send(EventType.KeyDown,KeyCode.Return);
        Check(m.attempts==5,"Refocus frame accepted Return");
        Time.frameCount++;
        keyboard.numpadEnterKey.isPressed=true;
        Send(EventType.Repaint);
        Send(EventType.KeyDown,KeyCode.KeypadEnter);
        Check(m.attempts==5,"Held keypad key rearmed after refocus");
        keyboard.numpadEnterKey.isPressed=false;
        Send(EventType.Repaint);
        Send(EventType.KeyDown,KeyCode.Return);
        Check(m.attempts==6 && !_choosingSlot,"Neutral keyboard did not rearm");

        _choosingSlot=true;
        UnityEngine.InputSystem.Keyboard.current=null;
        FocusChanged(false);
        FocusChanged(true);
        Time.frameCount++;
        Send(EventType.Repaint);
        Send(EventType.KeyDown,KeyCode.Return);
        Check(m.attempts==6,"Missing device rearmed without release");
        Send(EventType.KeyUp,KeyCode.Return);
        Send(EventType.KeyDown,KeyCode.KeypadEnter);
        Check(m.attempts==7 && !_choosingSlot,"Release failed to rearm without a device");
    }
}
"@
[SlotLayoutProbe]::new().Run($network,$read)
Write-Output 'PASS 32 lobby readiness combinations, mocked slot buttons, retry, held keys, focus recovery, Back and Escape'

Add-Type -AssemblyName System.Drawing
$bmp = [Drawing.Bitmap]::new(1,1)
$g = [Drawing.Graphics]::FromImage($bmp)
try {
    foreach ($size in '1280x720','1920x1080','1280x800','1920x1200','2560x1080','3440x1440') {
        $w,$h = [int[]]$size.Split('x')
        $s = [math]::Min($w/1280.0,$h/720.0)
        $gap = [math]::Floor($ny*$s) - [math]::Ceiling(($y+3*$pitch+$height)*$s)
        if ($gap -lt 1 -or $height -gt $pitch -or $ny+$nh -gt $fy -or $fy+$fh -gt 720 -or
            $x+$width -gt 1280 -or $nx+$nw -gt 1280 -or $fx+$fw -gt 1280) { throw "$size overlap or overflow" }
        $samples = @(@('network',$network,'Bahnschrift',$fontSize,$nw,$nh),
                     @('read',$read,'Bahnschrift',$fontSize,$nw,$nh),@('keys',$keys,'Consolas',14,$fw,$fh))
        $widths = foreach ($sample in $samples) {
            $font = [Drawing.Font]::new($sample[2],$sample[3]*$s,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
            try {
                $extent = $g.MeasureString($sample[1],$font)
                if ($extent.Width -gt $sample[4]*$s -or $extent.Height -gt $sample[5]*$s) { throw "$size clipped $($sample[0])" }
                "$($sample[0]) $([math]::Ceiling($extent.Width))/$($sample[4]*$s)"
            } finally { $font.Dispose() }
        }
        Write-Output "$size estimated px $($widths -join ', '), Back gap $gap"
    }
} finally { $g.Dispose(); $bmp.Dispose() }
