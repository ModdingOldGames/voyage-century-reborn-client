using System;
using System.Collections.Generic;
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
    /// <summary>"worn": clothes of ours as the game puts them on, with the 0.70 head, hands and forearms from the install, as one
    /// .glb in the rest position. For looking at the joins; it holds 0.70 meshes and must never be delivered.</summary>
    static class Worn
    {
        public static int Run(string folder, string output, string client, int face)
        {
            var info = ItemModelInfo.Read(Path.GetFullPath(folder));
            if (info == null || info.Kind != ItemModelKind.Body) { Console.Error.WriteLine("not a folder of clothes: " + folder); return 2; }
            if (client == null) { Console.Error.WriteLine("this needs the 0.70 install (--client)"); return 2; }
            var m = ItemModel.Load(info);
            var locator = new ResourceLocator(Path.Combine(client, "resource"));
            var resolver = new ActorResolver(locator);
            bool woman = ItemModelIds.IsFemale(info.Id);
            if (face == 0) face = woman ? 3101002 : 3101001;
            var glb = new GlbWriter { Generator = "ItemModelCheck worn (has 0.70 meshes in it: only for looking at here)" };
            var hands = Donor(resolver, m, out var part);
            Add(glb, "clothes", hands != null ? m.Handless : m.Main, t => Ours(m, t));
            if (hands != null) Add(glb, "hands", hands, t => Theirs(locator, part, t));
            foreach (var p in resolver.Resolve(woman ? 3001002 : 3001001, new Dictionary<string, int> { ["Face"] = face, ["Hair"] = 0, ["BodyType"] = 0, ["TexColor"] = 0 }).Parts)
            {
                if (!p.Visible || p.ModelPath.IndexOf("head", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var gm = GmModel.Load(p.ModelPath);
                if (gm.IsSkinned) Add(glb, Path.GetFileNameWithoutExtension(p.ModelPath), gm, t => Theirs(locator, p, t));
            }
            File.WriteAllBytes(output, glb.ToArray());
            Console.WriteLine($"{Path.GetFileName(info.Folder)} on face {face}, {(hands == null ? "its own hands" : m.ForearmTop > 0f ? $"0.70 arms up to {m.ForearmTop:0.000} m" : "0.70 hands")}: {output}");
            return 0;
        }

        /// <summary>The 0.70 hands or arms the game would draw with a model, null when it draws the model's own.</summary>
        public static GmModel Donor(ActorResolver resolver, ItemModel m, out ActorPart part)
        {
            part = null;
            if (m.Handless == null) return null;
            part = resolver.Resolve(m.ForearmTop > 0f ? HandGraft.ArmDonor(m.Id) : HandGraft.Donor(m.Id), name => (int?)0)?.Parts.Find(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath));
            if (part == null) return null;
            var gm = GmModel.Load(part.ModelPath);
            return m.ForearmTop > 0f ? HandGraft.Arms(gm, m.ForearmTop) : HandGraft.Cut(gm);
        }

        static (int, int, byte[]) Ours(ItemModel m, string texture)
        {
            if (!m.Images.ContainsKey(texture)) return (0, 0, null);
            var img = m.Images[texture];
            return (img.Width, img.Height, img.Levels[0]);
        }

        static (int, int, byte[]) Theirs(ResourceLocator locator, ActorPart part, string texture)
        {
            string file = locator.FindTexture(texture, part.TextureFolders, part.ModelFolder);
            if (file == null) return (0, 0, null);
            var tx = TxTexture.Load(file);
            return (tx.Width, tx.Height, tx.DecodeRgba32(0, 0));
        }

        static void Add(GlbWriter glb, string name, GmModel gm, Func<string, (int W, int H, byte[] Rgba)> picture)
        {
            var parts = new List<(Shape, int)>();
            foreach (var group in gm.Objects.Where(o => o.TriangleCount > 0 && o.IsVisible).GroupBy(o => o.MaterialIndex))
            {
                var shape = new Shape();
                foreach (var o in group)
                {
                    var b = gm.Buffers[o.BufferIndex];
                    var map = new Dictionary<int, int>();
                    int V(int v) { if (!map.TryGetValue(v, out int n)) map[v] = n = shape.Add(b.Positions[v], b.UVs[0][v].X, b.UVs[0][v].Y); return n; }
                    foreach (var (x, y, z) in gm.ObjectTriangles(o)) shape.Tri(V(x), V(y), V(z));
                }
                var mat = gm.Materials[group.Key];
                var (w, h, rgba) = mat.DiffuseTexture >= 0 ? picture(gm.Textures[mat.DiffuseTexture]) : (0, 0, null);
                byte[] png = rgba != null ? PngWriter.Encode(w, h, rgba) : PngWriter.Rgba(4, 4, (u, v) => (.6f, .6f, .6f, 1f));
                parts.Add((shape, glb.Material(name + group.Key, png)));
            }
            if (parts.Count > 0) glb.Node(name, mesh: glb.Mesh(name, parts.ToArray()));
        }
    }
}
