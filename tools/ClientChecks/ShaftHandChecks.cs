using System;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The supporting right hand on the shaft (ShaftHand): it holds in the run and in every blow, and the elbow never jumps.</summary>
    static class ShaftHandChecks
    {
        public static void Run(Action<bool, string> check)
        {
            check(ShaftHand.Of("running1") && ShaftHand.Of("attack1_3") && !ShaftHand.Of("attack11_1") && !ShaftHand.Of("standing0") && !ShaftHand.Of("die1"), "the hand goes to the shaft in the clips of stance 1 only");
            foreach (var moves in CaptainMoves.All("the supporting hand on the shaft"))
            {
                Console.WriteLine("reads " + moves.File + " for the supporting hand on the shaft");
                string models = Path.Combine(Environment.GetEnvironmentVariable("VCO_CLIENT_PATH"), "resource", "MODELS", "object");
                var skeleton = moves.Skeleton;
                var figure = GmModel.Load(Path.Combine(models, "actor", "main", moves.Sex + ".GM"));
                var body = GmModel.Load(Path.Combine(models, "actor", "body", moves.Sex == "woman" ? "3403001.GM" : "3401001.GM"));
                Matrix4x4 Fist(string label, int bone)
                {
                    var m = figure.Labels.First(l => l.Name.Equals(label, StringComparison.OrdinalIgnoreCase)).Matrix;
                    // The male rig can lack a fingertip label. Match ActorFactory.FistShift.
                    Vector3? Tip(GmModel g) => g.Labels.Where(l => l.BoneIndex == bone + 1 &&
                        l.Name?.EndsWith("Finger0Nub", StringComparison.OrdinalIgnoreCase) == true)
                        .Select(l => (Vector3?)l.Matrix.Translation).FirstOrDefault();
                    if (Tip(body) is Vector3 visible && Tip(figure) is Vector3 bind) m.Translation += visible - bind;
                    return m * skeleton.InverseBind[bone];
                }
                foreach (int model in new[] { 4000161, 4000191, 4001350, 4002416, 4002417, 4003085, 4003086 })
                {
                    string path = Path.Combine(models, model + ".gm");
                    if (!File.Exists(path)) path = Path.Combine(models, "xinwuqi", model + ".gm");
                    var gun = GmModel.Load(path);
                    bool mirrored = ShaftHand.MirrorModel(gun);
                    check(mirrored == (model != 4002417), $"{model} long gun handedness");
                    var mount = (mirrored ? Matrix4x4.CreateScale(-1f, 1f, 1f) : Matrix4x4.Identity) * Fist("s_weapon2", ShaftHand.Holding);
                    var stock = ShaftHand.Stock(gun, mount, Fist("s_weapon", ShaftHand.Hand));
                    float muzzle = gun.Objects.Where(o => o.TriangleCount > 0).Max(o =>
                        gun.Buffers[o.BufferIndex].Positions.Skip(o.FirstVertex).Take(o.VertexCount).Max(v => v.Z));
                    float grab = DrawStroke.GunGrab(muzzle, .51f);
                    check(grab > .4f && grab <= .51f && grab + .064f < muzzle, $"{model} initial grip stays below muzzle");
                    check(stock != null && stock.Shaft.Length >= 12, $"{moves.File} gun {model} has a continuous stock");
                    if (stock == null) continue;
                    foreach (string name in new[] { "standing6", "walking6", "running6", "attacking6" })
                    {
                        var clip = moves.Clips.Find(name);
                        check(ShaftHand.CarryingGun(name) && clip != null, $"{moves.File} has gun carry {name}");
                        if (clip == null) continue;
                        var at = new Vector3[26];
                        var turn = new Quaternion[26];
                        float gap = 0, error = 0, reachError = 0, swing = 0;
                        for (int f = clip.StartFrame; f <= clip.EndFrame; f++)
                        {
                            OtherSide.Pose(skeleton, f, turn, at);
                            var palm = at[19] + Vector3.Transform(stock.Palm, turn[19]);
                            gap = Math.Max(gap, stock.Nearest(palm, at[24], turn[24], out var target, out _));
                            error = Math.Max(error, stock.Nearest(target, at[24], turn[24], out _, out _));
                            // The glove and the stock shape can shift the palm substantially.
                            // Check the actual elbow arc to the target instead
                            // of assuming a fixed distance implies anatomical reachability.
                            var inv = Quaternion.Inverse(turn[18]);
                            var upper = Vector3.Transform(at[17] - at[18], inv);
                            var lower = Vector3.Transform(palm - at[18], inv);
                            var want = target - at[17];
                            float a = upper.X * lower.X + upper.Z * lower.Z;
                            float b = upper.X * lower.Z - upper.Z * lower.X;
                            float c = (upper.LengthSquared() + lower.LengthSquared() - want.LengthSquared()) * .5f - upper.Y * lower.Y;
                            float mid = MathF.Atan2(b, a), delta = MathF.Acos(Math.Clamp(c / MathF.Sqrt(a * a + b * b), -1f, 1f));
                            static float Wrap(float radians) => MathF.Atan2(MathF.Sin(radians), MathF.Cos(radians));
                            float one = Wrap(mid + delta), two = Wrap(mid - delta);
                            float change = MathF.Abs(one) < MathF.Abs(two) ? one : two;
                            var joint = skeleton.Animation.Rotations[18][f];
                            float bend = -Wrap(2f * MathF.Atan2(joint.Y, joint.W));
                            change = bend - Math.Clamp(bend - change, Math.Min(bend, 3f * MathF.PI / 180f), Math.Max(bend, 140f * MathF.PI / 180f));
                            var ray = Vector3.Transform(Vector3.Transform(lower, Quaternion.CreateFromAxisAngle(Vector3.UnitY, change)) - upper, turn[18]);
                            reachError = Math.Max(reachError, MathF.Abs(ray.Length() - want.Length()));
                            swing = Math.Max(swing, MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(ray), Vector3.Normalize(want)), -1f, 1f)));
                        }
                        check(gap < .32f && error < .0001f && reachError < .001f && swing < 50f * MathF.PI / 180f,
                            $"{moves.File} {model} {name} stock target lies on mesh centreline within reach, {gap*100:0.0} cm correction, {reachError*1000:0.00} mm residual, {swing*57.296f:0.0} degrees");
                    }
                }
                check(!ShaftHand.CarryingGun("attack6_1") && !ShaftHand.CarryingGun("skill6_1") &&
                      !ShaftHand.CarryingGun("wound6"), "Carrying the gun leaves fire, skills and hit reactions alone");
                // axes with the blade on +X hang mirrored in the left hand (ActorFactory.CarriedTurn)
                foreach (var (axe, mirrored) in new[] { (4001220, true), (4001240, true), (4001310, false) })
                {
                    var toHand = (mirrored ? Matrix4x4.CreateScale(-1f, 1f, 1f) : Matrix4x4.Identity) * Fist("s_weapon2", ShaftHand.Holding);
                    var model = GmModel.Load(Path.Combine(models, axe + ".gm"));
                    check(ShaftHand.MirrorModel(model) == mirrored, $"{axe} shaft handedness");
                    var hold = ShaftHand.Of(model, toHand, Fist("s_weapon", ShaftHand.Hand));
                    check(hold != null, moves.File + ", " + axe + ": the model has a shaft for two hands");
                    if (hold == null) continue;
                    foreach (var clip in moves.Clips.Clips.Where(c => ShaftHand.Of(c.Name) && !c.Name.StartsWith("skill")).OrderBy(c => c.Name))
                    {
                        float before = 0f, after = 0f, askew = 0f, jump = 0f, own = 0f, least = 1f;
                        var last = default(ShaftHand.Arm); var lastOwn = last;
                        for (float f = clip.StartFrame; f <= clip.EndFrame; f += .25f)
                        {
                            var turn = new Quaternion[26]; var at = new Vector3[26];
                            int a = (int)f, b = Math.Min(a + 1, clip.EndFrame);
                            for (int i = 0; i < 26; i++)
                            {
                                int p = skeleton.Parents[i];
                                var q = Quaternion.Slerp(skeleton.Animation.Rotations[i][a], skeleton.Animation.Rotations[i][b], f - a);
                                turn[i] = i == 0 || p < 0 ? q : Quaternion.Normalize(turn[p] * q);
                                at[i] = i == 0 || p < 0 ? Vector3.Zero : at[p] + Vector3.Transform(skeleton.Offsets[i], turn[p]);
                            }
                            var arm = new ShaftHand.Arm { Collar = at[16], Blade = turn[16], Shoulder = at[17], Elbow = at[18], Wrist = at[19], Upper = turn[17], Fore = turn[18], Hand = turn[19] };
                            var was = arm;
                            float Gap(ShaftHand.Arm x, out Vector3 along) => hold.Nearest(x.Wrist + Vector3.Transform(hold.Palm, x.Hand), at[24], turn[24], out _, out along);
                            before = Math.Max(before, Gap(arm, out _));
                            least = Math.Min(least, hold.Hold(ref arm, at[24], turn[24], 1f));
                            after = Math.Max(after, Gap(arm, out var way));
                            askew = Math.Max(askew, MathF.Acos(Math.Min(1f, Vector3.Dot(way, Vector3.Transform(hold.Through, arm.Hand)))) * 57.3f);
                            // the elbow about the shoulder, in degrees a frame of the file, beside the clip's own
                            if (f > clip.StartFrame)
                            {
                                float Turned(Vector3 u, Vector3 v) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(u), Vector3.Normalize(v)), -1f, 1f)) * 57.3f * 4f;
                                jump = Math.Max(jump, Turned(arm.Elbow - arm.Shoulder, last.Elbow - last.Shoulder));
                                own = Math.Max(own, Turned(was.Elbow - was.Shoulder, lastOwn.Elbow - lastOwn.Shoulder));
                            }
                            last = arm; lastOwn = was;
                        }
                        check(after < .025f && askew < (before > .2f ? 40f : moves.Modern ? 15f : 5f), // in a far swing the hand lies less in line for a moment
                            $"{moves.File}, {axe}: hand on the shaft in {clip.Name} ({before * 100f:0.0} cm off before, {after * 100f:0.0} cm now, {askew:0} degrees askew, weight {least:0.00})");
                        check(jump < Math.Max(60f, own * 1.6f), $"{moves.File}, {axe}: the elbow swings evenly in {clip.Name} ({jump:0} degrees a frame at most, {own:0} in 0.70's clip)");
                    }
                }
            }
        }
    }
}
