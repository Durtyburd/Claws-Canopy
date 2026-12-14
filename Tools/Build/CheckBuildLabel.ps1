#requires -Version 7.0
# pwsh -NoProfile -File Tools/Build/CheckBuildLabel.ps1 [-CheckPackages]
# Exercise the lobby formatter and its repaint cache in memory. Optional package
# checks read existing Windows build metadata only. No Unity or save access.
param([switch]$CheckPackages)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$menu = Get-Content -LiteralPath (Join-Path $root 'Assets/Scripts/Prototype/SessionMenus.cs') -Raw
function Get-LabelSnippet([string]$pattern) {
    $found = [regex]::Matches($menu, $pattern)
    if ($found.Count -ne 1) { throw "Review SessionMenus.cs for $pattern" }
    $found[0].Value
}
$method = Get-LabelSnippet '(?s)private static string BuildLabel\(\).*?\n            \}'
$cache = Get-LabelSnippet 'private static string _build;'
$draw = Get-LabelSnippet '_build\s*\?\?=\s*BuildLabel\(\)'
if ($menu -notmatch 'Label\(new Rect\(810,615,400,30\),_build\s*\?\?=\s*BuildLabel\(\),Muted,14,true\);\s*if \(PrototypePlayer.DevelopmentCheatsEnabled\)' -or
    [regex]::Matches($menu,'\bBuildLabel\(').Count -ne 2) {
    throw 'Check the cached, right-aligned lobby label outside developer mode.'
}

# Intercept just the file open so missing and inaccessible files can be tested
# without moving or replacing any real sidecar. Keep path construction intact.
if (!$method.Contains('System.IO.File.OpenText(path)')) { throw 'Review the sidecar reader.' }
$method = $method.Replace('System.IO.File.OpenText(path)', 'OpenText(path)')
$source = @"
using System;
using System.IO;
public static class BuildLabelProbe {
    static class Application {
        public static bool isEditor;
        public static string buildGUID, dataPath;
        public const string version="0.1.0";
    }
    $cache
    $method
    static int opens;
    static string mode, contents;
    static TextReader OpenText(string path) {
        opens++;
        var expected=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"BUILD_INFO.txt");
        if (Path.GetFullPath(path)!=expected) throw new InvalidOperationException("Wrong sidecar location");
        if (mode=="missing") throw new FileNotFoundException();
        if (mode=="denied") throw new UnauthorizedAccessException();
        if (mode=="package") return File.OpenText(path);
        return new StringReader(contents);
    }
    static string Draw() => $draw;
    public static string Read(string data,string guid,string input,string kind) {
        Application.dataPath=data;
        Application.buildGUID=guid;
        Application.isEditor=kind=="editor";
        contents=input;
        mode=kind;
        _build=null;
        opens=0;
        string label=Draw();
        if (Draw()!=label || opens!=(Application.isEditor ? 0 : 1))
            throw new InvalidOperationException("Unexpected file access on repaint or in editor");
        return label;
    }
}
"@
Add-Type -TypeDefinition $source

function Get-LocalStamp([string]$utc) {
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $instant = [DateTimeOffset]::ParseExact($utc,'O',$culture,[Globalization.DateTimeStyles]::None)
    $instant.LocalDateTime.ToString('yyyy-MM-dd HH:mm:ss',$culture)
}
function Test-Label($kind,$guid,$text,$expected) {
    $actual = [BuildLabelProbe]::Read((Join-Path $root 'Example_Data'),$guid,$text,$kind)
    if ($actual -cne $expected) { throw "$kind expected '$expected', got '$actual'" }
}
$guid = 'fedd3bbe9b1841948a15e81cad9efcbd'
$utc = '2026-12-14T03:50:27.7738450Z'
$line = "Built UTC: $utc"
$stamp = "BUILD $(Get-LocalStamp $utc) LOCAL"
$short = 'BUILD FEDD3BBE'
Test-Label editor $guid $line 'EDITOR'
Test-Label valid $guid ($line + [Environment]::NewLine + 'Scene: Assets/Scenes/LoggingForestBlockout.unity') "$stamp / FEDD3BBE"
Test-Label valid 'invalid' $line $stamp
Test-Label missing $guid '' $short
Test-Label denied $guid '' $short
Test-Label missing ([Guid]::Empty.ToString()) '' 'VERSION 0.1.0'
Test-Label malformed 'bad' 'bad' 'VERSION 0.1.0'
foreach ($bad in @('', 'Built UTC: nonsense', 'Built UTC: 2026-02-30T03:50:27.7738450Z',
        $line.TrimEnd('Z'), ($line + ' extra'), ('wrong prefix' + [Environment]::NewLine + $line))) {
    Test-Label malformed $guid $bad $short
}
Write-Output 'PASS lobby build label, editor, cache, timestamp, GUID and version fallbacks'

if ($CheckPackages) {
    $seen = @{}
    foreach ($name in 'CrewPreview','RecoveryPrototype','WildlifePreview') {
        $folder = Join-Path $root "Builds/$name"
        $data = Join-Path $folder 'ClawCanopyPrototype_Data'
        $ids = @(Get-Content -LiteralPath (Join-Path $data 'boot.config') | Where-Object { $_ -match '^build-guid=' })
        if ($ids.Count -ne 1 -or $ids[0] -cnotmatch '^build-guid=([0-9a-fA-F]{32})$') { throw "$name invalid build GUID" }
        $id = $Matches[1].Substring(0,8).ToUpperInvariant()
        $full = $Matches[1]
        if ([Guid]$full -eq [Guid]::Empty -or $seen.ContainsKey($id)) { throw "$name empty or duplicate build ID $id" }
        $seen[$id] = $name
        $first = Get-Content -LiteralPath (Join-Path $folder 'BUILD_INFO.txt') -TotalCount 1
        if ($first -cnotmatch '^Built UTC: (.+Z)$') { throw "$name invalid UTC header" }
        $expected = "BUILD $(Get-LocalStamp $Matches[1]) LOCAL / $id"
        $actual = [BuildLabelProbe]::Read($data,$full,'','package')
        if ($actual -cne $expected) { throw "$name expected '$expected', got '$actual'" }
        Write-Output "PASS $name $actual"
    }
}
