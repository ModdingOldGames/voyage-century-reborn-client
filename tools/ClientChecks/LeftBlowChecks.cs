using System;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The blows of the left hand (OtherSide), made from the player's own clips: the whole body moves, the feet stay.</summary>
    static partial class LeftBlowChecks
    {
        public static void Run(Action<bool, string> check, string assets)
        {
            CheckDraws(check, assets);
            foreach (var moves in CaptainMoves.All("blows of the left hand"))
            {
                bool modern = moves.Modern; string sex = moves.Sex;
                var skeleton = moves.Skeleton; var clips = moves.Clips;
                Console.WriteLine("reads " + moves.File + " for the blows of the captains");
                // the right hand's blows of the six stances: without a hit moment the server's blow has no sound, spark or flinch in time
                // (0.70 itself left the mark out of the woman's attack2_4 in the newer set)
                for (int stance = 1; stance <= 6; stance++)
                {
                    var dumb = clips.Clips.Where(c => System.Text.RegularExpressions.Regex.IsMatch(c.Name, "^attack" + stance + "_[1-6]$") && !c.Events.Any(e => OtherSide.Strikes(e.Name))
                        && !(modern && sex == "woman" && c.Name == "attack2_4")).Select(c => c.Name).ToList();
                    check(dumb.Count == 0, $"{moves.File}: every blow of stance {stance} has a hit moment" + (dumb.Count == 0 ? "" : ", but not " + string.Join(", ", dumb)));
                }
                var rig = new Rig(moves, assets);
                rig.CheckSwords(check, assets);
                foreach (var (pistol, cuts) in new[] { (false, false), (false, true), (true, false) })
                {
                    string what = sex + (modern ? " (new)" : "") + (pistol ? ", pistol" : cuts ? ", cut" : ", thrust");
                    var names = OtherSide.Blows(sex == "man", pistol, cuts, modern);
                    check(names.Distinct().Count() >= 2, what + ": at least two different blows");
                    foreach (string name in names)
                    {
                        var clip = clips.Find(name);
                        bool strikes = clip != null && clip.Events.Any(e => OtherSide.Strikes(e.Name));
                        check(strikes, $"{moves.File}: {name}, played by the left hand, has a hit moment");
                        if (!strikes) continue;
                        check(clip.Speed <= 0f || clip.Speed == 1f, $"{what}: {name} runs at the plain speed");
                        int hit = clip.Events.Where(e => OtherSide.Strikes(e.Name)).Min(e => e.Frame), first = pistol ? hit - 5 : clip.StartFrame;
                        foreach (int main in new[] { 2, 4 })
                        {
                            var guard = clips.Find("attacking" + main);
                            int stand = pistol || modern ? guard.StartFrame : -1;
                            var made = OtherSide.Of(skeleton, clip, guard, modern, .95f, out int strike, main: main);
                            string label = $"{what}, main {main}: {name}";
                            check(made != null, label + " has a usable clip");
                            if (made == null) continue;
                            check(strike == hit - first, label + " keeps its hit marker");
                            rig.Check(check, label, made, guard, clip, strike);

                            int n = made.Root.Length;
                            float slide = 0f, wrung = 0f, jerk = 0f, bodies = 9f, blades = 9f, left = 0f, chest = 0f, floor = 9f;
                            var own = new Quaternion[26]; var ownAt = new Vector3[26];
                            var bind = new Quaternion[26];
                            for (int b = 0; b < 26; b++) bind[b] = Quaternion.CreateFromRotationMatrix(skeleton.BindWorld[b]);
                            Quaternion before = default;
                            Vector3 start = default;
                            for (int f = 0; f < n; f++)
                            {
                                OtherSide.Pose(skeleton, stand >= 0 ? stand : first + f, own, ownAt);
                                var turn = new Quaternion[26]; var at = new Vector3[26];
                                for (int b = 0; b < 26; b++)
                                {
                                    int p = skeleton.Parents[b];
                                    turn[b] = b == 0 || p < 0 ? made.Turns[f][b] : turn[p] * made.Turns[f][b];
                                    at[b] = b == 0 || p < 0 ? made.Root[f] : at[p] + Vector3.Transform(skeleton.Offsets[b], turn[p]);
                                }
                                // a thigh twisted against the hips wrings the skirt of a coat
                                foreach (int thigh in new[] { 4, 8 })
                                {
                                    var q = Quaternion.Inverse(turn[3] * Quaternion.Inverse(bind[3])) * (turn[thigh] * Quaternion.Inverse(bind[thigh]));
                                    float a = 2f * MathF.Atan2(q.Y, q.W);
                                    wrung = Math.Max(wrung, MathF.Abs(a - MathF.Tau * MathF.Round(a / MathF.Tau)) * 57.3f);
                                    if (f > 0) jerk = Math.Max(jerk, 2f * MathF.Acos(Math.Min(1f, MathF.Abs(Quaternion.Dot(made.Turns[f][thigh], made.Turns[f - 1][thigh])))) * 57.3f);
                                }
                                foreach (int ankle in new[] { 6, 10 }) slide = Math.Max(slide, Vector3.Distance(at[ankle], made.Ankles[f][ankle == 6 ? 0 : 1]));
                                Vector3 r = Vector3.Transform(OtherSide.Blade, turn[19]), l = Vector3.Transform(new Vector3(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z), turn[24]);
                                if (f == strike && !pistol)
                                {
                                    var tip = at[24] + l * .65f;
                                    check(at[24].Z > .35f && tip.Z > .90f && Math.Abs(tip.X) < .45f,
                                        $"{label} reaches forward with the left fist {at[24].Z:0.00} m, blade tip {tip.Z:0.00} m, off line {tip.X:0.00} m");
                                }
                                bodies = Math.Min(bodies, Math.Min(OtherSide.Apart(at[19] + r * .15f, at[19] + r * .9f, at[3], at[14]) - .15f, OtherSide.Apart(at[24] + l * .15f, at[24] + l * .65f, at[3], at[14]) - .15f));
                                blades = Math.Min(blades, OtherSide.Apart(at[19], at[19] + r * .85f, at[24], at[24] + l * .65f));
                                floor = Math.Min(floor, Math.Min((at[19] + r * .9f).Y, (at[24] + l * .65f).Y));
                                if (f == 0) { before = pistol ? own[14] : turn[14]; start = at[24]; } // a shot turns out of the guard
                                left = Math.Max(left, Vector3.Distance(at[24], start));
                                chest = Math.Max(chest, 2f * MathF.Acos(Math.Min(1f, MathF.Abs(Quaternion.Dot(before, turn[14])))) * 57.3f);
                            }
                            check(slide < .004f, $"{what}: the feet of {name} stay on their steps ({slide * 100f:0.0} cm off)");
                            check(wrung < 135f && jerk < (modern ? 125f : 75f), $"{what}: the coat is not wrung in {name} (thigh against hips {wrung:0} degrees, {jerk:0} a frame)");
                            check(made.Lowered < .18f, $"{what}: the hips go down {made.Lowered * 100f:0.0} cm for {name}");
                            check(left > .25f && chest > 14f, $"{what}: hand and chest move in {name} ({left:0.00} m, {chest:0} degrees)");
                            check(pistol || bodies > .02f && blades > .04f && floor > .05f, $"{what}: both blades stay clear in {name} (body {bodies * 100f:0} cm, each other {blades * 100f:0} cm, ground {floor * 100f:0} cm; the guard hand turned by {made.Guarded:0} degrees)");
                            check((hit - first) / 15f <= .74f, $"{what}: {name} strikes within {(hit - first) / 15f:0.00} s of {(n - 1) / 15f:0.00} s");
                        }
                    }
                }
            }
        }

        static float Degrees(Quaternion q) => 2f * MathF.Acos(Math.Min(1f, MathF.Abs(q.W))) * 57.3f;
    }
}
