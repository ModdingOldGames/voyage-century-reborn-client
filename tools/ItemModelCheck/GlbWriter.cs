using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>A triangle mesh under construction, in GM space (the test models are made in the space the game draws in and
    /// mirrored on writing, as a delivery is).</summary>
    sealed class Shape
    {
        public readonly List<Vector3> Pos = new List<Vector3>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<(int A, int B, float W)> Skin = new List<(int, int, float)>();
        public readonly List<int> Tris = new List<int>();

        public int Add(Vector3 p, float u, float v, int a = 0, int b = 0, float w = 1f) { Pos.Add(p); Uv.Add(new Vector2(u, v)); Skin.Add((a, b, w)); return Pos.Count - 1; }

        /// <summary>Counter-clockwise from outside in glTF terms: Cross(b - a, c - a) points out in GM numbers.</summary>
        public void Tri(int a, int b, int c) { Tris.Add(a); Tris.Add(b); Tris.Add(c); }
        public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        public void Box(Vector3 lo, Vector3 hi, float u0 = 0, float v0 = 0, float u1 = 1, float v1 = 1)
        {
            var mid = (lo + hi) / 2;
            foreach (var n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
            {
                var s = Math.Abs(n.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY;
                var t = Vector3.Cross(n, s);
                var h = (hi - lo) / 2;
                int i = Pos.Count;
                foreach (var (a, b) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    Add(mid + (n + s * a + t * b) * h, u0 + (u1 - u0) * (b + 1) / 2, v1 - (v1 - v0) * (a + 1) / 2);
                Quad(i, i + 1, i + 2, i + 3);
            }
        }

        /// <summary>Rings of equal size joined into a tube; ring k's points come from <paramref name="point"/>(k, 0..1 round).</summary>
        public void Tube(int rings, int sides, Func<int, float, Vector3> point, Func<int, (int, int, float)> skin, bool capStart, bool capEnd, float u0 = 0, float v0 = 0, float u1 = 1, float v1 = 1)
        {
            int first = Pos.Count;
            for (int k = 0; k < rings; k++)
                for (int s = 0; s <= sides; s++)
                {
                    float f = s / (float)sides;
                    var w = skin != null ? skin(k) : (0, 0, 1f);
                    Add(point(k, f == 1f ? 0f : f), u0 + (u1 - u0) * f, v0 + (v1 - v0) * k / (rings - 1), w.Item1, w.Item2, w.Item3);
                }
            // outward whichever way the rings run
            var c0 = Centre(point, 0, sides); var c1 = Centre(point, 1, sides);
            var p0 = point(0, 0f); var face = Vector3.Cross(point(0, 1f / sides) - p0, point(1, 0f) - p0);
            bool turn = Vector3.Dot(face, p0 - c0 + (point(1, 0f) - c1)) < 0;
            for (int k = 0; k + 1 < rings; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a = first + k * (sides + 1) + s, b = a + 1, c = b + sides + 1, d = a + sides + 1;
                    if (turn) Quad(a, d, c, b); else Quad(a, b, c, d);
                }
            if (capStart) Cap(first, sides, c0, turn);
            if (capEnd) Cap(first + (rings - 1) * (sides + 1), sides, Centre(point, rings - 1, sides), !turn);
        }

        static Vector3 Centre(Func<int, float, Vector3> point, int k, int sides) { var c = Vector3.Zero; for (int s = 0; s < sides; s++) c += point(k, s / (float)sides); return c / sides; }

        void Cap(int ring, int sides, Vector3 centre, bool turn)
        {
            int c = Add(centre, Uv[ring].X, Uv[ring].Y, Skin[ring].A, Skin[ring].B, Skin[ring].W);
            for (int s = 0; s < sides; s++) if (turn) Tri(c, ring + s, ring + s + 1); else Tri(c, ring + s + 1, ring + s);
        }

        public Vector3[] Normals()
        {
            // one normal per place, so UV seams stay smooth
            var sum = new Dictionary<(int, int, int), Vector3>();
            (int, int, int) Key(Vector3 p) => ((int)Math.Round(p.X * 2000), (int)Math.Round(p.Y * 2000), (int)Math.Round(p.Z * 2000));
            for (int i = 0; i < Tris.Count; i += 3)
            {
                var n = Vector3.Cross(Pos[Tris[i + 1]] - Pos[Tris[i]], Pos[Tris[i + 2]] - Pos[Tris[i]]);
                for (int k = 0; k < 3; k++) { var key = Key(Pos[Tris[i + k]]); sum[key] = (sum.TryGetValue(key, out var s) ? s : Vector3.Zero) + n; }
            }
            return Pos.Select(p => sum.TryGetValue(Key(p), out var n) && n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.UnitY).ToArray();
        }
    }

    /// <summary>Writes a .glb the way a delivery looks: glTF axes, embedded PNGs, empties as labels.</summary>
    sealed class GlbWriter
    {
        readonly List<string> _nodes = new List<string>(), _meshes = new List<string>(), _skins = new List<string>(), _views = new List<string>(), _accessors = new List<string>(), _images = new List<string>(), _materials = new List<string>(), _animations = new List<string>();
        readonly List<List<int>> _children = new List<List<int>>();
        readonly List<int> _roots = new List<int>();
        readonly MemoryStream _bin = new MemoryStream();
        /// <summary>Skins every vertex to five bones, the fifth in a second set (a damaged delivery).</summary>
        public bool FiveBones;
        public string Generator = "ItemModelCheck testmodels";

        static string F(float f) => f.ToString("0.######", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"[{F(v.X)},{F(v.Y)},{F(v.Z)}]";
        static Vector3 Mirror(Vector3 v) => new Vector3(v.X, v.Y, -v.Z);

        /// <summary>A node; position and rotation in GM space relative to the parent.</summary>
        public int Node(string name, int parent = -1, Vector3 at = default, Quaternion? turn = null, int mesh = -1, int skin = -1)
        {
            var q = turn ?? Quaternion.Identity;
            _nodes.Add($"\"name\":\"{name}\",\"translation\":{V(Mirror(at))},\"rotation\":[{F(-q.X)},{F(-q.Y)},{F(q.Z)},{F(q.W)}]" + (mesh >= 0 ? ",\"mesh\":" + mesh : "") + (skin >= 0 ? ",\"skin\":" + skin : ""));
            _children.Add(new List<int>());
            int i = _nodes.Count - 1;
            if (parent >= 0) _children[parent].Add(i); else _roots.Add(i);
            return i;
        }

        int Accessor(byte[] data, int component, int count, string type, string extra = "")
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            _views.Add($"{{\"buffer\":0,\"byteOffset\":{_bin.Length},\"byteLength\":{data.Length}}}");
            _bin.Write(data);
            _accessors.Add($"{{\"bufferView\":{_views.Count - 1},\"componentType\":{component},\"count\":{count},\"type\":\"{type}\"{extra}}}");
            return _accessors.Count - 1;
        }

        static byte[] Bytes(IEnumerable<float> f) => f.SelectMany(BitConverter.GetBytes).ToArray();

        public int Material(string name, byte[] png)
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            _views.Add($"{{\"buffer\":0,\"byteOffset\":{_bin.Length},\"byteLength\":{png.Length}}}");
            _bin.Write(png);
            _images.Add($"{{\"bufferView\":{_views.Count - 1},\"mimeType\":\"image/png\"}}");
            _materials.Add($"{{\"name\":\"{name}\",\"pbrMetallicRoughness\":{{\"baseColorTexture\":{{\"index\":{_images.Count - 1}}},\"metallicFactor\":0}}}}");
            return _materials.Count - 1;
        }

        public int Mesh(string name, params (Shape Shape, int Material)[] parts) => Mesh(name, false, parts);

        public int Mesh(string name, bool skinned, params (Shape Shape, int Material)[] parts)
        {
            var prims = new List<string>();
            foreach (var (s, m) in parts)
            {
                var min = new Vector3(float.MaxValue); var max = new Vector3(float.MinValue);
                foreach (var p in s.Pos) { min = Vector3.Min(min, Mirror(p)); max = Vector3.Max(max, Mirror(p)); }
                var n = s.Normals();
                string at = $"\"POSITION\":{Accessor(Bytes(s.Pos.SelectMany(p => new[] { p.X, p.Y, -p.Z })), 5126, s.Pos.Count, "VEC3", $",\"min\":{V(min)},\"max\":{V(max)}")}"
                    + $",\"NORMAL\":{Accessor(Bytes(n.SelectMany(p => new[] { p.X, p.Y, -p.Z })), 5126, n.Length, "VEC3")}"
                    + $",\"TEXCOORD_0\":{Accessor(Bytes(s.Uv.SelectMany(p => new[] { p.X, p.Y })), 5126, s.Uv.Count, "VEC2")}";
                if (skinned && FiveBones)
                    foreach (int set in new[] { 0, 1 })
                        at += $",\"JOINTS_{set}\":{Accessor(s.Skin.SelectMany(w => set == 0 ? new[] { (byte)w.A, (byte)((w.A + 1) % 26), (byte)((w.A + 2) % 26), (byte)((w.A + 3) % 26) } : new byte[] { (byte)((w.A + 4) % 26), 0, 0, 0 }).ToArray(), 5121, s.Pos.Count, "VEC4")}"
                            + $",\"WEIGHTS_{set}\":{Accessor(Bytes(s.Skin.SelectMany(w => set == 0 ? new[] { 0.6f, 0.1f, 0.1f, 0.1f } : new[] { 0.1f, 0f, 0f, 0f })), 5126, s.Pos.Count, "VEC4")}";
                else if (skinned)
                    at += $",\"JOINTS_0\":{Accessor(s.Skin.SelectMany(w => new[] { (byte)w.A, (byte)w.B, (byte)0, (byte)0 }).ToArray(), 5121, s.Pos.Count, "VEC4")}"
                        + $",\"WEIGHTS_0\":{Accessor(Bytes(s.Skin.SelectMany(w => new[] { w.A == w.B ? 1f : w.W, w.A == w.B ? 0f : 1f - w.W, 0f, 0f })), 5126, s.Pos.Count, "VEC4")}";
                var idx = new List<byte>();
                for (int i = 0; i < s.Tris.Count; i += 3) foreach (int k in new[] { 0, 2, 1 }) idx.AddRange(BitConverter.GetBytes((ushort)s.Tris[i + k]));
                prims.Add($"{{\"attributes\":{{{at}}},\"indices\":{Accessor(idx.ToArray(), 5123, s.Tris.Count, "SCALAR")},\"material\":{m}}}");
            }
            _meshes.Add($"{{\"name\":\"{name}\",\"primitives\":[{string.Join(",", prims)}]}}");
            return _meshes.Count - 1;
        }

        /// <summary>A skin whose bind matrices are the inverse of the given GM world matrices.</summary>
        public int Skin(int[] joints, Matrix4x4[] world)
        {
            var mirror = Matrix4x4.CreateScale(1, 1, -1);
            var f = new List<float>();
            foreach (var w in world)
            {
                Matrix4x4.Invert(mirror * w * mirror, out var m);
                f.AddRange(new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 });
            }
            _skins.Add($"{{\"joints\":[{string.Join(",", joints)}],\"inverseBindMatrices\":{Accessor(Bytes(f), 5126, world.Length, "MAT4")}}}");
            return _skins.Count - 1;
        }

        /// <summary>Rotation keys (GM space) for some nodes.</summary>
        public void Animation(string name, float[] times, params (int Node, Quaternion[] Keys)[] tracks)
        {
            int time = Accessor(Bytes(times), 5126, times.Length, "SCALAR", $",\"min\":[{F(times[0])}],\"max\":[{F(times[times.Length - 1])}]");
            var samplers = tracks.Select(t => $"{{\"input\":{time},\"output\":{Accessor(Bytes(t.Keys.SelectMany(q => new[] { -q.X, -q.Y, q.Z, q.W })), 5126, times.Length, "VEC4")}}}").ToList();
            _animations.Add($"{{\"name\":\"{name}\",\"samplers\":[{string.Join(",", samplers)}],\"channels\":[{string.Join(",", tracks.Select((t, i) => $"{{\"sampler\":{i},\"target\":{{\"node\":{t.Node},\"path\":\"rotation\"}}}}"))}]}}");
        }

        public byte[] ToArray()
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            string List(string name, List<string> l) => l.Count > 0 ? $",\"{name}\":[{string.Join(",", l)}]" : "";
            string json = $"{{\"asset\":{{\"version\":\"2.0\",\"generator\":\"{Generator}\"}},\"scene\":0,\"scenes\":[{{\"nodes\":[{string.Join(",", _roots)}]}}],\"buffers\":[{{\"byteLength\":{_bin.Length}}}]"
                + List("nodes", _nodes.Select((n, i) => "{" + n + (_children[i].Count > 0 ? ",\"children\":[" + string.Join(",", _children[i]) + "]" : "") + "}").ToList())
                + List("meshes", _meshes) + List("skins", _skins) + List("accessors", _accessors) + List("bufferViews", _views) + List("images", _images)
                + List("textures", _images.Select((_, i) => $"{{\"source\":{i}}}").ToList()) + List("materials", _materials) + List("animations", _animations) + "}";
            var j = Encoding.UTF8.GetBytes(json);
            j = j.Concat(Enumerable.Repeat((byte)' ', (4 - j.Length % 4) % 4)).ToArray();
            using var o = new MemoryStream();
            using var w = new BinaryWriter(o);
            w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + j.Length + 8 + _bin.Length));
            w.Write((uint)j.Length); w.Write(0x4E4F534Au); w.Write(j);
            w.Write((uint)_bin.Length); w.Write(0x004E4942u); w.Write(_bin.ToArray());
            return o.ToArray();
        }
    }

    static class PngWriter
    {
        public static byte[] Encode(int width, int height, byte[] rgba) => Rgba(width, height, (u, v) =>
        {
            int at = ((int)(v * height) * width + (int)(u * width)) * 4;
            return (rgba[at] / 255f, rgba[at + 1] / 255f, rgba[at + 2] / 255f, rgba[at + 3] / 255f);
        });

        public static byte[] Rgba(int width, int height, Func<float, float, (float R, float G, float B, float A)> paint)
        {
            using var raw = new MemoryStream();
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
                for (int y = 0; y < height; y++)
                {
                    z.WriteByte(0);
                    for (int x = 0; x < width; x++)
                    {
                        var c = paint((x + 0.5f) / width, (y + 0.5f) / height);
                        foreach (float v in new[] { c.R, c.G, c.B, c.A }) z.WriteByte((byte)Math.Clamp(v * 255f + 0.5f, 0, 255));
                    }
                }
            using var o = new MemoryStream();
            o.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            byte[] Be(int v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
            void Chunk(string id, byte[] d)
            {
                var body = Encoding.ASCII.GetBytes(id).Concat(d).ToArray();
                uint crc = 0xFFFFFFFF;
                foreach (byte b in body) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
                o.Write(Be(d.Length)); o.Write(body); o.Write(Be((int)~crc));
            }
            Chunk("IHDR", Be(width).Concat(Be(height)).Concat(new byte[] { 8, 6, 0, 0, 0 }).ToArray());
            Chunk("IDAT", raw.ToArray());
            Chunk("IEND", Array.Empty<byte>());
            return o.ToArray();
        }
    }
}
