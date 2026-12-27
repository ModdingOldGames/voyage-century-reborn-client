using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace OpenVCO.ItemModels
{
    /// <summary>One node of a .glb with its place in the scene (row-vector matrices, glTF axes).</summary>
    public sealed class GlbNode
    {
        public int Index, Parent = -1, Mesh = -1, Skin = -1;
        /// <summary>The name without the ".001" Blender appends to keep object names unique.</summary>
        public string Name = "";
        public Matrix4x4 Local = Matrix4x4.Identity, World = Matrix4x4.Identity;
        public bool InScene;
        public readonly List<int> Children = new List<int>();
    }

    /// <summary>
    /// A glTF 2.0 binary container: JSON, node tree and accessors. The item models are read with this instead of glTFast
    /// because they have to become a GmModel: glTFast hands out finished Unity meshes on the main thread, mirrors X instead
    /// of Z and drops the node structure the labels are in. This runs on any thread, and in the check tool without Unity.
    /// </summary>
    public sealed class GlbFile
    {
        public JsonValue Json;
        public GlbNode[] Nodes = Array.Empty<GlbNode>();
        byte[] _data;
        int _bin, _binLength;

        public string Generator => Json["asset"]["generator"].Text("");

        public static GlbFile Read(byte[] data)
        {
            if (data.Length < 20 || BitConverter.ToUInt32(data, 0) != 0x46546C67) throw new FormatException("not a .glb file");
            if (BitConverter.ToUInt32(data, 4) != 2) throw new FormatException("not glTF 2.0");
            long total = BitConverter.ToUInt32(data, 8);
            if (total > data.Length) throw new FormatException($"the file is cut off ({data.Length} of {total} bytes)");
            var glb = new GlbFile { _data = data };
            bool json = false;
            for (long at = 12; at + 8 <= total;)
            {
                long len = BitConverter.ToUInt32(data, (int)at);
                uint type = BitConverter.ToUInt32(data, (int)at + 4);
                if (at + 8 + len > total) throw new FormatException("a chunk runs past the end of the file");
                if (type == 0x4E4F534A && !json) { glb.Json = JsonValue.Parse(Encoding.UTF8.GetString(data, (int)at + 8, (int)len).TrimEnd('\0', ' ')); json = true; }
                else if (type == 0x004E4942 && glb._binLength == 0) { glb._bin = (int)at + 8; glb._binLength = (int)len; }
                at += 8 + len;
            }
            if (!json) throw new FormatException("no glTF JSON in the file");
            foreach (var e in glb.Json["extensionsRequired"].Items())
            {
                string name = e.Text("");
                if (name != "KHR_mesh_quantization" && name != "KHR_materials_unlit") throw new FormatException("uses " + name + ": export without compression or extensions");
            }
            glb.ReadNodes();
            return glb;
        }

        public static string CleanName(string name)
        {
            if (name == null) return "";
            name = name.Trim();
            int n = name.Length;
            return n > 4 && name[n - 4] == '.' && char.IsDigit(name[n - 3]) && char.IsDigit(name[n - 2]) && char.IsDigit(name[n - 1]) ? name.Substring(0, n - 4) : name;
        }

        void ReadNodes()
        {
            var list = Json["nodes"];
            Nodes = new GlbNode[list.Count];
            for (int i = 0; i < Nodes.Length; i++)
            {
                var j = list[i];
                Nodes[i] = new GlbNode { Index = i, Name = CleanName(j["name"].Text("")), Mesh = j["mesh"].Int(-1), Skin = j["skin"].Int(-1), Local = LocalOf(j) };
            }
            for (int i = 0; i < Nodes.Length; i++)
                foreach (var c in list[i]["children"].Items())
                {
                    int k = c.Int(-1);
                    if (k < 0 || k >= Nodes.Length || Nodes[k].Parent >= 0 || k == i) throw new FormatException("broken node tree");
                    Nodes[k].Parent = i;
                    Nodes[i].Children.Add(k);
                }
            var scene = Json["scenes"][Json["scene"].Int(0)]["nodes"];
            var stack = new Stack<int>();
            if (scene.Exists) foreach (var r in scene.Items()) stack.Push(r.Int(-1));
            else for (int i = 0; i < Nodes.Length; i++) if (Nodes[i].Parent < 0) stack.Push(i);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (i < 0 || i >= Nodes.Length || Nodes[i].InScene) throw new FormatException("broken scene");
                var n = Nodes[i];
                n.InScene = true;
                n.World = n.Parent >= 0 ? n.Local * Nodes[n.Parent].World : n.Local;
                foreach (int c in n.Children) stack.Push(c);
            }
        }

        static Matrix4x4 LocalOf(JsonValue j)
        {
            var m = j["matrix"];
            if (m.Count == 16) return MatrixAt(k => m[k].Float());
            var t = j["translation"]; var r = j["rotation"]; var s = j["scale"];
            var result = Matrix4x4.Identity;
            if (s.Count == 3) result = Matrix4x4.CreateScale(s[0].Float(1), s[1].Float(1), s[2].Float(1));
            if (r.Count == 4) result *= Matrix4x4.CreateFromQuaternion(new Quaternion(r[0].Float(), r[1].Float(), r[2].Float(), r[3].Float(1)));
            if (t.Count == 3) result.Translation = new Vector3(t[0].Float(), t[1].Float(), t[2].Float());
            return result;
        }

        /// <summary>glTF stores column-vector matrices by columns: read in order they are the row-vector matrix's rows.</summary>
        static Matrix4x4 MatrixAt(Func<int, float> f) => new Matrix4x4(f(0), f(1), f(2), f(3), f(4), f(5), f(6), f(7), f(8), f(9), f(10), f(11), f(12), f(13), f(14), f(15));

        /// <summary>The nearest named ancestor (or the node itself) the test accepts, or null.</summary>
        public GlbNode Up(GlbNode n, Func<GlbNode, bool> test)
        {
            while (n != null) { if (test(n)) return n; n = n.Parent >= 0 ? Nodes[n.Parent] : null; }
            return null;
        }

        static int Components(string type)
        {
            switch (type)
            {
                case "SCALAR": return 1;
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": case "MAT2": return 4;
                case "MAT3": return 9;
                case "MAT4": return 16;
                default: throw new FormatException("accessor type " + type);
            }
        }

        /// <summary>An accessor as floats (normalised integers scaled to 0..1 / -1..1).</summary>
        public float[] Floats(int accessor, int components)
        {
            var a = Json["accessors"][accessor];
            if (!a.Exists) throw new FormatException("missing accessor " + accessor);
            if (a["sparse"].Exists) throw new FormatException("sparse accessors are not supported");
            int n = Components(a["type"].Text("")), count = a["count"].Int(), type = a["componentType"].Int();
            if (n != components) throw new FormatException($"accessor {accessor} has {n} components, {components} expected");
            int size = type == 5120 || type == 5121 ? 1 : type == 5122 || type == 5123 ? 2 : type == 5125 || type == 5126 ? 4 : throw new FormatException("component type " + type);
            if (count < 0 || count > 4000000) throw new FormatException("accessor count " + count);
            var result = new float[count * n];
            if (!a["bufferView"].Exists) return result;
            var (start, length, stride) = View(a["bufferView"].Int(-1));
            if (stride == 0) stride = size * n;
            long offset = a["byteOffset"].Int();
            if (offset < 0 || (count > 0 && offset + (long)stride * (count - 1) + size * n > length)) throw new FormatException($"accessor {accessor} runs past its buffer");
            bool norm = a["normalized"].Bool();
            for (int i = 0; i < count; i++)
                for (int k = 0; k < n; k++)
                {
                    int at = start + (int)offset + i * stride + k * size;
                    float v;
                    switch (type)
                    {
                        case 5126: v = BitConverter.ToSingle(_data, at); break;
                        case 5125: v = BitConverter.ToUInt32(_data, at); break;
                        case 5123: v = BitConverter.ToUInt16(_data, at); if (norm) v /= 65535f; break;
                        case 5122: v = BitConverter.ToInt16(_data, at); if (norm) v = Math.Max(-1f, v / 32767f); break;
                        case 5121: v = _data[at]; if (norm) v /= 255f; break;
                        default: v = (sbyte)_data[at]; if (norm) v = Math.Max(-1f, v / 127f); break;
                    }
                    if (float.IsNaN(v) || float.IsInfinity(v)) throw new FormatException($"accessor {accessor} holds a value that is no number");
                    result[i * n + k] = v;
                }
            return result;
        }

        public int[] Ints(int accessor, int components)
        {
            var f = Floats(accessor, components);
            var r = new int[f.Length];
            for (int i = 0; i < f.Length; i++) r[i] = (int)f[i];
            return r;
        }

        public Matrix4x4[] Matrices(int accessor)
        {
            var f = Floats(accessor, 16);
            var r = new Matrix4x4[f.Length / 16];
            for (int i = 0; i < r.Length; i++) { int o = i * 16; r[i] = MatrixAt(k => f[o + k]); }
            return r;
        }

        (int Start, int Length, int Stride) View(int index)
        {
            var v = Json["bufferViews"][index];
            if (!v.Exists || v["buffer"].Int() != 0 || Json["buffers"][0]["uri"].Exists) throw new FormatException("data outside the .glb: embed everything in one file");
            int offset = v["byteOffset"].Int(), length = v["byteLength"].Int();
            if (offset < 0 || length < 0 || (long)offset + length > _binLength) throw new FormatException("a buffer view runs past the file's data");
            return (_bin + offset, length, v["byteStride"].Int());
        }

        /// <summary>sha256 of the shape alone (every mesh's points, normals, texture places, bones, weights and faces as floats).
        /// The build takes the pictures out of the file, so the file's own hash says nothing about the shape.</summary>
        public byte[] ShapeHash()
        {
            using var shape = new System.IO.MemoryStream();
            void Add(JsonValue accessor)
            {
                if (!accessor.Exists) return;
                int index = accessor.Int(-1);
                var values = Floats(index, Components(Json["accessors"][index]["type"].Text("")));
                var bytes = new byte[values.Length * 4];
                Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
                shape.Write(bytes, 0, bytes.Length);
            }
            foreach (var mesh in Json["meshes"].Items())
                foreach (var part in mesh["primitives"].Items())
                {
                    foreach (string name in new[] { "POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0" }) Add(part["attributes"][name]);
                    Add(part["indices"]);
                }
            shape.Position = 0;
            using var sha = System.Security.Cryptography.SHA256.Create();
            return sha.ComputeHash(shape);
        }

        /// <summary>The same file without its pictures: each image names its picture in the texture pack instead
        /// (&lt;pack&gt;#&lt;name&gt;). Everything else keeps its bytes.</summary>
        public byte[] WithoutImages(string pack, string side) => WithoutImages(image => pack + "#" + side + image);

        /// <summary>The same, with a name for each picture; null leaves it as it is.</summary>
        public byte[] WithoutImages(Func<int, string> name)
        {
            var names = Enumerable.Range(0, Json["images"].Count).Select(name).ToArray();
            var gone = new HashSet<int>();
            for (int i = 0; i < names.Length; i++) if (names[i] != null && Json["images"][i]["bufferView"].Exists) gone.Add(Json["images"][i]["bufferView"].Int(-1));
            for (int i = 0; i < names.Length; i++) if (names[i] == null && gone.Contains(Json["images"][i]["bufferView"].Int(-1))) throw new FormatException("two pictures share their bytes");
            foreach (var a in Json["accessors"].Items()) if (gone.Contains(a["bufferView"].Int(-1))) throw new FormatException("a picture shares its bytes with a mesh");
            using var bin = new System.IO.MemoryStream();
            var views = new List<string>();
            var moved = new Dictionary<int, int>();
            for (int v = 0; v < Json["bufferViews"].Count; v++)
            {
                if (gone.Contains(v)) continue;
                var (start, length, _) = View(v);
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                int at = (int)bin.Length;
                bin.Write(_data, start, length);
                moved[v] = views.Count;
                string view = Json["bufferViews"][v].Write(p => p == "/byteOffset" ? "" : null);
                views.Add("{\"byteOffset\":" + at + "," + view.Substring(1));
            }
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            string json = Json.Write(p =>
            {
                if (p == "/bufferViews") return "[" + string.Join(",", views) + "]";
                if (p == "/buffers") return "[{\"byteLength\":" + bin.Length + "}]";
                var s = p.Split('/');
                if (s.Length == 3 && s[1] == "images" && names[int.Parse(s[2])] is string named) return "{\"uri\":\"" + named + "\"}";
                if (s[s.Length - 1] == "bufferView")
                {
                    var v = Json;
                    for (int i = 1; i < s.Length; i++) v = int.TryParse(s[i], out int n) && v.IsArray ? v[n] : v[s[i]];
                    return moved[v.Int(-1)].ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                return null;
            });
            var text = new List<byte>(Encoding.UTF8.GetBytes(json));
            while (text.Count % 4 != 0) text.Add((byte)' ');
            using var o = new System.IO.MemoryStream();
            using var w = new System.IO.BinaryWriter(o);
            w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + text.Count + 8 + bin.Length));
            w.Write((uint)text.Count); w.Write(0x4E4F534Au); w.Write(text.ToArray());
            w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin.ToArray());
            w.Flush();
            return o.ToArray();
        }

        /// <summary>The bytes of an embedded image, or null when it only names an outside file.</summary>
        public byte[] Image(int index)
        {
            var i = Json["images"][index];
            if (!i["bufferView"].Exists) return null;
            var (start, length, _) = View(i["bufferView"].Int(-1));
            var r = new byte[length];
            Buffer.BlockCopy(_data, start, r, 0, length);
            return r;
        }

        /// <summary>The image of a material's base colour texture, or -1.</summary>
        public int BaseImage(int material)
        {
            var t = Json["materials"][material]["pbrMetallicRoughness"]["baseColorTexture"]["index"];
            return t.Exists ? Json["textures"][t.Int(-1)]["source"].Int(-1) : -1;
        }
    }
}
