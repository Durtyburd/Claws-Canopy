#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Standalone local host. Sample the request before PrototypePlayer consumes it.
    [DefaultExecutionOrder(-10000)]
    public sealed class JumpCheck : MonoBehaviour
    {
        private PrototypePlayer _player;
        private PrototypeCrewVisual _visual;
        private string _result, _run, _stage, _log = "";
        private float _deadline;
        private int _received;
        private bool _finished, _pose, _duplicateInAir, _queuedDuplicate;
        private readonly WaitForFixedUpdate _tick = new WaitForFixedUpdate();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode ||
                Array.IndexOf(args, "-csdev") < 0 || Array.IndexOf(args, "-cs-jump-check") < 0) return;

            var check = new GameObject("Jump check").AddComponent<JumpCheck>();
            check._result = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "JumpChecks", "result.txt");
            check._run = DateTime.UtcNow.ToString("O");
            check._deadline = Time.realtimeSinceStartup + 60;
            check.StartCoroutine(check.Guard(check.Run()));
        }

        private IEnumerator Guard(IEnumerator work)
        {
            while (!_finished)
            {
                object next;
                try
                {
                    if (!work.MoveNext()) { Finish(true, "Two standing jumps"); yield break; }
                    next = work.Current;
                }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return next;
            }
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false, "60 second timeout");
        }

        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            // Mirror raises this before dispatch. Inspect the payload while its buffer is valid.
            if (!_player || !(info.message is CommandMessage cmd) || cmd.netId != _player.netId ||
                cmd.componentIndex != _player.ComponentIndex || cmd.payload.Count == 0 ||
                Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(cmd.functionHash)?.Method.Name
                    .StartsWith("InvokeUserCode_CmdAction__", StringComparison.Ordinal) != true ||
                new NetworkReader(cmd.payload).ReadVarInt() != 9) return;
            _received++;
            if ((_received & 1) == 0)
                _duplicateInAir = _player.Jumping && !_player.CheckGrounded;
            _log += $"cmd9={_received} fixed={Time.fixedTime:F3} grounded={_player.CheckGrounded} jumping={_player.Jumping}\n";
        }

        private void FixedUpdate()
        {
            if (_player && _duplicateInAir && _player.CheckJumpPending) _queuedDuplicate = true;
        }

        private IEnumerator ObservePose()
        {
            var end = new WaitForEndOfFrame();
            while (!_finished)
            {
                yield return end;
                if (_player && _player.Jumping && !_player.CheckGrounded && _visual && _visual.JumpPoseActive)
                    _pose = true;
            }
        }

        private IEnumerator Run()
        {
            _stage = "startup";
            Directory.CreateDirectory(Path.GetDirectoryName(_result));
            File.WriteAllText(_result, "RUNNING " + _run);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline, "Expected offline scene");
            NetworkDiagnostics.InMessageEvent += Incoming;
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            _player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(_player && _player.isServer && _player.isLocalPlayer && _player.isOwned && _player.InShip,
                "Expected local host in ship");
            _visual = _player.GetComponentInChildren<PrototypeCrewVisual>(true);
            bool hasVisual = _visual != null;
            _log += $"netId={_player.netId} visual={hasVisual} fixedDelta={Time.fixedDeltaTime:F4}\n";
            if (hasVisual) StartCoroutine(ObservePose());

            for (int attempt = 1; attempt <= 2; attempt++)
            {
                _stage = $"jump {attempt} standing";
                int prior = (attempt - 1) * 2;
                int stable = 0;
                while (stable < 3)
                {
                    yield return _tick;
                    RequireStanding();
                    stable = _player.CheckGrounded && !_player.Jumping ? stable + 1 : 0;
                }
                Require(_received == prior && !_player.CheckJumpPending, "Unexpected jump input");
                Require(!hasVisual || (_visual && !_visual.JumpPoseActive), "Pose active before takeoff");
                _duplicateInAir = _queuedDuplicate = _pose = false;
                float start = _player.transform.position.y;
                _stage = $"jump {attempt} takeoff";
                _player.RequestCheckJump();
                do { yield return _tick; RequireStanding(); } while (!_player.Jumping);
                Require(_received == prior + 1 && !_player.CheckGrounded && _player.CheckVertical > 0,
                    "Expected one accepted ground command and upward takeoff");

                _stage = $"jump {attempt} airborne";
                float peak = _player.transform.position.y;
                float velocity = _player.CheckVertical;
                float launch = Time.fixedTime;
                _player.RequestCheckJump();
                bool descending = false;
                do
                {
                    yield return _tick;
                    RequireStanding();
                    Require(!_queuedDuplicate && !_player.CheckJumpPending, "Airborne command queued");
                    Require(_player.CheckVertical <= velocity, "Second upward impulse");
                    velocity = _player.CheckVertical;
                    float y = _player.transform.position.y;
                    if (!_player.CheckGrounded && y < peak) descending = true;
                    peak = Mathf.Max(peak, y);
                    Require(_player.Jumping != _player.CheckGrounded, "Jump flag disagrees with ground state");
                } while (!_player.CheckGrounded);

                _stage = $"jump {attempt} landed";
                _log += $"jump={attempt} startY={start:F4} peakY={peak:F4} height={peak-start:F4}m " +
                    $"landY={_player.transform.position.y:F4} elapsed={Time.fixedTime-launch:F3}s " +
                    $"duplicateInAir={_duplicateInAir} pose={(hasVisual ? _pose.ToString() : "unavailable")}\n";
                Require(_received == prior + 2 && _duplicateInAir, "Missing airborne duplicate at server");
                Require(peak > start && descending && _player.transform.position.y < peak, "Missing rise or descent");
                Require(!hasVisual || (_visual && _pose), "No airborne crew pose");
                float settled = Time.fixedTime + .3f;
                do
                {
                    yield return _tick;
                    RequireStanding();
                    Require(_player.CheckGrounded && !_player.Jumping && !_player.CheckJumpPending &&
                        !_queuedDuplicate && _received == prior + 2, "Unexpected relaunch or extra input");
                } while (Time.fixedTime < settled);
                if (hasVisual)
                {
                    var end = new WaitForEndOfFrame();
                    float recovery = Time.realtimeSinceStartup + 3f;
                    do
                    {
                        yield return end;
                        RequireStanding();
                        Require(_visual && Time.realtimeSinceStartup < recovery, "Pose failed to recover");
                        Require(_player.CheckGrounded && !_player.Jumping && !_player.CheckJumpPending &&
                            !_queuedDuplicate && _received == prior + 2, "Unexpected jump during pose recovery");
                    } while (_visual.JumpPoseActive);
                }
            }
        }

        private void RequireStanding()
        {
            Require(!NetworkServer.listen && NetworkServer.connections.Count == 1 && _player &&
                _player.isServer && _player.isLocalPlayer && _player.CheckStandingFoot, "Lost standing solo host");
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        private void OnDestroy() => NetworkDiagnostics.InMessageEvent -= Incoming;

        private void Finish(bool passed, string detail)
        {
            if (_finished) return;
            _finished = true;
            NetworkDiagnostics.InMessageEvent -= Incoming;
            string summary = $"{(passed ? "PASS" : "FAIL")} {_run} {_stage} {detail}\n{_log}";
            try { File.WriteAllText(_result, summary); }
            catch (Exception error) { passed = false; Debug.LogError(error); }
            if (!passed) Debug.LogError(summary);
            Application.Quit(passed ? 0 : 1);
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal bool CheckStandingFoot => IsAlive && !Seated && !_truck && truckId == 0 && !debugFlight &&
            !low && !IsDragging && _controller.enabled && _controller.detectCollisions && _move.sqrMagnitude == 0;
        internal bool CheckGrounded => _controller.isGrounded;
        internal bool CheckJumpPending => _jumpRequested;
        internal float CheckVertical => _vertical;
        internal void RequestCheckJump() => CmdAction(9);
    }
}
#endif
