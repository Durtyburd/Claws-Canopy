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
        // Reviving keeps this network identity. Fence off movement sent before rescue.
        [SyncVar] private uint _revivalGeneration;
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
        [SyncVar] private bool _runningSteps;
        [SyncVar] private int grassZones;
        [SyncVar(hook = nameof(DriverTruckChanged))] private uint truckId;
        [SyncVar] private uint winchId;
        private CharacterController _controller;
        private Camera _camera;
        private Light _light;
        private Light _remoteLight;
        private RiverNightView _weather;
        [SerializeField] private GameObject fieldModel;
        private FieldTorch _torch;
        private LocalFootsteps _steps;
        private Vector3 _stepOrigin;
        private float _stepElapsed;
        private bool _stepping;

        private void SampleSteps()
        {
            if (_steps==null) return;
            if (!ExposedOnFoot || InShip || Jumping || !Session || !Session.Run || !Session.Run.IsNightActive)
            {
                if (_stepping) _steps.Reset();
                _stepping=false;
                return;
            }
            Vector3 root=transform.position;
            if (!_stepping)
            {
                _stepOrigin=root;
                _stepElapsed=0;
                _stepping=true;
            }
            // Sample at most 25 Hz so a guest interpolating snapshots and a
            // host rendering faster than physics use comparable displacement.
            _stepElapsed+=Time.deltaTime;
            if (_stepElapsed<.04f) return;
            // Interpolation and uneven physics ticks can make a walk look like a sprint.
            var gait=low ? StepGait.Crouch : _runningSteps ? StepGait.Sprint : StepGait.Walk;
            // A guest's CharacterController is disabled. Use the same actual
            // support probe on both peers and ignore this player's own hull.
            bool floor=InteractionRay(root+Vector3.up*.32f,Vector3.down,out var hit,.56f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.normal.y>.55f;
            _steps.Tick(true,root,_stepElapsed,gait,floor,hit.collider);
            _stepElapsed=0;
            _stepOrigin=root;
        }
        internal CrewRagdoll Fall { get; private set; }
        private FieldMenu _menu;
        internal FieldMenu Menu => _menu;

        private void SetFieldCursor()
        {
            // Leaving also closes the field menu, but the lobby needs the pointer.
            _cursorLocked = !_menu.Open && NetworkClient.isConnected;
            Cursor.lockState = _cursorLocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !_cursorLocked;
            if (!_menu.Open) PlayerPrefs.Save();
        }
        internal RiverNightView Weather => _weather;

        public override void OnStopLocalPlayer()
        {
            SetFollowing(null);
            ReleaseBackupView();
            _weather?.Restore();
            base.OnStopLocalPlayer();
        }
        [SyncVar] private float viewPitch;
        // The host uses the newest validated aim, including turns between physics steps.
        internal Vector3 LookDirection => Quaternion.Euler(_serverPitch,_serverYaw,0)*Vector3.forward;
        internal bool ExposedOnFoot => IsAlive && !Seated && truckId==0 && !debugFlight;
        internal bool LethalImpact(float damage) => IsAlive && damage>=health &&
            !(DevelopmentCheatsEnabled && debugInvulnerable);
        // Silent opportunity to turn. Never expose a warning sound or HUD prompt.
        [SyncVar] private double _rearUntil;
        private PrototypeHuntTarget _rearSource;
        internal float FootstepReach
        {
            get
            {
                if (!ExposedOnFoot || low || !_controller.enabled || !_controller.isGrounded) return 0;
                var v=_controller.velocity;
                float speedSquared=v.x*v.x+v.z*v.z;
                return speedSquared>22 ? 12f : speedSquared>1 ? 6f : 0f;
            }
        }

        internal bool RearThreat => ExposedOnFoot && NetworkTime.time<_rearUntil;
        internal bool WarnRear(PrototypeHuntTarget source,double until)
        {
            if (!isServer || !ExposedOnFoot || RearThreat) return false;
            _rearSource=source;
            _rearUntil=until;
            return true;
        }
        internal void ClearRear(PrototypeHuntTarget source)
        {
            if (_rearSource!=source) return;
            _rearUntil=0;
            _rearSource=null;
        }
        private Vector2 _move;
        private bool _sprint, _reel, _brake;
        private bool _sprintExhausted;
        // Local send history is independent of the host's recovery state.
        private bool _sentDrag, _sentReel;
        private float _yaw, _pitch, _serverYaw, _serverPitch, _sendTimer, _lastInput, _actionTime;
        private Vector3 _impact;
        private float _vertical;
        [SyncVar] private bool _jumping;
        internal bool Jumping => _jumping && IsAlive && !Seated && truckId==0 && !debugFlight;
        private bool _jumpRequested;
        private PrototypeTruck _truck;
        // Separate client cache. Only the host owns _truck and may issue vehicle input.
        private PrototypeTruck _viewTruck;
        private PrototypeTruck ViewedTruck
        {
            get
            {
                if (truckId==0) return null;
                if (_truck && _truck.netId==truckId) return _truck;
                if ((!_viewTruck || _viewTruck.netId!=truckId) &&
                    NetworkClient.spawned.TryGetValue(truckId,out var identity) && identity)
                    _viewTruck=identity.GetComponent<PrototypeTruck>();
                return _viewTruck && _viewTruck.netId==truckId ? _viewTruck : null;
            }
        }

        internal Vector3 ViewPosition => ViewedTruck is PrototypeTruck truck
            ? truck.DriverViewPosition : transform.position+Vector3.up*EyeHeight;

        private uint _driverViewId;
        private float _lastCabYaw, _cabGrade, _footFov;
        private const float DriverFov=70f;

        // Follow the displayed chassis on both host and client. Retain the
        // driver's free look relative to it. Ignore roll and filter pitch so
        // hitting a rut does not throw the horizon around.
        private void FollowCab()
        {
            var truck=ViewedTruck;
            if (!truck || !IsAlive)
            {
                if (_driverViewId!=0) _camera.fieldOfView=_footFov;
                _driverViewId=0;
                return;
            }
            var forward=truck.transform.forward;
            float yaw=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            float grade=Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(forward.y,-1,1))*Mathf.Rad2Deg,-12,12);
            if (_driverViewId!=truckId)
            {
                if (_driverViewId==0) _footFov=_camera.fieldOfView;
                _driverViewId=truckId;
                _camera.fieldOfView=DriverFov;
                _yaw=yaw;
                _pitch=6f+grade;
                _cabGrade=grade;
                _sendTimer=0;
            }
            else
            {
                _yaw+=Mathf.DeltaAngle(_lastCabYaw,yaw);
                float next=Mathf.Lerp(_cabGrade,grade,1-Mathf.Exp(-7*Time.deltaTime));
                _pitch=Mathf.Clamp(_pitch+next-_cabGrade,-80f,80f);
                _cabGrade=next;
            }
            _lastCabYaw=yaw;
        }

        private PrototypeWinch _winch;
        private PrototypeSessionManager _session;
        private bool _cursorLocked = true;
        // A late joiner is waiting, never dead. Do not spawn a corpse or count
        // this connection in gameplay until the next host deployment.
        [SyncVar(hook=nameof(ShowSpectatorState))] private bool _waitingForDeployment;
        public bool IsSpectator => _waitingForDeployment;
        public bool IsAlive => !IsSpectator && health > 0;

        internal void WaitForDeployment()
        {
            _waitingForDeployment = true;
            _controller.enabled = false;
            ShowSpectatorState(false,true);
        }

        private void ShowSpectatorState(bool previous, bool waiting)
        {
            var visual = transform.Find("SuppliedCrewVisual");
            if (visual) visual.gameObject.SetActive(!waiting);
        }

        // Disconnected crew can leave gaps. Search the other three positions
        // before placing a new player alongside an occupied shop lane.
        internal static Vector3 ShopSpawn(int index, PrototypePlayer self=null)
        {
            for (int i=0;i<4;i++)
            {
                Vector3 spot=PrototypeDeliveryBay.Ship+new Vector3(-2.25f+((index+i)%4)*1.5f,.25f,0);
                bool occupied=false;
                foreach (var other in Players)
                    if (other && other!=self && other.IsAlive && (other.transform.position-spot).sqrMagnitude<1f)
                    { occupied=true; break; }
                if (!occupied) return spot;
            }
            return PrototypeDeliveryBay.Ship+new Vector3(0,.25f,-2);
        }
        public bool IsAtBase => InShip || Mathf.Abs(transform.position.x) <= 18 && transform.position.z >= -18 && transform.position.z <= 12;
        public float EyeHeight => Seated ? 1.15f : low ? 0.65f : 1.65f;
        public float Visibility => ViewedTruck is PrototypeTruck driving ? (driving.HeadlightsOn ? 1.5f : .52f) : (low ? 0.5f : 1) * (grassZones > 0 ? (low ? 0.15f : 0.6f) : 1) * (!BeamActive ? 0.52f : whiteLight ? 1.5f : 0.82f);
        public void EnterGrass() { if (isServer) grassZones++; }
        public void ExitGrass() { if (isServer) grassZones = Mathf.Max(0, grassZones - 1); }
        private PrototypeSessionManager Session => _session != null ? _session : (_session = FindAnyObjectByType<PrototypeSessionManager>());

        private void Awake() { _controller = GetComponent<CharacterController>(); }
        public override void OnStartServer() { Players.Add(this); }
        public override void OnStopServer() { ClearCrewCarry(); CancelDragging("Crew disconnected"); LeaveTruck(true); Players.Remove(this); }
        public override void OnStartClient()
        {
            if (!ViewRoster.Contains(this)) ViewRoster.Add(this);
            if (!isServer) _controller.enabled = false;
            ShowSpectatorState(false,IsSpectator);
            var beam = new GameObject("Crew flashlight"); beam.transform.SetParent(transform, false);
            _remoteLight = beam.AddComponent<Light>(); _remoteLight.type = LightType.Spot;
            _remoteLight.range = 32; _remoteLight.spotAngle = 58; _remoteLight.innerSpotAngle = 24;
        }
        public override void OnStartLocalPlayer()
        {
            _observedRevivalGeneration = _revivalGeneration;
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (cam.GetComponentInParent<PrototypePlayer>() == null) cam.gameObject.SetActive(false);
            var view = new GameObject("Local player view");
            view.transform.SetParent(transform, false);
            // ForestInstances follows the active local view after the lobby camera is disabled.
            view.tag = "MainCamera";
            _camera = view.AddComponent<Camera>(); _camera.nearClipPlane = 0.08f; _camera.farClipPlane = 250;
            // The default procedural sky is daylight even in a dark scene. The test yard is a night expedition.
            _footFov=_camera.fieldOfView;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = RenderSettings.fog ? RenderSettings.fogColor : new Color(0.009f, 0.014f, 0.024f);
            view.AddComponent<AudioListener>();
            ForestAudio.Attach(_camera);
            var samples=new System.Collections.Generic.Dictionary<string,AudioClip>();
            foreach(var clip in Resources.LoadAll<AudioClip>("ForestSteps")) samples[clip.name]=clip;
            _steps=new LocalFootsteps(view.AddComponent<AudioSource>(),samples,GetInstanceID());
            _light = view.AddComponent<Light>(); _light.type = LightType.Spot;
            _light.range = 32; _light.spotAngle = 58; _light.innerSpotAngle = 24;
            _yaw = transform.eulerAngles.y;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            ForestFogView.Attach(_camera);
            _weather = new RiverNightView(_camera);
            _torch = new FieldTorch(view.transform,fieldModel);
            _menu = new FieldMenu();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            if (Debug.isDebugBuild)
                Debug.Log("Prototype local input: keyboard=" + (Keyboard.current != null ? Keyboard.current.name : "missing") +
                    "; mouse=" + (Mouse.current != null ? Mouse.current.name : "missing") +
                    "; focused=" + Application.isFocused + "; development tools=" + DevelopmentCheatsEnabled);
        }

        private float _nextStandRequest;
        private bool _fieldUnfocused, _inputInterrupted;
        private bool _wasDownForInput;
        private uint _observedRevivalGeneration;
        private bool _waitUseRelease, _waitDragRelease, _waitReelRelease;
        private float _nextGripNeutral;

        private void OnApplicationFocus(bool focused)
        {
            _fieldUnfocused=!focused;
            // Update may stop entirely while minimized. Cancel before a device
            // reset can look like a tap, or elapsed time can turn it into a hook.
            if (!focused && isLocalPlayer && !_inputInterrupted) InterruptFieldInput();
        }

        private void InterruptFieldInput()
        {
            bool first=!_inputInterrupted;
            _inputInterrupted=true;
            _pendingBody=0;
            _waitUseRelease=_waitDragRelease=_waitReelRelease=true;
            _sentDrag=_sentReel=false;
            _sendTimer=0;
            if (!IsAlive || !NetworkClient.isConnected || !NetworkClient.ready) return;
            // Only a confirmed toggle grip needs continuing samples. A stopped
            // client still loses its claim through the server's normal timeout.
            if (!first && (!GripLatched || Time.unscaledTime<_nextGripNeutral)) return;
            _nextGripNeutral=Time.unscaledTime+.05f;
            CmdInput(Vector2.zero,_yaw,_pitch,false,false,false,false,true,false);
            if (DevelopmentCheatsEnabled && debugFlight && !Seated) CmdDebugLift(0);
        }

        private void Update()
        {
            if (!isLocalPlayer) return;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (_fixtureOwnsMovement) return;
#endif
            bool wasFlying = debugFlight;
            var kb = Keyboard.current; var mouse = Mouse.current;
            bool focused=!_fieldUnfocused && Application.isFocused;
            if (!focused || kb==null || !kb.enabled)
            {
                InterruptFieldInput();
                if (focused && !IsAlive && NetworkClient.isConnected && NetworkClient.ready) SpectatorInput(mouse);
                return;
            }
            if (!NetworkClient.isConnected || !NetworkClient.ready) return;
            // FaceHatch can arrive after input resumes. A guest can miss the
            // down frame entirely, so consume the generation on a usable sample.
            bool revived = IsAlive && (_wasDownForInput || _observedRevivalGeneration != _revivalGeneration);
            if (IsAlive) _observedRevivalGeneration = _revivalGeneration;
            _wasDownForInput = !IsAlive && !IsSpectator;
            if (!_cursorLocked || !IsAlive || Seated || truckId!=0 || debugFlight) _pendingBody=0;
            bool Held(FieldAction action) => kb[FieldKeys.For(action)].isPressed;
            bool Pressed(FieldAction action) => kb[FieldKeys.For(action)].wasPressedThisFrame;
            // A held Reel can pull another crew member's load near the hatch.
            // Preserve fresh presses and any stricter wait imposed by focus loss.
            if (revived && Session != null && Session.Run != null && Session.Run.IsNightActive &&
                Held(FieldAction.Reel) && !Pressed(FieldAction.Reel))
                _waitReelRelease=true;
            // The first sample after a device reset can be transiently empty.
            // Rearm each mapped hold separately on a later neutral sample.
            if (!_inputInterrupted)
            {
                if (_waitUseRelease && !Held(FieldAction.Use) && !Pressed(FieldAction.Use)) _waitUseRelease=false;
                if (_waitDragRelease && !Held(FieldAction.Drag)) _waitDragRelease=false;
                if (_waitReelRelease && !Held(FieldAction.Reel)) _waitReelRelease=false;
            }
            _inputInterrupted=false;
            if (_menu.Open)
            {
                _menu.HandleKeys(kb,Session);
                if (!_menu.Open) { SetFieldCursor(); return; }
            }
            else
            {
                // Closing restores cursor lock immediately. Consume that frame, but
                // let opening continue to the forced neutral input packet below.
                if (UpdateDevelopmentControls() && !_debugMenu) return;
                if (kb.escapeKey.wasPressedThisFrame && !_debugMenu)
                {
                    _menu.Toggle();
                    SetFieldCursor();
                    _sendTimer = 0;
                }
            }
            if (!IsAlive) { SpectatorInput(mouse); return; }
            if (_cursorLocked && mouse != null)
            {
                Vector2 look = mouse.delta.ReadValue() * _menu.Sensitivity;
                _yaw += look.x; _pitch = Mathf.Clamp(_pitch - look.y, -80, 80);
            }
            // Release the hand claim before a same-frame Use can try to hook it.
            // Opening either menu already forces this packet with both holds false.
            bool drag = _cursorLocked && !_waitDragRelease && Held(FieldAction.Drag);
            bool reel = _cursorLocked && !_waitReelRelease && Held(FieldAction.Reel);
            bool usePressed = _cursorLocked && !Seated && !_waitUseRelease && Pressed(FieldAction.Use);
            bool useHeld = _cursorLocked && !_waitUseRelease && Held(FieldAction.Use);
            bool releasedRecovery = (_sentDrag && !drag) || (_sentReel && !reel);
            _sendTimer -= Time.deltaTime;
            // Send the new aim before a same-frame Use command on the reliable channel.
            if (_sendTimer <= 0 || releasedRecovery || usePressed)
            {
                // An early release must not postpone the regular movement sample.
                if (_sendTimer <= 0) _sendTimer = 0.05f;
                _sentDrag = drag;
                _sentReel = reel;
                Vector2 movement = _cursorLocked ? new Vector2((Held(FieldAction.Right) ? 1 : 0) - (Held(FieldAction.Left) ? 1 : 0),
                    (Held(FieldAction.Forward) ? 1 : 0) - (Held(FieldAction.Back) ? 1 : 0)) : Vector2.zero;
                CmdInput(movement, _yaw, _pitch, _cursorLocked && Held(FieldAction.Sprint),
                    _cursorLocked && Held(FieldAction.Crouch), reel, drag,
                    !_cursorLocked || Held(FieldAction.Brake), useHeld);
                if (DevelopmentCheatsEnabled && debugFlight && !Seated)
                    CmdDebugLift(_cursorLocked ? (kb.spaceKey.isPressed ? 1 : 0) - (kb.leftCtrlKey.isPressed ? 1 : 0) : 0);
            }
            if (!_cursorLocked) return;
            if (Seated)
            {
                // Holding the stand key across a network seat acknowledgement must still stand.
                if (Held(FieldAction.Brake) && Time.unscaledTime >= _nextStandRequest)
                {
                    _nextStandRequest = Time.unscaledTime + .2f;
                    CmdAction(8);
                }
                return;
            }
            if (!HandleBodyUse(usePressed, useHeld) && usePressed) CmdAction(0);
            if (!usePressed && truckId==0 && !wasFlying && !debugFlight && Pressed(FieldAction.Brake)) CmdAction(9);
            if (Pressed(FieldAction.Secure)) RequestWinchAction(true);
            if (Pressed(FieldAction.Release)) RequestWinchAction(false);
            if (Pressed(FieldAction.Light)) CmdLamp(false);
            if (mouse != null && mouse.middleButton.wasPressedThisFrame) CmdLamp(true);
            float scroll = mouse == null ? 0 : mouse.scroll.ReadValue().y;
            if (scroll != 0 && IsAlive)
            {
                // Input System can supply normalized wheel ticks or native Windows deltas.
                float ticks = Mathf.Abs(scroll)>10f ? scroll/120f : scroll;
                RequestFocus(Mathf.Clamp01(_localFocus+ticks*0.1f));
            }
            if (Pressed(FieldAction.Deploy)) CmdAction(4);
            if (Pressed(FieldAction.Service)) CmdAction(5);
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) CmdAction(6);
            if (Pressed(FieldAction.Buy)) CmdAction(7);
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
            if (isLocalPlayer) { UpdateBackupView(); SampleSteps(); }
            if (IsSpectator)
            {
                if (_remoteLight) _remoteLight.enabled=false;
                if (isLocalPlayer && _camera)
                {
                    if (FollowCrewView()) return;
                    _camera.transform.SetPositionAndRotation(transform.position+Vector3.up*EyeHeight,Quaternion.identity);
                    _light.enabled=false;
                    _torch.Show(false,false,false,_focus);
                    _weather.Tick(Session ? Session.Run : null);
                }
                return;
            }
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
                ApplyBeam(_remoteLight,!isLocalPlayer && truckId==0);
                _remoteLight.transform.position = ViewPosition;
                _remoteLight.transform.rotation = Quaternion.Euler(viewPitch, transform.eulerAngles.y, 0);
            }
            if (!isLocalPlayer || _camera == null) return;
            FollowCab();
            if (FollowCrewView()) return;
            _camera.transform.position = ViewPosition;
            _camera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            _weather.Tick(Session ? Session.Run : null);
            _torch.Show(IsAlive && !InShip && !Seated && truckId==0 &&
                (!PrototypeEnvironmentBuildCheck.HideInspectionHud || PrototypeEnvironmentBuildCheck.ShowEquipment),
                BeamActive,whiteLight,_focus);
            ApplyBeam(_light,truckId==0);
        }

        private void CmdInput(Vector2 movement, float yaw, float pitch, bool sprint, bool crouch, bool reel, bool drag, bool brake, bool interact)
        {
            CmdFieldInput(movement, yaw, pitch, sprint, crouch, reel, drag, brake, interact, _revivalGeneration);
        }

        [Command]
        private void CmdFieldInput(Vector2 movement, float yaw, float pitch, bool sprint, bool crouch, bool reel, bool drag, bool brake, bool interact, uint generation)
        {
            if (generation != _revivalGeneration || !IsAlive) return;
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD)
            // Discard already queued local packets during a scripted physics walk.
            if (_fixtureOwnsMovement) return;
#endif
            _holdingScreen = interact;
            ReceiveMovement(movement, yaw, pitch, sprint, crouch, reel, drag, brake);
        }

        // Pedestrians have a single speed budget. The truck's accelerator
        // and steering wheel are independent, including when reversing.
        private static Vector2 DriveAxes(Vector2 movement,bool driving) =>
            driving ? new Vector2(Mathf.Clamp(movement.x,-1f,1f),Mathf.Clamp(movement.y,-1f,1f)) :
                Vector2.ClampMagnitude(movement,1f);

        // Called on the server after Mirror dispatch or by the editor physics fixture.
        private void ReceiveMovement(Vector2 movement, float yaw, float pitch, bool sprint, bool crouch, bool reel, bool drag, bool brake)
        {
            if (IsSpectator) return;
            if (!float.IsFinite(movement.x) || !float.IsFinite(movement.y) || !float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
            _move = DriveAxes(movement,_truck!=null); _serverYaw = yaw % 360; _serverPitch = Mathf.Clamp(pitch, -80, 80);
            viewPitch = _serverPitch;
            ReceiveDragInput(drag);
            // Holding Reel before reaching the truck must also acquire it on entry.
            if (reel)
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
            TickCrewCarry();
            bool fresh = Time.time - _lastInput < 0.3f;
            bool launch = _jumpRequested;
            _jumpRequested = false;
            if (!IsAlive || _truck || Seated || debugFlight) { _jumping = false; _runningSteps = false; }
            if (!IsAlive) { CancelDragging("Player died"); LeaveTruck(); return; }
            if (_launchNotice != null && NetworkTime.time > _noticeUntil) _launchNotice = null;
            if (Seated) { TickChair(fresh); return; }
            if (_truck==null && BeamActive) charge = Mathf.Max(0, charge - Time.fixedDeltaTime * (whiteLight ? 0.12f : 0.05f));
            if (_truck != null)
            {
                CancelDragging("Entered vehicle");
                _controller.enabled = false;
                transform.position = _truck.Seat.position;
                transform.rotation = Quaternion.Euler(0,_serverYaw,0);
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
                // Recover one second of stamina after exhaustion so held sprint cannot alternate every tick.
                if (stamina <= 0) _sprintExhausted = true;
                else if (stamina >= 12f) _sprintExhausted = false;
                bool running = !CarryingCrew && fresh && _sprint && !low && !_sprintExhausted && _move.sqrMagnitude > 0 && !IsDragging;
                _runningSteps = running;
                stamina = Mathf.Clamp(stamina + Time.fixedDeltaTime * (running ? -18 : 12), 0, 100);
                var move = Quaternion.Euler(0, _serverYaw, 0) * new Vector3(_move.x, 0, _move.y);
                if (CarryingCrew) move *= .65f;
                if (!fresh) move = Vector3.zero;
                if (launch && _controller.isGrounded && !_jumping)
                {
                    _vertical = 6f;
                    _jumping = true;
                }
                else _vertical = _controller.isGrounded ? -2 : Mathf.Max(-35, _vertical - 20 * Time.fixedDeltaTime);
                float moveSpeed = IsDragging ? (IsDraggingLarge ? 0.75f : 1.35f) : low ? 2 : running ? 6 : 4;
                var collisions = _controller.Move((move * moveSpeed + _impact + Vector3.up * _vertical) * Time.fixedDeltaTime);
                if ((collisions & CollisionFlags.Above) != 0 && _vertical > 0) _vertical = 0;
                if ((collisions & CollisionFlags.Below) != 0) _jumping = false;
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
            if (_truck != null && !changeLens) { _truck.ToggleHeadlights(); return; }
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
            float wet = RiverNightView.Submerged(ViewPosition);
            if (wet>0)
            {
                // Suspended sediment scatters even a tightly focused beam.
                beam.range = Mathf.Lerp(beam.range,whiteLight ? 2.45f : 1.65f,wet);
                beam.intensity = Mathf.Lerp(beam.intensity,whiteLight ? 13f : 4f,wet);
                beam.spotAngle = Mathf.Lerp(beam.spotAngle,84,wet);
            }
            beam.innerSpotAngle = beam.spotAngle * Mathf.Lerp(0.54f,0.34f,_focus);
        }

        private void RequestWinchAction(bool secure)
        {
            var winch = NearestHudWinch();
            if (winch && (Vector3.Distance(transform.position, winch.transform.position) >= 5f ||
                          (secure && !winch.Target))) winch = null;
            var intent = winch ? winch.ObservedIntent(secure) :
                (secure ? PrototypeWinch.Intent.Secure : PrototypeWinch.Intent.HandOnly);
            CmdWinchAction(winch ? winch.netId : 0u, (byte)intent, winch ? winch.OperationRevision : 0UL);
        }

        [Command]
        private void CmdWinchAction(uint expectedWinch, byte intent, ulong expectedRevision)
        {
            if (!IsAlive || Seated || Time.time < _actionTime || intent > (byte)PrototypeWinch.Intent.Unload) return;
            _actionTime = Time.time + 0.12f;
            // Personal release remains valid even if the observed truck changed.
            if (intent != (byte)PrototypeWinch.Intent.Secure) CancelDragging("Released by crew");
            if (intent == (byte)PrototypeWinch.Intent.HandOnly || expectedWinch == 0) return;
            var winch = NearestWinch(5);
            if (winch && winch.netId == expectedWinch) winch.TryOperate(intent, expectedRevision);
        }

        [Command]
        private void CmdAction(int action)
        {
            if (action == 1 || action == 2) return;
            if (!IsAlive) return;
            // Standing cancels boarding even on the same tick as sitting down.
            if (Seated) { if (action == 8) StandUp(); return; }
            if (action == 9)
            {
                // Only a fresh on-foot press can initiate a jump. Never queue a jump for landing.
                if (!_truck && !debugFlight && !_jumping && _controller.enabled && _controller.isGrounded)
                    _jumpRequested = true;
                return;
            }
            if (action == 8 || Time.time < _actionTime) return;
            _actionTime = Time.time + 0.12f;
            if (action == 4) { if (InShip && !Session.Run.IsNightActive) Session.BeginOrEndNight(this); return; }
            if (action == 5 && IsAtBase)
            {
                charge = 100;
                foreach (var truck in FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None))
                    if (Vector3.Distance(truck.transform.position, transform.position) < 12) { truck.Recharge(100); truck.Repair(200); }
                return;
            }
            if (action == 7 && InShip && Session.CanBuy() && health < 150 && Session.Run.TrySpend(System.Guid.NewGuid().ToString("N"), 40))
            { health = Mathf.Min(150, health + 25); Session.SaveShop(); return; }
            if (action == 0 && TryCrewUse()) return;
            if (action == 0 && _truck != null) { LeaveTruck(); return; }
            Vector3 origin = transform.position + Vector3.up * EyeHeight;
            Vector3 direction = Quaternion.Euler(_serverPitch, _serverYaw, 0) * Vector3.forward;
            if (!(action==0 ? InteractionRay(origin,direction,out var hit,4f,~0,QueryTriggerInteraction.Ignore) : Physics.Raycast(origin, direction, out hit, action == 6 ? 90 : 4, ~0, QueryTriggerInteraction.Ignore))) return;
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
                // Discard the approach walk before granting control.
                _move=Vector2.zero;
                _brake=true;
                _serverYaw=vehicle.transform.eulerAngles.y;
                viewPitch=_serverPitch=6;
                _vertical = 0; _jumpRequested = _jumping = false;
                _truck = vehicle; truckId = vehicle.netId; vehicle.SetDriven(true); return;
            }
            // Body interactions use a separate, identity-checked tap/hold command.
        }

        private PrototypeWinch NearestWinch(float range)
        {
            PrototypeWinch closest = null;
            // Match the nearest spawned winch shown by the HUD without allocating
            // a scene-wide results array for every held input packet.
            if (NetworkServer.active)
            {
                foreach (var identity in NetworkServer.spawned.Values)
                {
                    if (!identity || !identity.TryGetComponent<PrototypeWinch>(out var candidate)) continue;
                    float distance = Vector3.Distance(transform.position, candidate.transform.position);
                    if (distance < range) { closest = candidate; range = distance; }
                }
                return closest;
            }
            // Offline physics fixtures have no Mirror spawn registry.
            foreach (var winch in FindObjectsByType<PrototypeWinch>(FindObjectsSortMode.None))
            {
                float distance = Vector3.Distance(transform.position, winch.transform.position);
                if (distance < range) { closest = winch; range = distance; }
            }
            return closest;
        }

        // Only the requesting driver should see a refused exit. A held seat
        // on its own is ambiguous while a command is still in transit.
        private double _exitBlockedUntil;
        private bool ExitBlockedNotice => isLocalPlayer && IsAlive && truckId != 0 &&
            Time.unscaledTimeAsDouble < _exitBlockedUntil;

        private void DriverTruckChanged(uint previous, uint current) => _exitBlockedUntil = 0;

        [TargetRpc]
        private void TargetExitBlocked(NetworkConnectionToClient owner, uint truck)
        {
            if (isLocalPlayer && IsAlive && truck != 0 && truckId == truck)
                _exitBlockedUntil = Time.unscaledTimeAsDouble + 2.5;
        }

        private void LeaveTruck(bool force = false)
        {
            CancelDragging("Left vehicle");
            if (_truck == null) { truckId = 0; return; }
            Vector3 exit = _truck.ExitPoint.position;
            // Disconnect and death must still release the seat even without standing room.
            if (!force && IsAlive && !_truck.TryDriverExit(out exit))
            {
                if (connectionToClient != null) TargetExitBlocked(connectionToClient, truckId);
                return;
            }
            _truck.SetDriven(false); _truck = null; truckId = 0;
            _move = DriveAxes(_move, false);
            transform.position = exit; _controller.enabled = true;
        }

        /// <summary>Host-only contact response; damage and impulse are independent.</summary>
        public void ReceiveImpact(float damage, Vector3 impulse)
        {
            if (!isServer || !IsAlive) return;
            if (!DevelopmentCheatsEnabled || !debugInvulnerable) health = Mathf.Max(0, health - damage);
            if (!IsAlive) { ClearRear(_rearSource); ClearCrewCarry(); CancelDragging("Player died"); }
            _impact = Vector3.ClampMagnitude(impulse, 15);
            if (_truck != null) _truck.TakeDamage(damage);
        }

        public void ExpireOutsideBase() { if (isServer && !IsAtBase) { health = 0; CancelDragging("Expedition expired"); LeaveTruck(); } }
        public void PrepareForNight(bool deploy = false, bool returning = false)
        {
            if (!isServer) return;
            CancelDragging("Expedition reset");
            if (IsSpectator)
            {
                if (!deploy) return;
                _waitingForDeployment=false;
                ShowSpectatorState(true,false);
                health=100;
            }
            if (!deploy) health = returning && health <= 0 ? RecoveryHealth : 100;
            charge = 100; stamina = 100; _sprintExhausted = false;
            _chair = 0; _boarding = 0; _holdingScreen = false; _launchNotice = null; low = false;
            if (_truck != null) { _truck.SetDriven(false); _truck = null; truckId = 0; }
            float offset = -2.25f + Players.IndexOf(this)*1.5f;
            MoveCrew(deploy ? HatchPosition(offset)
                            : ShopSpawn(Players.IndexOf(this),this));
            if (deploy) FaceHatch();
            _controller.enabled = true; _impact = Vector3.zero; _vertical = 0; _jumpRequested = _jumping = false; grassZones = 0;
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
            ClearCrewCarry();
            health = 0;
            _chair = 0;
            _boarding = 0;
            CancelDragging("Crew lost");
            LeaveTruck(true);
        }

        private void MoveCrew(Vector3 destination)
        {
            ClearRear(_rearSource);
            ClearCrewCarry();
            _controller.enabled = false;
            SnapCrewPose(destination);
            RpcSnapCrewPose(destination);
            _controller.enabled = !Seated;
            _vertical = 0; _jumpRequested = _jumping = false;
            _impact = Vector3.zero;
        }

        // A host also receives its own reliable RPC. Never reset the host's
        // delta-compression history after its first position packet has gone out.
        [ClientRpc]
        private void RpcSnapCrewPose(Vector3 destination)
        {
            if (!isServer) SnapCrewPose(destination);
        }

        private void SnapCrewPose(Vector3 destination)
        {
            transform.SetPositionAndRotation(destination, Quaternion.identity);
            // Discard pre-move interpolation only. NetworkTransformReliable.ResetState
            // would also zero both baselines while other clients still use the old one.
            if (TryGetComponent<NetworkTransformBase>(out var stream))
            {
                stream.clientSnapshots.Clear();
                stream.serverSnapshots.Clear();
            }
            Physics.SyncTransforms();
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

        // The hatch faces +Z. Keep all four lanes beyond the overhead screen and
        // inside the deck so walking forward works immediately, even after looking up.
        private Vector3 HatchPosition(float lane)
        {
            // A late join can reuse a still occupied slot after another player leaves.
            int first = Mathf.Clamp(Mathf.RoundToInt((lane+2.25f)/1.5f),0,3);
            for (int i=0;i<4;i++)
            {
                var point = PrototypeDeliveryBay.Pod + new Vector3(-2.25f+((first+i)%4)*1.5f,.06f,2.05f);
                bool free = true;
                foreach (var other in Players)
                {
                    if (!other || other==this || !other.IsAlive || other.Seated) continue;
                    if ((other.transform.position-point).sqrMagnitude < 1f) { free=false; break; }
                }
                if (free) return point;
            }
            return PrototypeDeliveryBay.Pod + new Vector3(lane,.06f,2.05f);
        }

        [TargetRpc]
        private void FaceHatch() { _yaw = 0; _pitch = 0; _sendTimer = 0; }

        private void StandUp()
        {
            _chair = 0;
            _boarding = 0;
            MoveCrew(HatchPosition(transform.position.x-PrototypeDeliveryBay.Pod.x));
            FaceHatch();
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
            if (_debugMenu) { DrawDevelopmentMenu(); return; }
            if (Event.current.type == EventType.Repaint) DrawFieldHud(Session ? Session.Run : null);
        }
    }
}
