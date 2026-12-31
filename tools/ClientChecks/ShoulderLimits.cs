using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Animation;
using OpenVCO.World;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// Do the shoulders stay what 0.70's own clips do with them? For both arms, against the chest: where the upper arm points, how
    /// far the collar bone is turned, and how fast the upper arm swings. A left arm is measured as its mirror picture. The range is
    /// every frame of 0.70's clips with weapons in one hand and of its walking, running and flinching, on all four figures.
    /// </summary>
    static class ShoulderLimits
    {
        const int Bones = 26;
        public const float WayOff = 18f, CollarOff = 12f, TurnOff = 38f;

        sealed class Rig
        {
            public CaptainMoves Moves; public Skeleton S; public Q[] Bind; public V Barrel; public List<Q[]> Cocking = new List<Q[]>();
            public V At(Q[] t, int bone) { var p = V.Zero; for (int b = bone; b > 0 && S.Parents[b] >= 0; b = S.Parents[b]) p += V.Transform(S.Offsets[b], t[S.Parents[b]]); return p; }
            public List<V> Ways = new List<V>(); public List<Q> Collars = new List<Q>(), Uppers = new List<Q>();
            public Q[] Clip(int f) => Enumerable.Range(0, Bones).Select(b => Q.Normalize(S.Animation.Rotations[b][f])).ToArray();
            public Q[] World(Q[] l)
            {
                var t = new Q[Bones];
                for (int b = 0; b < Bones; b++) t[b] = b == 0 || S.Parents[b] < 0 ? l[b] : Q.Normalize(t[S.Parents[b]] * l[b]);
                return t;
            }
            public (V way, Q collar, Q upper) Of(Q[] t, bool left)
            {
                int c = left ? 21 : 16;
                var chest = Q.Inverse(t[14] * Q.Inverse(Bind[14]));
                Q Against(int b) { var q = chest * t[b] * Q.Inverse(Bind[b]); return left ? new Q(q.X, -q.Y, -q.Z, q.W) : q; }
                return (V.Transform(V.Normalize(V.Transform(S.Offsets[18], Bind[17])), Against(c + 1)), Against(c), Against(c + 1));
            }
            public (float way, float collar, float turn) Off(Q[] t, bool left, out V at, bool strict = true)
            {
                var a = Of(t, left); at = a.way;
                float way = 180f, collar = 180f, turn = 180f;
                foreach (var q in Uppers) turn = Math.Min(turn, Turned(q, a.upper));
                foreach (var v in Ways) way = Math.Min(way, Between(v, a.way));
                foreach (var q in Collars) collar = Math.Min(collar, Turned(q, a.collar));
                // an arm that only hangs is no strain, 0.70 just has few of them so far in
                if (a.way.Y < -.85f) way = MathF.Max(0f, way - 7f);
                // whatever some skill of 0.70 does: never straight back, never back at shoulder height
                float most = a.way.Y > -.25f ? .24f : .50f;
                if (strict && a.way.Z < -most) way = Math.Max(way, 90f + 100f * (-most - a.way.Z));
                return (way, collar, turn);
            }
        }
        static float Between(V a, V b) => MathF.Acos(Math.Clamp(V.Dot(V.Normalize(a), V.Normalize(b)), -1f, 1f)) * 57.3f;
        static float Turned(Q a, Q b) => 2f * MathF.Acos(Math.Min(1f, MathF.Abs(Q.Dot(a, b)))) * 57.3f;

        public static void Run(Action<bool, string> check, string assets)
        {
            var rigs = new List<Rig>();
            foreach (var moves in CaptainMoves.All("the shoulders"))
            {
                var g = new Rig { Moves = moves, S = moves.Skeleton }; g.Bind = g.World(g.Clip(0)); rigs.Add(g);
                using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, "StreamingAssets", "OpenVCO", $"offhand_pistol.{moves.Sex}{(moves.Modern ? ".new" : "")}.json")));
                var axis = json.RootElement.GetProperty("aim").GetProperty("axis");
                g.Barrel = V.Normalize(new V(axis[0].GetSingle(), axis[1].GetSingle(), axis[2].GetSingle()));
                foreach (var frame in json.RootElement.GetProperty("clips").GetProperty("reload").GetProperty("frames").EnumerateArray())
                    g.Cocking.Add(frame.EnumerateArray().Select(q => new Q(q[0].GetSingle(), q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle())).ToArray());
                float back = 0f, most = 0f;
                foreach (var clip in moves.Clips.Clips)
                {
                    if (!Regex.IsMatch(clip.Name, @"^(standing|attacking|walking|running|wound|attack|skill)([02458])?(_\d+)?$") || clip.StartFrame < 0 || clip.EndFrame >= g.S.Animation.FrameCount) continue;
                    for (int f = clip.StartFrame; f <= clip.EndFrame; f++)
                        foreach (bool left in new[] { false, true })
                        {
                            var a = g.Of(g.World(g.Clip(f)), left);
                            back = Math.Min(back, a.way.Z); most = Math.Max(most, Turned(a.collar, Q.Identity));
                            if (g.Ways.All(v => Between(v, a.way) > 3f)) g.Ways.Add(a.way);
                            if (g.Uppers.All(q => Turned(q, a.upper) > 5f)) g.Uppers.Add(a.upper);
                            if (g.Collars.All(q => Turned(q, a.collar) > 2f)) g.Collars.Add(a.collar);
                        }
                }
                Console.WriteLine($"shoulder {moves.File}: {g.Ways.Count} directions, {g.Collars.Count} collar poses, collar to {most:0} degrees, back to {back:0.00}");
            }
            string film = Environment.GetEnvironmentVariable("SHOULDER_FILM");
            foreach (var g in rigs)
            {
                void Say(string what, IEnumerable<Q[]> poses, bool right = true)
                {
                    int f = 0;
                    var twist = new float[2]; var when = new int[2];
                    var worst = new[] { (0f, 0f, 0, 0, V.Zero), (0f, 0f, 0, 0, V.Zero) };
                    foreach (var pose in poses)
                    {
                        var t = g.World(pose);
                        for (int s = 0; s < 2; s++)
                        {
                            var o = g.Off(t, s == 1, out var at);
                            if (o.way > worst[s].Item1) { worst[s].Item1 = o.way; worst[s].Item3 = f; worst[s].Item5 = at; }
                            if (o.turn > twist[s]) { twist[s] = o.turn; when[s] = f; }
                            if (o.collar > worst[s].Item2) { worst[s].Item2 = o.collar; worst[s].Item4 = f; }
                        }
                        f++;
                    }
                    for (int s = right ? 0 : 1; s < 2; s++)
                        check(worst[s].Item1 <= WayOff && worst[s].Item2 <= CollarOff && twist[s] <= TurnOff, $"{g.Moves.File} {what} {(s == 1 ? "left" : "right")} shoulder: upper arm {worst[s].Item1:0} degrees outside 0.70's directions (frame {worst[s].Item3}, {worst[s].Item5.X:0.00} {worst[s].Item5.Y:0.00} {worst[s].Item5.Z:0.00}), collar bone {worst[s].Item2:0} (frame {worst[s].Item4}), upper arm turned {twist[s]:0} (frame {when[s]})");
                }
                foreach (int main in new[] { 2, 4, 5, 8 })
                {
                    var guard = g.Moves.Clips.Find(OtherSide.JointGuard(main));
                    foreach (int second in new[] { 2, 4, 5, 8 })
                    {
                        var layer = new PairGuard(g.S, guard);
                        V Axis(int school, bool left)
                        {
                            var v = school == 5 ? g.Barrel : new V(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z);
                            return left ? v : new V(v.X, -v.Y, v.Z);
                        }
                        Q[] Laid(Q[] pose, float share, int form) { var root = V.Zero; layer.Lay(pose, ref root, 1f, share, form, form, 0f, main, second, Axis(main, false), Axis(second, true), 1f); return pose; }
                        for (int form = 0; form < PairGuard.Forms; form++) Say($"guard {main} + {second} form {form}", new[] { Laid(g.Clip(guard.StartFrame), 1f, form) });
                        // cocking the left pistol in the guard: at the height of the chest, the barrel beside the face and never at it
                        if (second == 5)
                        {
                            float beside = 9f, clip = 9f, near = 9f, out1 = 0f, high = -9f, aside = 0f; int when = 0;
                            var arm = new List<Q[]>();
                            foreach (var frame in g.Cocking)
                            {
                                var p = Laid(g.Clip(guard.StartFrame), 1f, 0); // the clip moves the whole arm, the hold makes no difference
                                for (int b = 22; b <= 24; b++) p[b] = frame[b - 21];
                                void Look(ref float least, bool made)
                                {
                                    var t = g.World(p); V head = g.At(t, 15), hand = g.At(t, 24), barrel = V.Transform(g.Barrel, t[24]);
                                    if (made) high = Math.Max(high, hand.Y - head.Y);
                                    for (int i = 0; i < 4; i++)
                                    {
                                        var at = hand + barrel * (.12f * i) - head;
                                        if (at.Y < -.10f) continue; // below the chin
                                        if (at.X < least) { least = at.X; if (made) when = arm.Count; }
                                        if (made) near = Math.Min(near, MathF.Sqrt(at.X * at.X + at.Z * at.Z));
                                    }
                                }
                                Look(ref clip, false);
                                var w = g.World(p); var shoulder = g.At(w, 22);
                                float need = PairGuard.Aside(g.At(w, 15), shoulder, g.At(w, 24) - shoulder, V.Transform(g.Barrel, w[24]));
                                aside += Math.Clamp(need - aside, -PairGuard.AsideSpeed / 30f, PairGuard.AsideSpeed / 30f); out1 = Math.Max(out1, aside);
                                p[22] = Q.Normalize(Q.Inverse(w[21]) * PairGuard.Out(aside) * w[21] * p[22]);
                                w = g.World(p);
                                p[23] = Q.Normalize(Q.Inverse(w[22]) * PairGuard.Down(aside, V.Transform(g.S.Offsets[23], w[22]), V.Transform(g.S.Offsets[24], w[23])) * w[22] * p[23]);
                                ShoulderRange.Keep(g.S, p, true, 1f, 60f);
                                Look(ref beside, true);
                                arm.Add(p);
                            }
                            Say($"cocking with {main}", arm, false);
                            var ups = arm.Select(p => V.Normalize(V.Transform(g.S.Offsets[23], g.World(p)[22]))).ToList();
                            check(near >= .17f && beside >= .12f, $"{g.Moves.File} cocking with {main}: barrel {(beside > 8f ? "below the chin" : $"{beside * 100:0} cm beside the middle of the face (frame {when})")}, nearest {(near > 8f ? "-" : $"{near * 100:0} cm")} from the head's axis; the clip alone {(clip > 8f ? "below" : $"{clip * 100:0} cm")}; room asked {out1:0}, hand {high * 100:0} cm to the head at its highest, upper arm {ups.Max(a => a.Y):0.00} up, {ups.Min(a => a.Z):0.00} back, {ups.Max(a => a.X):0.00} out");
                        }
                        foreach (int variant in Enumerable.Range(1, 8).Where(n => g.Moves.Clips.Find($"attack{main}_{n}") != null && (main == 8 || main != 5)|| n < 3))
                        {
                            var clip = g.Moves.Clips.Find($"attack{main}_{variant}");
                            var one = main == 8 ? OtherSide.AxeStroke(g.S, clip, guard) : null;
                            for (int form = 0; form < PairGuard.Forms; form++)
                            {
                                var poses = (one != null ? one.Turns.Select(x => (Q[])x.Clone()) : Enumerable.Range(clip.StartFrame, clip.EndFrame - clip.StartFrame + 1).Select(g.Clip)).Select(p => Laid(p, 0f, form)).ToList();
                                Say($"right blow {main}_{variant}, {second} in the guard {form}", poses, one != null);
                                if (second != 5) continue;
                                // the quiet pistol arm: whatever the chest does, the elbow stays well below the shoulder and not behind it
                                var arms = poses.Select(p => V.Normalize(V.Transform(g.S.Offsets[23], g.World(p)[22]))).ToList();
                                // 0.70's deep lunges with sword and falchion bow and turn him further, the newer falchion's sixth blow most of all
                                float down = main is 5 or 8 ? .80f : .60f, behind = main is 5 or 8 ? .35f : main == 2 && variant == 6 && g.Moves.Modern ? .70f : .45f;
                                check(arms.All(a => a.Y <= -down && a.Z >= -behind), $"{g.Moves.File} right blow {main}_{variant}, pistol in the guard {form}: the left upper arm hangs, at most {arms.Max(a => a.Y):0.00} up and {arms.Min(a => a.Z):0.00} back");
                            }
                            for (int form = 0; form < OtherSide.JointForms; form++)
                            {
                                var made = OtherSide.Together(g.S, clip, guard, g.Moves.Clips.Find($"attack{second}_1"), main, second, g.Barrel, out _, form);
                                if (made != null && form < 3 && second == 8 && variant == 1 && main is 4 or 5 or 8) Console.WriteLine($"yaw {g.Moves.File} {main}+{second} form {form}: " + string.Join(" ", made.Turns.Select(x => { var c = V.Transform(V.UnitZ, g.World(x)[14] * Q.Inverse(g.Bind[14])); return $"{MathF.Atan2(c.X, c.Z) * 57.3f:0}/{MathF.Asin(-c.Y) * 57.3f:0}"; })));
                                if (made != null) Say($"joint {main}_{variant} + {second} form {form}", made.Turns);
                            }
                        }
                        bool cuts = second is 2 or 8, gun = second == 5;
                        foreach (string name in OtherSide.Blows(g.Moves.Sex == "man", gun, cuts, g.Moves.Modern, !gun))
                        {
                            var made = OtherSide.Of(g.S, g.Moves.Clips.Find(name), g.Moves.Clips.Find(OtherSide.GuardClip(main)), g.Moves.Modern, main == 5 ? 0f : .95f, out _, gun ? .65f : .95f, cuts, main);
                            if (made != null) Say($"left blow {name} with {main} + {second}", made.Turns);
                        }
                    }
                }
            }
            // a film of the test player: the finished pose of every picture (bones.tsv)
            if (!string.IsNullOrEmpty(film)) foreach (var folder in film.Split(';'))
            {
                var g = rigs.First(r => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder), "^f_[qx]" + (r.Moves.Sex == "man" ? "m" : "w") + (r.Moves.Modern ? "n" : "u")));
                var last = new V[2];
                foreach (var line in File.ReadLines(Path.Combine(folder, "bones.tsv")))
                {
                    var c = line.Split('\t'); var n = c[3].Split(' ').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    var t = g.World(Enumerable.Range(0, Bones).Select(b => new Q(n[b * 4], n[b * 4 + 1], n[b * 4 + 2], n[b * 4 + 3])).ToArray());
                    string text = c[0] + "\t" + c[1] + "\t" + c[2];
                    for (int s = 0; s < 2; s++) { var o = g.Off(t, s == 1, out var at); text += $"\t{(s == 1 ? "L" : "R")} way {o.way:0} turn {o.turn:0} collar {o.collar:0} speed {(last[s] == V.Zero ? 0 : Between(last[s], at)):0} at {at.X:0.00} {at.Y:0.00} {at.Z:0.00}"; last[s] = at; }
                    Console.WriteLine("film " + Path.GetFileName(folder) + "\t" + text);
                }
            }
        }
    }
}
