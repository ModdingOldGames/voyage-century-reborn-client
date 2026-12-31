using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Formats.Animation;
using OpenVCO.World;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace OpenVCO.ClientChecks
{
    static partial class LeftBlowChecks
    {
        const float Hz = 60f;
        const int Bones = OtherSide.Bones;
        static float Angle(Q a, Q b) => Degrees(Q.Normalize(Q.Inverse(a) * b));
        static float Wrap(float a) => MathF.IEEERemainder(a, MathF.Tau);
        static float Twist(Q q, V axis) => Wrap(2 * MathF.Atan2(V.Dot(new V(q.X, q.Y, q.Z), axis), q.W)) * 57.3f;

        sealed class Pose
        {
            public Q[] Turn = new Q[Bones];
            public V Root;
            public static Pose Mix(Pose a, Pose b, float w)
            {
                var p = new Pose { Root = V.Lerp(a.Root, b.Root, w) };
                for (int i = 0; i < Bones; i++) p.Turn[i] = Q.Slerp(a.Turn[i], b.Turn[i], w);
                return p;
            }
        }

        sealed class Motion
        {
            public readonly Dictionary<string, (float min, float max)> Range = new();
            public int Frame, Bone;
            public float Speed, Joint, Travel, Chest, Knee, Air, Slip;
            public readonly float[] Excursion = new float[2];
            public readonly List<float>[] Distance = { new(), new() };
            public bool Blade;
            public float GuardError, Hand = 2, Edge = 2, Arm = 2, Neck = 2;
            public void Record(string key, float value)
            {
                if (!float.IsFinite(value)) throw new InvalidOperationException(key + " has no finite value");
                Range[key] = Range.TryGetValue(key, out var r) ? (Math.Min(value, r.min), Math.Max(value, r.max)) : (value, value);
            }
            public float Peak(string key) => Math.Max(-Range[key].min, Range[key].max);
        }

        sealed partial class Rig
        {
            readonly CaptainMoves moves;
            readonly Skeleton skeleton;
            readonly Q[] bind = new Q[Bones];
            readonly V[] rest = new V[Bones];
            readonly Dictionary<int, Pose> poses = new();
            readonly Motion originals = new();
            readonly V forward, right;

            readonly Q[] low;
            readonly Dictionary<string, Q[][]> arms = new(), pistols = new();
            readonly V barrel;

            public Rig(CaptainMoves moves, string assets)
            {
                this.moves = moves;
                var file = System.IO.Path.Combine(assets, "StreamingAssets", "OpenVCO", $"offhand_blade.{moves.Sex}{(moves.Modern ? ".new" : "")}.json");
                using var data = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
                using var pistol = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file.Replace("offhand_blade.", "offhand_pistol.")));
                var axis = pistol.RootElement.GetProperty("aim").GetProperty("axis");
                barrel = V.Normalize(new V(axis[0].GetSingle(), axis[1].GetSingle(), axis[2].GetSingle()));
                foreach (bool gun in new[] { false, true })
                {
                    var clips = (gun ? pistol : data).RootElement.GetProperty("clips");
                    var posesByName = gun ? pistols : arms;
                    foreach (string key in new[] { "walk", "run", "guard_low", "flinch" })
                        posesByName[key] = clips.GetProperty(gun && key == "guard_low" ? "pistol_low" : key)
                            .GetProperty("frames").EnumerateArray().Select(frame =>
                                frame.EnumerateArray().Skip(1).Select(q => Q.Normalize(new Q(q[0].GetSingle(),
                                    q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle()))).ToArray()).ToArray();
                }
                low = arms["guard_low"][0];
                skeleton = moves.Skeleton;
                for (int b = 0; b < Bones; b++)
                {
                    bind[b] = Q.Normalize(Q.CreateFromRotationMatrix(skeleton.BindWorld[b]));
                    rest[b] = skeleton.BindWorld[b].Translation;
                }
                var along = rest[7] - rest[6] + rest[11] - rest[10];
                forward = V.Normalize(new V(along.X, 0, along.Z));
                right = V.Cross(V.UnitY, forward);
                if (V.Dot(right, rest[4] - rest[8]) < 0) right = -right;
                for (int stance = 1; stance <= 6; stance++)
                {
                    var guard = moves.Clips.Find("attacking" + stance);
                    Measure(originals, guard, f => Sample(guard, f, true), guard.EndFrame - guard.StartFrame);
                    for (int k = 1; k <= 6; k++)
                    {
                        var clip = moves.Clips.Find($"attack{stance}_{k}");
                        if (clip != null) Original(originals, guard, clip);
                    }
                }
            }

            Pose Frame(int f)
            {
                if (poses.TryGetValue(f, out var pose)) return pose;
                var an = skeleton.Animation;
                var p = new Pose { Root = an.RootPositions[f] * skeleton.RootScale };
                for (int i = 0; i < Bones; i++) p.Turn[i] = an.Rotations[i][f];
                return poses[f] = p;
            }

            Pose Sample(AnimationClip c, float f, bool loop = false)
            {
                int end = c.EndFrame - c.StartFrame;
                f = loop ? f % (end + 1) : Math.Clamp(f, 0, end);
                int a = (int)f, b = a == end ? (loop ? 0 : end) : a + 1;
                return Pose.Mix(Frame(c.StartFrame + a), Frame(c.StartFrame + b), f - a);
            }

            readonly Dictionary<AnimationClip, OtherSide> paired = new();
            Pose InGuard(AnimationClip c, float f, AnimationClip g)
            {
                if (!paired.TryGetValue(c, out var shot)) paired[c] = shot = c.Name.StartsWith("attack8_")
                    ? OtherSide.AxeStroke(skeleton, c, g) : OtherSide.PairedShot(skeleton, c, g);
                if (shot == null) return Sample(c, f);
                f = Math.Clamp(f, 0, shot.Root.Length - 1);
                Pose At(int i) => new Pose { Turn = shot.Turns[i], Root = shot.Root[i] };
                return Pose.Mix(At((int)f), At((int)Math.Ceiling(f)), f - (int)f);
            }

            void Original(Motion m, AnimationClip g, AnimationClip c)
            {
                int end = c.EndFrame - c.StartFrame;
                Measure(m, g, f => Pose.Mix(Sample(g, f, true), Sample(c, f),
                    Math.Clamp(Math.Min(f / 3, 1 + (end - f) / 3), 0, 1)), end + 4);
            }

            static float Pitch(V axis, V direction) => MathF.Asin(Math.Clamp(V.Dot(axis, direction), -1, 1)) * 57.3f;
            float Heading(Q q)
            {
                var d = V.Transform(forward, q);
                return MathF.Atan2(V.Dot(d, right), V.Dot(d, forward));
            }

            void Measure(Motion m, AnimationClip g, Func<float, Pose> sample, int end, Action<float, V[], Q[]> observe = null)
            {
                var chest = new List<Q>();
                var turn = new Q[Bones]; var at = new V[Bones]; var relative = new Q[Bones];
                var feet = new V[2]; var last = new V[2];
                Pose previous = null;
                V start = default; Q pelvis = default;
                OtherSide.Pose(skeleton, g.StartFrame, turn, at);
                var anchors = new[] { at[6], at[10] };
                var finish = new V[Bones];
                OtherSide.Pose(skeleton, g.StartFrame + end % (g.EndFrame - g.StartFrame + 1), new Q[Bones], finish);
                float guard = Heading(turn[3] * Q.Inverse(bind[3]));
                for (int i = 0; i <= end * 4; i++)
                {
                    var pose = sample(i * OtherSide.Fps / Hz);
                    for (int b = 0; b < Bones; b++)
                    {
                        int parent = skeleton.Parents[b];
                        turn[b] = parent < 0 || b == 0 ? pose.Turn[b] : turn[parent] * pose.Turn[b];
                        at[b] = parent < 0 || b == 0 ? pose.Root : at[parent] + V.Transform(skeleton.Offsets[b], turn[parent]);
                        relative[b] = turn[b] * Q.Inverse(bind[b]);
                    }
                    observe?.Invoke(i / Hz, at, turn);
                    if (m.Blade)
                    {
                        var tip = at[24] + V.Transform(new V(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z), turn[24]) * .85f;
                        m.Edge = Math.Min(m.Edge, OtherSide.Apart(at[24], tip, at[3], at[14]));
                        m.Hand = Math.Min(m.Hand, OtherSide.Apart(at[24], at[24], at[3], at[14]));
                        m.Arm = Math.Min(m.Arm, OtherSide.Apart(V.Lerp(at[23], at[24], .25f), at[24], at[3], at[14]));
                        m.Neck = Math.Min(m.Neck, OtherSide.Apart(at[24], tip, at[14], at[15]));
                    }
                    if (i == 0) start = at[3];
                    else m.Speed = Math.Max(m.Speed, Angle(pelvis, turn[3]) * Hz);
                    pelvis = turn[3];
                    var displacement = at[3] - start;
                    displacement.Y = 0;
                    m.Travel = Math.Max(m.Travel, displacement.Length());
                    float dot = 1f;
                    foreach (var earlier in chest) dot = Math.Min(dot, Math.Abs(Q.Dot(earlier, turn[14])));
                    m.Chest = Math.Max(m.Chest, 114.59f * MathF.Acos(dot));
                    chest.Add(turn[14]);
                    m.Record("hips from guard", Wrap(Heading(relative[3]) - guard) * 57.3f);
                    m.Record("chest against hips", Twist(Q.Inverse(relative[3]) * relative[14], V.UnitY));
                    var across = V.Transform(right, relative[3]);
                    across.Y = 0; across = V.Normalize(across);
                    m.Record("ankle separation", 100 * V.Dot(at[6] - at[10], across));
                    m.Record("knee separation", 100 * V.Dot(at[5] - at[9], across));
                    float ground = float.MaxValue;
                    for (int side = 0; side < 2; side++)
                    {
                        int thigh = side * 4 + 4, shin = thigh + 1, foot = thigh + 2, toes = thigh + 3;
                        var outer = side == 0 ? right : -right;
                        float sign = V.Dot(V.Cross(V.UnitY, forward), outer) > 0 ? 1 : -1;
                        var hip = Q.Inverse(relative[3]) * relative[thigh];
                        var knee = Q.Inverse(relative[thigh]) * relative[shin];
                        var ankle = Q.Inverse(relative[shin]) * relative[foot];
                        var upper = V.Normalize(rest[thigh] - rest[shin]);
                        var lower = V.Normalize(rest[foot] - rest[shin]);
                        var bent = V.Transform(lower, knee);
                        m.Record("thigh against hips", sign * Twist(hip, upper));
                        m.Record("thigh spread", Pitch(outer, V.Transform(-upper, hip)));
                        m.Record("shin twist", sign * Twist(knee, -lower));
                        m.Record("knee sideways", Pitch(outer, bent) - Pitch(outer, lower));
                        float Bend(V d) => MathF.Atan2(-V.Dot(d, forward), -d.Y);
                        float bend = Wrap(Bend(bent) - Bend(lower)) * 57.3f;
                        m.Record("knee bend", bend);
                        m.Knee = Math.Max(m.Knee, bend);
                        m.Record("foot twist", sign * Twist(ankle, V.UnitY));
                        m.Record("ankle pitch", Pitch(V.UnitY, V.Transform(forward, ankle)));
                        m.Record("ankle roll", Pitch(V.UnitY, V.Transform(outer, ankle)));
                        m.Record("toes against knee", sign * Wrap(Heading(relative[foot]) - Heading(relative[thigh])) * 57.3f);
                        m.Record("foot against hips", sign * Wrap(Heading(relative[foot]) - Heading(relative[3])) * 57.3f);
                        float Sole(int bone, float offset) => (at[bone] + V.Transform(forward * offset - V.UnitY * rest[bone].Y, relative[bone])).Y;
                        float low = Math.Min(Sole(foot, -.05f), Math.Min(Sole(toes, 0), Sole(toes, .06f)));
                        ground = Math.Min(ground, low);
                        m.Record("sole below ground", Math.Max(0, -100 * low));
                        if (i == 0) feet[side] = at[foot];
                        else
                        {
                            m.Slip = Math.Max(m.Slip, V.Distance(at[foot], last[side]));
                            for (int b = thigh; b <= toes; b++)
                            {
                                float angle = Angle(pose.Turn[b], previous.Turn[b]);
                                if (angle > m.Joint) { m.Joint = angle; m.Frame = i; m.Bone = b; }
                            }
                        }
                        float distance = V.Distance(at[foot], feet[side]);
                        m.Excursion[side] = Math.Max(m.Excursion[side], distance);
                        m.Distance[side].Add(distance);
                        if (i == 0 || i == end * 4) m.GuardError = Math.Max(m.GuardError, V.Distance(at[foot], i == 0 ? anchors[side] : finish[foot]));
                        last[side] = at[foot];
                    }
                    m.Air = Math.Max(m.Air, ground);
                    previous = pose;
                }
            }
            Motion Play(OtherSide made, AnimationClip g, AnimationClip before, AnimationClip after, int hit, bool blade = false, Action<float, V[], Q[]> observe = null, Q[] resting = null)
            {
                resting ??= low;
                var m = new Motion { Blade = blade };
                float weight = 0;
                var lastArm = new Q[4];
                float released = -1;
                Measure(m, g, f =>
                {
                    var p = Sample(g, f, true);
                    if (before != null && f < 3) p = Pose.Mix(InGuard(before, before.EndFrame - before.StartFrame, g), p, f / 3);
                    bool interrupted = after != null && f >= hit;
                    if (interrupted) p = Pose.Mix(p, InGuard(after, f - hit, g), Math.Min(1, (f - hit) / 3));
                    float time = f / OtherSide.Fps;
                    bool release = interrupted || time >= made.Duration - OtherSide.FadeOut;
                    weight = Math.Clamp(weight + (release ? -1 / OtherSide.FadeOut : 1 / OtherSide.FadeIn) / Hz, 0, 1);
                    if (weight > 0) made.Blend(p.Turn, ref p.Root, time, weight);
                    if (!blade) return p;
                    // OffhandArm blends separately, holding the last arm sample on release.
                    if (time >= made.Duration - OtherSide.FadeOut && released < 0) released = time;
                    float mix = released < 0 ? (time + 1 / Hz) / OtherSide.FadeIn : (time - released + 1 / Hz) / OtherSide.FadeOut;
                    mix = Math.Clamp(mix, 0, 1);
                    mix = mix * mix * (3 - 2 * mix);
                    for (int b = 22; b < Bones; b++)
                    {
                        if (released < 0)
                        {
                            var q = Q.Slerp(made.Turns[(int)f][b], made.Turns[(int)f + 1][b], f - (int)f);
                            p.Turn[b] = lastArm[b - 22] = Q.Slerp(resting[b - 22], q, mix);
                        }
                        else p.Turn[b] = Q.Slerp(lastArm[b - 22], resting[b - 22], mix);
                    }
                    return p;
                }, after == null ? made.Root.Length + 3 : hit + 3, observe);
                return m;
            }

            public void Check(Action<bool,string> check, string label, OtherSide made, AnimationClip g, AnimationClip clip, int hit, int main = 0)
            {
                var own = new Motion();
                Original(own, moves.Clips.Find("attacking" + clip.Name[6]), clip);
                var plain = Play(made, g, null, null, hit, clip.Name[6] != '5');
                if (clip.Name[6] != '5')
                    check(plain.Hand > .22f && plain.Edge > .20f && plain.Arm > .18f && plain.Neck > .16f,
                        $"{label} hand {plain.Hand*100:0.0}, edge {plain.Edge*100:0.0}, forearm {plain.Arm*100:0.0}, neck {plain.Neck*100:0.0} cm");
                check(plain.Travel >= own.Travel * 2 / 3 && plain.Knee >= own.Knee * 2 / 3 && plain.Chest >= own.Chest * 2 / 3,
                    $"{label} pelvis {plain.Travel*100:0.0}/{own.Travel*100:0.0} cm, knee {plain.Knee:0.0}/{own.Knee:0.0}, chest sweep {plain.Chest:0.0}/{own.Chest:0.0}");
                check(plain.Speed <= own.Speed + 5 && plain.Peak("hips from guard") <= Math.Min(30, own.Peak("hips from guard")) + 3 &&
                    plain.Peak("chest against hips") <= Math.Max(own.Peak("chest against hips"), GuardTwist(g)) + 3 &&
                    plain.Peak("thigh against hips") <= Math.Max(own.Peak("thigh against hips"), GuardThigh(g)) + 3,
                    $"{label} hip speed {plain.Speed:0}/{own.Speed:0}, hips {plain.Peak("hips from guard"):0}/{own.Peak("hips from guard"):0}, waist {plain.Peak("chest against hips"):0}/{own.Peak("chest against hips"):0}, thigh {plain.Peak("thigh against hips"):0}/{own.Peak("thigh against hips"):0}");
                check(plain.Excursion.Min() <= .06f, $"{label} support foot {plain.Excursion.Min()*100:0.0} cm");
                // A second step has a trough between two peaks. Measure its depth, so
                // breathing and small shifts of weight do not accumulate as another step.
                float extra = 0;
                foreach (var distances in plain.Distance)
                {
                    int peak = distances.IndexOf(distances.Max());
                    float high = 0;
                    for (int i = 0; i < peak; i++)
                    {
                        high = Math.Max(high, distances[i]);
                        extra = Math.Max(extra, high - distances[i]);
                    }
                    high = 0;
                    for (int i = distances.Count - 1; i > peak; i--)
                    {
                        high = Math.Max(high, distances[i]);
                        extra = Math.Max(extra, high - distances[i]);
                    }
                }
                check(plain.GuardError <= .03f && extra <= .06f,
                    $"{label} guard error {plain.GuardError*100:0.0} cm, extra step {extra*100:0.0} cm");
                void Healthy(Motion m, string when)
                {
                    var faults = new List<string>();
                    foreach (var (key, r) in m.Range)
                    {
                        var limit = originals.Range[key];
                        if (r.min < limit.min - 2 || r.max > limit.max + 2)
                            faults.Add($"{key} {r.min:0}..{r.max:0} vs {limit.min:0}..{limit.max:0}");
                    }
                    if (m.Air > originals.Air + .01f || m.Joint > originals.Joint + 2 || m.Slip > originals.Slip + .01f)
                        faults.Add($"air {m.Air:0.00}, joint {m.Bone} at {m.Frame} ({Hz} Hz) {m.Joint:0.00}/{originals.Joint:0.00}, foot {m.Slip:0.00}");
                    check(faults.Count == 0, $"{label} {when} {string.Join(", ", faults)}");
                }
                Healthy(plain, "alone");
                for (int k = 1; k <= 6; k++)
                {
                    var other = moves.Clips.Find($"attack{(main == 0 ? g.Name[^1] - '0' : main)}_{k}");
                    Healthy(Play(made, g, other, null, hit), "after " + other.Name);
                    Healthy(Play(made, g, null, other, hit), "interrupted by " + other.Name);
                }
            }
            float GuardTwist(AnimationClip g) => GuardPeak(g, "chest against hips");
            float GuardThigh(AnimationClip g) => GuardPeak(g, "thigh against hips");
            float GuardPeak(AnimationClip g, string key)
            {
                var m = new Motion();
                Measure(m, g, f => Sample(g, f), 0);
                return m.Peak(key);
            }
        }
    }
}
