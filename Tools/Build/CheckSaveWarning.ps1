#requires -Version 7.0
# Source-extracted HUD and exit labels only. No checkpoint or preference access.
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
$hud=Get-Content (Join-Path $root 'PrototypePlayer.Hud.cs') -Raw
$menu=Get-Content (Join-Path $root 'FieldMenu.cs') -Raw
$save=Get-Content (Join-Path $root 'PrototypeSessionManager.Saves.cs') -Raw
function Get-SaveSnippet($source,$pattern) {
    $found=[regex]::Matches($source,$pattern)
    if ($found.Count -ne 1) { throw "Recheck save warning extraction for $pattern" }
    $found[0]
}
$methods=(Get-SaveSnippet $hud '(?s)internal string HostSaveWarning.*?private void DrawSaveWarning\(\).*?\n        \}').Value
$exit=(Get-SaveSnippet $menu '(?s)else if \(_page==4\)\s*\{(.*?)\s*if\(Action\(394,').Groups[1].Value
$messages=Get-SaveSnippet $save 'SaveError\s*=\s*_pendingCheckpoint!=null\s*\?\s*"([^"]+)"\s*:\s*"([^"]+)"'
$retry=$messages.Groups[1].Value
$failed=$messages.Groups[2].Value
if ($retry -notmatch 'retry' -or $failed -match 'retry') { throw 'Review manager retry wording' }
$draw=(Get-SaveSnippet $hud '(?s)private void DrawFieldHud\(.*?\n        \}').Value
if ($draw.IndexOf('DrawSaveWarning();') -lt 0 -or $draw.IndexOf('DrawSaveWarning();') -gt $draw.IndexOf('return;') -or
    $hud.Contains('Prompt(581,Session.SaveError')) { throw 'Expected a single warning before downed and spectator returns' }
$height=[int](Get-SaveSnippet $hud 'Block\(new Rect\(338,y,604,(\d+)\),Panel\)').Groups[1].Value
$board=Get-SaveSnippet $hud 'Prompt\(_backup && _backup.enabled \? (\d+) : (\d+),\$"BOARD NOW'
$fieldRows=[regex]::Matches($hud,'Prompt\((\d+),') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique
$source=@"
using System;
using System.Collections.Generic;
public class SaveWarningProbe {
    class Node {public static implicit operator bool(Node n)=>n!=null;}
    class Manager:Node {public string SaveError;}
    class Camera:Node {public bool enabled;}
    Manager Session=new Manager();
    Camera _backup=new Camera();
    bool isServer, IsAlive=true, InShip, Seated;
    int truckId;
    int row;
    string text;
    void Prompt(int y,string s,bool warning) {
        if(row!=0 || !warning) throw new Exception("Duplicate or unmarked warning");
        row=y; text=s;
    }
    $methods
    static class NetworkServer {public static bool active;}
    const int Paper=1,Coral=2,_body=3;
    struct Rect {public int y,w,h; public Rect(int x,int y,int w,int h){this.y=y;this.w=w;this.h=h;}}
    public readonly HashSet<string> Lines=new HashSet<string>();
    string message,detail;
    int bottom;
    void Label(Rect r,string s,int color,int size,bool right,int font) {
        if(r.y<bottom || r.y+r.h>394 || r.w!=480 || size!=18 || font!=_body)
            throw new Exception("Exit warning overlaps heading/button or changed dimensions");
        bottom=r.y+r.h;
        foreach(var line in s.Split('\n')) Lines.Add(line);
        if(color==Coral) detail=s; else message=s;
    }
    void Exit() {
        var viewer=this;
        $exit
    }
    void Frame(int expected,string warning) {
        row=0; text=detail=message=null; bottom=229;
        DrawSaveWarning();
        Exit();
        if(row!=expected || text!=warning || detail!=warning ||
           message.Contains("unsaved checkpoint")!=(warning!=null) ||
           message.Contains("disconnects the crew")!=isServer ||
           (!isServer && message!="Disconnect and return to the lobby?"))
            throw new Exception("Unexpected HUD/exit warning: "+row+" "+text+" "+message+" "+detail);
    }
    public void Run(string retry,string failed) {
        foreach(string error in new[]{retry,failed}) {
            Session.SaveError=error;
            isServer=NetworkServer.active=false;
            InShip=true; Frame(0,null);
            InShip=false; Frame(0,null);
            isServer=NetworkServer.active=true;
            InShip=true; Frame(581,error);
            InShip=false; Frame(138,error);
            truckId=1; Frame(138,error);
            _backup.enabled=true; Frame(204,error);
            _backup.enabled=false; truckId=0;
            Seated=true; Frame(138,error);
            Seated=false; IsAlive=false; Frame(138,error);
            InShip=true; Frame(138,error);
            IsAlive=true;
            Session.SaveError=null; Frame(0,null);
            InShip=false; Frame(0,null);
        }
        Session=null; Frame(0,null);
    }
}
"@
Add-Type -TypeDefinition $source
$probe=[SaveWarningProbe]::new()
$probe.Run($retry,$failed)
foreach ($y in $fieldRows + [int]$board.Groups[2].Value) {
    if ([math]::Abs(138-$y) -lt $height -or [math]::Abs(204-$y) -lt $height) { throw "Field notice intersects row $y" }
}
if ([int]$board.Groups[1].Value+$height -gt 204) { throw 'Reverse boarding overlaps save notice' }
foreach ($y in 510,620,659) {
    if ($fieldRows -notcontains $y -or [math]::Abs(581-$y) -lt $height) { throw "Review shop notice at $y" }
}
# Same bold Windows font approximation as CheckHud. Unity rendering still needs visual QA.
Add-Type -AssemblyName System.Drawing
$image=[Drawing.Bitmap]::new(1,1)
$g=[Drawing.Graphics]::FromImage($image)
try {
    foreach ($scale in .75,1,1.5,2) {
        foreach ($face in 'Consolas','Bahnschrift') {
            $isHud=$face -eq 'Consolas'
            $lines=if ($isHud) { $retry,$failed } else { $probe.Lines }
            $width=if ($isHud) { 580 } else { 480 }
            $size=if ($isHud) { 15 } else { 18 }
            $font=[Drawing.Font]::new($face,$size*$scale,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
            try {
                foreach ($line in $lines) {
                    if ($g.MeasureString($line,$font).Width -gt $width*$scale) { throw "Clipped $face at $scale : $line" }
                }
            } finally { $font.Dispose() }
        }
    }
} finally { $g.Dispose(); $image.Dispose() }
Write-Output 'PASS host retry/nonretry, guest, shop, field, truck/reverse, seated, downed, exit and recovery. Notice bounds and estimated widths at 540/720/1080/1440p.'
