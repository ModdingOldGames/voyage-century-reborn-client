using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// How a clip goes round. Many 0.70 clips leave out the way from their last key back to the first (the tiger's standing clip:
    /// 11 steps in 0.73 s and a 3 cm jump), which shows as a hitch in every round. The missing way is added as one closing
    /// interval, as long as the limbs would need at their pace around the seam: no key changes, the feet keep their stride and
    /// blows keep their moment. A stray first or last key that belongs to another clip (the turtle's first) is left out. Measured once per
    /// skeleton and clip, in memory only. Free of Unity types, so it can be measured outside the game.
    /// </summary>
    public sealed class LoopClip
    {
        /// <summary>Metres a limb may jump at the seam before it is closed.</summary>
        public const float Tolerance = 0.004f;
        /// <summary>Up to so many steps the seam is taken as keys left out; more is a different pose, reached in BlendSeconds.</summary>
        public const float MissingSteps = 3f;
        public const float BlendSeconds = 0.3f;

        /// <summary>First key, and the intervals between keys up to the last one shown.</summary>
        public int Start { get; private set; }
        public int Span { get; private set; }
        /// <summary>Length of the closing interval, in key intervals (0: the clip meets itself).</summary>
        public float Close { get; private set; }
        /// <summary>One round, in key intervals.</summary>
        public float Total => Span + Close;

        static readonly ConditionalWeakTable<Skeleton, Dictionary<string, LoopClip>> Known = new ConditionalWeakTable<Skeleton, Dictionary<string, LoopClip>>();

        public static LoopClip Of(Skeleton skeleton, AnimationClip clip)
        {
            var clips = Known.GetOrCreateValue(skeleton);
            if (!clips.TryGetValue(clip.Name, out var round)) clips[clip.Name] = round = Measure(skeleton, clip);
            return round;
        }

        static float Apart(Matrix4x4[] a, Matrix4x4[] b)
        {
            float most = 0f;
            for (int i = Math.Min(2, a.Length - 1); i < a.Length; i++) most = Math.Max(most, Vector3.Distance(a[i].Translation, b[i].Translation));
            return most;
        }

        public static LoopClip Measure(Skeleton skeleton, AnimationClip clip)
        {
            int last = skeleton.Animation.FrameCount - 1;
            int start = Math.Max(0, Math.Min(last, clip.StartFrame)), end = Math.Max(start, Math.Min(last, clip.EndFrame));
            var round = new LoopClip { Start = start, Span = end - start };
            if (round.Span < 3) return round;
            Matrix4x4[] first = skeleton.Evaluate(start), second = skeleton.Evaluate(start + 1);
            Matrix4x4[] tail = skeleton.Evaluate(end), before = skeleton.Evaluate(end - 1);
            float seam = Apart(tail, first), step = Apart(before, tail);
            float into = Apart(first, second);
            if (seam > 0.1f && into > 0.1f)
            {
                float usual = Apart(second, skeleton.Evaluate(start + 2)), without = Apart(tail, second);
                if (into > 6f * Math.Max(usual, 0.002f) && without < 0.25f * seam)
                {
                    round.Start++;
                    round.Span--;
                    seam = without;
                    into = usual;
                }
            }
            if (seam > 0.1f && step > 0.1f)
            {
                var earlier = skeleton.Evaluate(end - 2);
                float usual = Apart(earlier, before), without = Apart(before, first);
                if (step > 6f * Math.Max(usual, 0.002f) && without < 0.25f * seam)
                {
                    round.Span--;
                    seam = without;
                    step = usual;
                }
            }
            if (seam <= Tolerance) return round;
            float pace = Math.Max(0.0005f, (step + into) / 2f), steps = seam / pace;
            round.Close = steps <= MissingSteps ? Math.Max(0.25f, steps) : Math.Max(MissingSteps, BlendSeconds * skeleton.Animation.FramesPerSecond);
            return round;
        }

        /// <summary>Where in the round a moment lies: the keys around it, the share of the way between the middle two (U), and how
        /// long the interval and its neighbours are.</summary>
        public struct Cut
        {
            public int Before, From, To, After;
            public float U, LengthBefore, Length, LengthAfter;
        }

        public Cut At(float position)
        {
            float x = Math.Max(0f, Math.Min(1f, position)) * Total;
            var c = new Cut { LengthBefore = 1f, Length = 1f, LengthAfter = 1f };
            if (Span < 1) { c.Before = c.From = c.To = c.After = Start; return c; }
            bool closing = Close > 0f;
            int i = (int)x;
            if (i >= Span)
            {
                if (!closing) { i = Span - 1; c.U = 1f; }
                else
                {
                    c.Before = Start + Span - 1; c.From = Start + Span; c.To = Start; c.After = Start + 1;
                    c.Length = Close;
                    c.U = Math.Min(1f, (x - Span) / Close);
                    return c;
                }
            }
            else c.U = x - i;
            c.From = Start + i;
            c.To = Start + i + 1;
            // past either end the round goes on: over the closing interval, or, where the ends are the same pose, straight on
            if (i > 0) c.Before = c.From - 1;
            else { c.Before = Start + (closing ? Span : Span - 1); if (closing) c.LengthBefore = Close; }
            if (i < Span - 1) c.After = c.To + 1;
            else { c.After = Start + (closing ? 0 : Math.Min(1, Span)); if (closing) c.LengthAfter = Close; }
            return c;
        }

        /// <summary>A bone's rotation there: the short way between two keys, or along a curve through the keys around them, so a
        /// limb changes its pace gradually instead of at every key (15 a second).</summary>
        public static Quaternion Rotation(Quaternion[] keys, in Cut c, bool curve)
        {
            Quaternion a = keys[c.From], b = Near(a, keys[c.To]);
            if (!curve) return Quaternion.Slerp(a, b, c.U);
            Quaternion p = Near(a, keys[c.Before]), n = Near(b, keys[c.After]);
            Weights(c, out float wp, out float wa, out float wb, out float wn);
            return Quaternion.Normalize(new Quaternion(
                p.X * wp + a.X * wa + b.X * wb + n.X * wn, p.Y * wp + a.Y * wa + b.Y * wb + n.Y * wn,
                p.Z * wp + a.Z * wa + b.Z * wb + n.Z * wn, p.W * wp + a.W * wa + b.W * wb + n.W * wn));
        }

        public static Vector3 Position(Vector3[] keys, in Cut c, bool curve)
        {
            if (!curve) return Vector3.Lerp(keys[c.From], keys[c.To], c.U);
            Weights(c, out float wp, out float wa, out float wb, out float wn);
            return keys[c.Before] * wp + keys[c.From] * wa + keys[c.To] * wb + keys[c.After] * wn;
        }

        // a Hermite curve whose pace at a key is the mean one over the two intervals beside it
        static void Weights(in Cut c, out float before, out float from, out float to, out float after)
        {
            float u = c.U, u2 = u * u, u3 = u2 * u;
            float into = (u3 - 2f * u2 + u) * c.Length / (c.LengthBefore + c.Length), outOf = (u3 - u2) * c.Length / (c.Length + c.LengthAfter);
            before = -into;
            from = 2f * u3 - 3f * u2 + 1f - outOf;
            to = -2f * u3 + 3f * u2 + into;
            after = outOf;
        }

        static Quaternion Near(Quaternion a, Quaternion b) => Quaternion.Dot(a, b) < 0f ? new Quaternion(-b.X, -b.Y, -b.Z, -b.W) : b;
    }
}
