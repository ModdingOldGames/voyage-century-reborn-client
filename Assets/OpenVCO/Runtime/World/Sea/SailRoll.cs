using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.World
{
    /// <summary>
    /// Whether a ship carries sail: set while she is under way or has orders to sail, furled up to the yards while she lies still.
    /// 0.70 does the same: GameProj.dll tells the rig of every ship "roll up" when her AutoDrive falls to 0 and "let fall" when it
    /// rises to 1 (message 1000001, states 4 and 6), and puts a ship that comes into sight in her place at once (states 1 and 3);
    /// Rigging.dll then rolls the cloth at ROLLINGSPEED. The sail step does not change the cloth. Our captains also sail to a
    /// clicked place with AutoDrive 0, so way through the water counts as orders too.
    /// No Unity types here: tools/ClientChecks runs this file as it is.
    /// </summary>
    public sealed class SailRoll
    {
        /// <summary>A ship lies still when she has made no way for so long (s): a gap between two courses furls nothing.</summary>
        public const float StillAfter = 1f;
        /// <summary>Time from full sail to furled (s); rigging.ini ROLLINGSPEED .0003 a millisecond.</summary>
        public static float Seconds = 1f / (0.0003f * 1000f);

        float _still, _roll;
        bool _known, _furl;

        /// <summary>The crew is taking the sails in, or has done so.</summary>
        public bool Furling => _furl;

        /// <summary>One picture further. Returns how far the sails are taken in: 0 set, 1 furled.</summary>
        public float Step(bool sailing, float dt)
        {
            if (!_known)
            {
                _known = true;
                _furl = !sailing;
                _still = sailing ? 0f : StillAfter;
                _roll = sailing ? 0f : 1f;
            }
            _still = sailing ? 0f : _still + dt;
            if (sailing) _furl = false;
            else if (_still >= StillAfter) _furl = true;
            _roll = Math.Clamp(_roll + (_furl ? dt : -dt) / Math.Max(0.1f, Seconds), 0f, 1f);
            return _roll * _roll * (3f - 2f * _roll); // starts and ends softly
        }

        // ---- the furled cloth ---------------------------------------------------------------------------------------

        /// <summary>Thickness of the roll as parts of the sail's height: rigging.ini ROLL_Z_VAL (fore and aft) and ROLL_Y_VAL (down).</summary>
        public static float RollZ = 0.05f, RollY = 0.06f;

        /// <summary>How full the roll is along the yard (t 0..1): thin at the ends, tied in between by the gaskets.</summary>
        static float Fullness(float t)
        {
            float end = Math.Min(1f, 6f * Math.Min(t, 1f - t));
            return (0.3f + 0.7f * Math.Max(0f, end)) * (0.85f - 0.15f * MathF.Cos(8f * MathF.PI * t));
        }

        /// <summary>Where a point of the cloth lies when the sail is furled: on a roll that hangs under the yard. The cloth goes once
        /// round it from the yard (s 0) to the foot (s 1).</summary>
        /// <param name="yard">the point of the yard above it</param>
        /// <param name="along">unit vector along the yard</param>
        /// <param name="down">unit vector from the yard towards the foot, square to the yard</param>
        /// <param name="t">place along the yard, 0..1</param>
        /// <param name="height">height of the sail</param>
        public static Vector3 Furled(Vector3 yard, Vector3 along, Vector3 down, float t, float s, float height, out Vector3 normal)
        {
            float full = height * Fullness(t), deep = 0.6f * RollY * full, wide = 0.75f * RollZ * full;
            var side = Vector3.Cross(along, down);
            float sin = MathF.Sin(2f * MathF.PI * s), cos = MathF.Cos(2f * MathF.PI * s);
            normal = Unit(side * (sin * deep) - down * (cos * wide), -down);
            return yard + down * (deep * (1f - cos)) + side * (wide * sin);
        }

        /// <summary>The direction from the yard a-b to the foot, square to the yard.</summary>
        public static Vector3 Down(Vector3 a, Vector3 b, Vector3 foot, out Vector3 along)
        {
            along = Unit(b - a, Vector3.UnitX);
            var d = foot - (a + b) * 0.5f;
            return Unit(d - along * Vector3.Dot(d, along), -Vector3.UnitY);
        }

        static Vector3 Unit(Vector3 v, Vector3 otherwise) => v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : otherwise;

        /// <summary>
        /// The furled places of sails modelled as meshes (our gaff and battened sails): each sail is a grid whose picture tells
        /// where a point lies, x 0..1 along the yard and y 0 at the yard .. 1 at the foot. Its top row is the yard.
        /// </summary>
        public static void FurlGrids(IReadOnlyList<Vector3> points, IReadOnlyList<Vector2> cloth, IReadOnlyList<int> triangles, Vector3[] furled, Vector3[] normals)
        {
            var root = new int[points.Count];
            for (int i = 0; i < root.Length; i++) { root[i] = i; furled[i] = points[i]; normals[i] = Vector3.UnitY; }
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int i = 0; i < triangles.Count; i += 3)
            {
                root[Find(triangles[i + 1])] = Find(triangles[i]);
                root[Find(triangles[i + 2])] = Find(triangles[i]);
            }
            var sails = new Dictionary<int, List<int>>();
            for (int i = 0; i < root.Length; i++)
            {
                int r = Find(i);
                if (!sails.TryGetValue(r, out var list)) sails[r] = list = new List<int>();
                list.Add(i);
            }
            foreach (var sail in sails.Values)
            {
                float top = float.MaxValue, foot = float.MinValue;
                foreach (int i in sail) { top = Math.Min(top, cloth[i].Y); foot = Math.Max(foot, cloth[i].Y); }
                if (foot - top < 0.1f) continue;
                var yard = sail.FindAll(i => cloth[i].Y < top + 0.02f);
                var low = sail.FindAll(i => cloth[i].Y > foot - 0.02f);
                yard.Sort((p, q) => cloth[p].X.CompareTo(cloth[q].X));
                if (yard.Count < 2) continue;
                Vector3 a = points[yard[0]], b = points[yard[yard.Count - 1]], under = Vector3.Zero;
                foreach (int i in low) under += points[i] / low.Count;
                var down = Down(a, b, under, out var along);
                float height = (under - (a + b) * 0.5f).Length();
                float left = cloth[yard[0]].X, width = Math.Max(1e-4f, cloth[yard[yard.Count - 1]].X - left);
                foreach (int i in sail)
                {
                    float t = Math.Clamp((cloth[i].X - left) / width, 0f, 1f);
                    furled[i] = Furled(Vector3.Lerp(a, b, t), along, down, t, (cloth[i].Y - top) / (foot - top), height, out normals[i]);
                }
            }
        }
    }
}
