using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using OpenVCO.Formats.Animation;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>Cocking a gun: the sound the owner chose, once for each shot and at the right moment, and never one of 0.70's.</summary>
    static class HammerClickChecks
    {
        const float Swing = 2.1f; // the server's AttackMilliseconds of SKILL_SHOT

        // the files as the owner heard them
        static readonly (string School, string Sound, string Sha)[] Chosen =
        {
            ("attack5_", "own/cock-pistol", "8fac6b6e904f98058f0c16e1f5fd85b1d3009d902b98271971c5534343c58eb8"),
            ("attack6_", "own/cock-musket", "03967329e0c85103bd53ec78cef54ff86522ecb157f5934288036fb01a057f5e"),
        };

        /// <summary>One clip played some times over, looked at <paramref name="rate"/> times a second.</summary>
        static List<(float At, string Sound)> Play(AnimationClip clip, int shots, float rate, HammerClick hammer)
        {
            var heard = new List<(float, string)>();
            float length = (clip.EndFrame - clip.StartFrame) / OtherSide.Fps;
            for (int shot = 0; shot < shots; shot++)
            for (int i = 0; i <= MathF.Min(length, Swing) * rate; i++)
            {
                float now = 1f + shot * Swing + i / rate;
                string sound = hammer.Right(clip, i / rate * OtherSide.Fps, shot, now);
                if (sound != null) heard.Add((now - 1f - shot * Swing, sound));
            }
            return heard;
        }

        public static void Run(Action<bool, string> check, string assets)
        {
            foreach (var (school, sound, sha) in Chosen)
            {
                string file = Path.Combine(assets, "OpenVCO", "Resources", "OpenVCO", "Weapons", sound.Substring(4) + ".wav");
                check(File.Exists(file) && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).Equals(sha, StringComparison.OrdinalIgnoreCase), sound + ": the sound the owner chose, unchanged");
                string meta = File.Exists(file + ".meta") ? File.ReadAllText(file + ".meta") : "";
                check(meta.Contains("compressionFormat: 0") && meta.Contains("normalize: 0") && meta.Contains("forceToMono: 0"), sound + ": Unity neither packs it nor changes its loudness");
                var clip = new AnimationClip { Name = school + "1" };
                check(OtherSide.Cocking(clip) == sound, school + "1 is cocked with " + sound);
            }
            check(OtherSide.CockLoudness == .5f, "locks play at the volume their files are levelled for");
            check(OtherSide.Cocking(null) == null && OtherSide.HammerSound == Chosen[0].Sound, "the left pistol has the same sound as the right one");

            // 0.70's sounds of putting on a gun and of a bolt: the first only for drawing, the second nowhere
            string runtime = Path.Combine(assets, "OpenVCO", "Runtime");
            foreach (string source in new[] { "Audio/ActorSounds.cs", "World/JointStrike.cs", "World/HammerClick.cs", "World/OffhandArm.cs" })
            {
                string text = File.ReadAllText(Path.Combine(runtime, source));
                check(!text.Contains("3015") && !text.Contains("5074"), source + ": neither SE3015 nor SE5074 when a gun is cocked");
            }
            check(File.ReadAllText(Path.Combine(runtime, "World/WeaponsAway.cs")).Contains("\"gun\" or \"pistol\" or \"longpistol\" => \"SE3015\""), "drawing a gun keeps SE3015");

            check(!Directory.EnumerateFiles(runtime, "*.cs", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains("SE5074")), "no bolt anywhere in the client");

            foreach (var moves in CaptainMoves.All("cocking a gun"))
            {
                foreach (var clip in moves.Clips.Clips)
                {
                    string sound = Chosen.FirstOrDefault(c => clip.Name.StartsWith(c.School, StringComparison.OrdinalIgnoreCase)).Sound;
                    if (sound == null)
                    {
                        if (Play(clip, 1, 30f, new HammerClick()).Count > 0) check(false, $"{moves.File} {clip.Name}: a hammer in a clip that is no plain shot of a gun");
                        continue;
                    }
                    float shot = clip.Events.Where(e => e.Name.Trim() == "pat39").Select(e => (e.ClampedFrame(clip) - clip.StartFrame) / OtherSide.Fps).DefaultIfEmpty(-1f).Min();
                    foreach (float rate in new[] { 10f, 30f, 144f })
                    {
                        var heard = Play(clip, 3, rate, new HammerClick());
                        check(heard.Count == 3 && heard.All(h => h.Sound == sound && h.At >= shot - .401f && h.At <= shot - .4f + 1f / rate + .001f),
                            $"{moves.File} {clip.Name} at {rate} pictures a second: {sound} once before each of three shots, 0.4 s ahead ({string.Join(" ", heard.Select(h => $"{shot - h.At:0.00}"))})");
                    }
                }
                foreach (var (school, _, _) in Chosen)
                    check(moves.Clips.Clips.Count(c => c.Name.StartsWith(school, StringComparison.OrdinalIgnoreCase)) == 6, $"{moves.File}: six plain shots {school}");

                var pistol = moves.Clips.Find("attack5_1");
                int at = OtherSide.Hammer(pistol);
                var both = new HammerClick();
                check(both.Right(pistol, at, 1, 5f) != null && both.Left(5.05f) == null && both.Left(5.5f) != null, moves.File + ": both pistols cocked at one moment are heard once, later ones again");
                var other = new HammerClick();
                check(other.Left(5f) != null && other.Right(pistol, at, 1, 5.05f) == null && other.Right(pistol, at + 4, 1, 5.3f) == null, moves.File + ": nor is the right one made up for afterwards");
            }
        }
    }
}
