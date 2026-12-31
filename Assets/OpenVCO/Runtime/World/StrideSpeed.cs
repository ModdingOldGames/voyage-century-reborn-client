using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// The pace a walk clip was drawn for: how fast the lowest foot moves back under the body while it carries it (m/s at
    /// playback rate 1), measured once per skeleton and clip from the player's own 0.70 files. The clip is then played faster or
    /// slower so the feet stay on the ground at the speed the server sends. 0 = not measurable (bees that fly, frogs that hop,
    /// clips that hardly move the feet): those keep their own rate.
    /// </summary>
    public static class StrideSpeed
    {
        /// <summary>The clip never runs slower or faster than this, whatever the pace.</summary>
        public const float MinRate = 0.3f, MaxRate = 2.2f, UnmeasuredRun = 4.8f, UnmeasuredMaxRate = 1.6f;

        static readonly ConditionalWeakTable<Skeleton, Dictionary<string, float>> Known = new ConditionalWeakTable<Skeleton, Dictionary<string, float>>();

        /// <summary>The pace a clip of our own was drawn for, as its modeller gives it: nothing is measured then.</summary>
        public static void Set(Skeleton skeleton, string clip, float pace) => Known.GetOrCreateValue(skeleton)[clip] = pace;

        /// <summary>Playback rate of the clip at that speed over ground.</summary>
        public static float Rate(Skeleton skeleton, AnimationClip clip, float speed)
        {
            if (skeleton == null || clip == null || speed <= 0f) return 1f;
            var clips = Known.GetOrCreateValue(skeleton);
            if (!clips.TryGetValue(clip.Name, out float pace)) clips[clip.Name] = pace = Measure(skeleton, clip);
            // a gallop without a planted foot (tiger, hare): its own rate up to a usual run, then faster with the speed
            if (pace <= 0f) return Math.Max(1f, Math.Min(UnmeasuredMaxRate, speed / UnmeasuredRun));
            return Math.Max(MinRate, Math.Min(MaxRate, speed / pace));
        }

        static readonly ConditionalWeakTable<Skeleton, Dictionary<string, float[]>> Hops = new ConditionalWeakTable<Skeleton, Dictionary<string, float[]>>();

        /// <summary>
        /// A hopping clip (frogs, toads): how far the body is ahead of or behind an even pace at a position 0..1 of the clip, as a
        /// share of the way of one pass, when it sits still on the ground and covers the whole way in the air. 0 for a clip that
        /// walks or flies.
        /// </summary>
        public static float HopLead(Skeleton skeleton, AnimationClip clip, float position)
        {
            if (skeleton == null || clip == null) return 0f;
            var clips = Hops.GetOrCreateValue(skeleton);
            if (!clips.TryGetValue(clip.Name, out var lead)) clips[clip.Name] = lead = MeasureHop(skeleton, clip);
            if (lead.Length < 2) return 0f;
            float at = Math.Max(0f, Math.Min(1f, position)) * (lead.Length - 1);
            int i = Math.Min(lead.Length - 2, (int)at);
            return lead[i] + (lead[i + 1] - lead[i]) * (at - i);
        }

        static float[] MeasureHop(Skeleton skeleton, AnimationClip clip)
        {
            var none = new float[0];
            int last = skeleton.Animation.FrameCount - 1;
            int start = Math.Max(0, Math.Min(last, clip.StartFrame)), end = Math.Max(start, Math.Min(last, clip.EndFrame));
            int count = end - start + 1, bones = skeleton.BoneCount;
            if (count < 5 || bones < 3) return none;
            // the lowest part of the body in every frame: on the ground, or all of it in the air
            var under = new float[count];
            float ground = float.MaxValue, peak = float.MinValue, top = float.MinValue;
            for (int f = 0; f < count; f++)
            {
                var world = skeleton.Evaluate(start + f);
                under[f] = float.MaxValue;
                for (int b = 2; b < bones; b++)
                {
                    under[f] = Math.Min(under[f], world[b].Translation.Y);
                    top = Math.Max(top, world[b].Translation.Y);
                }
                ground = Math.Min(ground, under[f]);
                peak = Math.Max(peak, under[f]);
            }
            // a bee bobs up and down as well, but high above the ground (its height 0); a walking bird lifts itself only a little
            if (peak - ground < 0.25f * (top - ground) || ground > 0.2f * (top - ground)) return none;
            var way = new float[count];
            for (int f = 1; f < count; f++)
                way[f] = way[f - 1] + ((under[f] + under[f - 1]) / 2f > ground + 0.12f * (peak - ground) ? 1f : 0f);
            float air = way[count - 1] / (count - 1);
            if (air < 0.2f || air > 0.85f) return none;
            for (int f = 0; f < count; f++) way[f] = way[f] / (air * (count - 1)) - (float)f / (count - 1);
            return way;
        }

        public static float Measure(Skeleton skeleton, AnimationClip clip)
        {
            int last = skeleton.Animation.FrameCount - 1;
            int start = Math.Max(0, Math.Min(last, clip.StartFrame)), end = Math.Max(start, Math.Min(last, clip.EndFrame));
            int count = end - start + 1, bones = skeleton.BoneCount;
            if (count < 3 || bones < 3) return 0f;
            var pose = new System.Numerics.Vector3[count][];
            float ground = float.MaxValue, top = float.MinValue;
            for (int f = 0; f < count; f++)
            {
                var world = skeleton.Evaluate(start + f);
                pose[f] = new System.Numerics.Vector3[bones];
                for (int b = 0; b < bones; b++)
                {
                    pose[f][b] = world[b].Translation;
                    top = Math.Max(top, pose[f][b].Y);
                    if (b >= 2) ground = Math.Min(ground, pose[f][b].Y); // bones 0 and 1 are the root and its footprint
                }
            }
            // feet: bones that come near the ground and swing
            var feet = new List<int>();
            for (int b = 2; b < bones; b++)
            {
                float low = float.MaxValue, minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int f = 0; f < count; f++)
                {
                    var p = pose[f][b];
                    low = Math.Min(low, p.Y);
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z);
                }
                if (low < ground + 0.18f * (top - ground) && Math.Max(maxX - minX, maxZ - minZ) > 0.05f) feet.Add(b);
            }
            // in the air all the time (bees) or by leaps (frogs)
            if (feet.Count == 0 || ground > 0.8f * (top - ground) || MeasureHop(skeleton, clip).Length > 0) return 0f;
            // the figure faces +Z: a foot on the ground goes back (a bear's paws brush the ground on their way forward as well)
            float fastest = 0f;
            for (int f = 0; f + 1 < count; f++)
                foreach (int b in feet) fastest = Math.Max(fastest, pose[f][b].Z - pose[f + 1][b].Z);
            float perSecond = skeleton.Animation.FramesPerSecond * (clip.Speed > 0f ? clip.Speed : 1f);
            var speeds = new List<float>();
            for (int f = 0; f + 1 < count; f++)
            {
                int foot = -1;
                foreach (int b in feet)
                    if (pose[f][b].Z - pose[f + 1][b].Z > 0.15f * fastest
                        && (foot < 0 || pose[f][b].Y + pose[f + 1][b].Y < pose[f][foot].Y + pose[f + 1][foot].Y)) foot = b;
                if (foot < 0) continue;
                float dx = pose[f + 1][foot].X - pose[f][foot].X, dz = pose[f + 1][foot].Z - pose[f][foot].Z;
                speeds.Add((float)Math.Sqrt(dx * dx + dz * dz) * perSecond);
            }
            if (speeds.Count < 3) return 0f;
            speeds.Sort();
            float low4 = speeds[speeds.Count / 4], median = speeds[speeds.Count / 2], high4 = speeds[speeds.Count * 3 / 4];
            // no steady planted foot: a hop, a hover or a shuffle
            return median < 0.15f || low4 <= 0f || high4 > 3f * low4 ? 0f : median;
        }
    }
}
