using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// Room between an upright pistol (<see cref="PistolUp"/>, <see cref="PairGuard"/>) and the hat (ours). Most hats need none. Where a brim
    /// would meet the barrel, the wrist leans the pistol away from the head, by no more than it takes; the arm stays as it is.
    /// Rotations are the skeleton's own, as in <see cref="OtherSide"/>.
    /// </summary>
    public sealed class HatRoom
    {
        /// <summary>Room from the barrel's middle line to the hat (m), and the most the pistol leans for it (degrees).</summary>
        public const float Room = .045f, Most = 30f;
        const float Speed = 40f, Barrel = .42f, Cell = .02f, Inner = .10f;
        const int Head = 15;

        readonly Vector3[] _points; // in the head bone's space
        readonly Vector3[] _seen;
        readonly float[] _need = new float[2], _shown = new float[2], _last = { float.NaN, float.NaN };

        /// <summary><paramref name="corners"/>: the corners of the hat's triangles in the head bone's space, three by three.</summary>
        public HatRoom(IReadOnlyList<Vector3> corners)
        {
            var cells = new Dictionary<(int, int, int), Vector3>();
            void Add(Vector3 p)
            {
                if (p.Length() >= Inner) cells[((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell))] = p;
            }
            for (int i = 0; i + 2 < corners.Count; i += 3)
            {
                Vector3 a = corners[i], u = corners[i + 1] - a, v = corners[i + 2] - a;
                int n = Math.Clamp((int)MathF.Ceiling(MathF.Max((u - v).Length(), MathF.Max(u.Length(), v.Length())) / Cell), 1, 24);
                for (int j = 0; j <= n; j++) for (int k = 0; k <= n - j; k++) Add(a + u * ((float)j / n) + v * ((float)k / n));
            }
            _points = new Vector3[cells.Count];
            cells.Values.CopyTo(_points, 0);
            _seen = new Vector3[_points.Length];
        }

        /// <summary>Leans the pistol of one hand. <paramref name="gun"/>: the barrel in the hand's space; <paramref name="share"/>: how much of the
        /// upright hold shows; <paramref name="time"/>: seconds, for an even movement. What was needed once stays as long as he stands so.</summary>
        public void Clear(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun, float share, float time)
        {
            if (share <= 0f) return;
            int side = left ? 1 : 0;
            float step = time - _last[side];
            bool fresh = !(step >= 0f && step < .5f);
            _last[side] = time;
            if (fresh) _need[side] = 0f;
            // on its way up or down it passes the hat anyhow; what counts is where it stays
            if (share >= .98f) _need[side] = MathF.Max(_need[side], Need(skeleton, pose, left, gun));
            _shown[side] = fresh ? _need[side] : MathF.Min(_need[side], _shown[side] + Speed * step);
            Lean(skeleton, pose, left, _shown[side] * Math.Clamp(share, 0f, 1f));
        }

        /// <summary>By how many degrees the pistol must lean away from the head in this pose.</summary>
        public float Need(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun)
        {
            var (hand, head, aim) = Where(skeleton, pose, left, gun);
            if (aim.Y < .5f) return 0f; // not upright
            var axis = Away(hand);
            var hat = Seen(head, hand);
            bool Free(float degrees) => Gap(hat, Vector3.Transform(aim, Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f))) >= Room;
            if (Free(0f)) return 0f;
            for (float to = 3f; to <= Most; to += 3f)
            {
                if (!Free(to)) continue;
                float from = to - 3f;
                for (int i = 0; i < 5; i++) { float mid = (from + to) / 2f; if (Free(mid)) to = mid; else from = mid; }
                return to;
            }
            return Most;
        }

        /// <summary>How near the barrel's middle line comes to the hat (m).</summary>
        public float Nearest(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun)
        {
            var (hand, head, aim) = Where(skeleton, pose, left, gun);
            var hat = Seen(head, hand);
            return Gap(hat, aim);
        }

        // the hat's points as seen from the hand
        Vector3[] Seen(Quaternion head, Vector3 hand)
        {
            for (int i = 0; i < _seen.Length; i++) _seen[i] = Vector3.Transform(_points[i], head) - hand;
            return _seen;
        }

        static float Gap(Vector3[] hat, Vector3 aim)
        {
            float least = float.MaxValue;
            foreach (var p in hat) least = MathF.Min(least, (p - aim * Math.Clamp(Vector3.Dot(p, aim), 0f, Barrel)).LengthSquared());
            return MathF.Sqrt(least);
        }

        static Vector3 Away(Vector3 hand)
        {
            var axis = Vector3.Cross(Vector3.UnitY, new Vector3(hand.X, 0f, hand.Z));
            return axis.LengthSquared() > 1e-6f ? Vector3.Normalize(axis) : Vector3.UnitZ;
        }

        static void Lean(Skeleton skeleton, Quaternion[] pose, bool left, float degrees)
        {
            if (degrees <= 0f) return;
            int bone = left ? 24 : 19;
            var hand = Place(skeleton, pose, bone) - Place(skeleton, pose, Head);
            var arm = World(skeleton, pose, bone - 1);
            pose[bone] = Quaternion.Normalize(Quaternion.Inverse(arm) * Quaternion.CreateFromAxisAngle(Away(hand), degrees * MathF.PI / 180f) * arm * pose[bone]);
        }

        static (Vector3 hand, Quaternion head, Vector3 aim) Where(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun)
        {
            int bone = left ? 24 : 19;
            var turn = World(skeleton, pose, bone);
            return (Place(skeleton, pose, bone) - Place(skeleton, pose, Head), World(skeleton, pose, Head), Vector3.Normalize(Vector3.Transform(gun, turn)));
        }

        static Vector3 Place(Skeleton skeleton, Quaternion[] pose, int bone)
        {
            var at = Vector3.Zero;
            for (int b = bone; b > 0 && skeleton.Parents[b] >= 0; b = skeleton.Parents[b]) at += Vector3.Transform(skeleton.Offsets[b], World(skeleton, pose, skeleton.Parents[b]));
            return at;
        }

        static Quaternion World(Skeleton skeleton, Quaternion[] pose, int bone)
        {
            var q = Quaternion.Identity;
            for (int i = bone; i >= 0; i = skeleton.Parents[i]) { q = pose[i] * q; if (i == 0) break; }
            return q;
        }
    }
}
