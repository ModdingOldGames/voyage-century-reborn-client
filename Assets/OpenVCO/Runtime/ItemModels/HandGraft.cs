using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// The hands of the 0.70 starter bodies on clothes of our own ("hands": {"graft_070": true} in the .json): cut out of the
    /// player's own install while loading, so no 0.70 mesh is in our files. In the starter bodies each hand is a piece of its
    /// own, closed all round and open at the wrist (41 triangles on 3401001, 40 on 3401002), in the rest position our bodies
    /// are modelled to. The sleeve covers the open end. No Unity types: runs on the loading threads.
    /// </summary>
    public static class HandGraft
    {
        public const int ManBody = 3401001, WomanBody = 3401002;
        public static int Donor(int body) => ItemModelIds.IsFemale(body) ? WomanBody : ManBody;

        // the player rig: forearm, hand, fingers
        const int RightArm = 18, LeftArm = 23;

        /// <summary>Both hands of a body, or null when it has no hand that is a piece of its own.</summary>
        public static GmModel Cut(GmModel body)
        {
            var objects = new List<GmObject>();
            var indices = new List<ushort>();
            bool right = false, left = false;
            foreach (var o in body.Objects)
            {
                var b = body.Buffers[o.BufferIndex];
                if (o.TriangleCount == 0 || b.BoneIndices == null || b.BlendWeights == null) continue;
                // pieces: triangles that share a position (texture seams split vertices, not the surface)
                var at = new Dictionary<(int, int, int), int>();
                var parent = new List<int>();
                int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
                var node = new int[o.VertexCount];
                for (int v = 0; v < o.VertexCount; v++)
                {
                    var p = b.Positions[o.FirstVertex + v];
                    var key = ((int)MathF.Round(p.X * 2000f), (int)MathF.Round(p.Y * 2000f), (int)MathF.Round(p.Z * 2000f));
                    if (!at.TryGetValue(key, out node[v])) { at[key] = node[v] = parent.Count; parent.Add(parent.Count); }
                }
                for (int t = 0; t < o.TriangleCount; t++)
                {
                    int i = (o.FirstTriangle + t) * 3;
                    int a = Find(node[body.Indices[i]]);
                    parent[a] = Find(node[body.Indices[i + 1]]);
                    parent[Find(node[body.Indices[i + 1]])] = Find(node[body.Indices[i + 2]]);
                }
                // a hand: nothing but forearm, hand and fingers of one arm, and mostly hand
                var arms = new Dictionary<int, (int Arm, int Hand, int All)>();
                for (int v = 0; v < o.VertexCount; v++)
                {
                    int n = (o.FirstVertex + v) * 4;
                    int bone = b.BlendWeights[o.FirstVertex + v] >= 0.5f ? b.BoneIndices[n] : b.BoneIndices[n + 1];
                    int arm = bone >= RightArm && bone <= RightArm + 2 ? RightArm : bone >= LeftArm && bone <= LeftArm + 2 ? LeftArm : -1;
                    int piece = Find(node[v]);
                    var c = arms.TryGetValue(piece, out var old) ? old : (arm, 0, 0);
                    arms[piece] = (c.Item1 == arm ? arm : -1, c.Item2 + (arm >= 0 && bone > arm ? 1 : 0), c.Item3 + 1);
                }
                int first = indices.Count / 3;
                for (int t = 0; t < o.TriangleCount; t++)
                {
                    int i = (o.FirstTriangle + t) * 3;
                    var c = arms[Find(node[body.Indices[i]])];
                    if (c.Arm < 0 || c.Hand * 2 <= c.All) continue;
                    if (c.Arm == RightArm) right = true; else left = true;
                    for (int k = 0; k < 3; k++) indices.Add(body.Indices[i + k]);
                }
                int count = indices.Count / 3 - first;
                if (count > 0) objects.Add(Compact(o, first, count));
            }
            if (!right || !left) return null;
            var cut = new GmModel { Textures = body.Textures, Materials = body.Materials, Buffers = new GmVertexBuffer[objects.Count], Objects = objects.ToArray() };
            var all = new List<ushort>();
            for (int i = 0; i < objects.Count; i++)
            {
                var o = objects[i];
                cut.Buffers[i] = WithWrist(body.Buffers[o.BufferIndex], o, indices.GetRange(o.FirstTriangle * 3, o.TriangleCount * 3), all);
                o.BufferIndex = i; o.FirstVertex = 0; o.VertexCount = cut.Buffers[i].VertexCount;
            }
            cut.Indices = all.ToArray();
            return cut;
        }

        static GmObject Compact(GmObject o, int first, int count) => new GmObject
        {
            Name = o.Name, Flags = o.Flags, BoundsCenter = o.BoundsCenter, BoundsRadius = o.BoundsRadius, BufferIndex = o.BufferIndex,
            FirstTriangle = first, TriangleCount = count, FirstVertex = o.FirstVertex, VertexCount = o.VertexCount, MaterialIndex = o.MaterialIndex,
        };

        /// <summary>How far the wrist goes on up into the sleeve, and how much narrower it gets there.</summary>
        const float WristLength = 0.025f, WristTaper = 0.85f;

        /// <summary>Only the vertices the object draws, its indices to them (added to all), and a ring that carries the open
        /// edge of each wrist on into the sleeve, so that no gap shows between them.</summary>
        static GmVertexBuffer WithWrist(GmVertexBuffer b, GmObject o, List<ushort> indices, List<ushort> all)
        {
            var map = new Dictionary<int, int>();
            var from = new List<int>();
            for (int i = 0; i < indices.Count; i++)
            {
                int v = o.FirstVertex + indices[i];
                if (!map.TryGetValue(v, out int n)) { map[v] = n = from.Count; from.Add(v); }
                indices[i] = (ushort)n;
            }
            (int, int, int) Key(int n) { var p = b.Positions[from[n]]; return ((int)MathF.Round(p.X * 2000f), (int)MathF.Round(p.Y * 2000f), (int)MathF.Round(p.Z * 2000f)); }
            var edges = new HashSet<((int, int, int), (int, int, int))>();
            for (int i = 0; i < indices.Count; i++) edges.Add((Key(indices[i]), Key(indices[i % 3 == 2 ? i - 2 : i + 1])));
            var open = new List<(int A, int B)>();
            for (int i = 0; i < indices.Count; i++)
            {
                int a = indices[i], c = indices[i % 3 == 2 ? i - 2 : i + 1];
                if (!Key(a).Equals(Key(c)) && !edges.Contains((Key(c), Key(a)))) open.Add((a, c));
            }
            var moved = new List<Vector3>();
            int drawn = from.Count;
            foreach (int side in new[] { -1, 1 })
            {
                // from the middle of the hand through the middle of its open edge: up the forearm
                Vector3 hand = default, wrist = default; int hands = 0, edge = 0;
                for (int n = 0; n < drawn; n++) if (b.Positions[from[n]].X * side > 0f) { hand += b.Positions[from[n]]; hands++; }
                var rim = open.FindAll(e => b.Positions[from[e.A]].X * side > 0f);
                foreach (var e in rim) { wrist += b.Positions[from[e.A]]; edge++; }
                if (hands == 0 || edge < 3) continue;
                hand /= hands; wrist /= edge;
                var up = Vector3.Normalize(wrist - hand) * WristLength;
                var ring = new Dictionary<int, int>();
                int Up(int n)
                {
                    if (ring.TryGetValue(n, out int r)) return r;
                    ring[n] = r = from.Count;
                    from.Add(from[n]);
                    moved.Add(wrist + (b.Positions[from[n]] - wrist) * WristTaper + up);
                    return r;
                }
                foreach (var (a, c) in rim) foreach (int n in new[] { c, a, Up(a), c, Up(a), Up(c) }) indices.Add((ushort)n);
            }
            o.FirstTriangle = all.Count / 3; o.TriangleCount = indices.Count / 3;
            all.AddRange(indices);
            T[] Pick<T>(T[] all, int each = 1)
            {
                if (all == null || all.Length < b.VertexCount * each) return all == null ? null : new T[0];
                var r = new T[from.Count * each];
                for (int i = 0; i < from.Count; i++) Array.Copy(all, from[i] * each, r, i * each, each);
                return r;
            }
            var uvs = new Vector2[b.UVs.Length][];
            for (int i = 0; i < uvs.Length; i++) uvs[i] = Pick(b.UVs[i]);
            var positions = Pick(b.Positions);
            for (int i = 0; i < moved.Count; i++) positions[drawn + i] = moved[i];
            return new GmVertexBuffer { Type = b.Type, Stride = b.Stride, VertexCount = from.Count, Positions = positions, Normals = Pick(b.Normals), Colors = Pick(b.Colors), UVs = uvs, BlendWeights = Pick(b.BlendWeights), BoneIndices = Pick(b.BoneIndices, 4) };
        }

        /// <summary>The cut hands in a glove: the same mesh, its materials on one picture.</summary>
        public static GmModel Gloved(GmModel hands, string texture)
        {
            var materials = new GmMaterial[hands.Materials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = new GmMaterial { Name = "hand_glove (two-sided)", Parameters = hands.Materials[i].Parameters, LayerKinds = new[] { 1, 0, 0, 0 }, LayerTextures = new[] { 0, -1, -1, -1 } };
            return new GmModel { Textures = new[] { texture }, Materials = materials, Buffers = hands.Buffers, Objects = hands.Objects, Indices = hands.Indices };
        }

        /// <summary>Our leather with the light and shade of the 0.70 hand, which draws the fingers on a flat mesh: the hand
        /// picture's brightness against its own average on the hand, over the repeated swatch. Only ever in memory.</summary>
        public static PngImage GloveImage(GmModel hands, byte[] hand, int width, int height, PngImage leather)
        {
            float Light(int x, int y) { int i = (y * width + x) * 4; return (0.3f * hand[i] + 0.59f * hand[i + 1] + 0.11f * hand[i + 2]) / 255f; }
            float sum = 0f; int n = 0;
            foreach (var o in hands.Objects)
            {
                var uv = hands.Buffers[o.BufferIndex].UVs[0];
                for (int t = 0; t < o.TriangleCount; t++)
                {
                    int i = (o.FirstTriangle + t) * 3;
                    var c = (uv[hands.Indices[i]] + uv[hands.Indices[i + 1]] + uv[hands.Indices[i + 2]]) / 3f;
                    int x = (int)((c.X - MathF.Floor(c.X)) * width), y = (int)((c.Y - MathF.Floor(c.Y)) * height);
                    sum += Light(Math.Min(x, width - 1), Math.Min(y, height - 1)); n++;
                }
            }
            float mean = n > 0 ? Math.Max(0.05f, sum / n) : 0.5f;
            var swatch = leather.Levels[0];
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float light = Math.Min(1.7f, Math.Max(0.4f, Light(x, y) / mean));
                int to = (y * width + x) * 4, s = (y % leather.Height * leather.Width + x % leather.Width) * 4;
                for (int k = 0; k < 3; k++) rgba[to + k] = (byte)Math.Min(255f, swatch[s + k] * light);
                rgba[to + 3] = 255;
            }
            return PngImage.FromRgba(rgba, width, height);
        }
    }
}
