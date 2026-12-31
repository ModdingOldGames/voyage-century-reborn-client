using System;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// What a shoulder may do in the movements we make ourselves (0.70's own clips are left alone): the upper arm never points
    /// straight back, not back at all at shoulder height, does not lie flat across the chest up there and does not rise in front of the face. Soft limits, so that an
    /// arm slows down before one instead of stopping dead. The whole arm turns at the shoulder; elbow and wrist stay as they are.
    /// </summary>
    public static class ShoulderRange
    {
        /// <summary>How far back and how far across the chest (sine) with the upper arm level or higher, and hanging.</summary>
        public const float BackLevel = .08f, BackDown = .36f, AcrossLevel = .54f, AcrossDown = .34f;
        const float Soft = .16f;

        /// <summary>The nearest direction a shoulder takes. In the chest's space, X outwards on the arm's own side.</summary>
        public static Vector3 Eased(Vector3 d)
        {
            for (int i = 0; i < 2; i++)
            {
                float level = Math.Clamp((d.Y + .92f) / .62f, 0f, 1f);
                level = level * level * (3f - 2f * level);
                float z = Above(d.Z, -(BackDown + (BackLevel - BackDown) * level));
                d = With(new Vector3(d.X, d.Y, 0f), new Vector3(0f, 0f, z), new Vector3(1f, -1f, 0f));
                // from across the chest it goes forwards and down, not up
                float x = Above(d.X, -(AcrossDown + (AcrossLevel - AcrossDown) * level)), over = x - d.X;
                d = With(new Vector3(0f, d.Y - .5f * over, MathF.Max(0f, d.Z) + (d.Z < 0f ? d.Z * MathF.Max(0f, 1f - 4f * over) : 0f) + over), new Vector3(x, 0f, 0f), new Vector3(0f, -1f, 1f));
                // nor above the shoulder in front of the face
                float top = .62f - .34f * Math.Clamp(-d.X / .3f, 0f, 1f), y = -Above(-d.Y, -top);
                d = With(new Vector3(d.X, 0f, d.Z), new Vector3(0f, y, 0f), new Vector3(0f, 0f, 1f));
            }
            return d;
        }

        static float Above(float v, float least)
        {
            float over = v - least;
            return over >= Soft ? v : over <= -Soft ? least : least + (over + Soft) * (over + Soft) / (4f * Soft);
        }

        static Vector3 With(Vector3 rest, Vector3 part, Vector3 otherwise)
        {
            if (rest.LengthSquared() < 1e-6f) rest = otherwise;
            return part + Vector3.Normalize(rest) * MathF.Sqrt(MathF.Max(0f, 1f - part.LengthSquared()));
        }

        /// <summary>Lays one arm of a pose (turns against the parent bone) into the range. <paramref name="aims"/>: the weapon goes on
        /// pointing where it did, as far as the wrist lets it (degrees).</summary>
        public static void Keep(Skeleton skeleton, Quaternion[] pose, bool left, float share = 1f, float aims = 0f)
        {
            int upper = left ? 22 : 17;
            Quaternion Turn(int bone) { var q = Quaternion.Identity; for (int i = bone; i >= 0; i = skeleton.Parents[i]) { q = pose[i] * q; if (i == 0) break; } return q; }
            var parent = Turn(skeleton.Parents[upper]);
            var pointed = Turn(upper + 2);
            var by = By(skeleton, Turn(14), parent * pose[upper], left, share);
            if (MathF.Abs(by.W) > .999999f) return;
            pose[upper] = Quaternion.Normalize(Quaternion.Inverse(parent) * by * parent * pose[upper]);
            if (aims <= 0f) return;
            var lower = Turn(upper + 1);
            var along = Vector3.Normalize(Vector3.Transform(skeleton.Offsets[upper + 2], lower));
            pose[upper + 2] = Quaternion.Normalize(Quaternion.Inverse(lower) * OtherSide.Straightened(skeleton, upper + 2, pointed, along, aims) * pointed);
        }

        /// <summary>By how much the arm must be turned, in the figure's space.</summary>
        public static Quaternion By(Skeleton skeleton, Quaternion chest, Quaternion arm, bool left, float share = 1f)
        {
            float side = left ? 1f : -1f;
            var body = chest * Quaternion.Inverse(Quaternion.CreateFromRotationMatrix(skeleton.BindWorld[14]));
            var now = Vector3.Normalize(Vector3.Transform(skeleton.Offsets[(left ? 22 : 17) + 1], arm));
            var d = Vector3.Transform(now, Quaternion.Inverse(body));
            var kept = Eased(new Vector3(side * d.X, d.Y, d.Z));
            var to = Vector3.Transform(new Vector3(side * kept.X, kept.Y, kept.Z), body);
            return Quaternion.Slerp(Quaternion.Identity, OtherSide.Between(now, to), share);
        }
    }
}
