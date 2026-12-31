using System;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// The trot of the pack animals [ours]. 0.70's zebra, whose rig donkey and mule use and the pack horse borrows, only strolls
    /// (0.8 m/s) or gallops; behind an owner who runs a loaded animal trots: two legs at a time, crosswise, and the back stays
    /// level. The steps are added behind the rig's own frames as clip "trotting0". Free of Unity types.
    /// </summary>
    public static class PackGait
    {
        public const string Clip = "trotting0";
        /// <summary>Key intervals of one round, and how fast the clip plays them.</summary>
        const int Steps = 20;
        const float ClipSpeed = 2f;
        /// <summary>The share of a round a hoof stands, and how far its leg swings to each side of upright (degrees).</summary>
        const float Stands = 0.4f, Swing = 24f;
        /// <summary>Metres all hooves leave the ground between two steps; the most a galloping animal does.</summary>
        const float Spring = 0.02f, MostLift = 0.08f;

        /// <summary>A leg: four bones from the hip or shoulder down, and the hoof.</summary>
        public readonly struct Leg
        {
            public readonly int Top, Hoof;
            public readonly bool Fore;
            /// <summary>When in the round it is set down (0 to 1).</summary>
            public readonly float Down;
            public Leg(int top, bool fore, float down) { Top = top; Hoof = top + 4; Fore = fore; Down = down; }
        }

        /// <summary>The legs of the zebra's rig and of the carriage horse's.</summary>
        public static readonly Leg[] Zebra = { new Leg(2, false, 0f), new Leg(8, false, 0.5f), new Leg(20, true, 0.5f), new Leg(26, true, 0f) };
        public static readonly Leg[] Horse = { new Leg(5, false, 0f), new Leg(10, false, 0.5f), new Leg(36, true, 0.5f), new Leg(42, true, 0f) };

        /// <summary>How far the four bones of a leg are turned forward from standing at a moment of its own round (degrees).</summary>
        static void Pose(bool fore, float at, float[] bones)
        {
            at -= (float)Math.Floor(at);
            float swing, fold = 0f;
            if (at < Stands) swing = Swing * (1f - 2f * at / Stands);
            else
            {
                float way = (at - Stands) / (1f - Stands);
                swing = -Swing * (float)Math.Cos(Math.PI * way);
                fold = (float)Math.Pow(Math.Sin(Math.PI * way), 1.5);
            }
            if (fore) { bones[0] = 0.8f * swing + 8f * fold; bones[1] = swing + 24f * fold; bones[2] = swing - 48f * fold; bones[3] = swing - 75f * fold; }
            else { bones[0] = 0.8f * swing + 16f * fold; bones[1] = swing - 22f * fold; bones[2] = swing + 6f * fold; bones[3] = swing - 40f * fold; }
        }

        static Quaternion Turn(Matrix4x4 m) => Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));

        /// <summary>The rig with the trot behind its own frames. The body keeps the small movements of the walking clip.</summary>
        public static Skeleton WithTrot(Skeleton rig, AniFile clips, Leg[] legs, out AniFile all)
        {
            var from = rig.Animation;
            int bones = rig.BoneCount, old = from.FrameCount, frames = old + Steps + 1;
            var walk = clips.Find("walking0") ?? throw new ArgumentException("no walking0");
            var an = new AnFile { FrameCount = frames, BoneCount = bones, FramesPerSecond = from.FramesPerSecond, Parents = rig.Parents, RootPositions = new Vector3[frames], Rotations = new Quaternion[bones][] };
            for (int b = 0; b < bones; b++)
            {
                an.Rotations[b] = new Quaternion[frames];
                Array.Copy(from.Rotations[b], an.Rotations[b], old);
            }
            for (int f = 0; f < old; f++) an.RootPositions[f] = from.RootPositions[f] * rig.RootScale;
            var bind = Array.ConvertAll(rig.BindWorld, Turn);
            var world = new Quaternion[bones];
            var angles = new float[4];
            for (int i = 0; i <= Steps; i++)
            {
                float at = (float)i / Steps;
                var pose = rig.Evaluate(walk.StartFrame + (i % Steps) * (walk.EndFrame - walk.StartFrame) / (float)Steps);
                for (int b = 0; b < bones; b++) world[b] = Turn(pose[b]);
                foreach (var leg in legs)
                {
                    Pose(leg.Fore, at - leg.Down, angles);
                    for (int k = 0; k <= 4; k++) // the hoof goes with the bone above it
                        world[leg.Top + k] = Quaternion.Concatenate(bind[leg.Top + k], Quaternion.CreateFromAxisAngle(Vector3.UnitX, -angles[Math.Min(k, 3)] * (float)Math.PI / 180f));
                }
                for (int b = 0; b < bones; b++)
                {
                    int p = rig.Parents[b];
                    an.Rotations[b][old + i] = Quaternion.Normalize(p >= 0 && p != b ? Quaternion.Concatenate(world[b], Quaternion.Conjugate(world[p])) : world[b]);
                }
                an.RootPositions[old + i] = rig.BindWorld[0].Translation;
            }
            Smooth(an, old);
            all = new AniFile { AnimationFile = clips.AnimationFile };
            all.Clips.AddRange(clips.Clips);
            all.Clips.Add(new AnimationClip { Name = Clip, StartFrame = old, EndFrame = old + Steps, Speed = ClipSpeed });
            var made = new Skeleton(an, new BonFile { Offsets = rig.Offsets, RootScale = Vector3.One });
            Ground(made, all, legs);
            return made;
        }

        /// <summary>Neighbouring keys turn the short way round.</summary>
        static void Smooth(AnFile an, int first)
        {
            foreach (var turns in an.Rotations)
                for (int f = Math.Max(1, first); f < an.FrameCount; f++)
                    if (Quaternion.Dot(turns[f], turns[f - 1]) < 0f) turns[f] = Quaternion.Negate(turns[f]);
        }

        /// <summary>Sets the height of the body so that the hooves that stand in the trot do stand, and a gallop does not fly.</summary>
        public static void Ground(Skeleton rig, AniFile clips, Leg[] legs)
        {
            var roots = rig.Animation.RootPositions;
            float Under(int f, Leg leg) => rig.Evaluate(f)[leg.Hoof].Translation.Y - rig.BindWorld[leg.Hoof].Translation.Y;
            if (clips.Find(Clip) is { } trot)
            {
                int start = trot.StartFrame;
                var lower = new float?[Steps];
                for (int i = 0; i < Steps; i++)
                    foreach (var leg in legs)
                    {
                        float at = (float)i / Steps - leg.Down;
                        at -= (float)Math.Floor(at + 1e-4);
                        if (at <= Stands + 1e-3f) lower[i] = Math.Min(lower[i] ?? float.MaxValue, Under(start + i, leg));
                    }
                for (int i = 0; i < Steps; i++)
                {
                    if (lower[i] is { } own) { roots[start + i].Y -= own; continue; }
                    int before = 1, after = 1;
                    while (lower[(i - before + Steps) % Steps] == null) before++;
                    while (lower[(i + after) % Steps] == null) after++;
                    float a = lower[(i - before + Steps) % Steps].Value, b = lower[(i + after) % Steps].Value, share = (float)before / (before + after);
                    roots[start + i].Y -= a + (b - a) * share - Spring * 4f * share * (1f - share);
                }
                // no jerk where one pair of legs takes over from the other
                for (int round = 0; round < 2; round++)
                {
                    var height = new float[Steps];
                    for (int i = 0; i < Steps; i++) height[i] = (roots[start + (i + Steps - 1) % Steps].Y + 2f * roots[start + i].Y + roots[start + (i + 1) % Steps].Y) / 4f;
                    for (int i = 0; i < Steps; i++) roots[start + i].Y = height[i];
                }
                roots[start + Steps] = roots[start];
            }
            if (clips.Find("running0") is { } run)
                for (int f = run.StartFrame; f <= run.EndFrame; f++)
                {
                    float lowest = float.MaxValue;
                    foreach (var leg in legs) lowest = Math.Min(lowest, Under(f, leg));
                    if (lowest > MostLift) roots[f].Y -= lowest - MostLift;
                }
        }
    }
}
