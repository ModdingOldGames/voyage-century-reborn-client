using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Textures;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>"wrist": the open edge of the 0.70 hands the client puts on our clothes, measured in the player's install: places,
    /// normals, weights and skin colour of every point, in the axes of a .glb.</summary>
    static class Wrist
    {
        public static int Run(string client)
        {
            if (client == null) { Console.Error.WriteLine("this needs the 0.70 install (--client)"); return 2; }
            var locator = new ResourceLocator(Path.Combine(client, "resource"));
            var resolver = new ActorResolver(locator);
            foreach (int body in new[] { 3490061, 3490062 })
            {
                int donor = HandGraft.Donor(body);
                var part = resolver.Resolve(donor, name => (int?)0)?.Parts.Find(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath));
                var cut = part == null ? null : HandGraft.Cut(GmModel.Load(part.ModelPath));
                Console.WriteLine($"{(body % 2 == 0 ? "woman" : "man")}, hands of {donor}");
                if (cut == null) { Console.WriteLine("  none"); continue; }
                foreach (var o in cut.Objects)
                {
                    var b = cut.Buffers[o.BufferIndex];
                    string name = cut.Textures[cut.Materials[o.MaterialIndex].DiffuseTexture];
                    var skins = Skins(locator, part, name);
                    // the edge of the hand is where the piece that goes on into the sleeve starts: its two ends share UV and normal
                    var tris = cut.ObjectTriangles(o).ToList();
                    (int, int, int) K(int v) { var p = b.Positions[v]; return ((int)MathF.Round(p.X * 2000f), (int)MathF.Round(p.Y * 2000f), (int)MathF.Round(p.Z * 2000f)); }
                    var edges = tris.SelectMany(t => new[] { (t.Item1, t.Item2), (t.Item2, t.Item3), (t.Item3, t.Item1) }).ToList();
                    var known = new HashSet<((int, int, int), (int, int, int))>(edges.Select(e => (K(e.Item1), K(e.Item2))));
                    var top = new HashSet<int>(edges.Where(e => !known.Contains((K(e.Item2), K(e.Item1)))).SelectMany(e => new[] { e.Item1, e.Item2 }));
                    var ring = new List<int>();
                    foreach (int v in top)
                        foreach (var e in edges)
                        {
                            int w = e.Item1 == v ? e.Item2 : e.Item2 == v ? e.Item1 : -1;
                            if (w >= 0 && !top.Contains(w) && b.UVs[0][w] == b.UVs[0][v] && !ring.Contains(w)) ring.Add(w);
                        }
                    foreach (int side in new[] { 1, -1 })
                    {
                        var points = ring.Where(v => b.Positions[v].X * side > 0f).ToList();
                        if (points.Count == 0) continue;
                        var mid = Vector3.Zero; var places = points.GroupBy(K).ToList(); foreach (var g in places) mid += b.Positions[g.First()] / places.Count;
                        float girth = 0f;
                        var round = places.OrderBy(g => MathF.Atan2(b.Positions[g.First()].Z - mid.Z, b.Positions[g.First()].X - mid.X)).ToList();
                        for (int i = 0; i < round.Count; i++) girth += Vector3.Distance(b.Positions[round[i].First()], b.Positions[round[(i + 1) % round.Count].First()]);
                        Console.WriteLine(FormattableString.Invariant($"  {(side > 0 ? "x > 0" : "x < 0")}: {places.Count} points, middle {mid.X:0.0000} {mid.Y:0.0000} {-mid.Z:0.0000}, girth {girth * 100f:0.0} cm, texture {name}"));
                        foreach (var g in round)
                            foreach (int v in g)
                            {
                                var p = b.Positions[v]; var n = b.Normals[v];
                                float w = b.BlendWeights[v];
                                Console.WriteLine(FormattableString.Invariant($"    {p.X,8:0.0000} {p.Y,7:0.0000} {-p.Z,8:0.0000} | normal {n.X,6:0.000} {n.Y,6:0.000} {-n.Z,6:0.000} | bone{b.BoneIndices[v * 4]} {w:0.00} bone{b.BoneIndices[v * 4 + 1]} {1f - w:0.00} | ") + string.Join(" ", skins.Select(s => s.Name + " " + s.At(b.UVs[0][v]))));
                            }
                        Console.WriteLine("    average: " + string.Join(" ", skins.Select(s => s.Name + " " + s.Mean(points.Select(v => b.UVs[0][v])))));
                    }
                }
            }
            foreach (int body in new[] { 3490061, 3490062 })
            {
                // the bare arms: the pictures on both sides of the line where hand and forearm meet
                int donor = HandGraft.ArmDonor(body);
                var part = resolver.Resolve(donor, name => (int?)0)?.Parts.Find(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath));
                var arms = part == null ? null : HandGraft.Arms(GmModel.Load(part.ModelPath), 1.3f);
                Console.WriteLine($"{(body % 2 == 0 ? "woman" : "man")}, arms of {donor}");
                if (arms == null) { Console.WriteLine("  none"); continue; }
                foreach (var o in arms.Objects)
                {
                    var b = arms.Buffers[o.BufferIndex];
                    string name = arms.Textures[arms.Materials[o.MaterialIndex].DiffuseTexture];
                    var skins = Skins(locator, part, name);
                    var used = arms.ObjectTriangles(o).SelectMany(t => new[] { t.Item1, t.Item2, t.Item3 }).Distinct().ToList();
                    var near = used.Where(v => b.Positions[v].Y > 0.985f && b.Positions[v].Y < 1.035f).ToList();
                    Console.WriteLine(FormattableString.Invariant($"  {name}: {o.TriangleCount} triangles, {used.Min(v => b.Positions[v].Y):0.000} to {used.Max(v => b.Positions[v].Y):0.000} m; at the wrist ") + (near.Count == 0 ? "nothing" : string.Join(" ", skins.Select(s => s.Name + " " + s.Mean(near.Select(v => b.UVs[0][v]))))));
                }
            }
            return 0;
        }

        sealed class Skin
        {
            public string Name; public int W, H; public byte[] Rgba;
            /// <summary>3 x 3 texels round a point, so that one speck does not count.</summary>
            float[] Colour(Vector2 uv)
            {
                var c = new float[3];
                int x = (int)MathF.Floor((uv.X - MathF.Floor(uv.X)) * W), y = (int)MathF.Floor((uv.Y - MathF.Floor(uv.Y)) * H);
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = 0; k < 3; k++) c[k] += Rgba[(((y + j + H) % H) * W + (x + i + W) % W) * 4 + k] / 9f;
                return c;
            }
            static string Text(float[] c) => string.Join(",", c.Select(v => ((int)MathF.Round(v)).ToString(CultureInfo.InvariantCulture)));
            public string At(Vector2 uv) => Text(Colour(uv));
            public string Mean(IEnumerable<Vector2> uvs) { var all = uvs.Select(Colour).ToList(); return Text(new[] { all.Average(c => c[0]), all.Average(c => c[1]), all.Average(c => c[2]) }); }
        }

        /// <summary>The texture and its other colours (name_c1, _c2 ... in the install).</summary>
        static List<Skin> Skins(ResourceLocator locator, ActorPart part, string name)
        {
            var all = new List<Skin>();
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
            string first = locator.FindTexture(name, part.TextureFolders, part.ModelFolder);
            if (first == null) return all;
            foreach (string f in Directory.GetFiles(Path.GetDirectoryName(first), Path.GetFileNameWithoutExtension(first) + "*" + Path.GetExtension(first)).OrderBy(f => f.Length).ThenBy(f => f))
            {
                var t = TxTexture.Load(f);
                all.Add(new Skin { Name = Path.GetFileNameWithoutExtension(f), W = t.Width, H = t.Height, Rgba = t.DecodeRgba32(0, 0) });
            }
            return all;
        }
    }
}
