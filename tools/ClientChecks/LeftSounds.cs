using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OpenVCO.Formats.Animation;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>What is heard of the left hand: every blow calls its hit once, at the frame its weapon strikes.</summary>
    static class LeftSounds
    {
        static readonly float[] Rates = { 8f, 15f, 24f, 30f, 60f, 144f };

        static List<(float At, AnimationEvent Event)> Calls(AnimationClip clip) => // as ActorAnimator.EventsOf
            clip.Events.Select(e => ((e.ClampedFrame(clip) - clip.StartFrame) / OtherSide.Fps / (clip.Speed > 0f ? clip.Speed : 1f), e)).OrderBy(c => c.Item1).ToList();
        static bool Hit(AnimationEvent e) => e.Name.Trim().StartsWith("asub", StringComparison.OrdinalIgnoreCase);
        static bool Shot(AnimationEvent e) => e.Name.Trim().Equals("pat39", StringComparison.OrdinalIgnoreCase);

        /// <summary>The calls of a blow that runs for so long (or is broken off then) at a steady rate, with the time of each tick.</summary>
        static List<(float At, AnimationEvent Event)> Play(List<(float At, AnimationEvent Event)> calls, float length, float tick)
        {
            var heard = new List<(float, AnimationEvent)>();
            int fired = 0;
            for (int i = 1; ; i++)
            {
                float now = Math.Min(i * tick, length);
                while (OtherSide.Due(calls, ref fired, now, out var e)) heard.Add((now, e));
                if (now >= length) return heard;
            }
        }

        static string Once(List<(float At, AnimationEvent Event)> calls, float contact, float length, float frame)
        {
            foreach (float rate in Rates)
            {
                float tick = frame * OtherSide.Fps / rate;
                var heard = Play(calls, length, tick);
                var hits = heard.Where(c => Hit(c.Event)).ToList();
                if (hits.Count != 1) return $"{hits.Count} hits at {rate} pictures a second";
                if (hits[0].At < contact - .001f || hits[0].At > contact + tick + .001f) return $"hit at {hits[0].At:0.000} instead of {contact:0.000}";
                if (heard.Count(c => OtherSide.Shout(c.Event)) > 1) return "two shouts";
                if (Play(calls, contact - frame * .1f, tick).Any(c => Hit(c.Event))) return "a hit though broken off before";
            }
            return null;
        }

        /// <summary>A pistol fires from afar, the blade beside it strikes only what it reaches.</summary>
        static void Reach(Action<bool, string> check)
        {
            int Together(int main, int left, float distance, bool captain, int blows = 12)
            {
                int count = 0, joint = 0;
                for (int i = 0; i < blows; i++) if (OtherSide.Joint(ref count, main, left, distance, captain)) joint++;
                return joint;
            }
            foreach (int left in new[] { 2, 4, 8 })
            {
                foreach (float far in new[] { -1f, 2.6f, 5f, 10f, 12f }) check(Together(5, left, far, false) == 0, $"pistol and left {left}, a monster at {far} m: the pistol fires alone");
                foreach (float far in new[] { -1f, 3.6f, 12f }) check(Together(5, left, far, true) == 0, $"pistol and left {left}, a captain at {far} m: the pistol fires alone");
                check(Together(5, left, 2.4f, false) == 4 && Together(5, left, 3.4f, true) == 4, $"pistol and left {left}: every third blow with both where the blade reaches");
                int count = 0, first = 0;
                for (int i = 0; i < 7; i++) OtherSide.Joint(ref count, 5, left, 10f, false);
                for (int i = 1; first == 0 && i < 9; i++) if (OtherSide.Joint(ref count, 5, left, 1.5f, false)) first = i;
                check(first == 3, $"pistol and left {left}: shots from afar do not count, the third blow close by is the first with both ({first})");
            }
            foreach (float far in new[] { -1f, 2f, 6f, 12f }) check(Together(5, 5, far, false) == 4, $"two pistols at {far} m: every third with both");
            foreach (int main in new[] { 2, 4, 8 })
            foreach (int left in new[] { 2, 4, 5, 8 }) check(Together(main, left, -1f, false) == 4, $"main {main}, left {left}: as before without a known distance");

            (float X, float Z, bool Captain) At(float yaw, float distance, bool captain = false) =>
                (distance * MathF.Sin(yaw * MathF.PI / 180f), distance * MathF.Cos(yaw * MathF.PI / 180f), captain);
            float Seen(float yaw, params (float, float, bool)[] all) => OtherSide.Faced(all, yaw).Distance;
            foreach (float yaw in new[] { 0f, 77f, 180f, 301.5f })
            {
                check(MathF.Abs(Seen(yaw, At(yaw, 2f)) - 2f) < .01f, $"facing {yaw}: the monster in front is found");
                check(Seen(yaw, At(yaw, 10f)) < 0f, $"facing {yaw}: one at 10 m is out of reach");
                check(Seen(yaw, At(yaw + 90f, 2f), At(yaw + 180f, 1.5f)) < 0f, $"facing {yaw}: beside and behind him does not count");
                check(Seen(yaw, At(yaw + 60f, 1.5f), At(yaw, 10f)) < 0f, $"facing {yaw}: a bystander beside the line does not bring the blade out");
                check(Seen(yaw, At(yaw, 2f), At(yaw + 1f, 9f)) < 0f, $"facing {yaw}: two on one line, one out of reach: not known");
                check(MathF.Abs(Seen(yaw, At(yaw + 5f, 2f), At(yaw + 40f, 9f)) - 2f) < .01f, $"facing {yaw}: others elsewhere do not matter");
                check(OtherSide.Faced(new[] { At(yaw, 3.3f, true) }, yaw) is (> 3f, true) && Seen(yaw, At(yaw, 3.3f)) < 0f, $"facing {yaw}: a captain is reached at 3.3 m, a monster is not");
            }
            check(Seen(0f) < 0f, "nobody there: not known");
        }

        /// <summary>The hammer of a pistol: once for a shot, clear of it, and in no movement that repeats itself.</summary>
        static void Hammers(Action<bool, string> check, CaptainMoves moves, string assets)
        {
            const float click = .21f; // length of our own sound, seconds
            foreach (var clip in moves.Clips.Clips)
            {
                int at = OtherSide.Hammer(clip);
                if (clip.Name.StartsWith("attack6_", StringComparison.OrdinalIgnoreCase)) continue; // a musket: HammerClickChecks
                if (!clip.Name.StartsWith("attack5_", StringComparison.OrdinalIgnoreCase)) { if (at >= 0) check(false, $"{moves.File} {clip.Name}: a hammer in a clip that is no plain pistol shot"); continue; }
                float shot = clip.Events.Where(Shot).Select(e => e.ClampedFrame(clip) - clip.StartFrame).DefaultIfEmpty(-1).Min();
                check(shot >= 0f && at >= 0 && (shot - at) / OtherSide.Fps >= click, $"{moves.File} {clip.Name}: hammer at frame {at}, shot at {shot}");
            }
            check(OtherSide.Hammer(moves.Clips.Find("attacking5")) < 0 && OtherSide.Hammer(null) < 0, $"{moves.File}: none while he only stands there");
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, "StreamingAssets", "OpenVCO", $"offhand_pistol.{moves.Sex}{(moves.Modern ? ".new" : "")}.json")));
            float fps = json.RootElement.GetProperty("fps").GetSingle();
            foreach (var arm in json.RootElement.GetProperty("clips").EnumerateObject())
            {
                var cocks = arm.Value.TryGetProperty("events", out var events) ? events.EnumerateArray().Where(e => e.GetProperty("name").GetString() == "cock").Select(e => e.GetProperty("frame").GetInt32()).ToList() : new List<int>();
                bool after = arm.Name is "reload" or "recock";
                bool good = after ? cocks.Count == 1 && (arm.Value.GetProperty("frames").GetArrayLength() - cocks[0]) / fps >= click : cocks.Count == 0;
                check(good, $"{moves.File} left pistol, {arm.Name}: {cocks.Count} time(s) cocked" + (after ? ", over before the movement ends" : ""));
            }
        }

        public static void Run(Action<bool, string> check, string assets)
        {
            Reach(check);
            foreach (var moves in CaptainMoves.All("the sounds of the left hand"))
            {
                string who = moves.File;
                Hammers(check, moves, assets);
                bool man = moves.Sex == "man";
                var known = new List<string>();
                foreach (bool pair in new[] { false, true })
                foreach (bool cuts in new[] { false, true }) known.AddRange(OtherSide.Blows(man, false, cuts, moves.Modern, pair));
                foreach (int main in new[] { 2, 4, 5, 8 })
                foreach (string name in known.Distinct())
                {
                    var clip = moves.Clips.Find(name);
                    var made = OtherSide.Of(moves.Skeleton, clip, moves.Clips.Find(OtherSide.GuardClip(main)), moves.Modern, .95f, out int strike, main: main);
                    string bad = made == null ? "no movement" : Once(Calls(clip), strike / OtherSide.Fps, (made.Root.Length - 1) / OtherSide.Fps, 1f / OtherSide.Fps);
                    check(bad == null, $"{who} main {main}, left {name}: hit heard once at the contact" + (bad == null ? "" : ", but " + bad));
                }

                using (var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, "StreamingAssets", "OpenVCO", $"offhand_blade.{moves.Sex}{(moves.Modern ? ".new" : "")}.json"))))
                {
                    float fps = json.RootElement.GetProperty("fps").GetSingle();
                    foreach (var arm in json.RootElement.GetProperty("clips").EnumerateObject())
                    {
                        if (!arm.Value.TryGetProperty("events", out var events)) continue;
                        foreach (var e in events.EnumerateArray().Where(e => e.GetProperty("name").GetString() == "hit"))
                            foreach (int school in new[] { 2, 4, 8 })
                            for (int n = 1; n <= 2; n++)
                            {
                                float hit = e.GetProperty("frame").GetInt32() / fps, length = arm.Value.GetProperty("frames").GetArrayLength() / fps;
                                string bad = Once(OtherSide.Fitted(Calls(moves.Clips.Find($"attack{school}_{n}")), hit, length), hit, length, 1f / fps);
                                check(bad == null, $"{who} arm alone, {arm.Name} with attack{school}_{n}: hit heard once at the contact" + (bad == null ? "" : ", but " + bad));
                            }
                    }
                }

                var barrel = System.Numerics.Vector3.UnitX;
                foreach (int main in new[] { 2, 4, 5, 8 })
                for (int n = 1; n <= 6; n++)
                {
                    var clip = moves.Clips.Find($"attack{main}_{n}");
                    if (clip == null || !clip.Events.Any(e => OtherSide.Strikes(e.Name))) continue;
                    foreach (int left in new[] { 2, 4, 8, 5 })
                    for (int form = 0; form < OtherSide.JointForms; form++)
                    {
                        string label = $"{who} attack{main}_{n} with left {left}, joint strike {form}";
                        var source = moves.Clips.Find($"attack{left}_1");
                        var joint = OtherSide.Together(moves.Skeleton, clip, moves.Clips.Find(OtherSide.JointGuard(main)), source, main, left, barrel, out int impact, form);
                        if (joint == null) { check(false, label + ": no movement"); continue; }
                        int last = joint.Root.Length - 1;
                        float contact = impact + OtherSide.Lag(form, left, last - impact, main);
                        var first = Calls(clip);
                        if (left == 5)
                        {
                            check(contact == impact && clip.Events.Any(e => e.ClampedFrame(clip) - clip.StartFrame == impact), label + ": the pistol fires on the marker");
                            continue;
                        }
                        var calls = OtherSide.SecondSounds(Calls(source), first, contact);
                        string bad = contact >= last ? "it lands after the end" : Once(calls, contact, last, 1f);
                        if (bad == null && first.Concat(calls).Count(c => OtherSide.Shout(c.Event)) > Math.Max(1, first.Count(c => OtherSide.Shout(c.Event)))) bad = "he shouts twice";
                        if (bad == null && calls.Any(c => Shot(c.Event))) bad = "a blade shoots";
                        check(bad == null, label + ": hit heard once at the left contact" + (bad == null ? "" : ", but " + bad));
                    }
                }
            }
            float twice = 20f * MathF.Log10(1f + OtherSide.SecondLoudness(true, true));
            check(twice > 2f && twice < 3.1f && OtherSide.SecondLoudness(false, true) == 1f && OtherSide.SecondLoudness(true, false) == 1f,
                $"two equal sounds at one moment are {twice:0.0} dB louder than one");
        }
    }
}
