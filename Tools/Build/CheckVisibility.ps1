# Run with pwsh -NoProfile -File Tools/Build/CheckVisibility.ps1 (PowerShell 7+).
# Compile the live scalar and meter snippets in memory. No Unity, physics or networking.
# Cover feedback and underwater detection are outside this range-only baseline.
#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '../../Assets/Scripts'
$player = Get-Content (Join-Path $scripts 'Prototype/PrototypePlayer.cs') -Raw
$hud = Get-Content (Join-Path $scripts 'Prototype/PrototypePlayer.Hud.cs') -Raw
$sight = Get-Content (Join-Path $scripts 'Perception/PrototypeSight.cs') -Raw

function Get-VisibilitySnippet($source, $pattern) {
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne 1) { throw "Expected one source match for $pattern. Review visibility test." }
    $found[0].Value
}

$beam = Get-VisibilitySnippet $player 'public bool BeamActive\s*=>[^;]+;'
$scalar = Get-VisibilitySnippet $player 'public float Visibility\s*=>[^;]+;'
$call = Get-VisibilitySnippet $hud 'Meter\([^;]*"VISIBILITY"[^;]*\);'
$meter = Get-VisibilitySnippet $hud '(?s)private static void Meter\(.*?\n        \}'
$sample = Get-VisibilitySnippet $sight 'float visibility\s*=[^;]+;'
$range = Get-VisibilitySnippet $sight 'float effectiveRange\s*=[^;]+;'
foreach ($point in 'head','chest') {
    $null = Get-VisibilitySnippet $sight "InConeAndRange\(eyePosition,\s*$point,\s*forward,\s*effectiveRange,"
}

# Replace only the drawing primitives. Capture the percentage label and actual fill width.
$source = @"
using System;
public class VisibilityRegression {
    bool low, whiteLight, lightPowered, IsAlive = true;
    int grassZones;
    float charge = 100;
    $beam
    $scalar
    static class Mathf { public static float Clamp01(float v) => Math.Clamp(v,0f,1f); }
    struct Color { public Color(float r,float g,float b,float a) {} }
    static readonly Color Coral = new Color(), Amber = new Color(), Paper = new Color();
    struct Rect { public float width; public Rect(float x,float y,float w,float h) { width=w; } }
    static string label;
    static float track, bar;
    static void Label(Rect r,string s,Color c,int size=14,bool right=false) { if(right) label=s; }
    static void Block(Rect r,Color c) { if(float.IsNaN(track)) track=r.width; else bar=r.width; }
    $meter
    public void Check(bool crouch,int grass,string lamp,float expected,int percent) {
        low=crouch; grassZones=grass; lightPowered=lamp!="off"; whiteLight=lamp=="white";
        var target=this;
        float range=22f;
        $sample
        $range
        label=null; track=bar=float.NaN;
        $call
        float sight=effectiveRange/range, fill=bar/track;
        if (!(Math.Abs(sight-expected)<1e-6f && Math.Abs(fill-sight/1.5f)<1e-6f && label==percent+"%"))
            throw new Exception($"crouch={low} grass={grass} lamp={lamp} expected {expected} and {percent}% got sight={sight} fill={fill} label={label}");
    }
}
"@
$type = Add-Type -TypeDefinition $source -PassThru | Where-Object Name -eq 'VisibilityRegression'
$test = [Activator]::CreateInstance($type)
# Independent expected sight multipliers and whole HUD percentages from Docs/hudHandoff.md.
foreach ($row in @(
    @($false,0, 0.52,35, 0.82,55, 1.50,100),
    @($true, 0, 0.26,17, 0.41,27, 0.75,50),
    @($false,1, 0.312,21, 0.492,33, 0.90,60),
    @($true, 1, 0.039,3, 0.0615,4, 0.1125,8)
)) {
    $i = 2
    foreach ($lamp in 'off','red','white') {
        $test.Check($row[0],$row[1],$lamp,$row[$i],$row[$i+1])
        $i += 2
    }
}
'PASS 12 visibility cases covering sight multiplier, HUD fill and percentage'
