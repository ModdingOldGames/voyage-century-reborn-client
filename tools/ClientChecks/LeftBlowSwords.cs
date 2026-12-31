using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenVCO.World;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace OpenVCO.ClientChecks
{
    static partial class LeftBlowChecks
    {
        static void CheckDraws(Action<bool, string> check, string assets)
        {
            check(DrawStroke.CarrySet(2, true) == 9 && DrawStroke.CarrySet(4, true) == 11 &&
                  DrawStroke.CarrySet(2, false) == 2 && DrawStroke.CarrySet(4, false) == 4 &&
                  DrawStroke.CarrySet(1, true) == 1 && DrawStroke.CarrySet(6, true) == 6,
                  "Only two-handed long blades and great swords change carrying stance");
            foreach (int hz in new[] { 24, 30, 60, 120, 144 })
            {
                float last = 0f;
                bool smooth = true;
                for (int tick = 1; tick <= hz; tick++)
                {
                    float time = DrawStroke.ReturnTime((float)tick / hz);
                    float rate = (time - last) * hz;
                    smooth &= rate >= .5999f && rate <= 1.0001f;
                    last = time;
                }
                check(smooth && Math.Abs(last - .92f) < 1e-5f &&
                      Math.Abs(DrawStroke.ReturnTime(.15f) - .09f) < 1e-5f,
                      $"Wide guard eases into the normal belt slide at {hz} Hz");
            }
            check(DrawStroke.StockTilt(0f) == 0f && DrawStroke.StockTilt(.75f) > 15f &&
                  DrawStroke.StockTilt(1.5f) == 16f && DrawStroke.StockTilt(3.5f) == 0f &&
                  DrawStroke.StockTilt(9f) == 0f,
                  "Stock clears the striding thigh only during the shoulder turn");
            foreach (float tail in new[] { .086f, .101f, .203f, .249f, .269f, .276f, .302f, .446f, .650f })
            foreach (float separation in new[] { -.05f, .054f, .11f, .168f, .278f })
            {
                var grip = DrawStroke.HiltDistance(tail, separation);
                check(grip >= .078f && grip <= tail && grip <= .16f &&
                      (tail < .118f || grip <= tail - .04f) &&
                      (separation != .11f || tail < .15f || grip == separation),
                      $"Supporting hand stays on a {tail:0.000} m handle from {separation:0.000} m spacing");
            }
            foreach (int set in new[] { 0, 1, 2, 4, 5, 6, 9, 11 })
            foreach (string state in new[] { "standing", "walking", "running", "attacking", "wound", "attack", "skill" })
                check(DrawStroke.HiltGuard(state + set) ==
                      (set is 9 or 11 && state is "standing" or "walking" or "running" or "attacking"),
                      $"Second hand on the pommel only in a two-handed carrying stance, {state}{set}");
            check(DrawStroke.Travelling("jump4_2") && DrawStroke.Travelling("Swimming0") &&
                  !DrawStroke.Travelling("run4") && !DrawStroke.Travelling(null), "Jump and swim release both arms, running leaves them free to draw");
            foreach (bool woman in new[] { false, true })
            foreach (bool modern in new[] { false, true })
            foreach (bool chair in new[] { false, true })
            foreach (bool pistol in new[] { false, true })
            foreach (bool drawing in new[] { false, true })
            {
                (V Right, V Left, V Wrist) At(float frame) =>
                    DrawStroke.PairArc(woman, modern, chair, pistol, drawing, frame);
                bool smooth = At(0) == default && At(drawing ? 5 : 9) == default && At(20) == default;
                float largest = 0f;
                for (int i = 1; i <= 80; i++)
                {
                    var p = At((i - 1) * .25f);
                    var q = At(i * .25f);
                    float step = Math.Max(V.Distance(p.Right, q.Right), V.Distance(p.Left, q.Left));
                    largest = Math.Max(largest, Math.Max(q.Left.Length(), q.Right.Length()));
                    smooth &= step < 9f && V.Distance(p.Wrist, q.Wrist) < 13f && q.Wrist.Length() < 55f;
                }
                if (woman && !modern && !drawing && !chair && !pistol)
                    check(At(.5f) == default && At(3.5f).Right.Length() > 5f && At(6.5f) == default,
                          "Usual female blade return clears the cuff before the slide");
                check(smooth && largest < 39f && (woman && !modern || largest > 0),
                    $"Paired shoulder arcs preserve grip, rest and blend: female={woman} newer={modern} chair={chair} pistol={pistol} draw={drawing}");
            }
            foreach (bool woman in new[] { false, true })
            foreach (bool modern in new[] { false, true })
            foreach (bool gun in new[] { false, true })
            {
                V Fan(float frame) => DrawStroke.ReturnFan(woman, modern, gun, frame);
                bool active = !modern || woman || gun;
                check(Fan(0) == V.Zero && Fan(6.5f) == V.Zero && Fan(9) == V.Zero &&
                      (Fan(2).Length() > 0) == active &&
                      Enumerable.Range(1, 36).All(i => V.Distance(Fan(i / 4f), Fan((i - 1) / 4f)) < 11f),
                      $"Moving return keeps the left point clear through the first turn, female={woman} modern={modern} right pistol={gun}");
            }
            foreach (bool woman in new[] { false, true })
            foreach (bool modern in new[] { false, true })
            foreach (bool draw in new[] { false, true })
            foreach (bool pistol in new[] { false, true })
            {
                (V Right, V Left, V Wrist) Stand(float f) =>
                    DrawStroke.PairArc(woman, modern, false, pistol, draw, f, standing: true);
                (V Right, V Left) Seat(float f) => DrawStroke.ShortSeat(woman, modern, draw, f);
                float marker = draw ? 5 : 9;
                bool smooth = Stand(0) == default && Stand(marker) == default && Stand(20) == default &&
                              Seat(0) == default && Seat(marker) == default && Seat(20) == default &&
                              Stand(draw ? 10 : 4).Right.Length() > 0 && Seat(draw ? 10 : 4).Right.Length() > 0;
                for (int i = 1; i <= 80; i++)
                {
                    float f = i * .25f;
                    var a = Stand(f - .25f);
                    var b = Stand(f);
                    smooth &= V.Distance(a.Right, b.Right) < 9 && V.Distance(a.Left, b.Left) < 9 &&
                              V.Distance(a.Wrist, b.Wrist) < 13 && b.Wrist.Length() < 55 &&
                              V.Distance(Seat(f - .25f).Right, Seat(f).Right) < 6 &&
                              V.Distance(Seat(f - .25f).Left, Seat(f).Left) < 6;
                }
                check(smooth, $"Standing pairs and seated short blades preserve the slide and guard, female={woman} modern={modern} draw={draw}");
            }
            var shortArc = DrawStroke.PairArc(true, false, false, false, false, 3.5f, true);
            check(shortArc.Right.Y < -12f && shortArc.Left.Y < -18f &&
                  DrawStroke.PairArc(true, false, false, false, false, 6.5f, true) == default,
                  "Short blade on the right clears the opposite cuff before returning to the belt");
            check(DrawStroke.BeltSwing(.2f, 1, 0) > 20f && DrawStroke.BeltSwing(.4f, 1, 0) == 0 &&
                  DrawStroke.BeltSwing(.2f, 1, 1) == 0 && DrawStroke.BeltSwing(.2f, 0, 0) == 0,
                  "Empty arms make belt room only in stride and before reaching the grip");
            check(DrawStroke.StrideTurn(0) == 0 && DrawStroke.StrideTurn(5) == 0 &&
                  DrawStroke.StrideTurn(7.5f) == 15 && DrawStroke.StrideTurn(12) == 0 &&
                  DrawStroke.StrideTurn(15) == 0, "Main hip draw turns out only between grip and guard");
            check(DrawStroke.ReturnAngle(0) == 0 && DrawStroke.ReturnAngle(1) == 0 &&
                  DrawStroke.ReturnAngle(.7f) > 10, "Second point opens in the turn and keeps both endpoint angles");
            foreach (bool draw in new[] { true, false })
            {
                int grip = draw ? 5 : 9;
                foreach (bool pistol in new[] { false, true })
                foreach (bool seated in new[] { false, true })
                {
                    var peak = DrawStroke.PistolPass(pistol, seated, draw, draw ? 11 : 3);
                    check(DrawStroke.PistolPass(pistol, seated, draw, 0) == (V.Zero, V.Zero) &&
                          DrawStroke.PistolPass(pistol, seated, draw, grip) == (V.Zero, V.Zero) &&
                          DrawStroke.PistolPass(pistol, seated, draw, 15) == (V.Zero, V.Zero) &&
                          peak.Arm.Length() < 30 && peak.Wrist.Length() is > 5 and < 42 &&
                          (peak.Arm == V.Zero) != pistol,
                          $"Pistol pass left pistol={pistol} seated={seated} draw={draw} preserves the belt and guard");
                }
                {
                    // the elbow goes to the wanted side of the line from shoulder to palm; the palm and the length of the arm stay
                    var palm = new V(.35f, -.25f, .3f); var elbow = new V(.12f, .16f, .2f); var line = V.Normalize(palm);
                    bool hangs = true;
                    foreach (float to in new[] { -20f, 0f, 62f })
                    {
                        float d = DrawStroke.Hanging(palm, elbow, to);
                        var after = V.Transform(elbow, Q.CreateFromAxisAngle(line, d / 57.29578f));
                        hangs &= after.Y < -.02f && Math.Abs(after.Length() - elbow.Length()) < 1e-4f &&
                                 Math.Abs(V.Dot(after, line) - V.Dot(elbow, line)) < 1e-4f && Math.Abs(DrawStroke.Hanging(palm, after, to)) < .1f;
                    }
                    check(hangs, "While the arms cross both elbows hang below the shoulder and the palms stay");
                }
                check(new DrawStroke.Crossing(draw, grip, grip, 1f).Hang == 1f &&
                      new DrawStroke.Crossing(draw, draw ? 0f : 15f, grip, draw ? 1f : 0f).Hang == 0f &&
                      new DrawStroke.Crossing(draw, draw ? grip + 9f : grip - 9f, grip, 1f).Hang == 0f,
                      $"The elbows hang while the arms cross and are free at both ends, grip={grip} drawing={draw}");
            }
            foreach (string sex in new[] { "man", "woman" })
            foreach (string set in new[] { "", ".new" })
            foreach (string variant in new[] { "wear_draw_hip", "wear_draw_hip_pistol", "wear_draw_back", "offhand_blade", "offhand_pistol" })
            {
                string suffixClip = variant == "wear_draw_hip_pistol" ? "_pistol" : "";
                string file = suffixClip == "" ? variant : "wear_draw_hip";
                string PathOf(string suffix) => Path.Combine(assets, "StreamingAssets", "OpenVCO", $"{file}.{sex}{suffix}.json");
                string path = File.Exists(PathOf(set)) ? PathOf(set) : PathOf("");
                using var data = JsonDocument.Parse(File.ReadAllText(path));
                var clips = data.RootElement.GetProperty("clips");
                var fps = data.RootElement.GetProperty("fps").GetSingle();
                float distance = DrawStroke.Travel(file == "wear_draw_back" ? "axe" : variant.EndsWith("pistol") ? "pistol" : "sabre");
                int Marker(string name, string tag) => clips.GetProperty(name + suffixClip).GetProperty("events").EnumerateArray()
                    .Single(e => e.GetProperty("name").GetString() == tag).GetProperty("frame").GetInt32();
                int grip = Marker("draw", "grip"), release = Marker("put_away", "release");
                float chair = DrawStroke.ChairPull(distance, sex == "woman", set != "");
                bool shorten = sex == "woman" && set != "" && distance == DrawStroke.Blade;
                check(shorten ? chair > 0 && chair < distance : chair == distance,
                    $"{variant} {sex}{set} seated pull within reach");
                if (file == "offhand_blade")
                {
                    foreach (bool draw in new[] { true, false })
                    {
                        int marker = draw ? grip : release;
                        if (sex == "woman" && set == "")
                            foreach (bool seated in new[] { false, true })
                            {
                                V Pass(float frame) => DrawStroke.BladePass(seated, draw, frame);
                                float delta = 0f;
                                for (int i = 1; i <= 60; ++i)
                                    delta = Math.Max(delta, V.Distance(Pass(i * .25f), Pass((i - 1) * .25f)));
                                check(Pass(0) == V.Zero && Pass(marker) == V.Zero && Pass(15) == V.Zero &&
                                      Pass(draw ? 12 : 3).Length() > 5f && delta < 9f,
                                      $"Female blade pass seated={seated} draw={draw} preserves grip and endpoints");
                            }
                        V Turn(float frame) => DrawStroke.ChairTurn(sex == "woman", set != "", draw, frame, marker);
                        float peak = 0f, step = 0f;
                        for (int i = 1; i <= 60; i++)
                        {
                            float frame = i * .25f;
                            peak = Math.Max(peak, Turn(frame).Length());
                            step = Math.Max(step, V.Distance(Turn(frame), Turn(frame - .25f)));
                        }
                        check(Turn(0) == V.Zero && Turn(marker) == V.Zero && Turn(15) == V.Zero &&
                              peak > 0f && peak < 60f && step < 7f,
                              $"Seated {sex}{set} drawing={draw} turns smoothly and leaves grip and rest unchanged");
                    }
                }
                if (file != "wear_draw_back")
                    check(Math.Abs(grip / fps - 5f / 30f) < 1e-5f && Math.Abs(release / fps - 9f / 30f) < 1e-5f,
                        $"{variant} {sex}{set} shared hip grip and release times");
                foreach (int hz in new[] { 30, 60, 120 })
                {
                    foreach (bool drawing in new[] { true, false })
                    {
                        bool ok = true, before = false, after = false;
                        int marker = drawing ? grip : release;
                        for (int tick = 0; tick <= hz * ((marker + 5) / fps + DrawStroke.Duration) / DrawStroke.Rate; tick++)
                        {
                            var stroke = new DrawStroke(tick * DrawStroke.Rate / hz, fps, marker, drawing, distance);
                            var seated = new DrawStroke(tick * DrawStroke.Rate / hz, fps, marker, drawing, chair);
                            ok &= seated.Frame == stroke.Frame && seated.Held == stroke.Held && seated.Pull <= stroke.Pull;
                            bool held = stroke.Held;
                            before |= held != drawing;
                            after |= held == drawing;
                            var keep = new DrawStroke.Plan(held, drawing, drawing, false, false);
                            var reverse = new DrawStroke.Plan(held, drawing, !drawing, false, false);
                            var rewind = new DrawStroke.Plan(held, drawing, !drawing, false, false, true);
                            float delta = DrawStroke.Rate / hz;
                            float back = rewind.Advance(tick * delta, delta);
                            ok &= rewind.Rewind && !rewind.Start && !rewind.Cancel &&
                                  Math.Abs(back - Math.Max(0, tick - 1) * delta) < .00001f;
                            var attack = new DrawStroke.Plan(held, drawing, true, true, false, true);
                            var wound = new DrawStroke.Plan(held, drawing, drawing, true, true);
                            var swim = new DrawStroke.Plan(held, drawing, false, true, false, true);
                            ok &= !attack.Rewind && !swim.Rewind;
                            var resume = new DrawStroke.Plan(wound.Target, null, drawing, false, false);
                            ok &= !keep.Start && !keep.Cancel && reverse.Cancel && reverse.Target != drawing &&
                                  attack.Cancel && attack.Target && wound.Cancel && wound.Target == held &&
                                  swim.Cancel && !swim.Target && resume.Start == (held != drawing) && !resume.Cancel;
                        }
                        check(before && after && ok, $"{variant} {sex}{set} {hz} Hz drawing={drawing} interrupt each tick and resume from the actual attachment");
                    }
                    float error = 0, last = 0;
                    bool forward = true;
                    for (int i = 0; i <= hz * DrawStroke.Duration; i++)
                    {
                        float t = (float)i / hz;
                        var draw = new DrawStroke(grip / fps + t, fps, grip, true, distance);
                        var away = new DrawStroke(release / fps + (DrawStroke.Duration - t), fps, release, false, distance);
                        forward &= draw.Held && draw.Pull + 1e-5f >= last && (i == 0 || away.Held);
                        last = draw.Pull;
                        error = Math.Max(error, Math.Abs(draw.Pull - away.Pull));
                        error = Math.Max(error, Math.Abs(draw.Frame - grip) + Math.Abs(away.Frame - release));
                    }
                    check(forward && error < 1e-4f && Math.Abs(distance - last) < 1e-4f,
                        $"{variant} {sex}{set} {hz} Hz, grip and release travel the same {distance*100:0} cm before turning");
                }
            }
        }

        sealed partial class Rig
        {
            // [estimate] Largest one-handed sword in the 0.70 line. Test at full reach
            // even when a player's installed model is shorter. Palm offsets from reachGrip.
            const float SwordLength = 1.51f;

            // Local short blades point down model -Z from the grip.
            static float Reach(string directory)
            {
                using var reader = new BinaryReader(File.OpenRead(Directory.GetFiles(directory, "*.glb").Single()));
                reader.BaseStream.Position = 12;
                int length = reader.ReadInt32();
                reader.ReadUInt32();
                using var json = JsonDocument.Parse(reader.ReadBytes(length));
                var model = json.RootElement;
                int index = model.GetProperty("meshes")[0].GetProperty("primitives")[0]
                    .GetProperty("attributes").GetProperty("POSITION").GetInt32();
                return -model.GetProperty("accessors")[index].GetProperty("min")[2].GetSingle();
            }

            public void CheckSwords(Action<bool, string> check, string assets)
            {
                var blades = Enumerable.Range(4900035, 6).Select(id =>
                {
                    string dir = Directory.GetDirectories(Path.Combine(assets, "StreamingAssets", "ItemModels"), id + "_*").Single();
                    using var data = JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(dir, "*.json").Single()));
                    var info = data.RootElement;
                    int school = OtherSide.OffhandStance(info.GetProperty("stance").GetInt32(), info.GetProperty("move").GetString());
                    float reach = Reach(dir);
                    check(school == (id is 4900036 or 4900038 ? 2 : 4) && reach > .3f && reach < .65f,
                        $"Short blade {id} school {school}, reach {reach*100:0.0} cm");
                    return (id, school, reach);
                }).ToArray();
                CheckSteps(check);
                CheckPistolStep(check);
                CheckBladeSkills(check);
                CheckFalchionCuts(check);
                foreach (int main in new[] { 2, 4, 5 }) CheckPair(check, main, SwordLength, 0, blades);
                // The shortest, the longest and the one with the longest butt of the fourteen axes (HandAxeChecks measures them all).
                CheckPair(check, 8, .80f, 4003054, blades);
                CheckPair(check, 8, 1.36f, 4001300, blades);
                CheckPair(check, 8, 1.18f, 4000050, blades);
                foreach (var blade in blades)
                    CheckPair(check, blade.school, blade.reach, blade.id, blades);
            }

            void CheckPistolStep(Action<bool, string> check)
            {
                var bare = Sample(moves.Clips.Find("standing0"), 0);
                var guard = Sample(moves.Clips.Find(OtherSide.GuardClip(5)), 0);
                foreach (bool opening in new[] { true, false })
                {
                    var first = opening ? bare : guard;
                    var last = opening ? guard : bare;
                    var step = new OtherSide.GuardStep(skeleton, opening) { Start = first.Root };
                    Array.Copy(first.Turn, step.From, 12);
                    float drift = 0, lowest = 1, endError = 0, bend = 0;
                    for (int side = 0; side < 2; side++)
                    {
                        Array.Copy(first.Turn, step.To, 12);
                        var from = step.Foot(side, first.Root);
                        Array.Copy(last.Turn, step.To, 12);
                        var to = step.Foot(side, last.Root);
                        float high = 0;
                        int shin = OtherSide.Legs[side][1];
                        Q previous = first.Turn[shin];
                        for (int i = 0; i <= 60; i++)
                        {
                            Array.Copy(last.Turn, step.To, 12);
                            var root = step.Blend(last.Root, i / 60f);
                            var ankle = step.Foot(side, root);
                            bool early = opening == (side == 0);
                            if (early ? i >= 30 : i <= 30)
                                drift = Math.Max(drift, V.Distance(ankle.place, early ? to.place : from.place));
                            if (i == 60) endError = Math.Max(endError, V.Distance(ankle.place, to.place));
                            high = Math.Max(high, ankle.place.Y - Math.Max(from.place.Y, to.place.Y));
                            bend = Math.Max(bend, 2 * MathF.Acos(Math.Min(1, Math.Abs(Q.Dot(previous, step.To[shin])))));
                            previous = step.To[shin];
                        }
                        lowest = Math.Min(lowest, high);
                    }
                    // Reverse on each tick, including mid-lift. Both ankles must
                    // retrace the original path, including the planted intervals.
                    for (int tick = 1; tick < 60; tick++)
                    {
                        Array.Copy(last.Turn, step.To, 12);
                        var at = step.Blend(last.Root, tick / 60f);
                        var back = new OtherSide.GuardStep(skeleton, !opening, 1f - step.Phase(tick / 60f)) { Start = at };
                        Array.Copy(step.To, back.From, 12);
                        float error = 0f;
                        for (int j = 0; j <= tick; j++)
                        {
                            Array.Copy(first.Turn, back.To, 12);
                            Array.Copy(last.Turn, step.To, 12);
                            var returning = back.Blend(first.Root, j / (float)tick);
                            var expected = step.Blend(last.Root, (tick - j) / 60f);
                            for (int side = 0; side < 2; side++)
                                error = Math.Max(error, V.Distance(back.Foot(side, returning).place, step.Foot(side, expected).place));
                        }
                        check(error < .002f && Math.Abs(back.Duration - step.Duration * tick / 60f) < .0001f,
                            $"{moves.File} paired pistol reverse opening={opening} tick {tick} ankle error {error*100:0.000} cm");
                    }
                    check(drift < .012f && lowest > .03f && endError < .001f && bend < .25f,
                        $"{moves.File} paired pistol step opening={opening} support drift {drift*100:0.00} cm, lift {lowest*100:0.0} cm, end {endError*100:0.00} cm, knee {bend:0.000} rad");
                }
            }

            // Original 0.70 right-hand falchion attacks. Some end with a low hold
            // after an overhead chop. Measure the arrival, before that hold.
            void CheckFalchionCuts(Action<bool, string> check)
            {
                var palm = moves.Sex == "man" ? new V(.1231f, .0211f, -.0314f) : new V(.0997f, .0103f, -.0241f);
                var turn = new Q[Bones];
                var at = new V[Bones];
                for (int i = 1; i <= 6; i++)
                {
                    var clip = moves.Clips.Find($"attack2_{i}");
                    if (clip == null) continue; // CheckPair reports missing source clips.
                    var tips = new V[clip.EndFrame - clip.StartFrame + 1];
                    for (int f = 0; f < tips.Length; f++)
                    {
                        OtherSide.Pose(skeleton, clip.StartFrame + f, turn, at);
                        // Remove the travelling root. Use the same 86 cm reference for every rig.
                        tips[f] = at[19] - at[0] + V.Transform(palm + OtherSide.Blade * .86f, turn[19]);
                    }
                    float reach = tips.Max(p => p.Z);
                    int arrival = Array.FindIndex(tips, p => p.Z >= reach - .10f);
                    float across = 0;
                    for (int f = Math.Max(2, arrival); f <= arrival + 1 && f < tips.Length; f++)
                    {
                        var swing = tips[f] - tips[f - 2];
                        swing.Z = 0;
                        across = Math.Max(across, swing.Length());
                    }
                    check(across > .60f, $"{moves.File} {clip.Name} right falchion tip sweeps {across:0.00} m across or down");
                }
            }

            void CheckSteps(Action<bool, string> check)
            {
                foreach (string gait in new[] { "walking", "running" })
                foreach (int set in new[] { 1, 2, 4, 5, 6, 9, 11 })
                {
                    var plain = moves.Clips.Find(gait + 0);
                    var armed = moves.Clips.Find(gait + set);
                    string label = $"{moves.File} {gait}{set}";
                    check(plain != null && armed != null, label + " armed and unarmed loops exist");
                    if (plain == null || armed == null) continue;
                    var a = LoopClip.Of(skeleton, plain);
                    var b = LoopClip.Of(skeleton, armed);
                    float offset = DrawStroke.Offset(skeleton, a, b);
                    float reverse = DrawStroke.Offset(skeleton, b, a);
                    float match = 0, reset = 0, peak = 0;
                    for (int i = 0; i < 128; i++)
                    {
                        float phase = i / 128f;
                        var before = DrawStroke.Stride(skeleton, a, phase);
                        var after = DrawStroke.Stride(skeleton, b, (phase + offset) % 1f);
                        float gap = V.Distance(before, after);
                        match += gap * gap;
                        peak = Math.Max(peak, gap);
                        reset += V.DistanceSquared(before, DrawStroke.Stride(skeleton, b, 0));
                    }
                    check((offset + reverse) % 1f == 0f && match < reset,
                        $"{label} reversible stride offset {offset:0.000}, peak ankle separation change {peak*100:0.0} cm, RMS {Math.Sqrt(match/128)*100:0.0} vs restart {Math.Sqrt(reset/128)*100:0.0} cm");
                }
            }

            void CheckBladeSkills(Action<bool, string> check)
            {
                foreach (int school in new[] { 2, 4 })
                for (int i = 1; i <= (school == 2 ? 5 : 4); i++)
                {
                    var clip = moves.Clips.Find($"skill{school}_{i}");
                    check(clip != null, $"{moves.File} has left blade skill {school}_{i}");
                    if (clip == null) continue;
                    float rate = skeleton.Animation.FramesPerSecond * (clip.Speed > 0 ? clip.Speed : 1);
                    float length = (clip.EndFrame - clip.StartFrame) / rate;
                    var contacts = clip.Events.Where(e => (e.Name ?? "").Trim().StartsWith("asub", StringComparison.OrdinalIgnoreCase) ||
                        (e.Name ?? "").Trim().StartsWith("pat", StringComparison.OrdinalIgnoreCase))
                        .Select(e => (e.ClampedFrame(clip) - clip.StartFrame) / rate).OrderBy(t => t).ToArray();
                    if (contacts.Length == 0) continue;
                    const float hit = .4f, end = .92f;
                    float SampleAt(float t) => OtherSide.BladeTime(t, length, contacts, hit, end);
                    bool ok = contacts.All(t => Math.Abs(SampleAt(t) - hit) < 1e-5f);
                    for (int k = 1; k < contacts.Length; k++)
                        if (contacts[k] > contacts[k - 1])
                            ok &= SampleAt((contacts[k] + contacts[k - 1]) / 2) < hit;
                    for (int tick = 0; tick <= length * 120; tick++)
                    {
                        float t = SampleAt(tick / 120f);
                        ok &= t >= 0 && t <= end + 1e-5f;
                    }
                    check(ok, $"{moves.File} left {clip.Name} reaches all {contacts.Length} contacts on the source clock");
                }
            }

            // Mirror the same 30 Hz arm samples as OffhandArm.Mirror. The barrel
            // reference must follow every pat39 without eliminating the kick between them.
            void CheckVolley(Action<bool,string> check, OpenVCO.Formats.Animation.AnimationClip clip)
            {
                float rate = skeleton.Animation.FramesPerSecond * (clip.Speed > 0 ? clip.Speed : 1);
                int span = clip.EndFrame - clip.StartFrame;
                int count = Math.Max(2, (int)Math.Round(30 * span / rate));
                var shots = clip.Events.Where(e => string.Equals(e.Name?.Trim(), "pat39", StringComparison.OrdinalIgnoreCase))
                    .Select(e => Math.Clamp((e.Frame - clip.StartFrame) * 30 / rate, 0, count - 1)).OrderBy(t => t).ToArray();
                if (shots.Length < 2) return;
                V Barrel(float frame)
                {
                    Pose At(int i) => Sample(clip, i * rate / 30f);
                    var p = Pose.Mix(At((int)frame), At((int)Math.Ceiling(frame)), frame - (int)frame);
                    Q Mirror(Q q) => new Q(-q.X, q.Y, -q.Z, q.W);
                    return V.Normalize(V.Transform(barrel, Mirror(p.Turn[17]) * Mirror(p.Turn[18]) * Mirror(p.Turn[19])));
                }
                var aim = new VolleyAim(shots, Barrel);
                float miss = 0, step = 0;
                foreach (float f in shots)
                    miss = Math.Max(miss, V.Distance(aim.At(f), Barrel(f)));
                for (int i = 1; i < 2 * count; i++)
                    step = Math.Max(step, V.Distance(aim.At(i * .5f), aim.At((i - 1) * .5f)));
                check(aim.Start <= shots[0] && aim.End == shots[^1] && miss < .001f && step < .3f,
                    $"{moves.File} left {clip.Name} references all {shots.Length} shots, error {miss:0.0000}, largest 60 Hz change {step:0.0000}");
            }

            void CheckPair(Action<bool, string> check, int main, float reach, int primary,
                (int id, int school, float reach)[] blades)
            {
                var guard = moves.Clips.Find(OtherSide.GuardClip(main));
                // Keep the conservative 65 cm reference as well as all six actual short blades.
                void CheckElbow(OtherSide clip, int hand, string label)
                {
                    float lowest = 1f;
                    foreach (var pose in clip.Turns)
                    {
                        V Segment(int b)
                        {
                            var v = skeleton.Offsets[b];
                            for (int i = b - 1; i >= 0; i = skeleton.Parents[i])
                                v = V.Transform(v, pose[i]);
                            return v;
                        }
                        var arm = Segment(hand - 1);
                        var reach = V.Normalize(arm + Segment(hand));
                        var pole = arm - V.Dot(arm, reach) * reach;
                        var down = V.Transform(new V(hand == 19 ? -.6f : .6f, -.8f, 0),
                            OtherSide.Between(V.UnitZ, reach));
                        lowest = Math.Min(lowest, V.Dot(V.Normalize(pole), down));
                    }
                    check(lowest > .78f, $"{label} elbow down and out hand {hand}, minimum alignment {lowest:0.000}");
                }
                void CheckCut(OtherSide clip, int marker, bool other, string label)
                {
                    int hand = other ? 24 : 19;
                    float WorstBend(int start, int end)
                    {
                        float worst = 0f;
                        for (int i = start; i <= end; i++)
                        {
                            var forearm = V.Normalize(skeleton.Offsets[hand]);
                            var palm = V.Normalize(moves.Sex == "man"
                                ? other ? new V(.1216f, -.0203f, -.0283f) : new V(.1231f, .0211f, -.0314f)
                                : other ? new V(.0973f, -.0104f, -.0246f) : new V(.0997f, .0103f, -.0241f));
                            float dot = V.Dot(forearm, V.Transform(palm, clip.Turns[i][hand]));
                            worst = Math.Max(worst, MathF.Acos(Math.Clamp(dot, -1f, 1f)) * 180f / MathF.PI);
                        }
                        return worst;
                    }
                    float wrist = WorstBend(0, clip.Turns.Length - 1);
                    float rest = WorstBend(marker + 2, clip.Turns.Length - 1);
                    check(wrist < 45 && rest < 32, $"{label} cutting wrist {hand} max {wrist:0.0} recovery {rest:0.0}");
                    V Direction(int frame)
                    {
                        var axis = OtherSide.Blade;
                        if (other) axis.Y = -axis.Y;
                        for (int i = hand; i >= 0; i = skeleton.Parents[i])
                            axis = V.Transform(axis, clip.Turns[frame][i]);
                        return V.Normalize(axis);
                    }
                    var before = Direction(marker - 1);
                    var at = Direction(marker);
                    var after = Direction(marker + 1);
                    var edge = OtherSide.CuttingEdge(other);
                    for (int i = hand; i >= 0; i = skeleton.Parents[i])
                        edge = V.Transform(edge, clip.Turns[marker][i]);
                    float lead = V.Dot(edge, V.Normalize(after - before));
                    check(lead > .80f, $"{label} edge leads hand {hand}, alignment {lead:0.000}");
                    float down = before.Y - after.Y;
                    float sweep = MathF.Sqrt(MathF.Pow(before.X - after.X, 2) + down * down);
                    check(before.Y > at.Y && at.Y > after.Y && down > .28f && sweep > .42f &&
                          sweep > 2 * MathF.Abs(before.Z - after.Z),
                        $"{label} edge sweep hand {hand}, downward {down:0.000}, across {sweep:0.000}, ahead {before.Z - after.Z:0.000}, heights {before.Y:0.00} {at.Y:0.00} {after.Y:0.00}");
                }
                var partners = new[] { (false,true,false,SwordLength,0), (false,true,true,SwordLength,0),
                    (true,false,false,.52f,0), (false,true,true,.80f,4003054), (false,true,true,1.36f,4001300), (false,true,true,1.18f,4000050),
                    (false,false,false,.65f,0), (false,false,true,.65f,0) }
                    .Concat(blades.Select(b => (false,false,b.school == 2,b.reach,b.id))).ToArray();
                CheckReady(check, main, reach, primary, partners);
                var layer = new PairGuard(skeleton, moves.Clips.Find(OtherSide.JointGuard(main)));
                foreach (var (gun, full, cuts, length, id) in partners)
                {
                    bool axe = Axe(id);
                    int schoolId = axe ? 8 : gun ? 5 : cuts ? 2 : 4;
                    foreach (int variant in new[] { 1, 2 })
                    for (int form = 0; form < OtherSide.JointForms; form++)
                    {
                        var source = moves.Clips.Find($"attack{main}_{variant}");
                        var jointGuard = moves.Clips.Find(OtherSide.JointGuard(main));
                        var together = OtherSide.Together(skeleton, source, jointGuard, moves.Clips.Find($"attack{schoolId}_1"),
                            main, schoolId, barrel, out int impact, form);
                        string both = $"{moves.File} joint {main}_{variant}/{primary} + {schoolId}/{id} form {form}";
                        // the second blade follows by one or two clip frames, a pistol fires on the marker
                        int lag = (int)OtherSide.Lag(form, schoolId, together.Root.Length - 1 - impact, main);
                        check(together != null && impact > 0, both + " shared impact");
                        if (together == null) continue;
                        CheckElbow(together, 19, both);
                        CheckElbow(together, 24, both);
                        if (main is 2 or 8) CheckCut(together, impact, false, both);
                        if (schoolId is 2 or 8) CheckCut(together, impact + lag, true, both);
                        var joint = new Edges(this, gun, main == 5, reach, length, primary, id);
                        Pose At(int i) => new Pose { Turn = together.Turns[i], Root = together.Root[i] };
                        var motion = new Motion();
                        float forward = 1;
                        float peakRight = float.MinValue, peakLeft = float.MinValue;
                        float hitRight = 0, hitLeft = 0;
                        Measure(motion, jointGuard, f => Pose.Mix(At((int)f), At((int)Math.Ceiling(f)), f - (int)f),
                            together.Root.Length - 1, (time, at, turn) =>
                            {
                                bool hit = Math.Abs(time * OtherSide.Fps - impact) < .01f, second = Math.Abs(time * OtherSide.Fps - impact - lag) < .01f;
                                joint.Visit(at, turn, true, hit);
                                peakRight = Math.Max(peakRight, joint.GuardZ);
                                peakLeft = Math.Max(peakLeft, joint.LeadZ);
                                if (hit)
                                {
                                    forward = Math.Min(forward, joint.GuardForward);
                                    hitRight = joint.GuardZ;
                                }
                                if (second)
                                {
                                    forward = Math.Min(forward, joint.LeadForward);
                                    hitLeft = joint.LeadZ;
                                }
                            });
                        check(forward > .98f && motion.Excursion.Min() < .04f && motion.Excursion.Max() < Math.Max(.04f, OtherSide.StepOf(main, schoolId) + .05f) && motion.Peak("hips from guard") < 10,
                            $"{both} forward {forward:0.000}, feet {motion.Excursion.Max()*100:0.0} cm, hips {motion.Peak("hips from guard"):0.0}");
                        CheckLife(check, both, together, impact, main, schoolId);
                        // Different lengths can put the exact forward extrema a tick
                        // apart. The tips must already be in reach at the marker, the second one when it follows.
                        check(peakRight - hitRight < .02f && peakLeft - hitLeft < .032f,
                            $"{both} remaining travel at impact R {100*(peakRight-hitRight):0.0} cm L {100*(peakLeft-hitLeft):0.0} cm");
                        joint.Report(check, both);
                        // the same strike as it is shown: out of each guard and back into it
                        for (int ready = 0; ready < PairGuard.Forms; ready++)
                        {
                            var shown = new Edges(this, gun, main == 5, reach, length, primary, id);
                            var laid = new Motion();
                            Measure(laid, jointGuard, f =>
                            {
                                var p = Pose.Mix(At((int)f), At((int)Math.Ceiling(f)), f - (int)f);
                                var mine = new Pose { Root = p.Root }; Array.Copy(p.Turn, mine.Turn, Bones);
                                var root = mine.Root;
                                layer.Lay(mine.Turn, ref root, f / OtherSide.Fps, together.GuardShare(f), ready, ready, 1f, main, schoolId,
                                    main == 5 ? new V(barrel.X, -barrel.Y, barrel.Z) : OtherSide.Blade, gun ? barrel : new V(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z));
                                mine.Root = root;
                                return mine;
                            }, together.Root.Length - 1, (time, at, turn) => shown.Visit(at, turn, true, Math.Abs(time * OtherSide.Fps - impact) < .01f));
                            check(together.GuardShare(0) > .99f && together.GuardShare(together.Root.Length - 1) > .99f && together.GuardShare(impact) == 0f && together.GuardShare(impact + lag) == 0f,
                                $"{both} leaves guard {ready} and comes back to it");
                            shown.Report(check, $"{both} out of guard {ready}");
                        }
                    }
                    var names = OtherSide.Blows(moves.Sex == "man", gun, cuts, moves.Modern, full);
                    string school = axe ? "axe" : gun ? "pistol" : full ? "long blade" : "short blade";
                    check(names.Distinct().Count() == (full ? 3 : 2), moves.File + " distinct left attacks " + school);
                    foreach (string name in names)
                    {
                        var clip = moves.Clips.Find(name);
                        var made = OtherSide.Of(skeleton, clip, guard, moves.Modern, main == 5 ? 0f : Math.Max(.65f, reach), out int hit, full ? length : .65f, cuts, main);
                        string label = $"{moves.File} main {main}/{primary} left {school}/{id} {name}";
                        check(made != null && hit > 0 && hit <= 11, label + " has a timely hit");
                        if (made == null) continue;
                        if (!gun) CheckElbow(made, 24, label);
                        if (cuts) CheckCut(made, hit, true, label);
                        Check(check, label, made, guard, clip, hit, main);
                        var pair = new Edges(this, gun, main == 5, reach, length, primary, id);
                        Play(made, guard, null, null, hit, true, (time, at, turn) =>
                            pair.Visit(at, turn, time < made.Duration - OtherSide.FadeOut,
                                Math.Abs(time * OtherSide.Fps - hit) < .01f), gun ? pistols["guard_low"][0] : low);
                        if (gun) check(pair.Shots == 1 && pair.AimError < .001f, label + " keeps the barrel on target at the shot");
                        pair.Report(check, label + " left");
                    }
                }
                var mainClips = new[] { "standing", "attacking", "walking", "running", "wound" }.Select(prefix => prefix + main)
                    .Concat(Enumerable.Range(1, 6).Select(i => $"attack{main}_{i}"))
                    .Concat(Enumerable.Range(1, main == 2 ? 5 : main == 5 ? 8 : 4)
                        .Where(i => !(moves.Modern && main == 5 && i == 2)).Select(i => $"skill{main}_{i}"));
                if (main == 8) mainClips = new[] { OtherSide.GuardClip(8) }.Concat(OtherSide.AxeBlows(moves.Modern));
                foreach (var (gun, full, _, length, id) in partners.DistinctBy(p => (p.Item1, p.Item4)))
                foreach (string name in mainClips)
                {
                    var clip = moves.Clips.Find(name);
                    check(clip != null, moves.File + " has " + name);
                    if (clip == null) continue;
                    if (gun && main == 5 && name.StartsWith("skill5_")) CheckVolley(check, clip);
                    var pair = new Edges(this, gun, main == 5, reach, length, primary, id);
                    var posesByName = gun ? pistols : arms;
                    var shots = clip.Events.Where(e => main == 5 && e.Name.Trim().Equals("pat39", StringComparison.OrdinalIgnoreCase))
                        .Select(e => e.Frame - clip.StartFrame).Distinct().ToArray();
                    var measured = new Motion();
                    float aim = 0;
                    Measure(measured, guard, f =>
                    {
                        var pose = InGuard(clip, f, guard);
                        if (shots.Contains((int)f) && f == (int)f)
                        {
                            var source = Frame(clip.StartFrame + (int)f);
                            Q Hand(Pose p)
                            {
                                Q q = Q.Identity;
                                for (int i = 19; i >= 0; i = skeleton.Parents[i])
                                {
                                    q = p.Turn[i] * q;
                                    if (i == 0) break;
                                }
                                return q;
                            }
                            aim = Math.Max(aim, Angle(Hand(source), Hand(pose)));
                        }
                        string key = name.StartsWith("walking") ? "walk" : name.StartsWith("running") ? "run" : "guard_low";
                        if (name.StartsWith("wound") && f * 2 < posesByName["flinch"].Length - 1) key = "flinch";
                        var arm = posesByName[key];
                        float phase = key is "guard_low" or "flinch" ? f * 2 % arm.Length :
                            f * arm.Length / (clip.EndFrame - clip.StartFrame + 1);
                        int i = (int)phase;
                        for (int b = 0; b < low.Length; b++)
                            pose.Turn[22 + b] = Q.Slerp(arm[i][b], arm[(i + 1) % arm.Length][b], phase - i);
                        return pose;
                    }, clip.EndFrame - clip.StartFrame, (time, at, turn) =>
                        pair.Visit(at, turn, false, shots.Any(f => Math.Abs(time * OtherSide.Fps - f) < .01f)));
                    if (main == 8 && name.StartsWith("attack8_"))
                    {
                        int marker = clip.Events.Where(e => OtherSide.Strikes(e.Name)).Min(e => e.Frame) - clip.StartFrame;
                        CheckCut(paired[clip], marker, false, moves.File + " right " + name);
                    }
                    if (main == 5 && (shots.Length > 0 || name.StartsWith("attack5_")))
                    {
                        check(paired[clip] != null && measured.Excursion.Max() < .04f && measured.Peak("hips from guard") < 10 && aim < .1f,
                            $"{moves.File} {name} paired shot feet {measured.Excursion.Max()*100:0.0} cm, hips {measured.Peak("hips from guard"):0.0}, aim {aim:0.00} degrees");
                        check(shots.Length > 0 && pair.Shots == shots.Length && pair.AimError < .001f,
                            $"{moves.File} {name} holds original aim at all {shots.Length} shots");
                    }
                    pair.Report(check, moves.File + $" {primary}/{id}" + (gun ? " pistol" : full ? " long blade" : " short blade") + " right " + name);
                }
            }

            // What the owner called stiff: arms alone on an upright figure, both together, then a frozen end. Limits from
            // measuring 0.70's own blows (docs: design/dual-wielding.md) and the old joint strike, which fails all of them.
            void CheckLife(Action<bool, string> check, string label, OtherSide made, int hit, int main, int second)
            {
                const int Steps = 4; // 60 Hz
                int n = (made.Root.Length - 1) * Steps + 1;
                var at = new V[n][]; var turn = new Q[n][];
                for (int i = 0; i < n; i++)
                {
                    float f = i / (float)Steps; int a = (int)f, b = Math.Min(a + 1, made.Root.Length - 1);
                    var p = Pose.Mix(new Pose { Turn = made.Turns[a], Root = made.Root[a] }, new Pose { Turn = made.Turns[b], Root = made.Root[b] }, f - a);
                    at[i] = new V[Bones]; turn[i] = new Q[Bones];
                    for (int k = 0; k < Bones; k++)
                    {
                        int parent = skeleton.Parents[k]; bool root = k == 0 || parent < 0;
                        turn[i][k] = root ? p.Turn[k] : Q.Normalize(turn[i][parent] * p.Turn[k]);
                        at[i][k] = root ? p.Root : at[i][parent] + V.Transform(skeleton.Offsets[k], turn[i][parent]);
                    }
                }
                int blow = hit * Steps;
                bool guns = main == 5 && second == 5;
                // back and up first, then forward and down
                float back = 0, forward = 0, down = 0;
                var least = new[] { 999f, 999f }; var most = new float[2];
                float Bow(int i) => MathF.Asin(Math.Clamp(V.Normalize(at[i][14] - at[i][3]).Z, -1, 1)) * 57.3f;
                float upright = Bow(0), arch = 0, bow = 0;
                for (int i = 0; i < n; i++)
                {
                    if (i <= blow) { back = Math.Max(back, at[0][3].Z - at[i][3].Z); arch = Math.Max(arch, upright - Bow(i)); }
                    forward = Math.Max(forward, at[i][3].Z - at[0][3].Z); down = Math.Max(down, at[0][3].Y - at[i][3].Y); bow = Math.Max(bow, Bow(i) - upright);
                    for (int side = 0; side < 2; side++)
                    {
                        int t = side == 0 ? 4 : 8;
                        float bent = MathF.Acos(Math.Clamp(V.Dot(V.Normalize(at[i][t + 1] - at[i][t]), V.Normalize(at[i][t + 2] - at[i][t + 1])), -1, 1)) * 57.3f;
                        least[side] = Math.Min(least[side], bent); most[side] = Math.Max(most[side], bent);
                    }
                }
                float knee = Math.Max(most[0] - least[0], most[1] - least[1]);
                check(back > (guns ? .02f : .04f) && forward > (guns ? .07f : .15f) && down > (guns ? .04f : .08f) && bow > (guns ? 5 : 10) && knee > (guns ? 8 : 15),
                    $"{label} weight back {back*100:0.0}, forward {forward*100:0.0}, down {down*100:0.0} cm, bends {arch:0} back {bow:0} forward, knee {knee:0}");
                // each part is fastest before the next one
                int Fastest(Func<int, V> of)
                {
                    int best = 1; float top = 0;
                    for (int i = Math.Max(Steps, blow - Math.Min(4, hit / 2) * Steps); i <= Math.Min(n - 1, blow + Steps); i++)
                    { float s = V.Distance(of(i), of(i - Steps)); if (s > top + 1e-4f) { top = s; best = i; } }
                    return best;
                }
                int lowPelvis = Fastest(i => at[i][3]); int lowChest = Fastest(i => at[i][14] - at[i][3]);
                var tip = main == 5 ? new V(barrel.X, -barrel.Y, barrel.Z) : OtherSide.Blade;
                int lowHand = Fastest(i => at[i][19] - at[i][14] + V.Transform(tip, turn[i][19]) * .6f);
                check(lowPelvis <= lowChest && lowChest <= lowHand && lowPelvis < lowHand,
                    $"{label} order before the hit: pelvis {(blow-lowPelvis)*1000/60}, chest {(blow-lowChest)*1000/60}, weapon {(blow-lowHand)*1000/60} ms");
                // no dead hold: after the blow something always moves until he is back in the guard
                int still = 0, longest = 0;
                for (int i = blow + 1; i < n; i++)
                {
                    float speed = 0;
                    foreach (int k in new[] { 3, 14, 19, 24 }) speed = Math.Max(speed, V.Distance(at[i][k], at[i - 1][k]) * 60);
                    bool home = V.Distance(at[i][19], at[n - 1][19]) < .03f && V.Distance(at[i][24], at[n - 1][24]) < .03f && V.Distance(at[i][3], at[n - 1][3]) < .03f;
                    still = speed < .10f && !home ? still + 1 : 0; longest = Math.Max(longest, still);
                }
                check(longest <= 8, $"{label} longest dead hold after the blow {longest*1000/60} ms");
            }

            static bool Axe(int id) => id is 4003054 or 4001300 or 4000050;

            void CheckReady(Action<bool, string> check, int main, float reach, int primary, IEnumerable<(bool gun, bool full, bool cuts, float length, int id)> partners)
            {
                var clip = moves.Clips.Find(OtherSide.JointGuard(main));
                check(PairGuard.Stands("stand", false) && PairGuard.Stands("action", false) && !PairGuard.Stands("action", true) && !PairGuard.Stands("run", false) && !PairGuard.Stands("dying", false),
                    $"{moves.File} guard {main} holds while the server says he strikes");
                foreach (var (gun, _, cuts, length, id) in partners)
                {
                    int second = Axe(id) ? 8 : gun ? 5 : cuts ? 2 : 4;
                    var layer = new PairGuard(skeleton, moves.Clips.Find(OtherSide.JointGuard(main)));
                    var right = main == 5 ? new V(barrel.X, -barrel.Y, barrel.Z) : OtherSide.Blade;
                    var left = gun ? barrel : new V(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z);
                    for (int form = 0; form < PairGuard.Forms; form++)
                    {
                        // out of the bare stance and out of the guard he comes to one and the same hold
                        Pose Held(OpenVCO.Formats.Animation.AnimationClip under)
                        {
                            var p = Sample(under, 0, true);
                            var mine = new Pose { Root = p.Root }; Array.Copy(p.Turn, mine.Turn, Bones);
                            var root = mine.Root; layer.Lay(mine.Turn, ref root, 1f, 1f, form, form, 1f, main, second, right, left);
                            return mine;
                        }
                        Q World(Pose p, int bone) { var q = Q.Identity; for (int i = bone; i >= 0; i = skeleton.Parents[i]) { q = p.Turn[i] * q; if (i == 0) break; } return q; }
                        var one = Held(clip); var two = Held(moves.Clips.Find("standing0"));
                        check(MathF.Abs(Q.Dot(World(one, 19), World(two, 19))) > .9999f && MathF.Abs(Q.Dot(World(one, 24), World(two, 24))) > .9999f,
                            $"{moves.File} guard {main}/{primary} + {second}/{id} form {form} is the same hold after any movement");
                        // a blade is held towards the enemy, not at the sky
                        float Up(int bone, V axis) => MathF.Asin(Math.Clamp(V.Transform(V.Normalize(axis), World(one, bone)).Y, -1f, 1f)) * 57.3f;
                        if (main is 2 or 4) check(Up(19, right) < 45f, $"{moves.File} guard {main} + {second} form {form} right blade {Up(19, right):0} degrees up");
                        if (second is 2 or 4) check(Up(24, left) < 45f, $"{moves.File} guard {main} + {second} form {form} left blade {Up(24, left):0} degrees up");
                    }
                    for (int from = 0; from < PairGuard.Forms; from++)
                    for (int to = 0; to < PairGuard.Forms; to++)
                    {
                        var pair = new Edges(this, gun, main == 5, reach, length, primary, id);
                        var m = new Motion();
                        float foot = 0;
                        int span = clip.EndFrame - clip.StartFrame;
                        Measure(m, clip, f =>
                        {
                            var p = Sample(clip, f, true);
                            var mine = new Pose { Root = p.Root }; Array.Copy(p.Turn, mine.Turn, Bones);
                            var before = Ankle(mine);
                            var root = mine.Root;
                            float t = f / OtherSide.Fps;
                            layer.Lay(mine.Turn, ref root, t * 3f, Math.Min(1f, t / .4f), from, to, Math.Clamp((t - .6f) / PairGuard.Change, 0, 1), main, second, right, left);
                            mine.Root = root;
                            var after = Ankle(mine);
                            foot = Math.Max(foot, Math.Max(V.Distance(before.r, after.r), V.Distance(before.l, after.l)));
                            return mine;
                        }, span, (time, at, turn) => pair.Visit(at, turn, false));
                        string label = $"{moves.File} guard {main}/{primary} + {second}/{id} form {from} to {to}";
                        check(foot < .005f, $"{label} feet stay, {foot*1000:0} mm");
                        pair.Report(check, label);
                        // the hold itself is clear: a correction would jump when a blow begins and the other hand takes it over
                        if (from == to) check(pair.Moved < 20f, $"{label} arms are moved by {pair.Moved:0} degrees to keep clear");
                    }
                }
                (V r, V l) Ankle(Pose p)
                {
                    V Of(int bone)
                    {
                        var place = V.Zero;
                        for (int i = bone; i >= 0; i = skeleton.Parents[i]) { place = (i == 0 ? p.Root : skeleton.Offsets[i]) + V.Transform(place, p.Turn[i]); if (i == 0) break; }
                        return place;
                    }
                    return (Of(6), Of(10));
                }
            }

            sealed class Edges
            {
                readonly SwordGuard solver = new SwordGuard();
                readonly V rightPalm, leftPalm, leftAxis;
                readonly bool gun, rightGun;
                readonly V rightAxis;
                readonly float rightTail, leftTail;

                // Grip to butt, rounded up from the displayed meshes in the player.
                static float Tail(int id) => id switch
                {
                    4003054 => .242f, 4001300 => .124f, 4000050 => .178f,
                    4900035 => .142f, 4900036 => .093f, 4900037 => .111f,
                    4900038 => .109f, 4900039 => .092f, 4900040 => .114f,
                    _ => .198f
                };

                public Edges(Rig rig, bool pistol, bool primaryPistol, float reach, float length, int primary, int secondary)
                {
                    rightTail = primaryPistol ? .114f : Tail(primary);
                    leftTail = pistol ? .114f : Tail(secondary);
                    bool man = rig.moves.Sex == "man";
                    rightPalm = man ? new V(.1231f, .0211f, -.0314f) : new V(.0997f, .0103f, -.0241f);
                    leftPalm = man ? new V(.1216f, -.0203f, -.0283f) : new V(.0973f, -.0104f, -.0246f);
                    var axis = OtherSide.Blade;
                    gun = pistol;
                    rightGun = primaryPistol;
                    rightAxis = primaryPistol ? new V(rig.barrel.X, -rig.barrel.Y, rig.barrel.Z) * .52f :
                        OtherSide.Blade * reach;
                    leftAxis = pistol ? rig.barrel * .52f :
                        new V(axis.X, -axis.Y, axis.Z) * length;
                }
                float between = 9, floor = 9, body = 9, arm = 9, legs = 9;

                public float GuardForward { get; private set; }
                public float LeadForward { get; private set; }

                public float AimError { get; private set; }
                public int Shots { get; private set; }

                public float GuardZ, LeadZ;

                /// <summary>Degrees the solver has to move the arms to keep the weapons clear.</summary>
                public float Moved => 2f * 57.3f * (MathF.Acos(Math.Min(1f, MathF.Abs(solver.Shoulder.W))) + MathF.Acos(Math.Min(1f, MathF.Abs(solver.Wrist.W))) +
                    MathF.Acos(Math.Min(1f, MathF.Abs(solver.LeadShoulder.W))) + MathF.Acos(Math.Min(1f, MathF.Abs(solver.LeadWrist.W))));

                public void Visit(V[] at, Q[] turn, bool left, bool hit = false)
                {
                    var r = at[19] + V.Transform(rightPalm, turn[19]);
                    var l = at[24] + V.Transform(leftPalm, turn[24]);
                    var right = new SwordGuard.Sword(r, r + V.Transform(rightAxis, turn[19]), rightTail);
                    var other = new SwordGuard.Sword(l, l + V.Transform(leftAxis, turn[24]), leftTail);
                    var lead = left ? other : right;
                    var guard = left ? right : other;
                    int h = left ? 19 : 24;
                    lead = solver.Fit(at, h, guard, lead, 1f / Hz, left ? gun : rightGun);
                    if (hit && (left ? gun : rightGun))
                    {
                        Shots++;
                        AimError = Math.Max(AimError, V.Distance(lead.Tip, left ? other.Tip : right.Tip));
                    }
                    V Lift(V point) => at[h - 2] + V.Transform(point - at[h - 2], solver.Shoulder);
                    V Adjust(V point) => Lift(at[h]) + V.Transform(point - at[h], solver.Wrist * solver.Shoulder);
                    var a = Adjust(guard.Grip);
                    var b = Adjust(guard.Tip);
                    GuardZ = b.Z;
                    LeadZ = lead.Tip.Z;
                    GuardForward = V.Normalize(b - a).Z;
                    LeadForward = V.Normalize(lead.Tip - lead.Grip).Z;
                    var elbow = Lift(at[h - 1]);
                    between = Math.Min(between, OtherSide.Apart(a, b, lead.Grip, lead.Tip));
                    floor = Math.Min(floor, Math.Min(b.Y, lead.Tip.Y));
                    arm = Math.Min(arm, Math.Min(OtherSide.Apart(elbow, a, lead.Grip, lead.Tip),
                        OtherSide.Apart(at[left ? 22 : 17] + V.Transform(at[left ? 23 : 18] - at[left ? 22 : 17], solver.LeadShoulder), lead.Grip, a, b)));
                    void CheckEdge(V from, V to)
                    {
                        body = Math.Min(body, OtherSide.Apart(from, to, at[3], at[14]));
                        for (int k = 4; k <= 8; k += 4)
                            legs = Math.Min(legs, Math.Min(OtherSide.Apart(from, to, at[k], at[k+1]),
                                OtherSide.Apart(from, to, at[k+1], at[k+2])));
                    }
                    var butt = a - V.Normalize(b - a) * (left ? rightTail : leftTail);
                    var otherButt = lead.Grip - V.Normalize(lead.Tip - lead.Grip) * (left ? leftTail : rightTail);
                    if (leftTail + rightTail > 0)
                    {
                        between = Math.Min(between, OtherSide.Apart(butt, b, otherButt, lead.Tip));
                        floor = Math.Min(floor, Math.Min(butt.Y, otherButt.Y));
                    }
                    CheckEdge(butt, b);
                    CheckEdge(otherButt, lead.Tip);
                }

                public void Report(Action<bool, string> check, string label)
                {
                    check(between >= .04f && floor >= .025f && arm >= .064f && body >= .17f && legs >= .075f,
                        $"{label} minimum cm blades {between*100:0.0}, ground {floor*100:0.0}, arm {arm*100:0.0}, torso {body*100:0.0}, legs {legs*100:0.0}");
                }
            }
        }
    }
}
