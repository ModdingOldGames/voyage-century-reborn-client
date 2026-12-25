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

        /// <summary>The 0.70 bodies whose bare arms go on clothes with short sleeves ("forearm_070": true): skin and hand of one
        /// colour and one surface.</summary>
        public const int ManArm = 3401003, WomanArm = 3402066;
        public static int ArmDonor(int body) => ItemModelIds.IsFemale(body) ? WomanArm : ManArm;
        /// <summary>The highest cut the donor has skin for (below the armpit), in metres above the ground in the rest position.</summary>
        public static float ArmTop(int body) => ItemModelIds.IsFemale(body) ? 1.36f : 1.42f;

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
            return new GmVertexBuffer { Type = b.Type, Stride = b.Stride, VertexCount = from.Count, Positions = positions, Normals = Pick(b.Normals), Colors = Pick(b.Colors), UVs = uvs, BlendWeights = Pick(b.BlendWeights), BoneIndices = Pick(b.BoneIndices, 4), FourWeights = Pick(b.FourWeights, 4) };
        }

        /// <summary>The last piece of a bare arm, inside the sleeve, gets narrower towards the cut, so that it stays inside the cloth.</summary>
        const float SleeveLength = 0.04f, SleeveTaper = 0.7f;

        /// <summary>Both arms of a body from the finger tips up to a height, or null when one is missing: every triangle that hangs
        /// on the bones of one arm alone, cut level. The cut lies inside the sleeve.</summary>
        public static GmModel Arms(GmModel body, float top)
        {
            int Arm(int bone) => bone >= RightArm - 1 && bone <= RightArm + 2 ? RightArm : bone >= LeftArm - 1 && bone <= LeftArm + 2 ? LeftArm : -1;
            var found = new List<(GmObject Object, int A, int B, int C)>();
            float right = 0f, left = 0f; // how high each arm goes
            foreach (var o in body.Objects)
            {
                var b = body.Buffers[o.BufferIndex];
                if (o.TriangleCount == 0 || b.BoneIndices == null || b.BlendWeights == null) continue;
                int Bone(int v) => b.BlendWeights[v] >= 0.5f ? b.BoneIndices[v * 4] : b.BoneIndices[v * 4 + 1];
                foreach (var (x, y, z) in body.ObjectTriangles(o))
                {
                    int arm = Arm(Bone(x));
                    if (arm < 0 || Arm(Bone(y)) != arm || Arm(Bone(z)) != arm) continue;
                    found.Add((o, x, y, z));
                    float high = MathF.Max(b.Positions[x].Y, MathF.Max(b.Positions[y].Y, b.Positions[z].Y));
                    if (arm == RightArm) right = MathF.Max(right, high); else left = MathF.Max(left, high);
                }
            }
            if (right < top || left < top) return null;
            float narrow = top - SleeveLength;

            var objects = new List<GmObject>(); var buffers = new List<GmVertexBuffer>(); var all = new List<ushort>();
            foreach (var o in body.Objects)
            {
                var b = body.Buffers[o.BufferIndex];
                var from = new List<(int A, int B, float T)>(); // each new vertex: on the way from A to B
                var map = new Dictionary<(int, int, float), int>();
                int Vertex(int p, int q, float y) // p itself, or the point of the edge p-q at a height
                {
                    if (p > q) (p, q) = (q, p);
                    if (map.TryGetValue((p, q, y), out int n)) return n;
                    map[(p, q, y)] = n = from.Count;
                    from.Add((p, q, p == q ? 0f : (y - b.Positions[p].Y) / (b.Positions[q].Y - b.Positions[p].Y)));
                    return n;
                }
                int first = all.Count / 3;
                foreach (var f in found)
                {
                    if (f.Object != o) continue;
                    var c = new[] { f.A, f.B, f.C };
                    foreach (var (lo, hi) in new[] { (float.MinValue, narrow), (narrow, top) })
                    {
                        var kept = new List<int>();
                        for (int k = 0; k < 3; k++)
                        {
                            int p = c[k], q = c[(k + 1) % 3];
                            float py = b.Positions[p].Y, qy = b.Positions[q].Y;
                            if (py >= lo && py <= hi) kept.Add(Vertex(p, p, 0f));
                            foreach (float y in py < qy ? new[] { lo, hi } : new[] { hi, lo }) if (py < y != qy < y && py != y && qy != y) kept.Add(Vertex(p, q, y));
                        }
                        for (int k = 2; k < kept.Count; k++) { all.Add((ushort)kept[0]); all.Add((ushort)kept[k - 1]); all.Add((ushort)kept[k]); }
                    }
                }
                if (all.Count / 3 == first) continue;
                T[] Near<T>(T[] list, int each = 1) // what cannot be mixed comes from the nearer end
                {
                    if (list == null || list.Length < b.VertexCount * each) return list == null ? null : new T[0];
                    var r = new T[from.Count * each];
                    for (int i = 0; i < from.Count; i++) Array.Copy(list, (from[i].T < 0.5f ? from[i].A : from[i].B) * each, r, i * each, each);
                    return r;
                }
                var normals = Near(b.Normals); var positions = new Vector3[from.Count];
                for (int i = 0; i < from.Count; i++)
                {
                    positions[i] = Vector3.Lerp(b.Positions[from[i].A], b.Positions[from[i].B], from[i].T);
                    if (normals.Length > 0 && from[i].T > 0f) normals[i] = Vector3.Normalize(Vector3.Lerp(b.Normals[from[i].A], b.Normals[from[i].B], from[i].T));
                }
                var uvs = new Vector2[b.UVs.Length][];
                for (int s = 0; s < uvs.Length; s++)
                {
                    uvs[s] = Near(b.UVs[s]);
                    for (int i = 0; i < uvs[s].Length; i++) uvs[s][i] = Vector2.Lerp(b.UVs[s][from[i].A], b.UVs[s][from[i].B], from[i].T);
                }
                var part = Compact(o, first, all.Count / 3 - first);
                part.BufferIndex = buffers.Count; part.FirstVertex = 0; part.VertexCount = from.Count;
                objects.Add(part);
                buffers.Add(new GmVertexBuffer { Type = b.Type, Stride = b.Stride, VertexCount = from.Count, Positions = positions, Normals = normals, Colors = Near(b.Colors), UVs = uvs, BlendWeights = Near(b.BlendWeights), BoneIndices = Near(b.BoneIndices, 4), FourWeights = Near(b.FourWeights, 4) });
            }
            Weld(buffers);
            Narrow(buffers, narrow, top);
            return new GmModel { Textures = body.Textures, Materials = body.Materials, Buffers = buffers.ToArray(), Objects = objects.ToArray(), Indices = all.ToArray() };
        }

        /// <summary>Draws the arm in between two heights, not at all at the lower and most at the upper one, towards its middle there.</summary>
        static void Narrow(List<GmVertexBuffer> buffers, float low, float top)
        {
            foreach (int side in new[] { -1, 1 })
            {
                Vector3? Middle(float y)
                {
                    Vector3 min = new Vector3(float.MaxValue), max = new Vector3(float.MinValue);
                    foreach (var b in buffers) foreach (var p in b.Positions) if (p.X * side > 0f && MathF.Abs(p.Y - y) < 0.0005f) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                    return min.X > max.X ? (Vector3?)null : (min + max) / 2f;
                }
                if (!(Middle(low) is Vector3 a) || !(Middle(top) is Vector3 z)) continue;
                foreach (var b in buffers)
                    for (int v = 0; v < b.VertexCount; v++)
                    {
                        var p = b.Positions[v];
                        if (p.X * side <= 0f || p.Y <= low) continue;
                        float t = (p.Y - low) / (top - low);
                        var middle = Vector3.Lerp(a, z, t); middle.Y = p.Y;
                        b.Positions[v] = middle + (p - middle) * (1f + (SleeveTaper - 1f) * t);
                    }
            }
        }

        /// <summary>Where two pieces meet (the man's forearm and hand) their vertices get one normal and the same bones, so
        /// neither light nor movement shows the join.</summary>
        static void Weld(List<GmVertexBuffer> buffers)
        {
            var at = new Dictionary<(int, int, int), List<(int Buffer, int V)>>();
            for (int i = 0; i < buffers.Count; i++)
                for (int v = 0; v < buffers[i].VertexCount; v++)
                {
                    var p = buffers[i].Positions[v];
                    var k = ((int)MathF.Round(p.X * 1000f), (int)MathF.Round(p.Y * 1000f), (int)MathF.Round(p.Z * 1000f));
                    if (!at.TryGetValue(k, out var l)) at[k] = l = new List<(int, int)>();
                    l.Add((i, v));
                }
            foreach (var l in at.Values)
            {
                if (l.TrueForAll(x => x.Buffer == l[0].Buffer)) continue;
                var one = buffers[l[0].Buffer]; int from = l[0].V;
                var sum = Vector3.Zero;
                foreach (var (i, v) in l) if (buffers[i].Normals.Length > v) sum += buffers[i].Normals[v];
                bool smooth = sum.Length() > 0.5f * l.Count; // not where two sides look away from each other
                foreach (var (i, v) in l)
                {
                    var b = buffers[i];
                    if (smooth && b.Normals.Length > v) b.Normals[v] = Vector3.Normalize(sum);
                    b.BlendWeights[v] = one.BlendWeights[from];
                    Array.Copy(one.BoneIndices, from * 4, b.BoneIndices, v * 4, 4);
                }
            }
        }

        /// <summary>The man's hand and forearm have a picture each. When somebody changed the one of the hand (another skin tone, a
        /// tattoo), the forearm takes its colour: how much more of red, green and blue it needs, or null when there is only one
        /// picture or the two already match, as the 0.70 ones do. picture: a texture's size and RGBA rows, top first.</summary>
        public static Vector3? Tint(GmModel arms, Func<string, (int Width, int Height, byte[] Rgba)> picture, out string forearm)
        {
            forearm = null;
            string hand = null; float lowest = float.MaxValue, highest = float.MinValue;
            foreach (var o in arms.Objects)
            {
                string name = arms.Textures[arms.Materials[o.MaterialIndex].DiffuseTexture];
                foreach (var p in arms.Buffers[o.BufferIndex].Positions)
                {
                    if (p.Y < lowest) { lowest = p.Y; hand = name; }
                    if (p.Y > highest) { highest = p.Y; forearm = name; }
                }
            }
            if (hand == null || hand == forearm) return null;
            Vector3? Wrist(string texture)
            {
                var (w, h, rgba) = picture(texture);
                if (rgba == null) return null;
                var sum = Vector3.Zero; int n = 0;
                foreach (var o in arms.Objects)
                {
                    if (arms.Textures[arms.Materials[o.MaterialIndex].DiffuseTexture] != texture) continue;
                    var b = arms.Buffers[o.BufferIndex];
                    for (int v = 0; v < b.VertexCount; v++)
                    {
                        if (MathF.Abs(b.Positions[v].Y - WristHeight) > 0.025f) continue;
                        var uv = b.UVs[0][v];
                        int x = Math.Min(w - 1, (int)((uv.X - MathF.Floor(uv.X)) * w)), y = Math.Min(h - 1, (int)((uv.Y - MathF.Floor(uv.Y)) * h)), i = (y * w + x) * 4;
                        sum += new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]); n++;
                    }
                }
                return n == 0 ? (Vector3?)null : sum / n;
            }
            if (!(Wrist(hand) is Vector3 to) || !(Wrist(forearm) is Vector3 from)) return null;
            var d = Vector3.Abs(to - from);
            if (MathF.Max(d.X, MathF.Max(d.Y, d.Z)) < SameSkin) return null;
            return new Vector3(to.X / MathF.Max(from.X, 8f), to.Y / MathF.Max(from.Y, 8f), to.Z / MathF.Max(from.Z, 8f));
        }

        /// <summary>Where hand and forearm meet; and how far (of 255) their colours may differ there before the forearm is
        /// coloured. The 0.70 ones differ by 8.</summary>
        const float WristHeight = 1.01f, SameSkin = 16f;

        /// <summary>A picture in the hand's colour (<see cref="Tint"/>). Only ever in memory.</summary>
        public static PngImage Tinted(byte[] rgba, int width, int height, Vector3 tint)
        {
            var to = (byte[])rgba.Clone();
            for (int i = 0; i < to.Length; i += 4)
            {
                to[i] = (byte)MathF.Min(255f, to[i] * tint.X); to[i + 1] = (byte)MathF.Min(255f, to[i + 1] * tint.Y); to[i + 2] = (byte)MathF.Min(255f, to[i + 2] * tint.Z);
            }
            return PngImage.FromRgba(to, width, height);
        }

        /// <summary>The pieces with a picture (under another name, when given), or all the others.</summary>
        public static GmModel Pieces(GmModel gm, string texture, bool others, string rename = null)
        {
            var kept = Array.FindAll(gm.Objects, o => gm.Textures[gm.Materials[o.MaterialIndex].DiffuseTexture] == texture != others);
            return new GmModel { Textures = Array.ConvertAll(gm.Textures, t => rename != null && t == texture ? rename : t), Materials = gm.Materials, Buffers = gm.Buffers, Objects = kept, Indices = gm.Indices };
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
