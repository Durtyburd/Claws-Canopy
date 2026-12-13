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
#if UNITY_EDITOR
        private bool _fixtureOwnsMovement;
        public void SetFixtureMovement(bool active) => _fixtureOwnsMovement = active;
        // Exercise the real Mirror command on the local host during validation.
        public void StageLampKey(bool lens) => CmdLamp(lens);
        public void StageCoverPose(bool crouching)
        {
            if (!_fixtureOwnsMovement || !MayUseDevelopmentTools) throw new InvalidOperationException("Host fixture only");
            ReceiveMovement(Vector2.zero,0,0,false,crouching,false,false,false);
        }

        /// <summary>Feed each simulated physics step to the server input handler.
        /// The local Mirror queue only flushes on rendered frames, which can span many physics ticks.</summary>
        public void StageDragWalk(bool held, float movement)
        {
            if (!MayUseDevelopmentTools) throw new InvalidOperationException("Host fixture only");
            _sendTimer = held ? 0.4f : 0;
            ReceiveMovement(new Vector2(0, movement), 90, 0, false, false, false, held, false);
        }
#endif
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

        /// <summary>Drive the ordinary focus interpolation for fixed camera comparisons.</summary>
        public bool StageBeamFocus(float setting)
        {
            if (!MayUseDevelopmentTools || !float.IsFinite(setting)) return false;
            RequestFocus(Mathf.Clamp01(setting));
            return true;
        }
        public float DisplayedFocus => _focus;
        public bool BeamFocusReached(float setting) =>
            Mathf.Abs(beamSetting/255f-setting)<0.01f && Mathf.Abs(_focus-setting)<0.015f;

        /// <summary>Sets the flashlight mode for an explicitly authorized local-host development inspection.</summary>
        public bool SetDevelopmentFlashlight(bool white, bool powered = true)
        {
            if (!MayUseDevelopmentTools || !IsAlive) return false;
            whiteLight = white; lightPowered = powered; return true;
        }

        /// <summary>Stages a finite local-host flight inspection view, clearing network interpolation; never available in normal play.</summary>
        public bool StageDevelopmentView(Vector3 position, Vector3 lookAt)
        {
            if (!MayUseDevelopmentTools || !debugFlight || !IsAlive ||
                !float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
                !float.IsFinite(lookAt.x) || !float.IsFinite(lookAt.y) || !float.IsFinite(lookAt.z)) return false;
            Vector3 direction = lookAt - (position + Vector3.up * EyeHeight);
            if (direction.sqrMagnitude < 0.01f) return false;
            _yaw = _serverYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            _pitch = _serverPitch = Mathf.Clamp(-Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg, -80, 80);
            var networkTransform = GetComponent<Mirror.NetworkTransformBase>();
            if (networkTransform == null) return false;
            networkTransform.ServerTeleport(position, Quaternion.Euler(0, _yaw, 0));
            return true;
        }

        /// <summary>Executes a validated development action for the local host only.</summary>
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
            if (action >= 10 && action <= 21)
            {
                Vector3 direction = Quaternion.Euler(0, _serverYaw, 0) * Vector3.forward;
                int species = (action - 10) / 2;
                float distance = species >= 2 ? 12 : 7;
                return Session != null && Session.DebugSpawnSpecies(this, species, action % 2 == 1,
                    transform.position + direction * distance);
            }
            if (action == 1) { debugInvulnerable = !debugInvulnerable; return true; }
            if (action == 2) { health = 100; stamina = 100; charge = 100; return true; }
            if (action == 3) { PrepareForNight(Session.Run.IsNightActive); return true; }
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
            if (action == 7) { if (InShip && Session != null && !Session.Run.IsNightActive) { Session.BeginOrEndNight(this); return true; } return false; }
            return false;
        }

        private void DrawDevelopmentMenu()
        {
            if (!_debugMenu || !DevelopmentCheatsEnabled) return;
            float width = Mathf.Min(450, Screen.width - 24);
            GUILayout.BeginArea(new Rect(Mathf.Max(12, Screen.width - width - 16), 16, width, Mathf.Min(680, Screen.height - 32)), GUI.skin.box);
            GUILayout.Label("F5 — DEVELOPMENT TOOLS");
            GUILayout.Label("Supplied creature models — prototype animation, AI and physics; art polish remains in progress.");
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
            GUILayout.Space(10); GUILayout.Label("SPAWN AHEAD — LEAVE ROOM FOR LARGE BODIES");
            if (GUILayout.Button("Raptor — alive")) CmdDevelopmentAction(10);
            if (GUILayout.Button("Raptor — corpse")) CmdDevelopmentAction(11);
            if (GUILayout.Button("Iguanodon — alive")) CmdDevelopmentAction(12);
            if (GUILayout.Button("Iguanodon — corpse")) CmdDevelopmentAction(13);
            if (GUILayout.Button("Parasaurolophus — alive")) CmdDevelopmentAction(14);
            if (GUILayout.Button("Parasaurolophus — corpse")) CmdDevelopmentAction(15);
            if (GUILayout.Button("T. rex — alive")) CmdDevelopmentAction(16);
            if (GUILayout.Button("T. rex — corpse")) CmdDevelopmentAction(17);
            if (GUILayout.Button("Compy - alive")) CmdDevelopmentAction(18);
            if (GUILayout.Button("Compy - corpse")) CmdDevelopmentAction(19);
            if (GUILayout.Button("Pachy - alive")) CmdDevelopmentAction(20);
            if (GUILayout.Button("Pachy - corpse")) CmdDevelopmentAction(21);
            GUILayout.Label("Spawn limit: 24 targets. Ground placement rejects blocked positions.");
            if (GUILayout.Button("Kill aimed dinosaur")) CmdDevelopmentAction(6);
            GUILayout.Space(10); GUILayout.Label("RECOVERY / EXPEDITION");
            if (GUILayout.Button("Recharge + repair truck")) CmdDevelopmentAction(4);
            if (GUILayout.Button("Recover empty, unoccupied truck to base")) CmdDevelopmentAction(5);
            if (GUILayout.Button("Deploy from ship")) CmdDevelopmentAction(7);
            GUILayout.EndScrollView(); GUI.enabled = previous;
            if (GUILayout.Button("Close (F5 / Escape)")) SetDebugMenu(false);
            if (GUILayout.Button("Quit prototype")) Application.Quit();
            GUILayout.EndArea();
        }
    }
}
