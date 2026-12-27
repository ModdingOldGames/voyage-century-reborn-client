using System;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>Animals and monsters: a clip goes round without a jump (LoopClip), a pet follows evenly (PetGlide).</summary>
    static class CreatureChecks
    {
        public static void Run(Action<bool, string> check)
        {
            Glide(check);
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string folder = client == null ? null : Path.Combine(client, "resource", "animation");
            if (folder == null || !Directory.Exists(folder)) { Console.WriteLine("skip  creature clips: VCO_CLIENT_PATH names no 0.70 install"); return; }
            var tiger = new Skeleton(AnFile.Load(Path.Combine(folder, "tiger.an")), BonFile.Load(Path.Combine(folder, "3205099.BON")));
            foreach (var clip in AniFile.Load(Path.Combine(folder, "tiger3.ani")).Clips.Where(c => c.Name == "standing0" || c.Name == "walking0" || c.Name == "running0"))
            {
                var round = LoopClip.Of(tiger, clip);
                float before = Apart(tiger, tiger.Animation.Rotations, round.Start + round.Span, round.Start), step = 1f / 240f, most = 0f, usual = 0f;
                for (float p = 0f; p < 1f; p += step)
                {
                    float way = Moved(tiger, round, p, (p + step) % 1f);
                    if (p + step >= 1f || p * round.Total >= round.Span) most = Math.Max(most, way); else usual = Math.Max(usual, way);
                }
                check(round.Close > 0f && most <= usual * 1.2f, $"the tiger's {clip.Name} goes round without a jump (its ends are {before * 100f:0.0} cm apart)");
                bool keys = true;
                for (int k = 0; k <= round.Span; k++)
                {
                    var cut = round.At(k / round.Total);
                    for (int b = 0; b < tiger.BoneCount; b++)
                        keys &= Math.Abs(Quaternion.Dot(LoopClip.Rotation(tiger.Animation.Rotations[b], cut, true), Quaternion.Normalize(tiger.Animation.Rotations[b][round.Start + k]))) > 0.9999f;
                }
                check(keys, $"the tiger's {clip.Name} keeps every pose of the 0.70 file");
            }
        }

        static float Apart(Skeleton s, Quaternion[][] r, int a, int b)
        {
            Matrix4x4[] x = s.Evaluate(a), y = s.Evaluate(b);
            return Enumerable.Range(2, x.Length - 2).Max(i => Vector3.Distance(x[i].Translation, y[i].Translation));
        }

        static float Moved(Skeleton s, LoopClip round, float from, float to)
        {
            Matrix4x4[] Pose(float at)
            {
                var cut = round.At(at);
                var local = new Matrix4x4[s.BoneCount];
                for (int b = 0; b < local.Length; b++)
                {
                    var m = Matrix4x4.CreateFromQuaternion(LoopClip.Rotation(s.Animation.Rotations[b], cut, true));
                    m.Translation = b == 0 ? LoopClip.Position(s.Animation.RootPositions, cut, true) * s.RootScale : s.Offsets[b];
                    local[b] = m;
                }
                return Skeleton.Compose(local, s.Parents);
            }
            Matrix4x4[] x = Pose(from), y = Pose(to);
            return Enumerable.Range(2, x.Length - 2).Max(i => Vector3.Distance(x[i].Translation, y[i].Translation));
        }

        // the server's legs (ClientSession.PetCombat FollowOwner): once a second, 3 m/s near its owner and 6 m/s beyond 5 m
        static void Glide(Action<bool, string> check)
        {
            foreach (float pace in new[] { 1.6f, 4f })
            {
                var glide = new PetGlide();
                glide.Snap(0f, 0f, 0);
                var late = new Random(5);
                float server = 0f, from = 0f, speed = 0f, slowest = 99f, behind = 0f;
                double legAt = 0, next = 0;
                int leg = 0, changes = 0;
                bool ran = false;
                for (int f = 1; f < 60 * 30; f++)
                {
                    double t = f / 60d;
                    if (t >= next)
                    {
                        float left = 3f + pace * (float)Math.Min(t, 20d) - server - 1.5f;
                        if (left > 0.5f) { from = server; speed = left > 5f ? 6f : 3f; server += Math.Min(speed, left - 0.2f); leg++; legAt = t; }
                        next = Math.Floor(t) + 1d + 0.1d * late.NextDouble();
                    }
                    glide.Step(leg, from, 0f, server, 0f, speed, false, 1f / 60f);
                    if (t < 5d || t > 20d) continue;
                    slowest = Math.Min(slowest, glide.Speed);
                    if (glide.Running != ran && t > 6d) changes++;
                    ran = glide.Running;
                    behind = Math.Max(behind, Math.Min(server, from + (float)(t - legAt) * speed) - glide.X);
                }
                check(slowest > 0.7f * pace && changes == 0, $"behind an owner at {pace} m/s a pet neither stops nor changes between walk and run (slowest {slowest:0.0} m/s, {changes} changes)");
                check(behind < 2.5f && !glide.Moving && Math.Abs(glide.X - server) < 0.05f, $"it stays near its real place ({behind:0.0} m) and comes to rest on it");
            }
            var hunter = new PetGlide();
            hunter.Snap(0f, 0f, 0);
            hunter.Step(1, 0f, 0f, 6f, 0f, 6f, true, 1f / 60f);
            check(hunter.Speed >= 6f, "a pet sent at an enemy is off at full speed");
            hunter.Step(2, 60f, 0f, 60f, 0f, 0f, false, 1f / 60f);
            check(hunter.X == 60f && !hunter.Moving, "a pet put elsewhere is there at once");
            var corner = new PetGlide();
            corner.Snap(0f, 0f, 0);
            corner.Step(1, 0f, 0f, 4f, 0f, 3f, false, 1f / 60f);
            for (int f = 0; f < 60; f++) corner.Step(1, 0f, 0f, 4f, 0f, 3f, false, 1f / 60f);
            float off = 0f;
            for (int f = 0; f < 200; f++) { corner.Step(2, 4f, 0f, 4f, 4f, 3f, false, 1f / 60f); off = Math.Max(off, Math.Min(Math.Abs(corner.Z), Math.Abs(corner.X - 4f))); }
            check(off < 0.01f && corner.Z > 3.9f, "it goes round a corner the way the server did");
        }
    }
}
