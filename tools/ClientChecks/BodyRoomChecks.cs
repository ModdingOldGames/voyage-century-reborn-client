using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.World;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace OpenVCO.ClientChecks
{
    /// <summary>No forearm, hand or pistol in the body (BodyRoom): all garments of 0.70 on all four figures, a very full made-up chest, and with
    /// PACK_SHAPES the torsos of the character packs (a folder of files made from the packs outside the repository).</summary>
    static class BodyRoomChecks
    {
        const int Bones = 26;
        sealed class Body { public string Name; public BodyRoom Room; public bool Pack; }

        public static void Run(Action<bool, string> check, string assets)
        {
            string install = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH"), shapes = Environment.GetEnvironmentVariable("PACK_SHAPES");
            var all = CaptainMoves.All("the room before the body");
            if (all.Count == 0) return;
            string bodies = Path.Combine(install, "resource", "MODELS", "object", "actor", "body");
            var limits = ShoulderLimits.Measures(assets);
            foreach (var moves in all)
            {
                var s = moves.Skeleton;
                string file = Path.Combine(assets, "StreamingAssets", "OpenVCO", $"offhand_pistol.{moves.Sex}{(moves.Modern ? ".new" : "")}.json");
                using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
                var axis = json.RootElement.GetProperty("aim").GetProperty("axis");
                V left = V.Normalize(new V(axis[0].GetSingle(), axis[1].GetSingle(), axis[2].GetSingle())), right = new V(left.X, -left.Y, left.Z);
                var cocking = json.RootElement.GetProperty("clips").GetProperty("reload").GetProperty("frames").EnumerateArray()
                    .Select(f => f.EnumerateArray().Select(q => new Q(q[0].GetSingle(), q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle())).ToArray()).ToList();
                Q[] Clip(int f) => Enumerable.Range(0, Bones).Select(b => Q.Normalize(s.Animation.Rotations[b][f])).ToArray();
                Q World(Q[] l, int bone) { var q = Q.Identity; for (int i = bone; i >= 0; i = s.Parents[i]) { q = l[i] * q; if (i == 0) break; } return q; }
                IEnumerable<int> Frames(string name, int step = 1) { var c = moves.Clips.Find(name); if (c == null) yield break; for (int f = c.StartFrame; f <= c.EndFrame; f += step) yield return f; }

                // ---- the poses
                var poses = new List<(string what, bool left, bool one, Q[] pose)>();
                var guard = moves.Clips.Find(OtherSide.JointGuard(5));
                var layer = new PairGuard(s, guard);
                void Both(string what, Q[] p) { poses.Add((what, false, false, p)); poses.Add((what, true, false, p)); }
                foreach (string clip in new[] { "standing5", "attacking5" })
                    for (int form = 0; form < PairGuard.Forms; form++)
                        foreach (int f in Frames(clip, 6))
                        {
                            var p = Clip(f); var root = V.Zero;
                            layer.Lay(p, ref root, f * .21f, 1f, form, form, 1f, 5, 5, right, left);
                            Both($"{(clip[0] == 's' ? "standing" : "fighting")} two", p);
                        }
                // two pistols outside a fight: 0.70's plain standing clip, only the arms are ours
                {
                    float low = 90f, legs = 0f, lean = 0f, turnedOut = 0f, hip = 0f, way = 0f, turn = 0f, wrung = 0f, wring = 0f, near = 9f, high = -9f, deep = 9f, out1 = -9f, hang = 0f, wrist = 0f, jump = 0f;
                    V At(Q[] p, int bone) { var at = V.Zero; for (int b = bone; b > 0 && s.Parents[b] >= 0; b = s.Parents[b]) at += V.Transform(s.Offsets[b], World(p, s.Parents[b])); return at; }
                    Q Collar(Q[] p, int arm) => Q.Inverse(World(p, arm - 1)) * World(p, arm);
                    // how far an upper arm is turned about itself from the plain standing clip
                    float Twist(Q[] p, Q[] plain, int arm)
                    {
                        V own = V.Normalize(s.Offsets[arm + 1]); var q = Q.Inverse(Collar(plain, arm)) * Collar(p, arm);
                        float d = V.Dot(new V(q.X, q.Y, q.Z), own); return 2f * MathF.Atan2(MathF.Abs(d), MathF.Abs(q.W)) * 57.3f;
                    }
                    float Chest(Q[] p) { var ears = At(p, 22) - At(p, 17); return MathF.Atan2(ears.Z, ears.X) * 57.3f; }
                    float Back(Q[] p) { var t = At(p, 14) - At(p, 2); return MathF.Atan2(t.Z, t.Y) * 57.3f; }
                    for (int form = 0; form < PairGuard.Forms; form++)
                        foreach (int f in Frames("standing0", 6))
                        {
                            var plain = Clip(f); var p = Clip(f); var root = V.Zero;
                            layer.Lay(p, ref root, f * .21f, 1f, form, form, 1f, 5, 5, right, left, calm: 1f);
                            Both("calm two", p);
                            var fight = Clip(guard.StartFrame); var ground = V.Zero; layer.Lay(fight, ref ground, f * .21f, 1f, form, form, 1f, 5, 5, right, left);
                            for (int b = 0; b < 12; b++) legs = Math.Max(legs, Angle(p[b] * Q.Inverse(plain[b])));
                            hip = Math.Max(hip, root.Length()); lean = Math.Max(lean, MathF.Abs(Back(p) - Back(plain))); turnedOut = Math.Max(turnedOut, MathF.Abs(Chest(p)) - MathF.Abs(Chest(plain)));
                            for (int h = 0; h < 2; h++)
                            {
                                int a = 17 + 5 * h; V hand = At(p, a + 2) - At(p, 15), barrel = V.Transform(h == 0 ? right : left, World(p, a + 2)), upper = V.Normalize(At(p, a + 1) - At(p, a));
                                low = Math.Min(low, MathF.Asin(Math.Clamp(barrel.Y, -1f, 1f)) * 57.3f);
                                high = Math.Max(high, hand.Y); deep = Math.Min(deep, hand.Y); hang = Math.Max(hang, MathF.Acos(Math.Clamp(-upper.Y, -1f, 1f)) * 57.3f);
                                out1 = Math.Max(out1, MathF.Abs(hand.X) - MathF.Abs((At(p, a) - At(p, 15)).X));
                                for (int i = 0; i < 10; i++) { var at = hand + barrel * (.05f * i); if (at.Y > -.12f) near = Math.Min(near, MathF.Sqrt(at.X * at.X + at.Z * at.Z)); }
                                var o = limits[moves.File](p, h == 1); way = Math.Max(way, o.way); turn = Math.Max(turn, o.turn);
                                wrung = Math.Max(wrung, Twist(p, plain, a)); wring = Math.Max(wring, Twist(fight, plain, a));
                            }
                        }
                    // into the fight and out of it over the same clip
                    Q[] prior = null;
                    for (int i = 0; i <= 18; i++) { var p = Clip(Frames("standing0").First()); var root = V.Zero; layer.Lay(p, ref root, 1f + i / 60f, 1f, 1, 1, 1f, 5, 5, right, left, calm: 1f - i / 18f); if (prior != null) for (int b = 0; b < Bones; b++) jump = Math.Max(jump, Angle(World(p, b) * Q.Inverse(World(prior, b)))); prior = p; }
                    check(low >= 55f && legs <= .5f && hip <= .002f && lean <= 3f && turnedOut <= 2f && near >= .17f && high <= -.12f && deep >= -.36f && out1 <= .14f && hang <= 25f && way <= ShoulderLimits.WayOff && turn <= ShoulderLimits.TurnOff && wrung < wring && jump <= 12f,
                        $"{moves.File} two pistols at rest: barrels at least {low:0} degrees up, legs {legs:0.0} and back {lean:0.0} degrees from 0.70's plain standing, chest turned aside {turnedOut:0} more, hips moved {hip * 1000:0} mm, hands {deep * 100:0}..{high * 100:0} cm to the head and {out1 * 100:0} cm outside the shoulder, barrel {near * 100:0} cm from the head's axis, upper arm {hang:0} degrees from hanging, shoulder {way:0} / {turn:0} off, upper arm turned about itself {wrung:0} (in the fight {wring:0}), into the fight {jump:0.0} degrees a frame of 1/60");
                }
                foreach (string clip in new[] { "walking5", "running5" })
                    for (int form = 0; form < PairGuard.Forms; form++)
                        foreach (int f in Frames(clip))
                        {
                            var p = Clip(f);
                            layer.Carry(p, f / 30f, 1f, 1f, form, form, 1f, right, left);
                            Both(clip[0] == 'w' ? "walking two" : "running two", p);
                        }
                float aside = 0f;
                foreach (var frame in cocking) { var p = Clip(guard.StartFrame); var root = V.Zero; layer.Lay(p, ref root, 1f, 1f, 0, 0, 1f, 5, 5, right, left); for (int b = 22; b <= 24; b++) p[b] = frame[b - 21]; V At(int bone) { var at = V.Zero; for (int b = bone; b > 0 && s.Parents[b] >= 0; b = s.Parents[b]) at += V.Transform(s.Offsets[b], World(p, s.Parents[b])); return at; }
                    var shoulder = At(22); aside += Math.Clamp(PairGuard.Aside(At(15), shoulder, At(24) - shoulder, V.Transform(left, World(p, 24))) - aside, -PairGuard.AsideSpeed / 30f, PairGuard.AsideSpeed / 30f);
                    p[22] = Q.Normalize(Q.Inverse(World(p, 21)) * PairGuard.Out(aside) * World(p, 21) * p[22]);
                    p[23] = Q.Normalize(Q.Inverse(World(p, 22)) * PairGuard.Down(aside, V.Transform(s.Offsets[23], World(p, 22)), V.Transform(s.Offsets[24], World(p, 23))) * World(p, 22) * p[23]);
                    ShoulderRange.Keep(s, p, true, 1f, 60f); poses.Add(("cocking two", true, false, p)); }
                foreach (int v in new[] { 1, 2 }) foreach (int f in Frames("attack5_" + v)) { var p = Clip(f); var root = V.Zero; layer.Lay(p, ref root, 1f, 0f, 0, 0, 1f, 5, 5, right, left, 1f); Both("shot right", p); }
                foreach (string name in OtherSide.Blows(moves.Sex == "man", true, false, moves.Modern, false))
                {
                    var made = OtherSide.Of(s, moves.Clips.Find(name), moves.Clips.Find(OtherSide.GuardClip(5)), moves.Modern, 0f, out _, .65f, false, 5);
                    if (made != null) foreach (var p in made.Turns) Both("shot left", (Q[])p.Clone());
                }
                for (int form = 0; form < OtherSide.JointForms; form++)
                {
                    var made = OtherSide.Together(s, moves.Clips.Find("attack5_1"), guard, moves.Clips.Find("attack5_1"), 5, 5, left, out _, form);
                    if (made != null) foreach (var p in made.Turns) Both("shot both", (Q[])p.Clone());
                }
                var newer = all.First(m => m.Modern && m.Sex == moves.Sex);
                var up = new PistolUp(s, newer.Skeleton.Animation, newer.Clips.Find(PistolUp.Clip).StartFrame);
                foreach (int f in Frames("standing5", 6)) { var p = Clip(f); up.Lay(p, 1f); poses.Add(("standing one", false, true, p)); poses.Add(("standing one, other hand", true, true, p)); }
                foreach (int f in Frames("attacking5", 6)) { var p = Clip(f); poses.Add(("fighting one", false, true, p)); poses.Add(("fighting one, other hand", true, true, p)); }
                foreach (int f in Frames("walking5")) { var p = Clip(f); up.Lay(p, 1f, 1f); poses.Add(("walking one", false, true, p)); poses.Add(("walking one, other hand", true, true, p)); }
                bool ownRun = PistolUp.Upright(s, moves.Clips.Find("running5"), right);
                check(ownRun == (moves.Modern && moves.Sex == "man"), $"{moves.File} only the newer male run has one pistol upright by itself");
                foreach (int f in Frames("running5")) { var p = Clip(f); if (!ownRun) up.Lay(p, 1f, 1f); poses.Add(("running one", false, true, p)); poses.Add(("running one, other hand", true, true, p)); }
                foreach (int v in new[] { 1, 2 }) foreach (int f in Frames("attack5_" + v, 2)) poses.Add(("shot one", false, true, Clip(f)));

                // on his way: upright all the time, legs, hips and back the clip's own, and near the hold he stands with
                V Hand(Q[] p, int bone) { var at = V.Zero; for (int b = bone; b > 0 && s.Parents[b] >= 0; b = s.Parents[b]) at += V.Transform(s.Offsets[b], World(p, s.Parents[b])); return at; }
                foreach (string clip in new[] { "walking5", "running5" })
                    for (int form = -1; form < PairGuard.Forms; form++)
                    {
                        if (form < 0 && clip == "running5" && PistolUp.Upright(s, moves.Clips.Find(clip), right)) continue;
                        float low = 90f, far = 0f, fast = 0f, own = 0f, way = 0f, turn = 0f, apart = 0f, sway = 0f; bool legs = true;
                        var stood = new V[2]; var last = new V[2]; var then = new V[2]; var box = new[] { new V(9f), new V(-9f), new V(9f), new V(-9f) };
                        var still = Clip(Frames("standing5").First()); var ground = V.Zero;
                        if (form < 0) new PistolUp(s, all.First(m => m.Modern && m.Sex == moves.Sex).Skeleton.Animation, all.First(m => m.Modern && m.Sex == moves.Sex).Clips.Find(PistolUp.Clip).StartFrame).Lay(still, 1f);
                        else layer.Lay(still, ref ground, 1f, 1f, form, form, 1f, 5, 5, right, left);
                        for (int h = 0; h < 2; h++) stood[h] = Hand(still, 19 + 5 * h) - Hand(still, 15);
                        var mover = new PistolUp(s, all.First(m => m.Modern && m.Sex == moves.Sex).Skeleton.Animation, all.First(m => m.Modern && m.Sex == moves.Sex).Clips.Find(PistolUp.Clip).StartFrame);
                        foreach (int f in Frames(clip))
                        {
                            var was = Clip(f); var p = Clip(f);
                            if (form < 0) mover.Lay(p, 1f, 1f); else layer.Carry(p, f / 30f, 1f, 1f, form, form, 1f, right, left);
                            for (int b = 0; b < (form < 0 ? 12 : 16); b++) legs &= p[b] == was[b];
                            for (int h = 0; h < 2; h++)
                            {
                                if (form >= 0 || h == 0) low = Math.Min(low, MathF.Asin(Math.Clamp(V.Transform(h == 0 ? right : left, World(p, 19 + 5 * h)).Y, -1f, 1f)) * 57.3f);
                                var at = Hand(p, 19 + 5 * h) - Hand(p, 15);
                                far = Math.Max(far, (at - stood[h]).Length());
                                if (last[h] != V.Zero) fast = Math.Max(fast, (at - last[h]).Length());
                                var hung = Hand(was, 19 + 5 * h) - Hand(was, 15); if (then[h] != V.Zero) own = Math.Max(own, (hung - then[h]).Length()); then[h] = hung;
                                last[h] = at; box[2 * h] = V.Min(box[2 * h], at); box[2 * h + 1] = V.Max(box[2 * h + 1], at);
                                var o = limits[moves.File](p, h == 1); way = Math.Max(way, o.way); turn = Math.Max(turn, o.turn);
                            }
                            if (form < 0) apart = Math.Max(apart, (Hand(p, 19) - Hand(p, 24)).Length());
                        }
                        sway = Math.Max((box[1] - box[0]).Length(), (box[3] - box[2]).Length());
                        check(low >= 50f && legs && far <= .22f && fast <= Math.Max(.06f, own) && apart <= .20f && PistolCup.Share(apart) == 1f && way <= ShoulderLimits.WayOff && turn <= ShoulderLimits.TurnOff && sway >= .01f,
                            $"{moves.File} {clip} with {(form < 0 ? "one pistol" : "two pistols, form " + form)}: muzzle at least {low:0} degrees up, legs and hips {(legs ? "as in 0.70" : "CHANGED")}, hands at most {far * 100:0} cm from where he stands with them, sway {sway * 100:0.0} cm, {fast * 100:0.0} cm a frame (0.70: {own * 100:0.0}){(form < 0 ? $", hands {apart * 100:0} cm apart (a character pack keeps both at the pistol)" : "")}, shoulder {way:0} / {turn:0} degrees off");
                    }

                // how 0.70 itself carries one pistol, and the other single weapons, on its way
                foreach (string name in new[] { "standing", "walking", "running", "attacking" })
                    foreach (int set in new[] { 5, 4, 2, 8, 6, 1, 0 })
                    {
                        var fs = Frames(name + set).ToList(); if (fs.Count == 0) { Console.WriteLine($"body gait {moves.File} {name}{set}: none"); continue; }
                        var look = fs.Select(f =>
                        {
                            var p = Clip(f); var t = Enumerable.Range(0, Bones).Select(b => World(p, b)).ToArray();
                            V At(int bone) { var at = V.Zero; for (int b = bone; b > 0 && s.Parents[b] >= 0; b = s.Parents[b]) at += V.Transform(s.Offsets[b], t[s.Parents[b]]); return at; }
                            int hand = set is 6 or 1 ? 24 : 19; var v = set == 5 ? right : set == 6 ? left : hand == 24 ? new V(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z) : OtherSide.Blade;
                            return (up: MathF.Asin(Math.Clamp(V.Transform(v, t[hand]).Y, -1f, 1f)) * 57.3f, high: (At(hand) - At(15)).Y * 100f, apart: (At(19) - At(24)).Length() * 100f);
                        }).ToList();
                        Console.WriteLine($"body gait {moves.File} {name}{set}: weapon {look.Min(l => l.up):0}..{look.Max(l => l.up):0} degrees up, hand {look.Min(l => l.high):0}..{look.Max(l => l.high):0} cm to the head, hands {look.Min(l => l.apart):0}..{look.Max(l => l.apart):0} cm apart");
                    }

                // ---- the bodies
                var arms = BodyRoom.Rest(s);
                var rooms = new List<Body>();
                foreach (string path in Directory.GetFiles(bodies, "340*.GM"))
                {
                    if (!int.TryParse(Path.GetFileNameWithoutExtension(path), out int id) || id % 2 == (moves.Sex == "man" ? 0 : 1)) continue;
                    var gm = GmModel.Load(path);
                    var corners = new List<V>();
                    foreach (var o in gm.Objects)
                    {
                        var buffer = gm.Buffers[o.BufferIndex];
                        if (!buffer.IsSkinned) continue;
                        bool On(int v) => BodyRoom.Torso(buffer.BoneIndices[v * 4 + (buffer.BlendWeights[v] >= .5f ? 0 : 1)]);
                        foreach (var (a, b, c) in gm.ObjectTriangles(o)) if (On(a) && On(b) && On(c)) { corners.Add(buffer.Positions[a]); corners.Add(buffer.Positions[b]); corners.Add(buffer.Positions[c]); }
                    }
                    if (corners.Count > 0) rooms.Add(new Body { Name = id.ToString(), Room = new BodyRoom(s, s.Parents[16], new BodyRoom.Map(corners, arms), arms) });
                }
                // a made-up chest much fuller than any garment of 0.70, so that the rule is tried without a pack
                {
                    var gm = GmModel.Load(Path.Combine(bodies, moves.Sex == "woman" ? "3403002.GM" : "3401001.GM")); var corners = new List<V>();
                    float shoulder = arms[0].Shoulder.Y;
                    // and narrow shoulders with it
                    var narrow = arms.Select(a => { var by = new V(-.45f * a.Shoulder.X, 0f, 0f); return new BodyRoom.Arm { Collar = a.Collar + by, Shoulder = a.Shoulder + by, Elbow = a.Elbow + by, Wrist = a.Wrist + by }; }).ToArray();
                    V Full(V p) { float y = (p.Y - (shoulder - .15f)) / .16f, x = (MathF.Abs(p.X) - .09f) / .10f; return p.Z <= 0f ? p : p + new V(0f, 0f, .17f * MathF.Exp(-y * y - x * x)); }
                    foreach (var o in gm.Objects) { var b = gm.Buffers[o.BufferIndex]; if (!b.IsSkinned) continue; bool On(int v) => BodyRoom.Torso(b.BoneIndices[v * 4 + (b.BlendWeights[v] >= .5f ? 0 : 1)]); foreach (var (i, j, k) in gm.ObjectTriangles(o)) if (On(i) && On(j) && On(k)) { corners.Add(Full(b.Positions[i])); corners.Add(Full(b.Positions[j])); corners.Add(Full(b.Positions[k])); } }
                    rooms.Add(new Body { Name = "full", Pack = true, Room = new BodyRoom(s, s.Parents[16], new BodyRoom.Map(corners, narrow), narrow) });
                }
                if (moves.Sex == "woman" && shapes != null)
                    foreach (string path in Directory.GetFiles(shapes, "*.bin"))
                    {
                        var v = MemoryMarshal.Cast<byte, V>(File.ReadAllBytes(path)).ToArray();
                        var own = new[] { 0, 4 }.Select(i => new BodyRoom.Arm { Collar = v[i], Shoulder = v[i + 1], Elbow = v[i + 2], Wrist = v[i + 3] }).ToArray();
                        rooms.Add(new Body { Name = Path.GetFileNameWithoutExtension(path), Pack = true, Room = new BodyRoom(s, 13, new BodyRoom.Map(v.Skip(8).ToArray(), own), own) });
                    }

                if (moves.Sex == "woman")
                    check(poses.Any(p => p.what is "fighting two" or "running two" && rooms.First(x => x.Name == "full").Room.Deep(s, p.pose, p.left, p.left ? left : right) > .02f), $"{moves.File} the made-up chest reaches into an arm in the guard or on the run, so the rule is tried");

                // ---- measured
                string[] parts = { "forearm", "hand", "pistol" };
                foreach (var kind in new[] { "0.70", "full", "packs" })
                {
                    var some = rooms.Where(r => kind == "0.70" ? !r.Pack : r.Pack && r.Name == "full" == (kind == "full")).ToList();
                    if (some.Count == 0) continue;
                    foreach (var group in poses.GroupBy(p => (p.what, p.left)))
                    {
                        float[] was = { -9f, -9f, -9f }, now = { -9f, -9f, -9f };
                        float most = 0f, aim = 0f, jump = 0f; var met = new HashSet<string>(); string worst = "", worstAfter = ""; float w0 = -9f, w1 = -9f; int touched = 0, n = 0; float way = 0f, turned = 0f, wayWas = 0f, turnWas = 0f;
                        foreach (var body in some)
                        {
                            Q before = Q.Identity; bool first = true;
                            foreach (var (_, isLeft, one, pose) in group)
                            {
                                var gun = one && isLeft ? V.Zero : isLeft ? left : right; int c = isLeft ? 22 : 17;
                                n++;
                                float deep = -9f;
                                for (int k = 0; k < (gun == V.Zero ? 2 : 3); k++) { float d = body.Room.Deep(s, pose, isLeft, gun, k); was[k] = Math.Max(was[k], d); deep = Math.Max(deep, d); }
                                if (deep > w0) { w0 = deep; worst = body.Name; }
                                if (deep > BodyRoom.Touch) { touched++; met.Add(body.Name); }
                                var p = (Q[])pose.Clone();
                                body.Room.Clear(s, p, isLeft, gun, 1f, float.NaN, group.Key.what.StartsWith("shot") ? 12f : BodyRoom.Most);
                                if (deep <= BodyRoom.Touch) { if (!p.SequenceEqual(pose)) check(false, $"{moves.File} {group.Key.what} {body.Name}: an arm that touches nothing stays"); }
                                else if (!group.Key.what.StartsWith("shot"))
                                {
                                    var o = limits[moves.File](p, isLeft); var b0 = limits[moves.File](pose, isLeft);
                                    way = Math.Max(way, o.way); turned = Math.Max(turned, o.turn); wayWas = Math.Max(wayWas, b0.way); turnWas = Math.Max(turnWas, b0.turn);
                                }
                                deep = -9f;
                                for (int k = 0; k < (gun == V.Zero ? 2 : 3); k++) { float d = body.Room.Deep(s, p, isLeft, gun, k); now[k] = Math.Max(now[k], d); deep = Math.Max(deep, d); }
                                if (deep > w1) { w1 = deep; worstAfter = body.Name; }
                                var q = World(p, c) * Q.Inverse(World(pose, c));
                                most = Math.Max(most, Angle(q));
                                if (gun != V.Zero) aim = Math.Max(aim, MathF.Acos(Math.Clamp(V.Dot(V.Transform(gun, World(p, c + 2)), V.Transform(gun, World(pose, c + 2))), -1f, 1f)) * 57.3f);
                                if (!first) jump = Math.Max(jump, Angle(q * Q.Inverse(before)));
                                before = q; first = false;
                            }
                        }
                        string Cm(float[] d) => string.Join(" ", d.Select((x, k) => x < -.5f ? "" : $"{parts[k]} {x * 100:0.0}"));
                        bool shot = group.Key.what.StartsWith("shot");
                        check(shot ? aim <= 2f : w1 <= (kind == "0.70" ? .01f : .025f) && aim <= 1f && way <= Math.Max(ShoulderLimits.WayOff, wayWas) && turned <= Math.Max(ShoulderLimits.TurnOff, turnWas),
                            $"{moves.File} {kind} {group.Key.what} {(group.Key.left ? "left" : "right")}: {met.Count} of {some.Count} bodies met, {Math.Max(0f, w0) * 100:0.0} cm deep before, {Math.Max(0f, w1) * 100:0.0} now, weapon {aim:0.0} degrees off its way, shoulder {way:0} / {turned:0} degrees off (before {wayWas:0} / {turnWas:0})");
                        Console.WriteLine($"body {moves.File} {kind} {group.Key.what} {(group.Key.left ? "left" : "right")}: {met.Count}/{some.Count} bodies, {100 * touched / Math.Max(1, n)}% of poses; deepest cm {Cm(was)} ({worst}) -> {Cm(now)} ({worstAfter}); arm turned to {most:0}, weapon off {aim:0.0}, step {jump:0}");
                    }
                }
            }
        }
        static float Angle(Q q) => 2f * MathF.Acos(Math.Min(1f, MathF.Abs(q.W))) * 57.3f;
    }
}
