using System;
using System.Collections.Generic;

namespace OpenVCO.World
{
    /// <summary>
    /// How a pet is drawn on its way behind its owner. The server moves it once a second, on a leg it covers faster than that, so
    /// drawn as sent it ran and stood still by turns (up to twice a second) and jumped when a second came late. Here it takes a
    /// little longer than the server's second for each leg and so walks on evenly into the next one; it gathers and loses speed
    /// gradually. In a fight it is where the server has it as quickly as before. Drawing only, free of Unity types.
    /// </summary>
    public sealed class PetGlide
    {
        /// <summary>Seconds a leg is spread over: the server's second and a reserve for one that comes late.</summary>
        public const float LegSeconds = 1.25f;
        /// <summary>m/s gained or lost in a second.</summary>
        public const float Pull = 8f;
        /// <summary>Farther than this it does not walk there (a door, a teleport).</summary>
        public const float SnapDistance = 24f;
        /// <summary>It sets off for more than this, so a step aside does not set its legs going.</summary>
        public const float DeadBand = 0.3f;
        /// <summary>It runs from RunFrom on and walks again below WalkFrom (m/s).</summary>
        public const float RunFrom = 3f, WalkFrom = 2.4f;

        public float X { get; private set; }
        public float Z { get; private set; }
        public float Speed { get; private set; }
        public bool Moving { get; private set; }
        public bool Running { get; private set; }
        /// <summary>Direction of travel (length 1), the last one while it stands.</summary>
        public float DirX { get; private set; }
        public float DirZ { get; private set; } = 1f;

        bool _set;
        int _leg = int.MinValue;
        float _want;
        // the ends of the server's legs still ahead: the pet goes past each of them, so it never cuts a corner the server went round
        readonly List<(float X, float Z)> _way = new List<(float X, float Z)>();

        public void Snap(float x, float z, int leg)
        {
            X = x; Z = z; Speed = 0f; Moving = Running = false; _want = 0f; _leg = leg; _set = true;
            _way.Clear();
        }

        float Left()
        {
            float x = X, z = Z, left = 0f;
            foreach (var p in _way)
            {
                left += (float)Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z));
                (x, z) = p;
            }
            return left;
        }

        /// <summary>leg: the count of placements received; from, dest: the last one; serverSpeed: its speed (0: placed there);
        /// fighting: it goes for an enemy, and no time is lost.</summary>
        public void Step(int leg, float fromX, float fromZ, float destX, float destZ, float serverSpeed, bool fighting, float dt)
        {
            if (!_set) { Snap(destX, destZ, leg); return; }
            if (leg != _leg)
            {
                _leg = leg;
                float ax = destX - X, az = destZ - Z, jump = (float)Math.Sqrt(ax * ax + az * az);
                if (jump > SnapDistance || (serverSpeed <= 0f && jump > 2f)) { Snap(destX, destZ, leg); return; }
                if (fighting) _way.Clear();
                // where the server's leg starts, unless the pet is as good as there
                else if (_way.Count > 0) _way[_way.Count - 1] = (fromX, fromZ);
                _way.Add((destX, destZ));
                float whole = Left();
                _want = fighting ? Math.Max(serverSpeed, whole / 0.5f) : whole / LegSeconds;
                if (fighting) Speed = _want;
            }
            float left = Left();
            if (dt <= 0f || (!Moving && left < DeadBand)) return;
            if (left < 0.02f) { Speed = 0f; Moving = Running = false; _way.Clear(); return; }
            if (!fighting)
            {
                float goal = Math.Min(Math.Max(_want, 0.4f), (float)Math.Sqrt(2f * Pull * left) + 0.1f);
                Speed = goal > Speed ? Math.Min(goal, Speed + Pull * dt) : Math.Max(goal, Speed - 2f * Pull * dt);
            }
            Moving = true;
            Running = Speed > (Running ? WalkFrom : RunFrom);
            float go = Speed * dt;
            while (go > 0f && _way.Count > 0)
            {
                float dx = _way[0].X - X, dz = _way[0].Z - Z, d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d > 1e-4f) { DirX = dx / d; DirZ = dz / d; }
                if (d <= go) { X = _way[0].X; Z = _way[0].Z; _way.RemoveAt(0); go -= d; continue; }
                X += DirX * go; Z += DirZ * go;
                break;
            }
        }
    }
}
