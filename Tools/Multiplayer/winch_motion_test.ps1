# Run pwsh -NoProfile -File Tools/Multiplayer/winch_motion_test.ps1.
# Read production methods without modifying project files. Execute in memory only.
$ErrorActionPreference='Stop'
$base = Join-Path $PSScriptRoot '../../Assets/Scripts'
$winch = Get-Content -Raw -LiteralPath (Join-Path $base 'Recovery/PrototypeWinch.cs')
$player = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypePlayer.cs')
$hud = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypePlayer.Hud.cs')
$truck = Get-Content -Raw -LiteralPath (Join-Path $base 'Vehicles/PrototypeTruck.cs')
$test = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'winch_motion_harness.cs')
function Get-MotionSourceBlock([string]$body, [string]$pattern) {
    $found = [regex]::Matches($body, $pattern, 'Multiline, Singleline')
    if ($found.Count -ne 1) { throw "Expected one source block for $pattern" }
    $found[0].Value
}
$test = $test.Replace('/*speed*/', (Get-MotionSourceBlock $truck 'public float SpeedMetresPerSecond => [^;]+;'))
$test = $test.Replace('/*hint*/', (Get-MotionSourceBlock $hud 'private const float HudCableRange[^\n]*\n.*?private string RecoveryHint\(.*?\n        \}'))
$test = $test.Replace('/*block*/', (Get-MotionSourceBlock $hud 'private string HookBlockReason\(.*?\n        \}'))
$test = $test.Replace('/*fresh*/', (Get-MotionSourceBlock $player 'bool fresh = Time\.time - _lastInput [^;]+;'))
$test = $test.Replace('/*refresh*/', (Get-MotionSourceBlock $player 'if \(_winch != null && fresh && _reel.*?_winch\.Reel\(true\);'))
Add-Type -TypeDefinition ($winch + [Environment]::NewLine + $test) -Language CSharp
[ClawCanopy.Prototype.MotionReview]::Run()
