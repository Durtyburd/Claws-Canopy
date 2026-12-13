using Mirror;
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Development-only tools for the prototype player. Server validates every action and only
    /// the local host may mutate the world. Fields remain present in release assemblies so Unity
    /// and Mirror see identical serialized layouts; all behavior is gated at runtime.
    /// </summary>
    public sealed partial class PrototypePlayer
    {
        [SyncVar] private bool debugFlight;
        [SyncVar] private bool debugInvulnerable;
        [SyncVar] private string debugMessage = "Host development tools ready.";
        private bool _debugMenu;
        private bool _debugPreviousCursor;
        private float _lastSpaceTap = -10;
        private float _debugLift, _lastDebugLift, _nextDebugAction;
        private Vector2 _debugScroll;
        // Editor automation retains its development hooks; every player build opts in explicitly.
        private static readonly bool DevelopmentLaunch = HasDevelopmentLaunchArgument();
        public static bool DevelopmentCheatsEnabled => Application.isEditor || DevelopmentLaunch;

        private static bool HasDevelopmentLaunchArgument()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length; i++)
                if (string.Equals(arguments[i], "-csdev", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        public bool DebugFlightActive => debugFlight;
        private bool MayUseDevelopmentTools => DevelopmentCheatsEnabled && isServer &&
            connectionToClient != null && connectionToClient == NetworkServer.localConnection;

        // Returns whether Escape was consumed, preventing the normal cursor handler reopening input.
        private bool UpdateDevelopmentControls()
        {
            if (!DevelopmentCheatsEnabled) return false;
            var keyboard = Keyboard.current;
            if (keyboard.f5Key.wasPressedThisFrame) SetDebugMenu(!_debugMenu);
            if (_debugMenu && keyboard.escapeKey.wasPressedThisFrame) { SetDebugMenu(false); return true; }
            if (_cursorLocked && truckId == 0 && keyboard.spaceKey.wasPressedThisFrame)
            {
                if (Time.unscaledTime - _lastSpaceTap <= 0.3f)
                {
                    CmdDevelopmentAction(0); _lastSpaceTap = -10;
                }
                else _lastSpaceTap = Time.unscaledTime;
            }
            return false;
        }

        private void SetDebugMenu(bool open)
        {
            if (open) _debugPreviousCursor = _cursorLocked;
            _debugMenu = open;
            _cursorLocked = open ? false : _debugPreviousCursor;
            _lastSpaceTap = -10;
            Cursor.lockState = _cursorLocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !_cursorLocked;
        }

        [Command]
        private void CmdDebugLift(float lift)
        {
            if (!MayUseDevelopmentTools || !debugFlight || !float.IsFinite(lift)) return;
            _debugLift = Mathf.Clamp(lift, -1, 1); _lastDebugLift = Time.time;
        }

        [Command]
        private void CmdDevelopmentAction(int action)
        {
            if (!MayUseDevelopmentTools || Time.unscaledTime < _nextDebugAction) return;
            _nextDebugAction = Time.unscaledTime + 0.15f;
            debugMessage = ApplyDevelopmentAction(action) ? "Applied." : "Blocked: check clearance, capacity, seat state or base location.";
        }

        /// <summary>Host-only implementation shared with Editor integration checks; no client-supplied prefab/value.</summary>
        public bool ApplyDevelopmentAction(int action)
        {
            if (!MayUseDevelopmentTools) return false;
            if (action == 0)
            {
                if (!IsAlive || _truck != null) return false;
                if (debugFlight)
                {
                    var occupied = Physics.OverlapCapsule(transform.position + Vector3.up * 0.35f,
                        transform.position + Vector3.up * 1.5f, 0.29f, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var collider in occupied) if (!collider.transform.IsChildOf(transform)) return false;
                }
                debugFlight = !debugFlight; _debugLift = 0; _vertical = 0; _impact = Vector3.zero;
                _controller.detectCollisions = !debugFlight;
                return true;
            }
            if (action >= 10 && action <= 13)
            {
                Vector3 direction = Quaternion.Euler(0, _serverYaw, 0) * Vector3.forward;
                return Session != null && Session.DebugSpawnTarget(this, action >= 12, action == 11 || action == 13,
                    transform.position + direction * 7);
            }
            if (action == 1) { debugInvulnerable = !debugInvulnerable; return true; }
            if (action == 2) { health = 100; stamina = 100; charge = 100; return true; }
            if (action == 3) { PrepareForNight(); return true; }
            if (action == 4)
            {
                foreach (var truck in FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None))
                { truck.Recharge(100); truck.Repair(200); }
                return true;
            }
            if (action == 5)
            {
                foreach (var truck in FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None))
                {
                    // Do not teleport an occupied truck or cargo through another crew member.
                    if (truck.IsDriven || truck.GetComponent<PrototypeWinch>().SecuredCount > 0 || truck.GetComponent<PrototypeWinch>().Target != null) continue;
                    truck.ResetAtBase(new Vector3(0, 0.3f, 0), Quaternion.identity);
                }
                return true;
            }
            if (action == 6)
            {
                Vector3 origin = transform.position + Vector3.up * EyeHeight;
                Vector3 direction = Quaternion.Euler(_serverPitch, _serverYaw, 0) * Vector3.forward;
                if (Physics.Raycast(origin, direction, out var hit, 100, ~0, QueryTriggerInteraction.Ignore))
                {
                    var target = hit.collider.GetComponentInParent<PrototypeHuntTarget>();
                    if (target != null) { target.TakeDamage(10000); return true; }
                }
                return false;
            }
            if (action == 7) { if (IsAtBase && Session != null) { Session.BeginOrEndNight(this); return true; } return false; }
            return false;
        }

        private void DrawDevelopmentMenu()
        {
            if (!_debugMenu || !DevelopmentCheatsEnabled) return;
            float width = Mathf.Min(450, Screen.width - 24);
            GUILayout.BeginArea(new Rect(Mathf.Max(12, Screen.width - width - 16), 16, width, Mathf.Min(680, Screen.height - 32)), GUI.skin.box);
            GUILayout.Label("F5 — DEVELOPMENT TOOLS");
            GUILayout.Label("Placeholder creatures only. New model rigs are not integrated yet.");
            GUILayout.Label(debugMessage);
            bool host = isServer && isLocalPlayer;
            if (!host) GUILayout.Label("World cheats are available to the session host only.");
            bool previous = GUI.enabled; GUI.enabled = host;
            _debugScroll = GUILayout.BeginScrollView(_debugScroll);
            if (GUILayout.Button(debugFlight ? "Disable flight (double Space)" : "Enable flight (double Space)")) CmdDevelopmentAction(0);
            GUILayout.Label("Flight: WASD + look, Space up, Ctrl down, Shift fast.\nNo collision while flying. Leave solid geometry before disabling.");
            if (GUILayout.Button(debugInvulnerable ? "God mode: ON" : "God mode: OFF")) CmdDevelopmentAction(1);
            if (GUILayout.Button("Heal + refill stamina + flashlight")) CmdDevelopmentAction(2);
            if (GUILayout.Button("Return player to base")) CmdDevelopmentAction(3);
            GUILayout.Space(10); GUILayout.Label("SPAWN ABOUT 7 METRES AHEAD");
            if (GUILayout.Button("Small dinosaur — alive")) CmdDevelopmentAction(10);
            if (GUILayout.Button("Small dinosaur — corpse")) CmdDevelopmentAction(11);
            if (GUILayout.Button("Large dinosaur — alive")) CmdDevelopmentAction(12);
            if (GUILayout.Button("Large dinosaur — corpse")) CmdDevelopmentAction(13);
            GUILayout.Label("Spawn limit: 24 targets. Ground placement rejects blocked positions.");
            if (GUILayout.Button("Kill aimed dinosaur")) CmdDevelopmentAction(6);
            GUILayout.Space(10); GUILayout.Label("RECOVERY / EXPEDITION");
            if (GUILayout.Button("Recharge + repair truck")) CmdDevelopmentAction(4);
            if (GUILayout.Button("Recover empty, unoccupied truck to base")) CmdDevelopmentAction(5);
            if (GUILayout.Button("Start / end night (at base)")) CmdDevelopmentAction(7);
            GUILayout.EndScrollView(); GUI.enabled = previous;
            if (GUILayout.Button("Close (F5 / Escape)")) SetDebugMenu(false);
            if (GUILayout.Button("Quit prototype")) Application.Quit();
            GUILayout.EndArea();
        }
    }
}
