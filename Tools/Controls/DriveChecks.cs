// Exercise keyboard sampling through the server axis assignment. The truck records
// the fixed-step input arguments without simulating wheel forces or Mirror delivery.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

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
