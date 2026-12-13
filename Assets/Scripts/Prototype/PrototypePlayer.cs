using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Server-authoritative player for the isolated recovery yard. Requires CharacterController,
    /// NetworkIdentity and server-to-client NetworkTransform. Input belongs only to the local player.
    /// This prototype intentionally keeps the original player prefab and scenes untouched.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(NetworkIdentity))]
    public sealed partial class PrototypePlayer : NetworkBehaviour
    {
        private static readonly List<PrototypePlayer> Players = new List<PrototypePlayer>();
        public static IReadOnlyList<PrototypePlayer> Active => Players;
        [SyncVar] private float health = 100;
        [SyncVar] private float stamina = 100;
        [SyncVar] private float charge = 100;
        [SyncVar] private bool whiteLight;
        [SyncVar] private bool lightPowered = true;
        // Transmit the requested focus only. Each client eases its own rendered beam.
        [SyncVar] private byte beamSetting = 128;
        private float _focus = 0.5f;
        private float _localFocus = 0.5f;
        private float _focusVelocity;
        private byte _sentFocus = 128;
        public bool BeamActive => lightPowered && charge > 0 && IsAlive;
        public float FlashlightCharge => charge;
        [SyncVar] private bool low;
        [SyncVar] private int grassZones;
        [SyncVar] private uint truckId;
        [SyncVar] private uint winchId;
        private CharacterController _controller;
        private Camera _camera;
        private Light _light;
        private Light _remoteLight;
        private RiverNightView _weather;
        private FieldTorch _torch;
        internal CrewRagdoll Fall { get; private set; }
        private FieldMenu _menu;
        internal FieldMenu Menu => _menu;

        private void SetFieldCursor()
        {
            _cursorLocked = !_menu.Open;
            Cursor.lockState = _cursorLocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !_cursorLocked;
            if (_cursorLocked) PlayerPrefs.Save();
        }
        internal RiverNightView Weather => _weather;

        public override void OnStopLocalPlayer()
        {
            _weather?.Restore();
            base.OnStopLocalPlayer();
        }
        [SyncVar] private float viewPitch;
        private Vector2 _move;
        private bool _sprint, _reel, _brake;
        private float _yaw, _pitch, _serverYaw, _serverPitch, _sendTimer, _lastInput, _actionTime;
        private Vector3 _impact;
        private float _vertical;
        private PrototypeTruck _truck;
        private PrototypeWinch _winch;
        private PrototypeSessionManager _session;
        private bool _cursorLocked = true;
        public bool IsAlive => health > 0;
        public bool IsAtBase => InShip || Mathf.Abs(transform.position.x) <= 18 && transform.position.z >= -18 && transform.position.z <= 12;
        public float EyeHeight => Seated ? 1.15f : low ? 0.65f : 1.65f;
        public float Visibility => (low ? 0.5f : 1) * (grassZones > 0 ? (low ? 0.15f : 0.6f) : 1) * (!BeamActive ? 0.52f : whiteLight ? 1.5f : 0.82f);
        public void EnterGrass() { if (isServer) grassZones++; }
        public void ExitGrass() { if (isServer) grassZones = Mathf.Max(0, grassZones - 1); }
        private PrototypeSessionManager Session => _session != null ? _session : (_session = FindAnyObjectByType<PrototypeSessionManager>());

        private void Awake() { _controller = GetComponent<CharacterController>(); }
        public override void OnStartServer() { Players.Add(this); }
        public override void OnStopServer() { CancelDragging("Crew disconnected"); LeaveTruck(true); Players.Remove(this); }
        public override void OnStartClient()
        {
            if (!isServer) _controller.enabled = false;
            var beam = new GameObject("Crew flashlight"); beam.transform.SetParent(transform, false);
            _remoteLight = beam.AddComponent<Light>(); _remoteLight.type = LightType.Spot;
            _remoteLight.range = 32; _remoteLight.spotAngle = 58; _remoteLight.innerSpotAngle = 24;
        }
        public override void OnStartLocalPlayer()
        {
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (cam.GetComponentInParent<PrototypePlayer>() == null) cam.gameObject.SetActive(false);
            var view = new GameObject("Local player view");
            view.transform.SetParent(transform, false);
            // ForestInstances follows the active local view after the lobby camera is disabled.
            view.tag = "MainCamera";
            _camera = view.AddComponent<Camera>(); _camera.nearClipPlane = 0.08f; _camera.farClipPlane = 250;
            // The default procedural sky is daylight even in a dark scene. The test yard is a night expedition.
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = RenderSettings.fog ? RenderSettings.fogColor : new Color(0.009f, 0.014f, 0.024f);
            view.AddComponent<AudioListener>();
            _light = view.AddComponent<Light>(); _light.type = LightType.Spot;
            _light.range = 32; _light.spotAngle = 58; _light.innerSpotAngle = 24;
            _yaw = transform.eulerAngles.y;
            foreach (var renderer in GetComponentsInChildren<Renderer>()) renderer.enabled = false;
            _weather = new RiverNightView(_camera);
            _torch = new FieldTorch(view.transform);
            _menu = new FieldMenu();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            if (Debug.isDebugBuild)
                Debug.Log("Prototype local input: keyboard=" + (Keyboard.current != null ? Keyboard.current.name : "missing") +
                    "; mouse=" + (Mouse.current != null ? Mouse.current.name : "missing") +
                    "; focused=" + Application.isFocused + "; development tools=" + DevelopmentCheatsEnabled);
        }

        private void Update()
        {
            if (!isLocalPlayer || Keyboard.current == null || Mouse.current == null) return;
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (_menu.Open)
            {
                _menu.HandleKeys(kb,Session);
                if (!_menu.Open) { SetFieldCursor(); return; }
            }
            else
            {
                bool consumedEscape = UpdateDevelopmentControls();
                if (kb.escapeKey.wasPressedThisFrame && !consumedEscape && !_debugMenu)
                {
                    _menu.Toggle();
                    SetFieldCursor();
                    _sendTimer = 0;
                }
            }
            if (_cursorLocked)
            {
                Vector2 look = mouse.delta.ReadValue() * _menu.Sensitivity;
                _yaw += look.x; _pitch = Mathf.Clamp(_pitch - look.y, -80, 80);
            }
            _sendTimer -= Time.deltaTime;
            if (_sendTimer <= 0)
            {
                _sendTimer = 0.05f;
                Vector2 movement = _cursorLocked ? new Vector2((kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0),
                    (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0)) : Vector2.zero;
                CmdInput(movement, _yaw, _pitch, _cursorLocked && kb.leftShiftKey.isPressed,
                    _cursorLocked && kb.cKey.isPressed, _cursorLocked && kb.rKey.isPressed,
                    _cursorLocked && kb.vKey.isPressed, !_cursorLocked || kb.spaceKey.isPressed, _cursorLocked && kb.eKey.isPressed);
                if (DevelopmentCheatsEnabled && debugFlight)
                    CmdDebugLift(_cursorLocked ? (kb.spaceKey.isPressed ? 1 : 0) - (kb.leftCtrlKey.isPressed ? 1 : 0) : 0);
            }
            if (!_cursorLocked) return;
            if (Seated)
            {
                if (kb.spaceKey.wasPressedThisFrame) CmdAction(8);
                return;
            }
            if (kb.eKey.wasPressedThisFrame) CmdAction(0);
            if (kb.tKey.wasPressedThisFrame) CmdAction(1);
            if (kb.gKey.wasPressedThisFrame) CmdAction(2);
            if (kb.fKey.wasPressedThisFrame) CmdLamp(false);
            if (mouse.middleButton.wasPressedThisFrame) CmdLamp(true);
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0 && IsAlive)
            {
                // Input System can supply normalized wheel ticks or native Windows deltas.
                float ticks = Mathf.Abs(scroll)>10f ? scroll/120f : scroll;
                RequestFocus(Mathf.Clamp01(_localFocus+ticks*0.1f));
            }
            if (kb.nKey.wasPressedThisFrame) CmdAction(4);
            if (kb.jKey.wasPressedThisFrame) CmdAction(5);
            if (mouse.leftButton.wasPressedThisFrame) CmdAction(6);
            if (kb.bKey.wasPressedThisFrame) CmdAction(7);
        }

        private void RequestFocus(float amount)
        {
            _localFocus = amount;
            byte setting = (byte)Mathf.RoundToInt(amount*255);
            if (_sentFocus == setting) return;
            _sentFocus = setting;
            CmdFocus(setting);
        }

        // Only one optional flyer per crew. Competing selections resolve on the server.
        [Command]
        internal void CmdPickOffer(int index)
        {
            var run=Session.Run;
            if (IsAlive && IsAtBase && run.IsNightActive && run.SelectedOffer<0 &&
                index>=0 && index<run.Offers.Count) run.SelectedOffer=index;
        }

        [Command]
        private void CmdFocus(byte setting)
        {
            if (IsAlive) beamSetting = setting;
        }

        private void LateUpdate()
        {
            if (!IsAlive && Fall==null) Fall=new CrewRagdoll(this);
            if (Fall!=null)
            {
                if (!IsAlive && !Fall.Active) Fall.ImpactVelocity=_impact;
                Fall.Tick(IsAlive);
            }
            float target = isLocalPlayer ? _localFocus : beamSetting/255f;
            _focus = Mathf.SmoothDamp(_focus,target,ref _focusVelocity,0.13f);
            if (_remoteLight != null)
            {
                ApplyBeam(_remoteLight,!isLocalPlayer);
                _remoteLight.transform.position = transform.position + Vector3.up * EyeHeight;
                _remoteLight.transform.rotation = Quaternion.Euler(viewPitch, transform.eulerAngles.y, 0);
            }
            if (!isLocalPlayer || _camera == null) return;
            _camera.transform.position = transform.position + Vector3.up * EyeHeight;
            _camera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            _weather.Tick(Session ? Session.Run : null);
            _torch.Show(IsAlive && !InShip && !Seated && truckId==0 &&
                (!PrototypeEnvironmentBuildCheck.HideInspectionHud || PrototypeEnvironmentBuildCheck.ShowEquipment),
                BeamActive,whiteLight,_focus);
            ApplyBeam(_light,true);
        }

        [Command]
        private void CmdInput(Vector2 movement, float yaw, float pitch, bool sprint, bool crouch, bool reel, bool drag, bool brake, bool interact)
        {
#if UNITY_EDITOR
            // Discard already queued local packets during a scripted physics walk.
            if (_fixtureOwnsMovement) return;
#endif
            _holdingScreen = interact;
            ReceiveMovement(movement, yaw, pitch, sprint, crouch, reel, drag, brake);
        }

        // Called on the server after Mirror dispatch or by the editor physics fixture.
        private void ReceiveMovement(Vector2 movement, float yaw, float pitch, bool sprint, bool crouch, bool reel, bool drag, bool brake)
        {
            if (!float.IsFinite(movement.x) || !float.IsFinite(movement.y) || !float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
            _move = Vector2.ClampMagnitude(movement, 1); _serverYaw = yaw % 360; _serverPitch = Mathf.Clamp(pitch, -80, 80);
            viewPitch = _serverPitch;
            ReceiveDragInput(drag);
            if (reel && !_reel)
            {
                var nearby = NearestWinch(5);
                if (nearby != null) { _winch = nearby; winchId = nearby.netId; }
            }
            _sprint = sprint; _reel = reel; _brake = brake; _lastInput = Time.time;
            if (crouch) low = true;
            else if (low && CanStand()) low = false;
        }

        private void FixedUpdate()
        {
            if (!isServer) return;
            bool fresh = Time.time - _lastInput < 0.3f;
            if (!IsAlive) { CancelDragging("Player died"); LeaveTruck(); return; }
            if (_launchNotice != null && NetworkTime.time > _noticeUntil) _launchNotice = null;
            if (Seated) { TickChair(fresh); return; }
            if (BeamActive) charge = Mathf.Max(0, charge - Time.fixedDeltaTime * (whiteLight ? 0.12f : 0.05f));
            if (_truck != null)
            {
                CancelDragging("Entered vehicle");
                _controller.enabled = false;
                transform.position = _truck.Seat.position;
                _truck.SetDriverInput(fresh ? _move.y : 0, fresh ? _move.x : 0, _brake || !fresh);
            }
            else
            {
                if (!_controller.enabled) _controller.enabled = true;
                UpdateDragging(fresh);
                if (DevelopmentCheatsEnabled && debugFlight)
                {
                    _controller.detectCollisions = false;
                    Vector3 flight = Quaternion.Euler(_serverPitch, _serverYaw, 0) * new Vector3(_move.x, 0, _move.y);
                    if (!fresh) flight = Vector3.zero;
                    float lift = fresh && Time.time - _lastDebugLift < 0.3f ? _debugLift : 0;
                    _controller.Move(Vector3.ClampMagnitude(flight + Vector3.up * lift, 1) * (_sprint ? 24 : 12) * Time.fixedDeltaTime);
                    _vertical = 0; _impact = Vector3.zero;
                    transform.rotation = Quaternion.Euler(0, _serverYaw, 0);
                    return;
                }
                _controller.detectCollisions = true;
                _controller.height = low ? 0.8f : 1.8f;
                _controller.center = Vector3.up * (_controller.height / 2);
                bool running = fresh && _sprint && !low && stamina > 0 && _move.sqrMagnitude > 0 && !IsDragging;
                stamina = Mathf.Clamp(stamina + Time.fixedDeltaTime * (running ? -18 : 12), 0, 100);
                var move = Quaternion.Euler(0, _serverYaw, 0) * new Vector3(_move.x, 0, _move.y);
                if (!fresh) move = Vector3.zero;
                _vertical = _controller.isGrounded ? -2 : Mathf.Max(-35, _vertical - 20 * Time.fixedDeltaTime);
                float moveSpeed = IsDragging ? (IsDraggingLarge ? 0.75f : 1.35f) : low ? 2 : running ? 6 : 4;
                _controller.Move((move * moveSpeed + _impact + Vector3.up * _vertical) * Time.fixedDeltaTime);
                ApplyDragForce(fresh);
                _impact = Vector3.MoveTowards(_impact, Vector3.zero, 12 * Time.fixedDeltaTime);
                transform.rotation = Quaternion.Euler(0, _serverYaw, 0);
            }
            // Only active operators refresh the request. A previous operator must not cancel
            // a teammate's Reel(true); the winch's existing timeout handles release/disconnect.
            if (_winch != null && fresh && _reel && _truck == null && !IsDragging &&
                Vector3.Distance(transform.position, _winch.transform.position) < 5) _winch.Reel(true);
            if (transform.position.y < -15) ExpireOutsideBase();
        }

        // Only additional head space is queried: floor and our own controller must not block uncrouching.
        private bool CanStand()
        {
            var hits = Physics.OverlapCapsule(transform.position + Vector3.up * 1.05f,
                transform.position + Vector3.up * 1.55f, 0.26f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits) if (!hit.transform.IsChildOf(transform)) return false;
            return true;
        }

        // Power and colour are independent. A colour change never discharges or
        // powers the lamp, and a dark player retains the last selected lens.
        [Command]
        private void CmdLamp(bool changeLens)
        {
            if (!IsAlive) return;
            if (changeLens) whiteLight = !whiteLight;
            else lightPowered = !lightPowered;
        }

        private void ApplyBeam(Light beam, bool visible)
        {
            beam.enabled = visible && BeamActive;
            if (!beam.enabled) return;
            beam.color = whiteLight ? new Color(1,0.96f,0.87f) : new Color(1,0.045f,0.018f);
            // Tightening the cone concentrates its light, preserving the red lens's
            // shorter reach. Set the inner angle last so it never exceeds the cone.
            float concentration = _focus*_focus;
            beam.range = whiteLight ? Mathf.Lerp(15,53,_focus) : Mathf.Lerp(7,23,_focus);
            beam.intensity = whiteLight ? Mathf.Lerp(46,322,concentration) : Mathf.Lerp(10,62,concentration);
            beam.spotAngle = Mathf.Lerp(85,19,_focus);
            float wet = RiverNightView.Submerged(transform.position + Vector3.up*EyeHeight);
            if (wet>0)
            {
                // Suspended sediment scatters even a tightly focused beam.
                beam.range = Mathf.Lerp(beam.range,whiteLight ? 2.45f : 1.65f,wet);
                beam.intensity = Mathf.Lerp(beam.intensity,whiteLight ? 13f : 4f,wet);
                beam.spotAngle = Mathf.Lerp(beam.spotAngle,84,wet);
            }
            beam.innerSpotAngle = beam.spotAngle * Mathf.Lerp(0.54f,0.34f,_focus);
        }

        [Command]
        private void CmdAction(int action)
        {
            if (!IsAlive || Time.time < _actionTime) return;
            _actionTime = Time.time + 0.12f;
            if (Seated) { if (action == 8) StandUp(); return; }
            if (action == 4) { if (InShip && !Session.Run.IsNightActive) Session.BeginOrEndNight(this); return; }
            if (action == 5 && IsAtBase)
            {
                charge = 100;
                foreach (var truck in FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None))
                    if (Vector3.Distance(truck.transform.position, transform.position) < 12) { truck.Recharge(100); truck.Repair(200); }
                return;
            }
            if (action == 7 && InShip && !Session.Run.IsNightActive && health < 150 && Session.Run.TrySpend(System.Guid.NewGuid().ToString("N"), 40))
            { health = Mathf.Min(150, health + 25); return; }
            if (action == 0 && _truck != null) { LeaveTruck(); return; }
            if (action == 1 || action == 2)
            {
                if (action == 2) CancelDragging("Released by crew");
                var winch = NearestWinch(5);
                if (winch != null) { if (action == 1) winch.TrySecure(); else winch.Release(); }
                return;
            }
            Vector3 origin = transform.position + Vector3.up * EyeHeight;
            Vector3 direction = Quaternion.Euler(_serverPitch, _serverYaw, 0) * Vector3.forward;
            if (!Physics.Raycast(origin, direction, out var hit, action == 6 ? 90 : 4, ~0, QueryTriggerInteraction.Ignore)) return;
            if (action == 6)
            {
                if (!Session.Run.IsNightActive || _truck != null) return;
                var target = hit.collider.GetComponentInParent<PrototypeHuntTarget>();
                if (target != null) target.ReceiveShot(20, this);
                else hit.collider.GetComponentInParent<IDamageable>()?.TakeDamage(20);
                return;
            }
            if (action != 0) return;
            if (UseStation(hit.collider)) return;
            var vehicle = hit.collider.GetComponentInParent<PrototypeTruck>();
            if (vehicle != null && !vehicle.IsDriven)
            {
                _truck = vehicle; truckId = vehicle.netId; vehicle.SetDriven(true); return;
            }
            var carcass = hit.collider.GetComponentInParent<PrototypeCarcass>();
            if (carcass != null)
            {
                var winch = NearestWinch(30);
                if (winch != null && winch.TryAttach(carcass, transform)) { _winch = winch; winchId = winch.netId; }
            }
        }

        private PrototypeWinch NearestWinch(float range)
        {
            PrototypeWinch closest = null;
            foreach (var winch in FindObjectsByType<PrototypeWinch>(FindObjectsSortMode.None))
            {
                float distance = Vector3.Distance(transform.position, winch.transform.position);
                if (distance < range) { closest = winch; range = distance; }
            }
            return closest;
        }

        private void LeaveTruck(bool force = false)
        {
            CancelDragging("Left vehicle");
            if (_truck == null) { truckId = 0; return; }
            Vector3 exit = _truck.ExitPoint.position;
            // Refuse an obstructed exit instead of placing the player inside scenery.
            if (!force && IsAlive && Physics.CheckCapsule(exit + Vector3.up * 0.35f, exit + Vector3.up * 1.4f, 0.28f, ~0, QueryTriggerInteraction.Ignore)) return;
            _truck.SetDriven(false); _truck = null; truckId = 0;
            transform.position = exit; _controller.enabled = true;
        }

        /// <summary>Host-only contact response; damage and impulse are independent.</summary>
        public void ReceiveImpact(float damage, Vector3 impulse)
        {
            if (!isServer || !IsAlive) return;
            if (!DevelopmentCheatsEnabled || !debugInvulnerable) health = Mathf.Max(0, health - damage);
            if (!IsAlive) CancelDragging("Player died");
            _impact = Vector3.ClampMagnitude(impulse, 15);
            if (_truck != null) _truck.TakeDamage(damage);
        }

        public void ExpireOutsideBase() { if (isServer && !IsAtBase) { health = 0; CancelDragging("Expedition expired"); LeaveTruck(); } }
        public void PrepareForNight(bool deploy = false)
        {
            if (!isServer) return;
            CancelDragging("Expedition reset");
            if (!deploy) health = 100;
            charge = 100; stamina = 100;
            _chair = 0; _boarding = 0; _holdingScreen = false; _launchNotice = null; low = false;
            if (_truck != null) { _truck.SetDriven(false); _truck = null; truckId = 0; }
            float offset = -2.25f + Players.IndexOf(this)*1.5f;
            MoveCrew(deploy ? PrototypeDeliveryBay.Pod + new Vector3(offset,0.2f,0.3f)
                            : PrototypeDeliveryBay.Ship + new Vector3(offset,0.25f,0));
            _controller.enabled = true; _impact = Vector3.zero; _vertical = 0; grassZones = 0;
            _winch = null; winchId = 0;
            debugFlight = false; _debugLift = 0; _controller.detectCollisions = true;
        }

        /// <summary>Relative exposure from posture, vegetation and light; occlusion is checked by AI separately.</summary>
        private void DrawVisibilityMeter()
        {
            float fraction = Mathf.Clamp01(Visibility / 1.5f);
            GUILayout.Label($"Visibility {fraction * 100:0}%");
            Rect bar = GUILayoutUtility.GetRect(200, 7);
            Color previous = GUI.color;
            GUI.color = new Color(0.12f, 0.14f, 0.16f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = Color.Lerp(new Color(0.3f, 0.7f, 0.45f), new Color(0.95f, 0.5f, 0.2f), fraction);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * fraction, bar.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        #region Orbital seating and continuous console hold (chair zero is standing)
        [SyncVar] private int _chair;
        [SyncVar] private float _boarding;
        [SyncVar] private string _launchNotice;
        private double _noticeUntil;
        private bool _holdingScreen;
        public bool Seated => _chair != 0;
        public bool InShip => (transform.position-PrototypeDeliveryBay.Ship).sqrMagnitude < 15*15;

        internal void LostOnExpedition()
        {
            if (!isServer) return;
            health = 0;
            _chair = 0;
            _boarding = 0;
            CancelDragging("Crew lost");
            LeaveTruck(true);
        }

        private void MoveCrew(Vector3 destination)
        {
            _controller.enabled = false;
            transform.position = destination;
            GetComponent<NetworkTransformBase>()?.ServerTeleport(destination,Quaternion.identity);
            _controller.enabled = !Seated;
            _vertical = 0;
            _impact = Vector3.zero;
        }

        private bool UseStation(Collider part)
        {
            if (!Session.Run.IsNightActive || !part.GetComponentInParent<PrototypeDeliveryBay>()) return false;
            if (part.name == "OrbitalButton")
            {
                _launchNotice = PrototypeDeliveryBay.Current.Launch(Session.Run);
                _noticeUntil = NetworkTime.time + 4;
                return true;
            }
            if (!part.name.StartsWith("OrbitalSeat") || !int.TryParse(part.name.Substring(11),out int slot)
                || slot < 0 || slot >= 4) return false;
            foreach (var other in Players)
                if (other && other.IsAlive && other._chair == slot+1) return true;
            CancelDragging("Boarded pod");
            _chair = slot+1;
            low = false;
            MoveCrew(PrototypeDeliveryBay.Pod + new Vector3(-2.25f+slot*1.5f,0.12f,-1));
            FaceConsole();
            return true;
        }

        [TargetRpc]
        private void FaceConsole() { _yaw = 0; _pitch = -10; }

        private void StandUp()
        {
            _chair = 0;
            _boarding = 0;
            MoveCrew(PrototypeDeliveryBay.Pod + new Vector3(transform.position.x-PrototypeDeliveryBay.Pod.x,0.18f,0.3f));
        }

        private void TickChair(bool fresh)
        {
            transform.rotation = Quaternion.Euler(0,_serverYaw,0);
            var direction = Quaternion.Euler(_serverPitch,_serverYaw,0)*Vector3.forward;
            if (Session.Run.DepartureTime>0 || !fresh || !_holdingScreen ||
                !Physics.Raycast(transform.position+Vector3.up*EyeHeight,direction,out var hit,4,~0,QueryTriggerInteraction.Ignore)
                || hit.collider.name!="OrbitalScreen")
            {
                _boarding = 0;
                return;
            }
            _boarding = Mathf.Clamp01(_boarding+Time.fixedDeltaTime/2);
            if (_boarding >= 1) Session.RequestDeparture(this);
        }

        private void DrawOrbital(PrototypeRun run)
        {
            if (!run) return;
            float x = Screen.width/2f-170, y = Screen.height*0.71f;
            if (run.DepartureTime>0)
                GUI.Box(new Rect(x,y-34,340,30),$"BOARD NOW   /   {Mathf.Max(0,Mathf.CeilToInt((float)(run.DepartureTime-NetworkTime.time)))}s   /   Unseated crew will be lost");
            if (Seated)
            {
                GUI.Box(new Rect(x,y,340,42),"Look up and hold E to launch   /   Space to stand");
                GUI.color = Color.cyan;
                GUI.DrawTexture(new Rect(x+8,y+28,324*_boarding,6),Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            else if (!string.IsNullOrEmpty(_launchNotice))
                GUI.Box(new Rect(x,y,340,30),_launchNotice);
            else if (run.IsNightActive && IsAtBase)
                GUI.Box(new Rect(x,y,340,30),transform.position.x>3 ?
                    "G unload   /   Clear pad   /   E red switch" : "Aim at a pod chair and press E to board");
        }

#if UNITY_EDITOR
        // Host fixture feeds the same station and sight checks as ordinary play.
        public bool TestBoard(Collider seat) => isServer && UseStation(seat) && Seated;
        public void TestConsoleTick(bool held)
        {
            _serverYaw=0;
            _serverPitch=-27;
            _holdingScreen=held;
            TickChair(true);
        }
#endif
        #endregion

        private void OnGUI()
        {
            if (!isLocalPlayer || _menu == null) return;
            if (_menu.Open)
            {
                _menu.Draw(Session ? Session.Run : null,this);
                if (!_menu.Open) SetFieldCursor();
                return;
            }
            if (PrototypeEnvironmentBuildCheck.HideInspectionHud) return;
            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width / 2 - 5, Screen.height / 2 - 12, 20, 24), "+");
            var run = Session != null ? Session.Run : null;
            DrawOrbital(run);
            GUILayout.BeginArea(new Rect(16, 16, 580, 314), GUI.skin.box);
            GUILayout.Label("CLAW & CANOPY — RECOVERY PROTOTYPE");
            if (run != null) GUILayout.Label($"Day {run.Day} | Quota ${run.QuotaCredit}/${run.QuotaTarget} | Cash ${run.Cash} | {run.SecondsRemaining:0}s");
            GUILayout.Label($"HP {health:0} | Stamina {stamina:0} | Light {charge:0}% ({(!lightPowered ? "off" : charge <= 0 ? "empty" : whiteLight ? "white" : "red")})");
            GUILayout.Label($"Middle click: red/white  |  Wheel: wide to focused  {_focus*100:0}%");
            DrawVisibilityMeter();
            GUILayout.Label("WASD move/drive | Shift sprint | Hold C crouch | F light");
            GUILayout.Label("E enter/exit/hook aimed body | Hold R reel | T secure | G release");
            GUILayout.Label("Hold V, aim close at a downed body, then turn away and walk to drag; release V to let go.");
            if (IsDragging || _dragHeld) GUILayout.Label("Drag: " + DragStatus);
            GUILayout.Label("Mouse shoot | Space truck brake | Esc field menu");
            GUILayout.Label(InShip ? "Orbital store | N deploy | J charge | B $40 health" : "J service at base | E sit in pod | Hold E on overhead screen");
            if (DevelopmentCheatsEnabled) GUILayout.Label("F5 cheats | Double Space fly | Flight: Space up, Ctrl down, Shift fast");
            PrototypeWinch displayWinch = _winch;
            if (displayWinch == null && winchId != 0 && NetworkClient.spawned.TryGetValue(winchId, out var winchIdentity))
                displayWinch = winchIdentity.GetComponent<PrototypeWinch>();
            if (displayWinch != null) GUILayout.Label(displayWinch.Status);
            if (!IsAlive) GUILayout.Label("Dead — prototype reset on next expedition (rescue/spectate pending)");
            if (run != null && run.RunFailed) GUILayout.Label("Quota failed. At base press N to restart the run.");
            GUILayout.EndArea();
            DrawDevelopmentMenu();
        }
    }
}
