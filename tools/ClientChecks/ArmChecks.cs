using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;

namespace OpenVCO.ClientChecks
{
    /// <summary>The 0.70 hands and arms put on clothes of ours (HandGraft), cut from the player's own install.</summary>
    static class ArmChecks
    {
        public static void Run(Action<bool, string> check)
        {
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string folder = client == null ? null : Path.Combine(client, "resource", "MODELS", "object", "actor", "body");
            if (folder == null || !Directory.Exists(folder)) { Console.WriteLine("skip  hands and arms: VCO_CLIENT_PATH names no 0.70 install"); return; }
            foreach (int id in new[] { 3490061, 3490062 })
            {
                string who = id % 2 == 0 ? "woman" : "man";
                GmModel Body(int donor) => GmModel.Load(Path.Combine(folder, donor + ".GM"));
                check(HandGraft.Cut(Body(HandGraft.Donor(id))) != null, "the " + who + "'s starter body gives both hands");
                // a changed hand: the forearm follows, and only then
                var bare = HandGraft.Arms(Body(HandGraft.ArmDonor(id)), 1.3f);
                (int, int, byte[]) Skin(string texture, byte r, byte g, byte b) => (1, 1, texture == "hand.bmp" ? new byte[] { r, g, b, 255 } : new byte[] { 154, 106, 89, 255 });
                check(HandGraft.Tint(bare, t => Skin(t, 162, 111, 93), out _) == null, "the " + who + "'s forearm keeps its picture beside the 0.70 hand");
                var tint = HandGraft.Tint(bare, t => Skin(t, 77, 53, 45), out string forearm);
                if (id % 2 == 0) check(tint == null, "the woman's arm and hand are one picture: nothing to colour");
                else
                {
                    check(tint is Vector3 c && Math.Abs(c.X - 0.5f) < 0.01f && Math.Abs(c.Z - 0.5f) < 0.02f && forearm != "hand.bmp", "a darker hand makes the man's forearm as dark");
                    var a = HandGraft.Pieces(bare, forearm, false, "x"); var b = HandGraft.Pieces(bare, forearm, true);
                    check(a.Objects.Length > 0 && b.Objects.Length > 0 && a.Objects.Length + b.Objects.Length == bare.Objects.Length && a.Objects.All(o => a.Textures[a.Materials[o.MaterialIndex].DiffuseTexture] == "x"), "the coloured forearm and the hand are drawn once each");
                    check(tint is Vector3 d && HandGraft.Tinted(new byte[] { 154, 106, 89, 255 }, 1, 1, d).Levels[0].SequenceEqual(new byte[] { 77, 53, 45, 255 }), "its picture gets the hand's colour");
                }
                foreach (float top in new[] { 1.15f, 1.25f, HandGraft.ArmTop(id) })
                {
                    var arms = HandGraft.Arms(Body(HandGraft.ArmDonor(id)), top);
                    if (arms == null) { check(false, $"the {who}'s bare arms up to {top:0.00} m"); continue; }
                    var points = arms.Objects.SelectMany(o => arms.ObjectTriangles(o).SelectMany(t => new[] { t.A, t.B, t.C }).Select(v => arms.Buffers[o.BufferIndex].Positions[v])).ToList();
                    bool level = new[] { 1, -1 }.All(s => Math.Abs(points.Where(p => p.X * s > 0f).Max(p => p.Y) - top) < 0.001f && points.Where(p => p.X * s > 0f).Min(p => p.Y) < 0.92f);
                    check(level && points.All(p => Math.Abs(p.X) > 0.1f), $"the {who}'s bare arms go from the fingers up to {top:0.00} m and hold nothing else");
                    float Wide(float y) => points.Where(p => p.X > 0f && Math.Abs(p.Y - y) < 0.001f).Select(p => p.X).DefaultIfEmpty().Max() - points.Where(p => p.X > 0f && Math.Abs(p.Y - y) < 0.001f).Select(p => p.X).DefaultIfEmpty().Min();
                    check(Wide(top) > 0.02f && Wide(top) < Wide(top - 0.04f) * 0.85f, $"the {who}'s arm gets narrower inside the sleeve (cut at {top:0.00} m)");
                    // a line only one triangle has is an open edge: allowed at the cut alone, so hand and forearm are one surface
                    var lines = new Dictionary<((int, int, int), (int, int, int)), (int N, float Y)>();
                    (int, int, int) K(Vector3 p) => ((int)MathF.Round(p.X * 1000f), (int)MathF.Round(p.Y * 1000f), (int)MathF.Round(p.Z * 1000f));
                    for (int i = 0; i < points.Count; i += 3)
                        for (int k = 0; k < 3; k++)
                        {
                            var a = K(points[i + k]); var b = K(points[i + (k + 1) % 3]);
                            if (a.Equals(b)) continue;
                            var line = a.CompareTo(b) < 0 ? (a, b) : (b, a);
                            lines[line] = ((lines.TryGetValue(line, out var n) ? n.N : 0) + 1, Math.Min(points[i + k].Y, points[i + (k + 1) % 3].Y));
                        }
                    var open = lines.Values.Where(l => l.N == 1 && l.Y > 0.95f && l.Y < top - 0.002f).ToList();
                    check(open.Count == 0, $"no gap between the {who}'s hand and forearm (cut at {top:0.00} m)" + (open.Count > 0 ? $": {open.Count} open edges, lowest {open.Min(l => l.Y):0.000} m" : ""));
                }
            }
        }
    }
}
