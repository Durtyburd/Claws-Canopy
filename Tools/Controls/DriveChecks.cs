// Exercise keyboard sampling through the server axis assignment. The truck records
// the fixed-step input arguments without simulating wheel forces or Mirror delivery.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEngine
{
    static partial class Mathf
    {
        public const float Rad2Deg = 180f / MathF.PI;
        public static float Atan2(float x, float z) => MathF.Atan2(x,z);
        public static float Asin(float v) => MathF.Asin(v);
        public static float Exp(float v) => MathF.Exp(v);
        public static float DeltaAngle(float from, float to)
        {
            float delta = (to-from) % 360f;
            return delta > 180 ? delta-360 : delta <= -180 ? delta+360 : delta;
        }
    }
}

namespace ClawCanopy.Prototype
{
    partial class DriveHost
    {
        public DriveHost _truck;
        public Vector2 _move;
        public float throttle, steering;
        bool _brake => false;
        void SetDriverInput(float power, float turn, bool brake)
        {
            throttle = power;
            steering = turn;
        }
    }

    partial class PrototypePlayer
    {
        DriveHost drive;

        // Supply a resolved truck and a camera scalar. FollowCab itself comes from
        // production. No network lookup, LateUpdate scheduling or rendering here.
        class CabPose
        {
            public CabPose transform => this;
            public (float x, float y, float z) forward;
            public static bool operator !(CabPose pose) => pose == null;
        }
        class CabCamera { public float fieldOfView; }
        readonly CabCamera _camera = new();
        CabPose ViewedTruck;
        int _driverViewId;
        float _lastCabYaw, _cabGrade, _footFov;

        void CheckCabView()
        {
            void Pose(float heading, float elevation)
            {
                float a = heading / Mathf.Rad2Deg, b = elevation / Mathf.Rad2Deg;
                ViewedTruck.forward = (MathF.Sin(a)*MathF.Cos(b), MathF.Sin(b), MathF.Cos(a)*MathF.Cos(b));
                FollowCab();
            }
            void Expect(float yaw, float pitch, float fov)
            {
                Check(MathF.Abs(_yaw-yaw) < .001f && MathF.Abs(_pitch-pitch) < .001f &&
                      _camera.fieldOfView == fov,
                      $"expected yaw/pitch/FOV {yaw}/{pitch}/{fov}, got {_yaw}/{_pitch}/{_camera.fieldOfView}");
            }
            void Exit()
            {
                truckId = 0;
                ViewedTruck = null;
                FollowCab();
            }

            _camera.fieldOfView = 63;
            _yaw = -45;
            _pitch = -21;
            truckId = 1;
            ViewedTruck = new CabPose();
            Pose(179,0);
            Expect(179,6,70);
            Frame(new Keyboard(),new Mouse { delta = new(24,4) },"input");
            Pose(-179,0);
            Expect(205,2,70); // +2 degrees across the seam, keeping the 24-degree look offset.
            Pose(179,0);
            Expect(203,2,70);

            // One half-life per sample at the production filter rate of 7/s.
            Time.deltaTime = MathF.Log(2)/7;
            Pose(149,30);
            Expect(173,-4,70); // uphill target -12, filtered grade -6
            Pose(149,-30);
            Expect(173,5,70); // downhill target +12, filtered grade +3
            Pose(149,0);
            Expect(173,3.5f,70);
            Exit();
            Expect(173,3.5f,63);

            // Re-entering the same truck must sample the current foot FOV anew.
            _camera.fieldOfView = 81;
            truckId = 1;
            ViewedTruck = new CabPose();
            Pose(-32,8);
            Expect(-32,-2,70);
            Exit();
            Expect(-32,-2,81);
        }

        void CheckDriveAxes()
        {
            drive = new DriveHost();
            foreach (bool driving in new[] { false, true, false })
            {
                truckId = driving ? 1 : 0;
                drive._truck = driving ? drive : null;
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    var keys = new System.Collections.Generic.List<Key>();
                    if (x != 0) keys.Add(x > 0 ? Key.D : Key.A);
                    if (y != 0) keys.Add(y > 0 ? Key.W : Key.S);
                    Frame(new Keyboard(keys.ToArray()), null, y > 0 ? "forward" : "input");
                    if (driving)
                    {
                        drive.Tick(true);
                        Check(drive.throttle == y && drive.steering == x,
                              $"driver ({x},{y}) got throttle {drive.throttle}, steering {drive.steering}");
                    }
                    else
                    {
                        float scale = x != 0 && y != 0 ? 1 / MathF.Sqrt(2) : 1;
                        Check(MathF.Abs(drive._move.x - x*scale) < .00001f &&
                              MathF.Abs(drive._move.y - y*scale) < .00001f,
                              $"foot ({x},{y}) got {drive._move}");
                    }
                }
                if (driving)
                {
                    drive.Receive(new Vector2(-2f, .5f));
                    drive.Tick(true);
                    Check(drive.steering == -1f && drive.throttle == .5f, "steering changed throttle");
                    drive.Receive(new Vector2(.25f, 2f));
                    drive.Tick(true);
                    Check(drive.steering == .25f && drive.throttle == 1f, "throttle changed steering");
                }
            }
        }
    }
}
