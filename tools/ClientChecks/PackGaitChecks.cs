using System;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The trot of the pack animals (World/PackGait) on a four-legged rig of straight legs, one metre high.</summary>
    static class PackGaitChecks
    {
        public static void Run(Action<bool, string> check)
        {
            const int bones = 32, frames = 40;
            var offsets = new Vector3[bones];
            var parents = new int[bones];
            parents[0] = -1;
            offsets[0] = new Vector3(0, 1f, 0);
            foreach (var leg in PackGait.Zebra)
                for (int k = 0; k <= 4; k++)
                {
                    parents[leg.Top + k] = k == 0 ? 0 : leg.Top + k - 1;
                    offsets[leg.Top + k] = k == 0 ? new Vector3(leg.Top % 4 < 2 ? 0.2f : -0.2f, 0, leg.Fore ? 0.5f : -0.5f) : new Vector3(0, -0.25f, 0);
                }
            var an = new AnFile { FrameCount = frames, BoneCount = bones, FramesPerSecond = 15, Parents = parents, RootPositions = Enumerable.Repeat(offsets[0], frames).ToArray(), Rotations = new Quaternion[bones][] };
            for (int b = 0; b < bones; b++) an.Rotations[b] = Enumerable.Repeat(Quaternion.Identity, frames).ToArray();
            for (int f = 20; f < 30; f++) an.RootPositions[f].Y = 1.5f; // a gallop that flies half a metre high
            var clips = new AniFile();
            clips.Clips.Add(new AnimationClip { Name = "walking0", StartFrame = 0, EndFrame = 15 });
            clips.Clips.Add(new AnimationClip { Name = "running0", StartFrame = 20, EndFrame = 29 });
            var rig = PackGait.WithTrot(new Skeleton(an, new BonFile { Offsets = offsets, RootScale = Vector3.One }), clips, PackGait.Zebra, out var all);
            var trot = all.Find(PackGait.Clip);
            check(trot != null && LoopClip.Measure(rig, trot).Close == 0f, "the trot meets itself at the end of a round");
            float low = float.MaxValue, high = float.MinValue, step = 0f, last = float.NaN;
            for (int f = trot.StartFrame; f <= trot.EndFrame; f++)
            {
                var pose = rig.Evaluate(f);
                float under = PackGait.Zebra.Min(l => pose[l.Hoof].Translation.Y);
                (low, high) = (Math.Min(low, under), Math.Max(high, under));
                if (!float.IsNaN(last)) step = Math.Max(step, Math.Abs(pose[0].Translation.Y - last));
                last = pose[0].Translation.Y;
            }
            check(low > -0.03f && high < 0.06f, $"a trotting animal neither sinks nor flies (lowest hoof {low * 100:0.0} to {high * 100:0.0} cm)");
            check(step < 0.04f, $"its back stays level ({step * 100:0.0} cm between two keys)");
            float pace = StrideSpeed.Measure(rig, trot);
            check(pace > 2f && pace < 5f, $"its hooves stand at a usual run ({pace:0.0} m/s at its own rate)");
            check(PackGait.Zebra.Min(l => rig.Evaluate(25)[l.Hoof].Translation.Y) < 0.1f, "a gallop does not fly");
            check(rig.Evaluate(5)[0].Translation == offsets[0], "the rig's own standing and walking stay as they are");
        }
    }
}
