# Offline deterministic server replay. No editor, player or network.
param([switch]$Revision, [switch]$Cargo)
$ErrorActionPreference='Stop'
$base = Join-Path $PSScriptRoot '../../Assets/Scripts'
$winch = Get-Content -Raw -LiteralPath (Join-Path $base 'Recovery/PrototypeWinch.cs')
$player = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypePlayer.cs')
$drag = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypePlayer.Drag.cs')
$carcassSource = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypeCarcass.cs')
$test = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'winch_race_harness.cs')
function Get-RaceBlock([string]$source, [string]$pattern) {
    $found = [regex]::Matches($source, $pattern, 'Multiline, Singleline')
    if ($found.Count -ne 1) { throw "Expected exactly one matching block: $pattern" }
    $found[0].Value
}
$hud = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypePlayer.Hud.cs')
$legacy = Get-RaceBlock $player 'private void CmdAction\(int action\).*?\n        \}'
if ($legacy -match 'TrySecure|TryOperate|\.Release\(' -or $player -match 'CmdAction\(\s*[12]\s*\)') {
    throw 'Legacy action bypass'
}
# Split the command at the Mirror boundary so a press can precede delivery.
$dispatch = Get-RaceBlock $player 'private void RequestWinchAction\(bool secure\).*?private void CmdWinchAction\(.*?\n        \}'
$test = $test.Replace('/*dispatch*/', $dispatch.Replace('private void CmdWinchAction(', 'private void DeliverWinchAction('))
$test = $test.Replace('/*hud range*/', (Get-RaceBlock $hud 'private const float HudCableRange[^\n]+'))
$test = $test.Replace('/*hud nearest*/', (Get-RaceBlock $hud 'private PrototypeWinch NearestHudWinch\(\).*?\n        \}'))
$test = $test.Replace('/*action guard*/', (Get-RaceBlock $player 'private void CmdAction\(int action\).*?(?=if \(action == 9\))'))
$test = $test.Replace('/*cooldown*/', (Get-RaceBlock $player 'if \(action == 8 \|\| Time\.time < _actionTime\).*?_actionTime = [^;]+;'))

$test = $test.Replace('/*nearest*/', (Get-RaceBlock $player 'private PrototypeWinch NearestWinch\(float range\).*?\n        \}'))
$test = $test.Replace('/*movement*/', (Get-RaceBlock $player 'ReceiveDragInput\(drag\);.*?_lastInput = Time\.time;'))
$test = $test.Replace('/*fresh*/', (Get-RaceBlock $player 'bool fresh = Time\.time - _lastInput [^;]+;'))
$test = $test.Replace('/*refresh*/', (Get-RaceBlock $player 'if \(_winch != null && fresh && _reel.*?_winch\.Reel\(true\);'))
$test = $test.Replace('/*input*/', (Get-RaceBlock $player 'if \(Pressed\(FieldAction\.Secure\)\).*?if \(Pressed\(FieldAction\.Release\)\)[^\n]+'))
$test = $test.Replace('/*claims*/', (Get-RaceBlock $carcassSource 'public bool TryClaim\(uint claimant\).*?public void ReleaseClaim\(\).*?\n        \}'))
$test = $test.Replace('/*ownership*/', (Get-RaceBlock $carcassSource 'public bool IsClaimedBy\([^\n]+'))
$test = $test.Replace('/*authority*/', (Get-RaceBlock $carcassSource 'private bool CanMutate => [^;]+;'))
$test = $test.Replace('/*drag fields*/', (Get-RaceBlock $drag 'private const float DragAcquireRange.*?HookHoldSeconds\);'))
$test = $test.Replace('/*body use*/', (Get-RaceBlock $drag 'private bool HandleBodyUse\(.*?private bool IsDraggingLarge => [^;]+;'))
$test = $test.Replace('/*hand*/', (Get-RaceBlock $drag 'private void ReceiveDragInput\(.*?(?=private void ApplyDragForce)'))
$test = $test.Replace('/*cancel*/', (Get-RaceBlock $drag 'private uint DragClaimId => .*?private void CancelDragging\(.*?\n        \}'))
if ($Revision) {
    $test += [Environment]::NewLine + (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'winch_race_revision.cs'))
}
if ($Cargo) {
    $run = Get-Content -Raw -LiteralPath (Join-Path $base 'Economy/PrototypeRun.cs')
    $bay = Get-Content -Raw -LiteralPath (Join-Path $base 'Prototype/PrototypeDeliveryBay.cs')
    $ledger = Get-Content -Raw -LiteralPath (Join-Path $base 'Economy/QuotaLedger.cs')
    $control = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'winch_race_cargo.cs')
    $control = $control.Replace('/*pad*/', (Get-RaceBlock $bay 'private bool OnPad\(Vector3 point\).*?\n        \}'))
    $control = $control.Replace('/*eligibility*/', (Get-RaceBlock $bay 'if \(!body\.IsAttached[^\n]+body\.TryDeliver\(run\)\) count\+\+;'))
    $control = $control.Replace('/*receipt*/', (Get-RaceBlock $carcassSource 'public bool TryDeliver\(PrototypeRun run\).*?\n        \}'))
    $control = $control.Replace('/*credit*/', (Get-RaceBlock $run 'public bool TryDeliver\(string carcassId,.*?\n        \}'))
    $control = $control.Replace('/*run authority*/', (Get-RaceBlock $run 'public bool CanMutate => [^;]+;'))
    $control = $control.Replace('/*publish*/', (Get-RaceBlock $run 'private void Publish\(\).*?\n        \}'))
    $test += [Environment]::NewLine + $control
    $test += [Environment]::NewLine + (Get-RaceBlock $ledger 'namespace ClawCanopy\.Prototype.*\Z')
    $winch = "using System;`n" + $winch
}
Add-Type -TypeDefinition ($winch + [Environment]::NewLine + $test) -Language CSharp
if ($Revision) { [ClawCanopy.Prototype.WinchRace]::RevisionChecks() }
if ($Cargo) { [ClawCanopy.Prototype.WinchRace]::CargoChecks() }
if (!$Revision -and !$Cargo) { [ClawCanopy.Prototype.WinchRace]::Run() }
