# Run from PowerShell with Tools/Build/CheckHud.ps1. Source geometry and Windows
# font approximations only. Live focus, pixel rendering and Mirror still need Play Mode.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
$menus = Get-Content (Join-Path $root 'SessionMenus.cs') -Raw
$hud = Get-Content (Join-Path $root 'PrototypePlayer.Hud.cs') -Raw
$backup = Get-Content (Join-Path $root 'PrototypePlayer.BackupView.cs') -Raw
$dev = Get-Content (Join-Path $root 'PrototypePlayer.Development.cs') -Raw
$player = Get-Content (Join-Path $root 'PrototypePlayer.cs') -Raw

# Both transports must be inactive. Only a failed bind with completed shutdown
# may re-enter the picker while Mirror still reports Host mode.
$saveGate = (Get-Content (Join-Path $root 'PrototypeSessionManager.Saves.cs') -Raw) -replace '\s+',''
if ($menus -notmatch 'if\s*\(!manager\.LobbyReady\)\s*\{[^{}]*return;\s*\}\s*if\s*\(_choosingSlot\)' -or
    !$saveGate.Contains('LobbyReady=>!NetworkServer.active&&!NetworkClient.active&&(mode==NetworkManagerMode.Offline||(_hostStartRecovered&&mode==NetworkManagerMode.Host));') -or
    !$saveGate.Contains('if(!LobbyReady)returnfalse;') -or
    !$saveGate.Contains('_hostStartRecovered=false;StartHost();') -or
    !$saveGate.Contains('NetworkServer.Shutdown();_hostStartRecovered=!NetworkServer.active&&!NetworkClient.active;') -or
    $menus -notmatch 'GUI.FocusControl\(null\);\s*manager.StartClient' -or
    $player -notmatch '!_menu.Open\s*&&\s*NetworkClient.isConnected' -or
    $dev -notmatch '(?s)void SetDebugMenu.*?if \(open\)\s*\{[^}]*_sendTimer\s*=\s*0') {
    throw 'Recheck disconnect, join text focus and immediate F5 neutral input.'
}

# Use the actual driver prompt and exercise long, distinct remapped key names.
$driver = [regex]::Match($hud,'Prompt\(620,\$"([^"]* Exit truck)"\)').Groups[1].Value
foreach ($action in 'Brake','Light','Use') {
    if (!$driver.Contains("{KeyName(FieldAction.$action)}")) { throw "Missing driver binding for $action" }
}
$driver = $driver.Replace('{KeyName(FieldAction.Brake)}','Numpad Multiply')
$driver = $driver.Replace('{KeyName(FieldAction.Light)}','Numpad Divide')
$driver = $driver.Replace('{KeyName(FieldAction.Use)}','Numpad Subtract')
$driverSize = if ($driver.Length -le 66) {15} elseif ($driver.Length -le 77) {13} else {12}
$denial = [regex]::Match($hud,'Prompt\(581,\$"(Exit blocked[^"]+)",true\)').Groups[1].Value
if (!$denial.Contains('{KeyName(FieldAction.Use)}')) {throw 'Missing mapped exit retry warning'}
$denial = $denial.Replace('{KeyName(FieldAction.Use)}','Numpad Multiply')

# A reversing driver may also be outside the pod during the departure countdown.
$mirror = [regex]::Match($backup,'Block\(new Rect\((\d+),(\d+),(\d+),(\d+)\),Panel\)')
$boarding = [regex]::Match($hud,'Prompt\(_backup && _backup.enabled \? (\d+) : 96,\$"BOARD NOW')
if (!$mirror.Success -or !$boarding.Success) { throw "Cannot verify mirror and boarding bounds" }
if ($mirror.Success -and $boarding.Success) {
    $cameraBox = [System.Drawing.Rectangle]::new([int]$mirror.Groups[1].Value,[int]$mirror.Groups[2].Value,
        [int]$mirror.Groups[3].Value,[int]$mirror.Groups[4].Value)
    $promptBox = [System.Drawing.Rectangle]::new(338,[int]$boarding.Groups[1].Value,604,33)
    if ($cameraBox.IntersectsWith($promptBox)) {
        throw 'Reverse camera and BOARD NOW share the center prompt area. Check simultaneous visibility.'
    }
}

$bitmap = [System.Drawing.Bitmap]::new(1,1)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    foreach ($size in '1280x720','1920x1080','1280x800','1920x1200','2560x1080','3440x1440') {
        $w,$h = [int[]]($size.Split('x'))
        $scale = [Math]::Min($w/1280.0,$h/720.0)
        $dx = ($w-1280*$scale)/2
        $dy = ($h-720*$scale)/2
        # Include constant rectangles from both views and sample the last spawn row.
        $source = ($hud + $menus + $backup) -replace 'new Rect\((\d+),y,(\d+),36\)','new Rect($1,481,$2,36)'
        $rectangles = [regex]::Matches($source,'new Rect\((\d+),(\d+),(\d+),(\d+)\)')
        if ($rectangles.Count -lt 30) { throw 'Review rectangle extraction' }
        foreach ($r in $rectangles) {
            $x,$y,$width,$height = 1..4 | ForEach-Object { [int]$r.Groups[$_].Value }
            if ($dx+($x+$width)*$scale -gt $w -or $dy+($y+$height)*$scale -gt $h) {
                throw "$size overflow $($r.Value)"
            }
        }
        foreach ($sample in @(
            @('Impact',92,'CLAW & CANOPY',720),
            @('Bahnschrift',18,'RESET VITALS TO 100',227),
            @('Consolas',14,'HEADLIGHTS  ON',185),
            @('Consolas',14,'HEADLIGHTS  OFF',185),
            @('Consolas',13,'REVERSE',75),
            @('Consolas',$driverSize,$driver,580),
            @('Consolas',15,$denial,580),
            @('Consolas',15,'V  Drag   /   Body is secured, claimed, blocked, or out of reach',580),
            @('Consolas',14,'Double Space toggles flight   /   Space up   /   Ctrl down   /   Shift fast',690),
            @('Consolas',19,'HUNT   20:00',158),
            @('Consolas',16,'NIGHT 03    QUOTA  $9999 / $9999',325)
        )) {
            $font = [System.Drawing.Font]::new($sample[0],$sample[1]*$scale,
                [System.Drawing.FontStyle]::Bold,[System.Drawing.GraphicsUnit]::Pixel)
            try {
                if ($graphics.MeasureString($sample[2],$font).Width -gt $sample[3]*$scale) {
                    throw "$size text overflow $($sample[2])"
                }
            } finally { $font.Dispose() }
        }
        Write-Output "$size passed $($rectangles.Count) bounds and eleven text widths"
    }
} finally { $graphics.Dispose(); $bitmap.Dispose() }
