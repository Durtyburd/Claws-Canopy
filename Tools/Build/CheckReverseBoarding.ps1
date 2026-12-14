#requires -Version 7.0
# pwsh -NoProfile -File Tools/Build/CheckReverseBoarding.ps1
# Offline source geometry only. No scene, camera rendering or gameplay simulation.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
function Read-ViewSource($name) {
    (Get-Content -LiteralPath (Join-Path $root $name) -Raw) -replace '//[^\r\n]*','' -replace '\s+',''
}
function Get-ViewMatch($source,$pattern) {
    $hits = [regex]::Matches($source,$pattern)
    if ($hits.Count -ne 1) { throw "Review HUD source. Expected one match for $pattern" }
    $hits[0]
}
function Get-ViewBox($match) {
    $x,$y,$w,$h = 1..4 | ForEach-Object { [int]$match.Groups[$_].Value }
    if ($w -le 0 -or $h -le 0) { throw "Empty rectangle: $match" }
    [System.Drawing.Rectangle]::new($x,$y,$w,$h)
}
function Get-PixelBox($box,$scale,$dx,$dy) {
    # Count partially covered pixels on either edge, even at fractional UI scales.
    [System.Drawing.Rectangle]::FromLTRB(
        [math]::Floor($dx+$box.Left*$scale), [math]::Floor($dy+$box.Top*$scale),
        [math]::Ceiling($dx+$box.Right*$scale), [math]::Ceiling($dy+$box.Bottom*$scale))
}

$menu = Read-ViewSource 'SessionMenus.cs'
$hud = Read-ViewSource 'PrototypePlayer.Hud.cs'
$rear = Read-ViewSource 'PrototypePlayer.BackupView.cs'
$view = Get-ViewMatch $menu 'floatscale=Mathf.Min\(Screen.width/(\d+)f,Screen.height/(\d+)f\);'
$vw,$vh = [int]$view.Groups[1].Value,[int]$view.Groups[2].Value
if (!$menu.Contains("GUI.matrix=Matrix4x4.TRS(newVector3((Screen.width-$vw*scale)/2,(Screen.height-$vh*scale)/2,0),Quaternion.identity,Vector3.one*scale)") -or
    $hud -notmatch 'voidDrawFieldHud\(PrototypeRunrun\).*?BeginView\(\);.*?BOARDNOW.*?if\(truckId==0\)Block\([^;]+;elseDrawBackupView\(\);' -or
    !$rear.Contains('if(!_backup||!_backup.enabled||!_mirror)return;') -or
    !$rear.Contains('!truck.Reversing||!IsAlive') -or !$rear.Contains('_backup.enabled=true;') -or
    !$rear.Contains('if(_backup)_backup.enabled=false;return;')) {
    throw 'Review camera visibility or the centered, uniform BeginView transform.'
}

$rect = 'newRect\((\d+),(\d+),(\d+),(\d+)\)'
$panel = Get-ViewBox (Get-ViewMatch $rear ("Block\($rect,Panel\);GUI.DrawTextureWithTexCoords"))
$image = Get-ViewBox (Get-ViewMatch $rear ("GUI.DrawTextureWithTexCoords\($rect,_mirror,newRect\(1,0,-1,1\)"))
$texture = Get-ViewMatch $rear '_mirror=newRenderTexture\((\d+),(\d+),'
$camera = Get-ViewMatch $rear '_backup.aspect=(\d+)f/(\d+)f;'
$tw,$th = [int]$texture.Groups[1].Value,[int]$texture.Groups[2].Value
if (!$panel.Contains($image) -or !$rear.Contains('_backup.targetTexture=_mirror;') -or
    $tw*$image.Height -ne $th*$image.Width -or
    $tw*[int]$camera.Groups[2].Value -ne $th*[int]$camera.Groups[1].Value) {
    throw 'Mirror frame, render target, camera aspect or display aspect mismatch.'
}

$branch = Get-ViewMatch $hud 'if\(IsAlive&&run.DepartureTime>0\)Prompt\(_backup&&_backup.enabled\?(\d+):(\d+),\$"BOARDNOW'
$prompt = Get-ViewMatch $hud 'Block\(newRect\((\d+),y,(\d+),(\d+)\),Panel\);'
function Get-BoardBox([int]$y) {
    [System.Drawing.Rectangle]::new([int]$prompt.Groups[1].Value,$y,
        [int]$prompt.Groups[2].Value,[int]$prompt.Groups[3].Value)
}
$active = Get-BoardBox $branch.Groups[1].Value
$normal = Get-BoardBox $branch.Groups[2].Value
# Negative control: move only the countdown Y into the mirror, in memory.
$bad = Get-BoardBox ($panel.Top + [math]::Floor($panel.Height/2))
foreach ($size in '1280x720','1920x1080','1280x800','1920x1200','2560x1080','3440x1440',
                  '1366x768','1024x768','3840x2160','5120x1440','720x1280') {
    $w,$h = [int[]]$size.Split('x')
    # Force the floating-point overload even if the width ratio is integral.
    $scale = [math]::Min([double]$w/$vw,[double]$h/$vh)
    $dx = ($w-$vw*$scale)/2
    $dy = ($h-$vh*$scale)/2
    $screen = [System.Drawing.Rectangle]::new(0,0,$w,$h)
    $mirror,$board,$idle,$control = @($panel,$active,$normal,$bad) | ForEach-Object {
        Get-PixelBox $_ $scale $dx $dy
    }
    if (!$screen.Contains($mirror) -or !$screen.Contains($board) -or !$screen.Contains($idle)) {
        throw "$size mirror or countdown exceeds screen bounds"
    }
    if ($mirror.IntersectsWith($board)) { throw "$size reverse mirror overlaps BOARD NOW" }
    if (!$mirror.IntersectsWith($control)) { throw "$size missed intentional overlap" }
    Write-Output "$size gap $($board.Top-$mirror.Bottom) px, mirror $($mirror.Width)x$($mirror.Height) px, overlap control detected"
}
Write-Output "PASS reverse and boarding geometry, $tw x $th source with matching camera and display aspect"
