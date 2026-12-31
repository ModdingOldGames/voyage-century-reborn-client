using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Animation;
using OpenVCO.World;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// Do both arms stay what an arm can do, in every guard, joint strike and blow of the left hand? The limits are 0.70's own: every frame of its
    /// one-handed clips on both captains in both sets. The elbow is a hinge about one axis; the upper arm may be rolled only as
    /// far as in 0.70's poses that point the same way; the wrist bends no further than in all but one percent of its frames.
    /// In a guard the edge of an axe or falchion looks at the enemy.
    /// </summary>
    static class ArmLimits
    {
        const int Bones = 26;
        const float Near = .94f, Spare = 15f, Edge = 30f;
        readonly struct Arm { public readonly V Way; public readonly Q Turn; public readonly float Flex; public Arm(V way, Q turn, float flex) { Way = way; Turn = turn; Flex = flex; } }

        sealed class Rig
        {
            public CaptainMoves Moves; public Skeleton S; public Q[] Bind; public V Hinge, Barrel; public float Wrist;
            public Q[] Clip(int f) => Enumerable.Range(0, Bones).Select(b => Q.Normalize(S.Animation.Rotations[b][f])).ToArray();
            public Q[] World(Q[] l)
            {
                var t = new Q[Bones];
                for (int b = 0; b < Bones; b++) t[b] = b == 0 || S.Parents[b] < 0 ? l[b] : Q.Normalize(t[S.Parents[b]] * l[b]);
                return t;
            }
            static Q Mirror(Q q) => new Q(q.X, -q.Y, -q.Z, q.W);
            /// <summary>The arm against the chest, a left one as its mirror picture.</summary>
            public Arm Of(Q[] t, bool left, out V hinge, out float wrist)
            {
                int h = left ? 24 : 19;
                var chest = Q.Inverse(t[14] * Q.Inverse(Bind[14]));
                Q Against(int b) { var q = chest * t[b] * Q.Inverse(Bind[b]); return left ? Mirror(q) : q; }
                var upper = V.Normalize(V.Transform(S.Offsets[18], Bind[17])); var fore = V.Normalize(V.Transform(S.Offsets[19], Bind[18]));
                Q turn = Against(h - 2), lower = Against(h - 1), hand = Against(h);
                V way = V.Transform(upper, turn), along = V.Transform(fore, lower);
                var cross = V.Cross(way, along);
                hinge = cross.LengthSquared() < 1e-8f ? V.Zero : V.Transform(V.Normalize(cross), Q.Inverse(turn));
                wrist = Between(V.Transform(fore, hand), along);
                return new Arm(way, turn, Between(way, along));
            }
        }

        static float Between(V a, V b) => MathF.Acos(Math.Clamp(V.Dot(V.Normalize(a), V.Normalize(b)), -1f, 1f)) * 57.3f;

        /// <summary>Degrees the upper arm is rolled out of the range of 0.70's poses that point the same way; 0 where it has too few.</summary>
        static float Roll(Arm a, List<Arm> own)
        {
            float low = 999f, high = -999f; int n = 0;
            foreach (var r in own)
            {
                if (V.Dot(r.Way, a.Way) < Near) continue;
                var q = Q.Normalize(a.Turn * Q.Inverse(OtherSide.Between(r.Way, a.Way) * r.Turn));
                float t = MathF.IEEERemainder(2f * MathF.Atan2(V.Dot(new V(q.X, q.Y, q.Z), a.Way), q.W) * 57.3f, 360f);
                low = Math.Min(low, t); high = Math.Max(high, t); n++;
            }
            return n < 10 || a.Flex < 15f || low <= 0f && high >= 0f ? 0f : low > 0f ? low : -high;
        }

        public static void Run(Action<bool, string> check, string assets)
        {
            var rigs = new List<Rig>(); var own = new List<Arm>();
            foreach (var moves in CaptainMoves.All("the limits of both arms"))
            {
                var g = new Rig { Moves = moves, S = moves.Skeleton }; g.Bind = g.World(g.Clip(0)); rigs.Add(g);
                using var json = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(assets, "StreamingAssets", "OpenVCO", $"offhand_pistol.{moves.Sex}{(moves.Modern ? ".new" : "")}.json")));
                var axis = json.RootElement.GetProperty("aim").GetProperty("axis");
                g.Barrel = V.Normalize(new V(axis[0].GetSingle(), axis[1].GetSingle(), axis[2].GetSingle()));
                var wrists = new List<float>(); var hinges = new List<V>();
                foreach (var clip in moves.Clips.Clips)
                {
                    var name = Regex.Match(clip.Name, @"^(standing|attacking|walking|running|wound|attack|skill)([2458])(_\d+)?$");
                    if (!name.Success || clip.StartFrame < 0 || clip.EndFrame >= g.S.Animation.FrameCount) continue;
                    for (int f = clip.StartFrame; f <= clip.EndFrame; f++)
                    {
                        var t = g.World(g.Clip(f));
                        var a = g.Of(t, false, out var hinge, out float wrist);
                        own.Add(a); wrists.Add(wrist); if (a.Flex > 15f) hinges.Add(hinge);
                        if (name.Groups[1].Value != "skill") own.Add(g.Of(t, true, out _, out _));
                    }
                }
                wrists.Sort(); g.Wrist = wrists[(int)(.99f * (wrists.Count - 1))];
                g.Hinge = V.Normalize(hinges.Aggregate(V.Zero, (x, y) => x + y));
                check(hinges.Max(h => Between(h, g.Hinge)) < 1f, $"{moves.File} 0.70 bends the elbow about one axis; its wrist goes to {g.Wrist:0} degrees");
            }
            foreach (var g in rigs)
            foreach (int main in new[] { 2, 4, 5, 8 })
            foreach (int second in new[] { 2, 4, 5, 8 })
            {
                var guard = g.Moves.Clips.Find(OtherSide.JointGuard(main));
                var layer = new PairGuard(g.S, guard);
                V Axis(int school, bool left)
                {
                    var v = school == 5 ? g.Barrel : new V(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z);
                    return left ? v : new V(v.X, -v.Y, v.Z);
                }
                for (int from = 0; from < PairGuard.Forms; from++)
                for (int to = 0; to < PairGuard.Forms; to++)
                foreach (float mix in from == to ? new[] { 0f } : new[] { .25f, .5f, .75f })
                {
                    var pose = g.Clip(guard.StartFrame); var root = g.S.Animation.RootPositions[guard.StartFrame] * g.S.RootScale;
                    layer.Lay(pose, ref root, 1f, 1f, from, to, mix, main, second, Axis(main, false), Axis(second, true));
                    var t = g.World(pose);
                    foreach (bool left in new[] { false, true })
                    {
                        int school = left ? second : main;
                        var a = g.Of(t, left, out var hinge, out float wrist);
                        float off = a.Flex > 15f ? Between(hinge, g.Hinge) : 0f, roll = Roll(a, own), edge = 0f;
                        if (school is 2 or 8 && from == to)
                        {
                            var hand = t[left ? 24 : 19]; var point = V.Normalize(V.Transform(Axis(school, left), hand)); var e = V.Transform(OtherSide.CuttingEdge(left), hand);
                            edge = Between(e - point * V.Dot(e, point), V.UnitZ - point * point.Z);
                        }
                        check(off < 2f && MathF.Abs(roll) < Spare && wrist < 58f && edge < Edge,
                            $"{g.Moves.File} guard {main} + {second} form {from} to {to} at {mix:0.00} {(left ? "left" : "right")} arm: elbow off its axis {off:0}, upper arm rolled past 0.70 {roll:0}, wrist {wrist:0}, edge off the enemy {edge:0}");
                    }
                }
                // the left hand alone, by turns with the right one
                bool cuts = second is 2 or 8, gun = second == 5;
                foreach (string name in OtherSide.Blows(g.Moves.Sex == "man", gun, cuts, g.Moves.Modern, !gun))
                {
                    var made = OtherSide.Of(g.S, g.Moves.Clips.Find(name), g.Moves.Clips.Find(OtherSide.GuardClip(main)), g.Moves.Modern, main == 5 ? 0f : .95f, out _, gun ? .65f : .95f, cuts, main);
                    if (made == null) continue;
                    int rolled = 0; float off = 0f, bent = 0f, most = 0f;
                    foreach (var turns in made.Turns)
                    {
                        var a = g.Of(g.World(turns), true, out var hinge, out float wrist);
                        if (a.Flex > 15f) off = Math.Max(off, Between(hinge, g.Hinge));
                        bent = Math.Max(bent, wrist);
                        float roll = MathF.Abs(Roll(a, own)); most = Math.Max(most, roll); if (roll > Spare) rolled++;
                    }
                    check(off < 2f && bent <= 66f && bent <= g.Wrist + 1f && rolled <= 2,
                        $"{g.Moves.File} {main} + {second}, {name} with the left hand: elbow off its axis {off:0}, wrist {bent:0} of {g.Wrist:0}, upper arm outside 0.70's range in {rolled} frames, by {most:0}");
                }
                foreach (int variant in new[] { 1, 2 })
                for (int form = 0; form < OtherSide.JointForms; form++)
                {
                    var made = OtherSide.Together(g.S, g.Moves.Clips.Find($"attack{main}_{variant}"), guard, g.Moves.Clips.Find($"attack{second}_1"), main, second, g.Barrel, out int hit, form);
                    if (made == null) continue;
                    foreach (bool left in new[] { false, true })
                    {
                        int rolled = 0; float off = 0f, bent = 0f, most = 0f;
                        for (int f = 0; f < made.Turns.Length; f++)
                        {
                            if (made.GuardShare(f) > .35f) continue;
                            var a = g.Of(g.World(made.Turns[f]), left, out var hinge, out float wrist);
                            if (a.Flex > 15f) off = Math.Max(off, Between(hinge, g.Hinge));
                            bent = Math.Max(bent, wrist);
                            float roll = MathF.Abs(Roll(a, own)); most = Math.Max(most, roll); if (roll > Spare) rolled++;
                        }
                        // 0.70 has few poses of an arm swung through; a picture or two may lie outside of them
                        check(off < 2f && bent <= 66f && bent <= g.Wrist + 1f && rolled <= 2,
                            $"{g.Moves.File} joint {main}_{variant} + {second} form {form} {(left ? "left" : "right")} arm: elbow off its axis {off:0}, wrist {bent:0} of {g.Wrist:0}, upper arm outside 0.70's range in {rolled} frames, by {most:0}");
                    }
                }
            }
        }
    }
}
