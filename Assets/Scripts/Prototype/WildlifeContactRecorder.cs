using System;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System.Globalization;
using System.IO;
using System.Text;
using Mirror;
using UnityEngine;
#endif

namespace ClawCanopy.Prototype
{
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
    /// <summary>
    /// Passive host probe. ObserveNight supplies its existing roster and time origin only
    /// when -cs-wildlife-contacts is explicitly selected. No scene or prefab attachment.
    /// Callback counts do not imply obstruction. Missing rows cannot establish clearance.
    /// </summary>
    public sealed class WildlifeContactRecorder : MonoBehaviour
    {
        private const int MaxActors = 32;
        private const int MaxGroups = 8;
        private const int BytesPerActor = 2 * 1024 * 1024;
        private const int MaxPath = 192;
        private Actor actor;
        private PrototypeHuntTarget owner;

        // One sample per distinct collider and normal band in each flush interval.
        // The last callback supplies all geometric fields, including the direction
        // Unity reported for this hit, not a steering heading or achieved movement.
        private struct Sample
        {
            public int collider, frame, layer;
            public uint other;
            public long count;
            public bool upward;
            public float first, last, length;
            public Vector3 point, normal, direction;
            public string path;
        }

        // Owned by the session so a destroyed animal cannot lose its final window.
        private sealed class Actor
        {
            public uint id;
            public float start;
            public WildlifeContactRecorder probe;
            public readonly Sample[] groups = new Sample[MaxGroups];
            public int used, bytes;
            public long observed, written, groupDrops, byteDrops;
            public MoveTrace moves;
        }

        private static int tracingActors;
        private struct Motion
        {
            public Vector3? heading;
            public Vector3 request, before, after, normal;
            public float seconds, horizontal, dot;
            public int frame, collider, hits;
            public uint other;
            public CollisionFlags flags;
            public bool lateral;
        }

        // One representative complete call per actor per Drain, including multiple
        // descent steps in one frame. A nested call gets its own callback scope.
        private sealed class MoveTrace
        {
            public CharacterController motor;
            public Motion current, best;
            public int rows;
            public long calls, horizontal, hits, lateralCalls, opposingCalls, errors;
            public float since;

            public void Hit(ControllerColliderHit hit)
            {
                if (motor == null || hit.controller != motor) return;
                current.hits++;
                var n = hit.normal;
                float length = Mathf.Sqrt(n.x*n.x + n.z*n.z);
                if (current.horizontal <= 0 || n.y >= .7f || length <= .01f) return;
                var r = current.request;
                float dot = (r.x*n.x + r.z*n.z) / (current.horizontal * length);
                if (current.lateral && dot >= current.dot) return;
                current.lateral = true;
                current.dot = dot;
                current.normal = n;
                current.collider = hit.collider.GetInstanceID();
                var other = hit.collider.GetComponentInParent<PrototypeHuntTarget>();
                current.other = other ? other.netId : 0;
            }

            public void Complete()
            {
                calls++;
                hits += current.hits;
                if (current.horizontal > 0) horizontal++;
                if (current.lateral)
                {
                    lateralCalls++;
                    if (current.dot < -.5f) opposingCalls++;
                }
                // Lowest normalized XZ dot wins. Without a lateral hit use the
                // largest requested XZ distance. Equal scores keep the first.
                if (calls == 1 || (current.lateral
                    ? !best.lateral || current.dot < best.dot
                    : !best.lateral && current.horizontal > best.horizontal))
                    best = current;
            }
        }

        internal static CollisionFlags Move(CharacterController motor, Vector3 requested, Vector3? heading)
        {
            if (tracingActors == 0) return motor.Move(requested);
            var probe = motor.GetComponent<WildlifeContactRecorder>();
            var a = probe ? probe.actor : null;
            var trace = a?.moves;
            if (trace == null || !NetworkServer.active || !probe.owner || !probe.owner.isServer ||
                probe.owner.IsDead) return motor.Move(requested);
            var outer = trace.current;
            var outerMotor = trace.motor;
            trace.current = new Motion {
                heading = heading, request = requested, before = motor.transform.position,
                horizontal = Mathf.Sqrt(requested.x*requested.x + requested.z*requested.z),
                seconds = Time.time - a.start, frame = Time.frameCount
            };
            trace.motor = motor;
            try
            {
                var flags = motor.Move(requested);
                trace.current.flags = flags;
                trace.current.after = motor.transform.position;
                trace.Complete();
                return flags;
            }
            catch { trace.errors++; throw; }
            finally { trace.motor = outerMotor; trace.current = outer; }
        }

        private static string Hierarchy(Transform node)
        {
            // Keep the leaf when a deep imported skeleton exceeds the path budget.
            string path = node.name;
            for (var parent = node.parent; parent && path.Length < MaxPath; parent = parent.parent)
                path = parent.name + "/" + path;
            if (path.Length > MaxPath || node.parent && path.Length == MaxPath)
                path = ".../" + path.Substring(path.Length - (MaxPath - 4));
            return path.Replace('\r', ' ').Replace('\n', ' ').Replace("\"", "\"\"");
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var a = actor;
            if (a == null || !NetworkServer.active || !owner || !owner.isServer || owner.IsDead ||
                !hit.collider || hit.controller.gameObject != gameObject) return;
            a.observed++;
            a.moves?.Hit(hit);
            if (a.bytes >= BytesPerActor) { a.byteDrops++; return; }
            int id = hit.collider.GetInstanceID();
            // Split contacts on a single mesh by normal to retain side hits alongside
            // upward-facing hits. The threshold is a grouping key, not a slope verdict.
            bool upward = hit.normal.y >= .7f;
            int i = 0;
            while (i < a.used && (a.groups[i].collider != id || a.groups[i].upward != upward)) i++;
            if (i == MaxGroups) { a.groupDrops++; return; }
            float now = Time.time - a.start;
            ref Sample sample = ref a.groups[i];
            if (i == a.used)
            {
                var other = hit.collider.GetComponentInParent<PrototypeHuntTarget>();
                sample = new Sample { collider = id, first = now, upward = upward,
                    other = other ? other.netId : 0, layer = hit.collider.gameObject.layer,
                    path = Hierarchy(hit.collider.transform) };
                a.used++;
            }
            sample.last = now;
            sample.frame = Time.frameCount;
            sample.count++;
            sample.point = hit.point;
            sample.normal = hit.normal;
            sample.direction = hit.moveDirection;
            sample.length = hit.moveLength;
        }

        // Caller requires both -cs-wildlife-contacts and -cs-wildlife-moves for traceMoves.
        internal static Session Attach(PrototypeHuntTarget[] animals, string folder, float start, bool traceMoves = false)
        {
            if (!Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled || !NetworkServer.active) return null;
            if (animals.Length == 0 || animals.Length > MaxActors)
                throw new ArgumentOutOfRangeException(nameof(animals), "Expected 1-32 night actors");
            var session = new Session(folder, start);
            try
            {
                if (traceMoves) session.EnableMoves(folder);
                foreach (var animal in animals) session.Add(animal);
                return session;
            }
            catch { session.Dispose(); throw; }
        }

        internal sealed class Session : IDisposable
        {
            private readonly Actor[] actors = new Actor[MaxActors];
            private readonly StreamWriter output;
            private StreamWriter moves;
            private readonly string summary;
            private readonly float start;
            private readonly int seed;
            private int count;
            private float next;
            private bool disposed;

            internal Session(string folder, float start)
            {
                seed = Wildlife.NightSeed;
                this.start = start;
                next = start + 1;
                summary = Path.Combine(folder, "night-contacts-summary.csv");
                using (var status = new StreamWriter(summary, false)) status.WriteLine("RUNNING");
                output = new StreamWriter(Path.Combine(folder, "night-contacts.csv"), false, new UTF8Encoding(false));
                output.WriteLine("seed,id,firstSeconds,lastSeconds,lastFrame,hits,colliderId,otherId,layer,path,pointX,pointY,pointZ,normalX,normalY,normalZ,moveX,moveY,moveZ,moveLength");
            }

            internal void EnableMoves(string folder)
            {
                moves = new StreamWriter(Path.Combine(folder, "night-moves.csv"), false, new UTF8Encoding(false));
                moves.WriteLine("seed,id,fromSeconds,toSeconds,overflow,calls,horizontalCalls,hits,lateralCalls,opposingCalls,errors,selection,seconds,frame,headingX,headingY,headingZ,requestX,requestY,requestZ,beforeX,beforeY,beforeZ,afterX,afterY,afterZ,deltaX,deltaY,deltaZ,flags,selectedHits,colliderId,otherId,normalX,normalY,normalZ,dotXZ");
            }

            private void WriteMoves(Actor a)
            {
                var m = a.moves;
                if (m == null) return;
                // Keep a single combined tail until disposal beyond 1,500 windows.
                bool overflow = m.rows >= 1500;
                if (overflow && !disposed) return;
                float end = Time.time - start;
                if (end <= m.since && m.calls == 0 && m.errors == 0) return;
                var b = m.best;
                var r = b.request;
                var p = b.before;
                var q = b.after;
                var n = b.normal;
                string selection = m.calls == 0 ? "none" : b.lateral ? "minDotXZ" : "maxRequestXZ";
                moves.Write(FormattableString.Invariant($"{seed},{a.id},{m.since:F6},{end:F6},{overflow},{m.calls},{m.horizontal},{m.hits},{m.lateralCalls},{m.opposingCalls},{m.errors},{selection}"));
                if (m.calls == 0) moves.WriteLine(new string(',', 25));
                else
                {
                    moves.Write(FormattableString.Invariant($",{b.seconds:F6},{b.frame},{b.heading?.x:F6},{b.heading?.y:F6},{b.heading?.z:F6},{r.x:F8},{r.y:F8},{r.z:F8},{p.x:F8},{p.y:F8},{p.z:F8},{q.x:F8},{q.y:F8},{q.z:F8},{q.x-p.x:F8},{q.y-p.y:F8},{q.z-p.z:F8},{(int)b.flags},{b.hits}"));
                    if (!b.lateral) moves.WriteLine(",,,,,,");
                    else
                    {
                        uint? other = b.other == 0 ? (uint?)null : b.other;
                        moves.WriteLine(FormattableString.Invariant($",{b.collider},{other},{n.x:F6},{n.y:F6},{n.z:F6},{b.dot:F6}"));
                    }
                }
                m.rows++;
                m.since = end;
                m.calls = m.horizontal = m.hits = m.lateralCalls = m.opposingCalls = m.errors = 0;
                m.best = default;
            }

            internal void Add(PrototypeHuntTarget animal)
            {
                if (!animal || !animal.isServer || animal.netId == 0 ||
                    !animal.GetComponent<CharacterController>() || animal.GetComponent<WildlifeContactRecorder>())
                    throw new InvalidOperationException("Expected a spawned host controller without a contact probe");
                var entry = new Actor { id = animal.netId, start = start };
                entry.probe = animal.gameObject.AddComponent<WildlifeContactRecorder>();
                actors[count++] = entry;
                entry.probe.owner = animal;
                entry.probe.actor = entry;
                if (moves != null)
                {
                    entry.moves = new MoveTrace();
                    tracingActors++;
                }
            }

            // Called alongside night.csv writes. Bound work even if called every frame.
            internal void Flush()
            {
                if (disposed || Time.time < next) return;
                next = Time.time + 1;
                Drain();
            }

            private void Drain()
            {
                for (int i = 0; i < count; i++)
                {
                    var a = actors[i];
                    WriteMoves(a);
                    for (int j = 0; j < a.used; j++)
                    {
                        ref Sample s = ref a.groups[j];
                        string other = s.other == 0 ? "" : s.other.ToString(CultureInfo.InvariantCulture);
                        string line = FormattableString.Invariant($"{seed},{a.id},{s.first:F4},{s.last:F4},{s.frame},{s.count},{s.collider},{other},{s.layer},\"{s.path}\",{s.point.x:F4},{s.point.y:F4},{s.point.z:F4},{s.normal.x:F4},{s.normal.y:F4},{s.normal.z:F4},{s.direction.x:F4},{s.direction.y:F4},{s.direction.z:F4},{s.length:F4}");
                        int bytes = Encoding.UTF8.GetByteCount(line) + output.NewLine.Length;
                        if (a.bytes + bytes > BytesPerActor) { a.byteDrops += s.count; continue; }
                        output.WriteLine(line);
                        a.bytes += bytes;
                        a.written += s.count;
                    }
                    a.used = 0;
                }
                output.Flush();
                moves?.Flush();
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                for (int i = 0; i < count; i++)
                {
                    var probe = actors[i].probe;
                    if (actors[i].moves != null) tracingActors--;
                    if (!probe) continue;
                    probe.actor = null;
                    probe.enabled = false;
                    UnityEngine.Object.Destroy(probe);
                }
                try { Drain(); }
                finally
                {
                    try { moves?.Dispose(); }
                    finally { output.Dispose(); }
                }
                using var status = new StreamWriter(summary, false);
                status.WriteLine("seed,id,observedHits,writtenHits,groupDrops,byteDrops,bytes");
                for (int i = 0; i < count; i++)
                {
                    var a = actors[i];
                    status.WriteLine(FormattableString.Invariant($"{seed},{a.id},{a.observed},{a.written},{a.groupDrops},{a.byteDrops},{a.bytes}"));
                }
            }
        }
    }
#else
    // Keeps the two integration lines valid outside development players.
    internal static class WildlifeContactRecorder
    {
        internal static Session Attach(PrototypeHuntTarget[] animals, string folder, float start, bool traceMoves = false) => null;
        internal sealed class Session : IDisposable
        {
            internal void Flush() { }
            public void Dispose() { }
        }
    }
#endif
}
