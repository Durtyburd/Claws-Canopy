# Unity MCP connection

Session note after the December 13 Editor restart: native tool schemas are available, but direct calls currently return “Unity not detected (no fresh discovery files found).” The project-local editor request dispatcher continues working for compilation, scene assembly, play checks and builds. Earlier successful MCP calls below remain historical evidence; tool availability alone is not proof of a live connection after a restart.

## Selected integration

Reuse the user's existing official Unity relay, already configured for Claude:

- Executable: `C:\Users\sethp\.unity\relay\relay_win.exe`
- MCP arguments: `--mcp --project-path "C:\Users\sethp\OneDrive\Documents\UndisclosedGame\Claw & Canopy\Claws-Canopy"`
- Codex server name: `unity_claw_canopy` (stdio, enabled; registered and read back using Codex CLI).
- Unity package: `com.unity.ai.assistant` version `2.22.0-pre.2`, matching the version installed in Corn Shucker.

Claude's existing configuration was inspected, not overwritten. No Coplay/community MCP server was installed. This setup uses the already installed relay; it does not subscribe to paid AI services.

## Verification status

- Relay process starts and completes MCP initialization.
- Initial tools/list returned an empty array before this project's bridge package was installed.
- Package installed and Editor compiled. Unity MCP settings show bridge Running.
- Outside-sandbox probe successfully discovers seven enabled tools: generation/model metadata, camera capture, console logs, C# commands and two scene-view captures. These are the existing enabled-tool preferences; no global approval policy was changed.
- Normal sandbox probes timed out or returned no tools. The same relay and project route succeeded outside the sandbox; local IPC access is an environment limitation, not evidence that the bridge is absent.
- Registering a Codex configuration does not prove tools are loaded in an existing chat. A new Codex session may be required.
- End-to-end verification passed: `Unity_GetConsoleLogs` returned `success: true` through the project-scoped relay. No modifying MCP tool was invoked during this connection check.

Keep Unity open. If it presents a connection approval, verify the requesting client/project before approving. Do not disable approval globally to make a connection work.

Read-only protocol probe: `python Tools/UnityMcp/probe.py`. It initializes and lists tools; `--describe TOOL` shows one schema and `--read-console` reads three errors. It does not approve clients or invoke modifying tools. In the current environment local IPC requires an approved outside-sandbox execution. Keep probe/helper code under Tools, not runtime Assets.

The official assistant relay is an older Unity integration. Unity documents a newer Unity CLI/Pipeline path; migrate deliberately if needed rather than installing two competing servers in the same project. Current priority is to verify the user's existing integration.

References: [Unity relay integration](https://docs.unity.cn/Packages/com.unity.ai.assistant@2.14/manual/integration/unity-mcp-overview.html), [Unity's CLI migration guidance](https://docs.unity.com/en-us/unity-cli/replace-mcp-server-unity-cli).
