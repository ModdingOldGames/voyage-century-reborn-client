using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// Room between an arm with a pistol and the body it is held in front of (ours). The poses are made for 0.70's own figures; where
    /// a fuller chest or a thick garment reaches into the forearm, the hand or the weapon, the whole arm turns at the shoulder, away
    /// from the body and by no more than it takes. The weapon goes on pointing where it did. An arm that touches nothing stays as it is.
    /// The body is a map of radii about the upright line through the chest, made once from whatever is drawn.
    /// Rotations are the skeleton's own, as in <see cref="OtherSide"/>.
    /// </summary>
    public sealed class BodyRoom
    {
        /// <summary>One arm at rest, in the figure's space.</summary>
        public struct Arm { public Vector3 Collar, Shoulder, Elbow, Wrist; }

        /// <summary>Half the thickness of forearm, hand and weapon (m), how deep they may press into cloth, and the most an
        /// arm turns at the shoulder and opens at the elbow (degrees).</summary>
        public const float Forearm = .035f, Hand = .035f, Gun = .015f, Touch = .005f, Most = 40f, Opens = 30f;
        const float Row = .02f, Away = 260f, Back = 90f;
        const int Turns = 72, Rows = 40, Steps = 20;

        /// <summary>The body as radii about the upright line, by height and side.</summary>
        public sealed class Map
        {
            readonly float[,] _out = new float[Rows, Turns];
            readonly Vector3 _middle;
            readonly float _low;

            /// <summary><paramref name="corners"/>: the torso's triangles at rest, three by three.</summary>
            public Map(IReadOnlyList<Vector3> corners, Arm[] arms)
            {
                float top = (arms[0].Shoulder.Y + arms[1].Shoulder.Y) / 2f;
                _low = top + .06f - Rows * Row;
                // the line stands in the ribs, not half way to a full breast
                float front = -9f, back = 9f;
                foreach (var p in corners) if (p.Y < top && p.Y > top - .25f && MathF.Abs(p.X) < .06f) { front = MathF.Max(front, p.Z); back = MathF.Min(back, p.Z); }
                _middle = new Vector3((arms[0].Shoulder.X + arms[1].Shoulder.X) / 2f, 0f, front > back ? MathF.Min(back + .10f, (front + back) / 2f) : arms[0].Shoulder.Z);
                for (int i = 0; i + 2 < corners.Count; i += 3)
                {
                    Vector3 a = corners[i], u = corners[i + 1] - a, v = corners[i + 2] - a;
                    int n = Math.Clamp((int)MathF.Ceiling(MathF.Max((u - v).Length(), MathF.Max(u.Length(), v.Length())) / .012f), 1, 30);
                    for (int j = 0; j <= n; j++) for (int k = 0; k <= n - j; k++) Mark(a + u * ((float)j / n) + v * ((float)k / n));
                }
            }

            void Mark(Vector3 p)
            {
                int row = (int)MathF.Round((p.Y - _low) / Row);
                if (row < 0 || row >= Rows) return;
                float x = p.X - _middle.X, z = p.Z - _middle.Z;
                int turn = ((int)MathF.Round(MathF.Atan2(x, z) / (2f * MathF.PI) * Turns) + Turns) % Turns;
                _out[row, turn] = MathF.Max(_out[row, turn], MathF.Sqrt(x * x + z * z));
            }

            // how far the body reaches at the height and on the side of that point
            float Reach(Vector3 p)
            {
                float y = (p.Y - _low) / Row, t = (MathF.Atan2(p.X - _middle.X, p.Z - _middle.Z) / (2f * MathF.PI) + 1f) * Turns;
                if (!(y > 0f && y < Rows - 1)) return 0f;
                int r = (int)y, a = (int)t; float fy = y - r, ft = t - a;
                a %= Turns; int b = (a + 1) % Turns;
                return (_out[r, a] * (1f - ft) + _out[r, b] * ft) * (1f - fy) + (_out[r + 1, a] * (1f - ft) + _out[r + 1, b] * ft) * fy;
            }

            /// <summary>How deep a ball at that point is in the body (negative: how far off), and the way out.</summary>
            public float Depth(Vector3 p, float radius, out Vector3 way)
            {
                var off = new Vector3(p.X - _middle.X, 0f, p.Z - _middle.Z);
                float length = off.Length(), reach = Reach(p);
                way = length > .01f ? off / length : Vector3.UnitZ;
                // only what is before him: an arm that passes his side or hangs behind the hip is left alone
                float before = Math.Clamp((off.Z + .01f) / .05f, 0f, 1f);
                if (reach <= 0f || before <= 0f) return -1f;
                // across a slope the way out is shorter than along the radius
                var side = new Vector3(way.Z, 0f, -way.X);
                float slopeT = (Reach(p + side * .02f) - Reach(p - side * .02f)) / .04f, slopeY = (Reach(p + Vector3.UnitY * .02f) - Reach(p - Vector3.UnitY * .02f)) / .04f;
                var normal = way - side * Math.Clamp(slopeT, -.8f, .8f) - Vector3.UnitY * Math.Clamp(slopeY, -.6f, .6f);
                float steep = normal.Length();
                way = normal / steep;
                float deep = (reach - length) / steep + radius;
                return deep > 0f ? deep * before : deep;
            }
        }

        readonly Map _map;
        readonly Arm[] _arms;
        readonly int _chest;
        readonly Quaternion _rest;
        readonly Quaternion[] _shown = { Quaternion.Identity, Quaternion.Identity };
        readonly float[] _last = { float.NaN, float.NaN };

        /// <summary><paramref name="chest"/>: the bone that carries the body before the arms; <paramref name="arms"/>: right, left.</summary>
        public BodyRoom(Skeleton skeleton, int chest, Map map, Arm[] arms)
        {
            _chest = chest; _map = map; _arms = arms;
            _rest = Quaternion.Inverse(Quaternion.CreateFromRotationMatrix(skeleton.BindWorld[chest]));
        }

        /// <summary>The arms of 0.70's own figures at rest.</summary>
        public static Arm[] Rest(Skeleton skeleton)
        {
            Arm Of(int c) => new Arm { Collar = skeleton.BindWorld[c].Translation, Shoulder = skeleton.BindWorld[c + 1].Translation, Elbow = skeleton.BindWorld[c + 2].Translation, Wrist = skeleton.BindWorld[c + 3].Translation };
            return new[] { Of(16), Of(21) };
        }

        /// <summary>Whether cloth and skin on that bone are of the torso: hips and back, not neck, collar bones or limbs.</summary>
        public static bool Torso(int bone) => bone is >= 0 and <= 3 or 12 or 13 or 14;

        static readonly (float at, float radius, int kind)[] Parts =
        {
            (.35f, Forearm, 0), (.5f, Forearm, 0), (.65f, Forearm, 0), (.8f, Forearm, 0), (.95f, Forearm, 0),
            (.07f, Hand, 1), (-.05f, Gun, 2), (.06f, Gun, 2), (.16f, Gun, 2), (.28f, Gun, 2),
        };

        struct Lie { public Vector3 Shoulder, Elbow, Wrist, Aim; }

        Lie Of(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun)
        {
            int c = left ? 21 : 16; var arm = _arms[left ? 1 : 0];
            var chest = Quaternion.Inverse(World(skeleton, pose, _chest) * _rest);
            var collar = World(skeleton, pose, c); var upper = collar * pose[c + 1]; var lower = upper * pose[c + 2]; var hand = lower * pose[c + 3];
            var bind = Quaternion.CreateFromRotationMatrix(skeleton.BindWorld[c]);
            Vector3 In(Vector3 v) => Vector3.Transform(v, chest);
            var lie = new Lie();
            lie.Shoulder = arm.Collar + In(Vector3.Transform(arm.Shoulder - arm.Collar, collar * Quaternion.Inverse(bind)));
            lie.Elbow = lie.Shoulder + In(Vector3.Normalize(Vector3.Transform(skeleton.Offsets[c + 2], upper))) * (arm.Elbow - arm.Shoulder).Length();
            lie.Wrist = lie.Elbow + In(Vector3.Normalize(Vector3.Transform(skeleton.Offsets[c + 3], lower))) * (arm.Wrist - arm.Elbow).Length();
            lie.Aim = gun == Vector3.Zero ? Vector3.Zero : In(Vector3.Normalize(Vector3.Transform(gun, hand))); // Zero: an empty hand
            return lie;
        }

        float Deepest(in Lie lie, Quaternion turn, out Vector3 at, out Vector3 way, int only = -1)
        {
            float most = -9f; at = lie.Wrist; way = Vector3.UnitZ;
            Vector3 elbow = lie.Shoulder + Vector3.Transform(lie.Elbow - lie.Shoulder, turn), wrist = lie.Shoulder + Vector3.Transform(lie.Wrist - lie.Shoulder, turn);
            var along = Vector3.Normalize(wrist - elbow);
            var palm = wrist + along * .07f;
            foreach (var (t, radius, kind) in Parts)
            {
                if (only >= 0 && kind != only) continue;
                var p = kind == 0 ? Vector3.Lerp(elbow, wrist, t) : kind == 1 ? palm : palm + lie.Aim * t;
                float deep = _map.Depth(p, radius, out var n);
                if (deep > most) { most = deep; at = p; way = n; }
            }
            return most;
        }

        /// <summary>How deep that arm is in the body (m, negative: how far off). <paramref name="part"/>: 0 forearm, 1 hand, 2 weapon, -1 all.</summary>
        public float Deep(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun, int part = -1) => Deepest(Of(skeleton, pose, left, gun), Quaternion.Identity, out _, out _, part);

        /// <summary>By how much the arm must turn at the shoulder, in the chest's space.</summary>
        Quaternion Need(in Lie lie, bool left)
        {
            var turn = Quaternion.Identity;
            for (int i = 0; i < Steps; i++)
            {
                float deep = Deepest(lie, turn, out var p, out var way) - Touch;
                if (deep <= .0005f) break;
                var arm = p - lie.Shoulder;
                var axis = Vector3.Cross(arm, way);
                float lever = axis.Length();
                if (lever < .03f) break;
                turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / lever, MathF.Min(.2f, deep / lever)) * turn);
                // the elbow does not go back for it: the shoulder keeps its range, the arm finds another way
                float side = left ? 1f : -1f;
                var upper = Vector3.Normalize(Vector3.Transform(lie.Elbow - lie.Shoulder, turn));
                var kept = ShoulderRange.Eased(new Vector3(side * upper.X, upper.Y, upper.Z));
                turn = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, OtherSide.Between(upper, Vector3.Normalize(new Vector3(side * kept.X, kept.Y, kept.Z))), MathF.Min(1f, Angle(turn) / 10f)) * turn);
            }
            return Limited(turn, Most);
        }

        /// <summary>Takes one arm out of the body. <paramref name="share"/>: how much of it shows (0 where the hand has to be somewhere);
        /// <paramref name="time"/>: seconds, for an even movement; <paramref name="most"/>: a movement that would need far more than that is left
        /// as it is. Returns by how much the wrist has moved, in the figure's space.</summary>
        public Vector3 Clear(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 gun, float share, float time, float most = Most)
        {
            int side = left ? 1 : 0, c = left ? 21 : 16;
            float step = time - _last[side];
            bool fresh = !(step >= 0f && step < .5f);
            _last[side] = time;
            var need = share > 0f ? Need(Of(skeleton, pose, left, gun), left) : Quaternion.Identity;
            float much = Angle(need);
            if (most < Most && much > most) need = Quaternion.Slerp(Quaternion.Identity, need, most / much * Math.Clamp(2f - much / most, 0f, 1f));
            if (most < Most && much > .01f)
            {
                // and never at the cost of the aim
                var body = World(skeleton, pose, _chest) * _rest; var low = body * need * Quaternion.Inverse(body) * World(skeleton, pose, c + 2);
                var bent = OtherSide.Straightened(skeleton, c + 3, World(skeleton, pose, c + 3), Vector3.Normalize(Vector3.Transform(skeleton.Offsets[c + 3], low)), Wrist(skeleton, pose, c));
                need = Quaternion.Slerp(Quaternion.Identity, need, Math.Clamp(1f - Angle(bent) / 2f, 0f, 1f));
            }
            need = Quaternion.Slerp(Quaternion.Identity, need, Math.Clamp(share, 0f, 1f));
            _shown[side] = fresh ? need : Towards(_shown[side], need, (Angle(need) >= Angle(_shown[side]) ? Away : Back) * step);
            if (Angle(_shown[side]) < .01f) return Vector3.Zero;
            float wrist = Wrist(skeleton, pose, c);
            var chest = World(skeleton, pose, _chest) * _rest;
            var turn = chest * _shown[side] * Quaternion.Inverse(chest);
            var collar = World(skeleton, pose, c);
            var upper = collar * pose[c + 1]; var lower = upper * pose[c + 2]; var hand = lower * pose[c + 3];
            var arm = Vector3.Transform(skeleton.Offsets[c + 2], upper) + Vector3.Transform(skeleton.Offsets[c + 3], lower);
            pose[c + 1] = Quaternion.Normalize(Quaternion.Inverse(collar) * turn * upper);
            // the hand keeps its turn, as far as the wrist goes along
            lower = turn * lower;
            var along = Vector3.Normalize(Vector3.Transform(skeleton.Offsets[c + 3], lower));
            pose[c + 3] = Quaternion.Normalize(Quaternion.Inverse(lower) * OtherSide.Straightened(skeleton, c + 3, hand, along, wrist) * hand);
            float whole = Math.Clamp((most - 12f) / (Most - 12f), 0f, 1f); // fades with the limit, so a blow begins without a jump
            if (whole > 0f)
            {
                // the shoulder keeps its range; what is left then is the elbow's, which opens a little
                float kept = whole * MathF.Min(1f, Angle(_shown[side]) / 10f);
                ShoulderRange.Keep(skeleton, pose, left, kept, wrist);
                var lie = Of(skeleton, pose, left, gun); var closed = lie.Wrist - lie.Elbow; var bend = Quaternion.Identity;
                for (int i = 0; i < Steps; i++)
                {
                    float deep = Deepest(lie, Quaternion.Identity, out var p, out var way) - Touch;
                    if (deep <= .0005f) break;
                    var fore = p - lie.Elbow; var axis = Vector3.Cross(fore, way); float lever = axis.Length();
                    if (lever < .03f) break;
                    bend = Limited(Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / lever, MathF.Min(.1f, deep / lever)) * bend), Opens);
                    lie.Wrist = lie.Elbow + Vector3.Transform(closed, bend);
                }
                bend = Quaternion.Slerp(Quaternion.Identity, bend, kept * Math.Clamp(share, 0f, 1f));
                if (Angle(bend) > .01f)
                {
                    upper = World(skeleton, pose, c + 1);
                    lower = chest * bend * Quaternion.Inverse(chest) * upper * pose[c + 2];
                    pose[c + 2] = Quaternion.Normalize(Quaternion.Inverse(upper) * lower);
                    pose[c + 3] = Quaternion.Normalize(Quaternion.Inverse(lower) * OtherSide.Straightened(skeleton, c + 3, hand, Vector3.Normalize(Vector3.Transform(skeleton.Offsets[c + 3], lower)), wrist) * hand);
                }
            }
            upper = World(skeleton, pose, c + 1); lower = upper * pose[c + 2];
            return Vector3.Transform(skeleton.Offsets[c + 2], upper) + Vector3.Transform(skeleton.Offsets[c + 3], lower) - arm;
        }

        // as far as a wrist may bend: 60 degrees, or what the movement has already
        static float Wrist(Skeleton skeleton, Quaternion[] pose, int c)
        {
            var along = Vector3.Normalize(Vector3.Transform(skeleton.Offsets[c + 3], World(skeleton, pose, c + 2)));
            return MathF.Max(60f, Angle(OtherSide.Straightened(skeleton, c + 3, World(skeleton, pose, c + 3), along, 0f)));
        }

        /// <summary>The other hand of a pistol held in both goes along when the first has been moved.</summary>
        public static void Follow(Skeleton skeleton, Quaternion[] pose, bool left, Vector3 by)
        {
            if (by.LengthSquared() < 1e-8f) return;
            int c = left ? 21 : 16;
            var collar = World(skeleton, pose, c); var upper = collar * pose[c + 1]; var lower = upper * pose[c + 2]; var hand = lower * pose[c + 3];
            var arm = Vector3.Transform(skeleton.Offsets[c + 2], upper) + Vector3.Transform(skeleton.Offsets[c + 3], lower);
            var turn = OtherSide.Between(Vector3.Normalize(arm), Vector3.Normalize(arm + by));
            pose[c + 1] = Quaternion.Normalize(Quaternion.Inverse(collar) * turn * upper);
            pose[c + 3] = Quaternion.Normalize(Quaternion.Inverse(turn * lower) * hand);
        }

        static float Angle(Quaternion q) => 2f * MathF.Acos(Math.Min(1f, MathF.Abs(q.W))) * 180f / MathF.PI;
        static Quaternion Limited(Quaternion q, float most) { float a = Angle(q); return a <= most ? q : Quaternion.Slerp(Quaternion.Identity, q, most / a); }
        static Quaternion Towards(Quaternion from, Quaternion to, float degrees)
        {
            float a = Angle(Quaternion.Inverse(from) * to);
            return a <= degrees || a < .001f ? to : Quaternion.Slerp(from, to, degrees / a);
        }

        static Quaternion World(Skeleton skeleton, Quaternion[] pose, int bone)
        {
            var q = Quaternion.Identity;
            for (int i = bone; i >= 0; i = skeleton.Parents[i]) { q = pose[i] * q; if (i == 0) break; }
            return q;
        }
    }
}
