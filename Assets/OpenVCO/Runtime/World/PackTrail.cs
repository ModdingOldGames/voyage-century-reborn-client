using System;
using System.Collections.Generic;
using OpenVCO.ItemModels;

namespace OpenVCO.World
{
    /// <summary>
    /// The numbers that belong to the shape of an animal. The .json of its coat may give each of them under "walk" (scale, ahead,
    /// behind, in_line, left, let_pass), so a remade body needs no change here.
    /// </summary>
    public sealed class PackBody
    {
        /// <summary>Its size, and the metres its middle lies before the origin of its model.</summary>
        public float Scale = 1f, Ahead;
        /// <summary>A model with a skeleton of our own: its moving clips begin at the same step, and Head is the bone of its head (-1: none).</summary>
        public bool Own;
        public int Head = -1;
        public float Behind = PackTrail.Behind, InLine = PackTrail.InLine, Left = PackTrail.Left, LetPass = PackTrail.LetPass;

        /// <summary>The numbers of one coat or animal (null: none here). scale and ahead are those of the 0.70 body under a coat;
        /// an animal of our own is as large as it was made and stands over its origin. What the file gives under "walk" wins.</summary>
        public static PackBody Of(ItemModel coat, float scale, float ahead)
        {
            var body = new PackBody { Scale = scale, Ahead = ahead };
            if (coat == null) return body;
            if (coat.Rig != null) (body.Scale, body.Ahead, body.Own, body.Head) = (1f, 0f, true, coat.Rig.Bone("head"));
            var walk = coat.Info.Json["walk"];
            body.Scale = walk["scale"].Float(body.Scale);
            body.Ahead = walk["ahead"].Float(body.Ahead);
            body.Behind = walk["behind"].Float(body.Behind);
            body.InLine = walk["in_line"].Float(body.InLine);
            body.Left = walk["left"].Float(body.Left);
            body.LetPass = walk["let_pass"].Float(body.LetPass);
            return body;
        }
    }

    /// <summary>
    /// The way of a pack animal behind its owner. It walks where he walked, so it takes his doors and stairs and cuts no corner,
    /// a little to the left of his steps (a pet keeps to the right); where there is no room beside them it falls into line behind.
    /// Drawing only: the server knows whose animal walks, not where. Free of Unity types.
    /// </summary>
    public sealed class PackTrail
    {
        /// <summary>Where this animal walks: a longer or broader one brings its own numbers with its coat (<see cref="PackBody"/>).</summary>
        public PackBody Body = new PackBody();

        /// <summary>Metres behind the owner along his way, beside him and in line.</summary>
        public const float Behind = 3.2f, InLine = 4.5f;
        /// <summary>Metres to the left of his steps.</summary>
        public const float Left = 1.2f;
        /// <summary>Farther than this it does not walk there (a door, a teleport).</summary>
        public const float SnapDistance = 24f;
        /// <summary>He never makes a step this long in one frame: he was set down elsewhere.</summary>
        public const float LongStep = 6f;
        /// <summary>Nearer to him than this it stands still: when he turns back he passes it, and it follows then.</summary>
        public const float LetPass = 3f;
        /// <summary>It sets off for more than this, so a step aside does not set its legs going.</summary>
        public const float DeadBand = 0.6f;
        /// <summary>It runs from RunFrom on and walks again below WalkFrom (m/s).</summary>
        public const float RunFrom = 3f, WalkFrom = 2.4f;
        /// <summary>m/s gained or lost in a second; the fastest it goes.</summary>
        public const float Pull = 9f, Fastest = 14f;
        /// <summary>It never goes slower than this (m/s) until it is there: no creeping up with a leg in the air.</summary>
        public const float Slowest = 0.9f;
        const float Near = 0.03f;
        const float Crumb = 0.25f, ShortCut = 1.4f;

        /// <summary>Whether it can stand at x, z; y is the height of the owner's steps there, and becomes that of the place.</summary>
        public delegate bool Room(float x, ref float y, float z);

        public float X { get; private set; }
        public float Y { get; private set; }
        public float Z { get; private set; }
        public float Speed { get; private set; }
        public bool Moving { get; private set; }
        public bool Running { get; private set; }
        /// <summary>It lies: it does not move until this is false. His steps are kept, and it catches up along them.</summary>
        public bool Held;
        /// <summary>It would set off now.</summary>
        public bool Wants { get; private set; }
        /// <summary>Where it looks (length 1).</summary>
        public float DirX { get; private set; }
        public float DirZ { get; private set; } = 1f;

        readonly List<(float X, float Y, float Z)> _way = new List<(float, float, float)>();
        float _cx, _cy, _cz, _side, _ownerSpeed, _lastX, _lastZ;
        bool _set;

        /// <summary>Puts it behind an owner who looks along (dirX, dirZ).</summary>
        public void Snap(float x, float y, float z, float dirX, float dirZ, Room room)
        {
            float length = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
            if (length > 0.01f) { DirX = dirX / length; DirZ = dirZ / length; }
            _way.Clear();
            (_lastX, _lastZ) = (x, z);
            Speed = _ownerSpeed = 0f;
            Moving = Running = false;
            _set = true;
            // as far back as there is ground: against a wall it stands closer, at worst where he stands
            float back = Body.Behind;
            for (; back > 0f; back -= 0.8f)
            {
                float height = y;
                if (!room(x - DirX * back, ref height, z - DirZ * back)) continue;
                (_cx, _cy, _cz) = (x - DirX * back, height, z - DirZ * back);
                break;
            }
            if (back <= 0f) (_cx, _cy, _cz) = (x, y, z);
            _side = Body.Left;
            if (!Stand(room)) { _side = 0f; Stand(room); }
            _way.Add((x, y, z));
        }

        bool Stand(Room room)
        {
            float x = _cx - DirZ * _side, z = _cz + DirX * _side, y = _cy;
            if (!room(x, ref y, z)) return false;
            (X, Y, Z) = (x, y, z);
            return true;
        }

        /// <summary>The owner is at x, y, z and looks along dirX, dirZ.</summary>
        public void Step(float x, float y, float z, float dirX, float dirZ, Room room, float dt)
        {
            if (dt <= 0f) return;
            float mx = x - _lastX, mz = z - _lastZ, moved = (float)Math.Sqrt(mx * mx + mz * mz);
            if (!_set || moved > LongStep || Flat(x - _cx, z - _cz) > SnapDistance) { Snap(x, y, z, dirX, dirZ, room); return; }
            (_lastX, _lastZ) = (x, z);
            _ownerSpeed += (Math.Min(Fastest, moved / dt) - _ownerSpeed) * Math.Min(1f, 6f * dt);

            // his steps: the last point is always where he is
            if (_way.Count > 1 && Flat(_way[_way.Count - 2], (x, y, z)) < Crumb) _way[_way.Count - 1] = (x, y, z);
            else if (_way.Count == 0 || Flat(_way[_way.Count - 1], (x, y, z)) > 0.001f) _way.Add((x, y, z));

            // he came back past it: it does not walk the loop he made
            float left = 0f;
            int cut = 0;
            (float X, float Y, float Z) at = (_cx, _cy, _cz);
            for (int i = 0; i < _way.Count; i++)
            {
                left += Flat(at, _way[i]);
                at = _way[i];
                if (left > 2f * ShortCut + 0.5f && Flat(at, (_cx, _cy, _cz)) < ShortCut && Math.Abs(at.Y - _cy) < 1f) cut = i;
            }
            if (cut > 0) { _way.RemoveRange(0, cut); left = Length(); }

            float keep = _side > 0.1f ? Body.Behind : Body.InLine;
            float want = left - keep;
            float goal = want <= Near || (!Moving && want < DeadBand) ? 0f : Math.Min(Fastest, Math.Min(Math.Max(Slowest, _ownerSpeed + 1.2f * want), (float)Math.Sqrt(2f * Pull * want) + 0.1f));
            if (Flat(x - X, z - Z) < Body.LetPass) goal = 0f;
            Wants = goal > 0f;
            if (Held) goal = 0f;
            Speed = goal > Speed ? Math.Min(goal, Speed + Pull * dt) : Math.Max(goal, Speed - 2f * Pull * dt);
            // by the goal, not by the first step: at 400 pictures a second that alone is hardly any speed
            if (goal < 0.05f && Speed < 0.05f) { Speed = 0f; Moving = Running = false; return; }
            Moving = true;
            Running = Speed > (Running ? WalkFrom : RunFrom);

            float go = Math.Min(Speed * dt, Math.Max(0f, left - 0.5f)), headX = 0f, headZ = 0f;
            while (go > 0f && _way.Count > 0)
            {
                var next = _way[0];
                float dx = next.X - _cx, dz = next.Z - _cz, d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d > 1e-3f) { headX = dx / d; headZ = dz / d; }
                if (d <= go) { (_cx, _cy, _cz) = next; go -= d; if (_way.Count == 1) break; _way.RemoveAt(0); continue; }
                float part = go / d;
                (_cx, _cy, _cz) = (_cx + dx * part, _cy + (next.Y - _cy) * part, _cz + dz * part);
                break;
            }
            if (headX != 0f || headZ != 0f) Turn(headX, headZ, Math.Min(1f, 7f * dt));

            // beside his steps where there is room for it, else in line; it changes over a step or two
            float side = Body.Left, ground = _cy;
            float ahead = Speed * 0.35f;
            if (!room(_cx - DirZ * side, ref ground, _cz + DirX * side) || !room(_cx + DirX * ahead - DirZ * side, ref ground, _cz + DirZ * ahead + DirX * side)) side = 0f;
            _side += Math.Max(-1.8f * dt, Math.Min(1.2f * dt, side - _side));
            if (!Stand(room)) { _side = Math.Max(0f, _side - 3f * dt); (X, Y, Z) = (_cx - DirZ * _side, _cy, _cz + DirX * _side); }
        }

        void Turn(float toX, float toZ, float share)
        {
            double from = Math.Atan2(DirX, DirZ), by = Math.Atan2(toX, toZ) - from;
            while (by > Math.PI) by -= 2 * Math.PI;
            while (by < -Math.PI) by += 2 * Math.PI;
            double now = from + by * share;
            DirX = (float)Math.Sin(now);
            DirZ = (float)Math.Cos(now);
        }

        float Length()
        {
            float sum = 0f;
            (float X, float Y, float Z) at = (_cx, _cy, _cz);
            foreach (var p in _way) { sum += Flat(at, p); at = p; }
            return sum;
        }

        static float Flat((float X, float Y, float Z) a, (float X, float Y, float Z) b) => Flat(a.X - b.X, a.Z - b.Z);
        static float Flat(float x, float z) => (float)Math.Sqrt(x * x + z * z);
    }
}
