#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ClawCanopy.Prototype
{
    // Terminal local host. Stage wildlife and view only. A virtual keyboard drives
    // the saved Use and Brake bindings through the normal Update and Mirror paths.
    [DefaultExecutionOrder(-1000)]
    public sealed class GripCheck : MonoBehaviour
    {
        private PrototypePlayer _player;
        private PrototypeHuntTarget _animal;
        private PrototypeCarcass _body;
        private PrototypeWinch _winch;
        private PrototypeTruck _truck;
        private Keyboard _keys;
        private string _result, _run, _phase = "startup", _log = "", _failure;
        private float _deadline;
        private int _commands;
        private bool _tracePress;
        private FieldAction _traceAction;
        private bool _aim, _away, _finished, _hook, _drop, _onBody;
        private readonly WaitForEndOfFrame _frame = new WaitForEndOfFrame();
        private readonly WaitForFixedUpdate _tick = new WaitForFixedUpdate();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode ||
                Array.IndexOf(args, "-csdev") < 0 || Array.IndexOf(args, "-cs-grip-check") < 0) return;
            var check = new GameObject("Grip check").AddComponent<GripCheck>();
            check._result = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "GripChecks", "result.txt");
            check._run = DateTime.UtcNow.ToString("O");
            check._deadline = Time.realtimeSinceStartup + 60;
            check.StartCoroutine(check.Guard());
        }

        private IEnumerator Guard()
        {
            var work = Run();
            while (!_finished)
            {
                object next;
                try
                {
                    Require(_failure == null, _failure);
                    if (!work.MoveNext()) { Finish(true, "Claim, jump, drop, rejection and transfer"); yield break; }
                    next = work.Current;
                }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return next;
            }
        }

        private void Update()
        {
            if (_finished) return;
            if (Time.realtimeSinceStartup >= _deadline) { Finish(false, "60 second timeout"); return; }
            if (_aim && _player && _body) _player.AimForGripCheck(_body, _away);
            if (_tracePress) TracePress("before-player-update");
        }

        // Runs after all Update methods and before the player's LateUpdate moves the camera.
        private void LateUpdate()
        {
            if (_tracePress && !_finished) TracePress("after-player-update");
        }

        private void TracePress(string phase)
        {
            var key = FieldKeys.For(_traceAction);
            var current = Keyboard.current;
            var button = _keys[key];
            _log += $"{phase} frame={Time.frameCount} t={Time.unscaledTime:F4} key={key} " +
                $"virtual={_keys.deviceId} current={current?.deviceId} focus={Application.isFocused} " +
                $"held={button.isPressed} edge={button.wasPressedThisFrame} commands={_commands} " +
                _player.GripProbe(_body) + "\n";
        }

        // Receipt precedes dispatch. Check results separately after the server tick.
        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if (!_player || !(info.message is CommandMessage cmd) || cmd.netId != _player.netId ||
                cmd.componentIndex != _player.ComponentIndex ||
                Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(cmd.functionHash)?.Method.Name
                    .StartsWith("InvokeUserCode_CmdBodyUse__", StringComparison.Ordinal) != true) return;
            try
            {
                var reader = new NetworkReader(cmd.payload);
                uint expected = reader.ReadVarUInt();
                _hook = reader.ReadBool();
                _drop = reader.ReadBool();
                float yaw = reader.ReadFloat(), pitch = reader.ReadFloat();
                var direction = Quaternion.Euler(Mathf.Clamp(pitch,-80,80), yaw % 360, 0) * Vector3.forward;
                _onBody = _player.InteractionRay(_player.ViewPosition, direction, out var hit, _hook ? 4f : 4.5f,
                    ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<PrototypeCarcass>() == _body;
                _commands++;
                _log += $"CmdBodyUse #{_commands} id={expected} hook={_hook} dropping={_drop} hitBody={_onBody}\n";
                if (!_body || expected != _body.netId) _failure = "Wrong body command identity";
            }
            catch (Exception error) { _failure = error.ToString(); }
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_result));
            File.WriteAllText(_result, "RUNNING " + _run);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline && !NetworkServer.active &&
                !NetworkClient.active, "Expected offline scene");
            NetworkDiagnostics.InMessageEvent += Incoming;
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            _player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(_player && _player.isLocalPlayer && _player.isServer && _player.isOwned &&
                _player.InShip && !NetworkServer.listen && NetworkServer.connections.Count == 1, "Expected solo host");

            _phase = "stage";
            manager.BeginOrEndNight(_player);
            Require(manager.Run && manager.Run.IsNightActive, "Deployment failed");
            _truck = FindAnyObjectByType<PrototypeTruck>();
            _winch = _truck.GetComponent<PrototypeWinch>();
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                animal.enabled = false;
                if (!animal.IsDead && animal.GetComponent<PrototypeCarcass>().SpeciesKey == "Compsognathus" &&
                    (!_animal || animal.netId < _animal.netId)) _animal = animal;
            }
            Require(_animal && _winch && _winch.netId != 0 && !_winch.Target, "Missing live small animal or free winch");
            _body = _animal.GetComponent<PrototypeCarcass>();
            Require(_body.netId != 0 && !_body.IsLarge && _body.Body.isKinematic, "Expected live small body");
            var motor = _animal.GetComponent<CharacterController>();
            motor.enabled = false;
            _animal.transform.SetPositionAndRotation(new Vector3(-5.5f,.15f,3.5f), Quaternion.Euler(0,90,0));
            _player.PlaceForGripCheck(new Vector3(-5.5f,.3f,1));
            Physics.SyncTransforms();
            motor.enabled = true;
            yield return _tick;
            _animal.TakeDamage(10000);
            yield return new WaitForSeconds(2);
            _keys = InputSystem.AddDevice<Keyboard>();
            _keys.MakeCurrent();
            _log += $"staged frozen AI, live physics, virtual Use={FieldKeys.For(FieldAction.Use)} " +
                $"Brake={FieldKeys.For(FieldAction.Brake)} player={_player.netId} body={_body.netId} " +
                $"winch={_winch.netId} position={_body.Body.worldCenterOfMass:F3}\n";
            _aim = true;
            yield return _frame;
            RequireFree();
            foreach (var step in Use(false, false, false)) yield return step;
            RequireGrip();

            _phase = "jump with grip";
            float start = _player.transform.position.y, peak = start;
            Press(FieldAction.Brake);
            yield return _frame;
            TracePress("brake-end");
            _tracePress = false;
            Release();
            do { yield return _tick; RequireGrip(); } while (!_player.Jumping);
            Require(!_player.GripGrounded, "No airborne controller");
            int airborne = 0;
            while (_player.Jumping)
            {
                airborne++;
                peak = Mathf.Max(peak, _player.transform.position.y);
                yield return _tick;
                RequireGrip();
            }
            Require(_player.GripGrounded && peak > start && _player.transform.position.y < peak, "Missing rise or landing");
            _log += $"grip retained airborneTicks={airborne} height={peak-start:F4}m landedY={_player.transform.position.y:F4}\n";
            foreach (var step in Use(false, true, true)) yield return step;
            RequireFree();
            foreach (var step in Use(false, false, false)) yield return step;
            RequireGrip();
            foreach (var step in Use(true, true, true)) yield return step;
            RequireGrip();
            _log += "Away hold rejected with hand claim intact\n";
            foreach (var step in Use(true, true, false)) yield return step;
            RequireLive();
            Require(_commands == 5 && !_player.IsDragging && !_player.GripLatched &&
                !_body.IsClaimedBy(_player.netId) && _body.IsClaimedBy(_winch.netId) &&
                _winch.Target == _body && _player.GripWinchId == _winch.netId, "Winch transfer failed " + _winch.Status);
        }

        private IEnumerable Use(bool hold, bool dropping, bool away)
        {
            _phase = $"{(hold ? "hold" : "tap")} dropping={dropping} away={away}";
            _away = away;
            yield return _frame;
            if (dropping) RequireGrip(); else RequireFree();
            Require(_player.GripGrounded, "Expected grounded Use");
            if (hold)
            {
                Vector3 center = _body.Body.worldCenterOfMass;
                float reach = Vector3.Distance(_player.transform.position, center);
                float cable = Vector3.Distance(_truck.WinchPoint.position, center);
                float speed = _truck.Body.linearVelocity.magnitude;
                _log += $"hold away={away} reach={reach:F3} cable={cable:F3} speed={speed:F3}\n";
                Require(_player.GripNearestWinch == _winch && _winch.SecuredCount == 0 &&
                    reach <= 4 && cable <= 30 && speed <= 1, "Winch preconditions unavailable");
            }
            int before = _commands;
            Press(FieldAction.Use);
            yield return _frame;
            TracePress("use-end");
            _tracePress = false;
            Require(_player.GripPendingBody == _body.netId && _commands == before, "Press failed to pin body");
            float down = Time.unscaledTime;
            if (hold)
            {
                while (_player.GripPendingBody != 0)
                {
                    RequireGrip();
                    Require(_keys[FieldKeys.For(FieldAction.Use)].isPressed, "Use released early");
                    yield return _frame;
                }
            }
            float duration = Time.unscaledTime - down;
            Release();
            yield return _frame;
            if (!hold) duration = Time.unscaledTime - down;
            Require((duration >= PrototypePlayer.GripHoldSeconds) == hold, "Unexpected Use duration");
            while (_commands == before) yield return _frame;
            yield return _tick;
            Require(_commands == before + 1 && _hook == hold && _drop == dropping && _onBody == !away,
                "Unexpected command count, flags or server aim");
            _log += $"{_phase} decisionAfter={duration:F3}s ownerHand={_body.IsClaimedBy(_player.netId)} " +
                $"ownerWinch={_body.IsClaimedBy(_winch.netId)}\n";
        }

        private void Press(FieldAction action)
        {
            _keys.MakeCurrent();
            _traceAction = action;
            _tracePress = true;
            _log += $"queue {_phase} frame={Time.frameCount} t={Time.unscaledTime:F4}\n";
            InputSystem.QueueStateEvent(_keys, new KeyboardState(FieldKeys.For(action)));
        }

        private void Release() => InputSystem.QueueStateEvent(_keys, new KeyboardState());

        private void RequireLive()
        {
            Require(_player && _player.GripFoot && _animal && _animal.IsDead && _body && !_body.Body.isKinematic &&
                !_body.IsSecured && !_body.IsDelivered && !NetworkServer.listen && NetworkServer.connections.Count == 1,
                "Lost standing host or dynamic corpse");
        }

        private void RequireGrip()
        {
            RequireLive();
            Require(_player.IsDragging && _player.GripLatched && _player.DraggedCarcass == _body &&
                _body.IsClaimedBy(_player.netId) && !_winch.Target, "Hand grip lost " + _player.DragStatus);
        }

        private void RequireFree()
        {
            RequireLive();
            Require(!_player.IsDragging && !_player.GripLatched && !_body.IsAttached && !_winch.Target,
                "Expected unclaimed corpse");
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }

        private void Cleanup()
        {
            NetworkDiagnostics.InMessageEvent -= Incoming;
            if (_keys != null && _keys.added) InputSystem.RemoveDevice(_keys);
            _keys = null;
        }

        private void OnDestroy() => Cleanup();

        private void Finish(bool passed, string detail)
        {
            if (_finished) return;
            _finished = true;
            Cleanup();
            string result = $"{(passed ? "PASS" : "FAIL")} {_run} {_phase} {detail}\n{_log}";
            try { File.WriteAllText(_result, result); }
            catch (Exception error) { passed = false; Debug.LogError(error); }
            if (!passed) Debug.LogError(result);
            Application.Quit(passed ? 0 : 1);
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal bool GripFoot => IsAlive && !Seated && !_truck && truckId == 0 && !debugFlight &&
            !low && _controller.enabled && _controller.detectCollisions && _cursorLocked;
        internal bool GripGrounded => _controller.isGrounded;
        internal static float GripHoldSeconds => HookHoldSeconds;
        internal uint GripPendingBody => _pendingBody;
        internal uint GripWinchId => winchId;
        internal PrototypeWinch GripNearestWinch => NearestWinch(30);
        internal void PlaceForGripCheck(Vector3 point) => MoveCrew(point);

        // Companion raycasts only. Never substitute a hit or change the staged aim.
        internal string GripProbe(PrototypeCarcass expected)
        {
            string state = $"pending={_pendingBody} drag={IsDragging} foot={GripFoot} menu={_menu.Open} " +
                $"local={isLocalPlayer} yaw={_yaw:F3} pitch={_pitch:F3}";
            if (!_camera || !expected || !expected.Body) return state + " missing camera or body";
            Vector3 eye = _camera.transform.position;
            Vector3 dir = Quaternion.Euler(_pitch, _yaw, 0) * Vector3.forward;
            string Ray(Vector3 from)
            {
                if (!Physics.Raycast(from, dir, out var hit, DragAcquireRange, ~0, QueryTriggerInteraction.Ignore))
                    return "miss";
                var target = hit.collider.GetComponentInParent<PrototypeCarcass>();
                return $"{hit.collider.name}#{hit.collider.GetInstanceID()} distance={hit.distance:F3} " +
                    $"body={(target ? target.netId : 0)} dynamic={(target && target.Body && !target.Body.isKinematic)}";
            }
            return state + $" camera={eye:F3} eye={ViewPosition:F3} com={expected.Body.worldCenterOfMass:F3} " +
                $"cameraRay=[{Ray(eye)}] eyeRay=[{Ray(ViewPosition)}]";
        }

        internal void AimForGripCheck(PrototypeCarcass body, bool away)
        {
            Vector3 direction = body.Body.worldCenterOfMass - ViewPosition;
            if (away) direction = -Vector3.ProjectOnPlane(direction, Vector3.up);
            if (direction.sqrMagnitude < .0001f) return;
            Vector3 angles = Quaternion.LookRotation(direction).eulerAngles;
            _yaw = angles.y;
            _pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x), -80, 80);
        }
    }
}
#endif
