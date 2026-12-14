#requires -Version 7.0
# Offline presentation probe. Settlement checks now always run. Keep the original
# -CheckSettlement invocation valid. No Unity, sockets or saves.
param([switch]$CheckSettlement)
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
function Get-RescueSection($name,$pattern) {
    $source=Get-Content (Join-Path $root "$name.cs") -Raw
    $matchesFound=[regex]::Matches($source,$pattern,[Text.RegularExpressions.RegexOptions]::Singleline)
    if ($matchesFound.Count -ne 1) {throw "Review $name extraction for $pattern"}
    $matchesFound[0].Value
}
$hud=Get-RescueSection PrototypePlayer.Hud 'bool following=.*?(?=if \(truckId==0\) Block\(new Rect\(638)'
$transition=Get-RescueSection PrototypePlayer.Hud 'internal bool ReturningToShip\(PrototypeRun run\) => [^;]+;'
$menuState=Get-RescueSection FieldMenu 'bool live=run && run.IsNightActive;\s*bool returning=[^;]+;'
$footer=Get-RescueSection FieldMenu 'Label\(new Rect\(width-520,656,454,34\).*?;'
$header=Get-RescueSection FieldMenu 'Label\(new Rect\(status\.x\+34,44,160,40\).*?;'
$seat=Get-RescueSection PrototypePlayer.Hud 'bool inField=run && run.IsNightActive && !InShip;\s*if \(Seated\).*?\n            \}'
$roster=Get-RescueSection FieldMenu 'Label\(new Rect\(270,y,163,40\).*?;'
$properties=foreach ($p in 'IsSpectator','IsAlive','Seated') {
    Get-RescueSection PrototypePlayer "public bool $p => [^;]+;"
}
$recover=Get-RescueSection PrototypePlayer.Rescue 'internal bool RecoverableBody => [^;]+;'
$carried=Get-RescueSection PrototypePlayer.CrewCarry 'internal bool IsCarriedByCrew => [^;]+;'
$follow=Get-RescueSection PrototypePlayer.Spectator 'public bool SpectatingCrew => [^;]+;'
$hp=Get-RescueSection PrototypePlayer.Rescue 'private const float RecoveryHealth = [^;]+;'
$returnHealth=Get-RescueSection PrototypePlayer 'if \(!deploy\) health = [^;]+;'
$reset=Get-RescueSection PrototypeSessionManager 'private IEnumerator ResetCrewAfterSettlement\(.*?\n        \}'
$extract=Get-RescueSection PrototypeSessionManager 'ResetCrewAfterSettlement\(_sessionGeneration,returning:true\)'
$deadline=Get-RescueSection PrototypeSessionManager 'ResetCrewAfterSettlement\(_sessionGeneration\)'
$wipe=Get-RescueSection PrototypeSessionManager 'ResetCrewAfterSettlement\(_sessionGeneration,true\)'
$source=@"
using System;
using System.Collections;
using System.Collections.Generic;
public class RescueHudProbe {
    public static implicit operator bool(RescueHudProbe p)=>p!=null;
    internal class PrototypeRun {
        public static implicit operator bool(PrototypeRun r)=>r!=null;
        public bool IsNightActive=true,RunFailed;
        public void RestartRun(){RunFailed=false;}
        public int Day=1,QuotaCredit=0,QuotaTarget=500,Cash=100;
        public float SecondsRemaining=1200,DepartureTime=0;
    }
    PrototypeRun run=new PrototypeRun();
    $transition
    RescueHudProbe _following;
    bool _waitingForDeployment,InShip;
    float health;
    int _chair=0,_crewCarrierId;
    $($properties -join [Environment]::NewLine)
    $recover
    $carried
    $follow
    $hp
    // Advance the actual reset iterator between HUD frames. Stand in for Unity's
    // timer, network state, shop teleport and ledger reset without starting a host.
    class WaitForSeconds {public float seconds; public WaitForSeconds(float t){seconds=t;}}
    static class NetworkServer {public const bool active=true;}
    PrototypeRun Run=>run;
    uint _sessionGeneration=1;
    bool _transitioning;
    string SaveError=>null;
    void SaveShop()=>throw new Exception("Unexpected save");
    $reset
    void ResetActorsAtBase(bool returning) {
        bool deploy=false;
        $returnHealth
        InShip=true;
    }
    static class NetworkTime {public const double time=10;}
    static class Mathf {
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static int CeilToInt(float x)=>(int)Math.Ceiling(x);
        public static float Clamp01(float x)=>Math.Clamp(x,0,1);
    }
    enum FieldAction {Deploy,Use,Brake}
    string KeyName(FieldAction a)=>a.ToString();
    float _boarding=0;
    class Color32 {public Color32(int r,int g,int b,int a){}}
    class Camera {public bool enabled=>false;public static implicit operator bool(Camera c)=>c!=null;}
    Camera _backup=null;
    const int Paper=0,Amber=1,Coral=2,Panel=3;
    struct Rect {public int x; public Rect(int x,int y,float w,int h){this.x=x;}}
    void Block(Rect r,object c){}
    void DrawSaveWarning(){}
    string hudStatus,menuStatus,footer,roster;
    bool interactive;
    Dictionary<int,string> prompts=new Dictionary<int,string>();
    void Prompt(int y,string s,bool alert=false)=>prompts.Add(y,s);
    void Label(Rect r,string s,int color,int size=14,bool right=false) {
        if(r.x==1084) hudStatus=s;
        if(r.x==1047) menuStatus=s;
        if(r.x==760) footer=s;
        if(r.x==270) roster=s;
    }
    void Draw() {
        $hud
        interactive=true;
        $seat
    }
    void Frame() {
        hudStatus=menuStatus=footer=roster=null; prompts.Clear(); interactive=false;
        Draw();
        int width=1280,y=246;
        var player=this; var viewer=this;
        $menuState
        var status=new Rect(width-267,44,201,40);
        int remaining=Mathf.CeilToInt(run.SecondsRemaining);
        $header
        $footer
        $roster
        Check(interactive==(IsAlive && (run.IsNightActive || InShip)),"action HUD gate");
        if(!IsAlive) Check(!prompts.ContainsKey(96) && !prompts.ContainsKey(162),"boarding/restart leaked");
        Check(hudStatus!=null && menuStatus!=null && footer!=null && roster!=null,"missing status");
    }
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    bool Has(int y,string part)=>prompts.TryGetValue(y,out string s) && s.Contains(part);
    void CheckReturning(string name) {
        Frame();
        Check(hudStatus=="RETURNING" && menuStatus=="RETURNING" && footer=="RETURNING TO SHIP" &&
              roster=="RETURNING" && prompts.Count==1 && Has(610,"Returning to ship") &&
              Has(610,"Quota failed")==run.RunFailed && !Has(610,"Restart"),name+" before relocation");
    }
    void Settlement(string name,IEnumerator reset,bool fall,bool failed,int expectedHealth) {
        health=0; InShip=false; _following=null;
        run.IsNightActive=false; run.DepartureTime=0; run.RunFailed=failed;
        _transitioning=true;
        Check(reset.MoveNext() && !InShip && _transitioning &&
              (fall ? reset.Current is WaitForSeconds wait && wait.seconds==3 : reset.Current==null),name+" delay");
        CheckReturning(name);
        Check(!reset.MoveNext() && !_transitioning && !run.RunFailed && InShip,name+" relocation");
        Frame();
        Check(health==expectedHealth && roster=="ON SHIP" &&
              hudStatus=="ABOARD SHIP" && menuStatus=="ABOARD SHIP" && !prompts.ContainsKey(610),name+" shop reset");
    }
    public void Exercise() {
        var survivor=new RescueHudProbe{health=100};
        run.DepartureTime=30; _following=survivor;
        Frame();
        Check(Has(610,"DOWNED") && Has(610,"Left click") && Has(649,"revive") &&
              roster=="DOWNED" && footer.Contains("SPECTATING"),"downed while following");
        _crewCarrierId=7; Frame();
        Check(Has(649,"Being carried") && !Has(649,"revive"),"carried");
        _crewCarrierId=0; Frame();
        Check(Has(649,"revive") && !Has(649,"Being carried"),"put down");
        health=RecoveryHealth; Frame();
        Check(health==1 && Has(96,"BOARD NOW") && !prompts.ContainsKey(610) &&
              !prompts.ContainsKey(649) && roster=="IN FIELD" && !footer.Contains("DOWNED"),"revival");
        health=0; survivor.health=0; Frame();
        Check(Has(610,"DOWNED") && !Has(610,"click"),"last survivor lost");
        _waitingForDeployment=true; health=100; survivor.health=100; Frame();
        Check(Has(610,"SPECTATING") && !prompts.ContainsKey(649) && roster=="SPECTATOR","late follow");
        // The old following target may remain valid until the camera's next update.
        run.IsNightActive=false; run.RunFailed=true; run.DepartureTime=0; Frame();
        Check(Has(610,"Waiting") && footer.Contains("WAITING") && !RecoverableBody &&
              hudStatus=="WAITING" && menuStatus=="WAITING" && roster=="SPECTATOR","waiting after settlement");
        _following=null; Frame();
        Check(Has(610,"Waiting") && !Has(610,"click"),"waiting without a target");
        _waitingForDeployment=false; run.IsNightActive=true; run.RunFailed=false; Frame();
        Check(IsAlive && !prompts.ContainsKey(610) && roster=="IN FIELD","next deployment");
        Settlement("unrecovered extraction",$extract,false,false,1);
        Settlement("deadline",$deadline,false,false,100);
        Settlement("wipe",$wipe,true,false,100);
        Settlement("quota wipe",$wipe,true,true,100);
        Settlement("quota extraction",$extract,false,true,100);
        InShip=false; _chair=1; run.RunFailed=true;
        CheckReturning("seated quota failure");
        run.RunFailed=false; run.DepartureTime=30;
        CheckReturning("stale departure time");
        run.IsNightActive=true; Frame();
        Check(Has(96,"BOARD NOW") && Has(624,"Stay seated"),"live seated departure");
    }
}
"@
Add-Type -TypeDefinition $source
[RescueHudProbe]::new().Exercise()
Write-Output 'PASS rescue/observer gates, carry, drop, revival, late join, waiting, redeployment and shop health'
Write-Output 'PASS one-frame extraction/deadline, three-second wipe, quota reset, stale departure and seated return'
