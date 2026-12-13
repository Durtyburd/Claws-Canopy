<#
.SYNOPSIS
Creates normal-play and development-play shortcuts beside the Recovery Prototype executable.
.DESCRIPTION
Uses the selected packaged executable and its containing directory as the working directory.
The normal shortcut passes no arguments; the development shortcut passes only -csdev.
#>
[CmdletBinding()]
param(
    [Parameter()]
    [string] $ExecutablePath = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Builds/RecoveryPrototype/ClawCanopyPrototype.exe')
)

$resolvedExecutable = (Resolve-Path -LiteralPath $ExecutablePath -ErrorAction Stop).Path
if ([IO.Path]::GetExtension($resolvedExecutable) -ine '.exe') {
    throw "Expected a Windows executable, received: $resolvedExecutable"
}

$shortcutDirectory = [IO.Path]::GetDirectoryName($resolvedExecutable)
$shell = New-Object -ComObject WScript.Shell
$shortcutSpecs = @(
    @{ Name = 'Play Prototype.lnk'; Arguments = '' },
    @{ Name = 'Play Prototype Dev.lnk'; Arguments = '-csdev' }
)

foreach ($spec in $shortcutSpecs) {
    $shortcutPath = Join-Path $shortcutDirectory $spec.Name
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $resolvedExecutable
    $shortcut.Arguments = $spec.Arguments
    $shortcut.WorkingDirectory = $shortcutDirectory
    $shortcut.Save()
    Write-Output "Created $shortcutPath"
}
