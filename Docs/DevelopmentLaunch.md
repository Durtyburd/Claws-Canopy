# Development launch

Player builds keep prototype cheats off unless the process command line contains the exact `-csdev` argument, matched without regard to letter case. This enables the F5 development menu, flight controls, invulnerability and host-only prototype actions. A normal launch, including a Debug build, has cheats disabled. The Unity Editor retains cheat access for editor-hosted automation checks.

`DevelopmentCheatsEnabled` is the shared gate for the menu, HUD hint, controls, movement, damage and session debug-spawn path. Existing server-side checks still require a local host connection for world-changing commands; `-csdev` does not grant remote clients authority.

To create Windows shortcuts beside `ClawCanopyPrototype.exe`, run this from the project root in PowerShell:

```powershell
./Tools/Build/CreatePlayShortcuts.ps1
```

The script verifies that the executable exists and creates:

- `Play Prototype.lnk` with no command-line arguments.
- `Play Prototype Dev.lnk` with `-csdev`.

Both shortcuts use the executable's containing folder as their working directory. To use a different packaged executable, pass its full path with `-ExecutablePath`.
