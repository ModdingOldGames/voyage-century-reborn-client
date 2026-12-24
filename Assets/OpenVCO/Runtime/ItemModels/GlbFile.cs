using System;
using System.Collections.Generic;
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
