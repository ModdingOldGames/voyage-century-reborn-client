using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// Turns the scene of a .glb into the GmModel the 0.70 parts use, so mounting, grip, blade edge, rigging and the rest
    /// need no second code path. GM space is Direct3D's (left-handed, Y up); the deliveries are in the frame of an
    /// OpenVCO.Dump gm2gltf export, which mirrors Z: positions, normals and labels are mirrored back here and the triangles
    /// wound the other way. UVs are the same in both (v = 0 at the top of the image).
    /// </summary>
    public static class GlbModels
    {
        static readonly Matrix4x4 MirrorZ = Matrix4x4.CreateScale(1f, 1f, -1f);

        public static Vector3 ToGm(Vector3 v) => new Vector3(v.X, v.Y, -v.Z);

        /// <summary>glTF world matrix in GM space, without scale (a label's size in Blender means nothing).</summary>
        public static Matrix4x4 ToGm(Matrix4x4 m)
        {
            m = MirrorZ * m * MirrorZ;
            var x = new Vector3(m.M11, m.M12, m.M13); var y = new Vector3(m.M21, m.M22, m.M23); var z = new Vector3(m.M31, m.M32, m.M33);
            x = Unit(x, Vector3.UnitX); y = Unit(y, Vector3.UnitY); z = Unit(z, Vector3.UnitZ);
            return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, m.M41, m.M42, m.M43, 1);
        }

        static Vector3 Unit(Vector3 v, Vector3 fallback) => v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : fallback;

        // ---- node roles -------------------------------------------------------------------------------------------

        /// <summary>Joint name -> bone index of the 0.70 rig: "bone7" -> 7, "&lt;id&gt;_root" -> 0. By name, not by order:
        /// Blender sorts the joints of an armature its own way on export. -1 for anything else.</summary>
        public static int BoneOf(string name)
        {
            name = name.Trim();
            if (name.StartsWith("bone", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out int i)) return i;
            return name.EndsWith("_root", StringComparison.OrdinalIgnoreCase) || name.Equals("root", StringComparison.OrdinalIgnoreCase) ? 0 : -1;
        }

        public static HashSet<int> Joints(GlbFile glb)
        {
            var set = new HashSet<int>();
            foreach (var s in glb.Json["skins"].Items()) foreach (var j in s["joints"].Items()) set.Add(j.Int(-1));
            return set;
        }

        public static bool IsLabel(GlbFile glb, GlbNode n, HashSet<int> joints)
        {
            if (!n.InScene || n.Mesh >= 0 || joints.Contains(n.Index) || n.Name.Length == 0) return false;
            // the armature object: joints hang below it
            return !n.Children.Any(c => joints.Contains(c)) && !glb.Json["nodes"][n.Index]["camera"].Exists;
        }

        /// <summary>The label group. In a GM it is the name of the node the points were made under, so it is the parent
        /// empty's name; a point the modeller left without a group gets the one its name belongs to.</summary>
        static string GroupOf(GlbFile glb, GlbNode n, HashSet<int> joints)
        {
            string parent = n.Parent >= 0 && glb.Nodes[n.Parent].Mesh < 0 && !joints.Contains(n.Parent) ? glb.Nodes[n.Parent].Name : "";
            string name = n.Name;
            string known = null;
            if (Is(name, "sf", 3) || Is(name, "st", 3)) known = "sail";
            else if (name.StartsWith("rey", StringComparison.OrdinalIgnoreCase) && name.IndexOf('_') > 0) known = "geometry";
            else if (name.Length == 4 && (name[0] == 'v' || name[0] == 'V') && char.IsDigit(name[1]) && char.IsDigit(name[2])) known = "vant";
            else if (Is(name, "f", 2) && name.IndexOf('_') > 0) known = "flag";
            else if (name.StartsWith("blade", StringComparison.OrdinalIgnoreCase) || name.Equals("s_attack1", StringComparison.OrdinalIgnoreCase)) known = "paticles_equip";
            if (known != null) return parent.StartsWith(known, StringComparison.OrdinalIgnoreCase) ? parent : known;
            if (n.Children.Count == 0)
                foreach (string g in new[] { "cannonl", "cannonr", "langhua", "armor" })
                    if (name.StartsWith(g, StringComparison.OrdinalIgnoreCase) && !parent.StartsWith(g, StringComparison.OrdinalIgnoreCase)) return g;
            return parent;
        }

        static bool Is(string name, string prefix, int digits)
        {
            if (name.Length < prefix.Length + digits || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            for (int i = 0; i < digits; i++) if (!char.IsDigit(name[prefix.Length + i])) return false;
            return true;
        }

        // ---- conversion -------------------------------------------------------------------------------------------

        sealed class Batch
        {
            public int Material;
            public bool Skinned;
            public readonly List<Vector3> Pos = new List<Vector3>(), Nrm = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<float> Weight = new List<float>();
            public readonly List<byte> Bones = new List<byte>();
            /// <summary>Four weights a vertex, and whether any vertex needs more than the two of a 0.70 file.</summary>
            public readonly List<float> Four = new List<float>();
            public bool MoreThanTwo;
            public readonly List<ushort> Index = new List<ushort>();
        }

        /// <summary>One GmModel of the chosen nodes: one object per material. <paramref name="textures"/> names the texture
        /// of a glTF image. <paramref name="boneOf"/> maps a joint node to a bone (skinned parts), null for rigid ones.</summary>
        public static GmModel Convert(GlbFile glb, IEnumerable<GlbNode> meshes, IEnumerable<GlbNode> labels, Func<int, string> textures, Func<GlbNode, int> boneOf = null)
        {
            var joints = Joints(glb);
            var batches = new List<Batch>();
            foreach (var node in meshes)
            {
                var skin = node.Skin >= 0 && boneOf != null ? glb.Json["skins"][node.Skin] : default;
                foreach (var prim in glb.Json["meshes"][node.Mesh]["primitives"].Items())
                {
                    if (prim["mode"].Int(4) != 4) throw new FormatException($"mesh {node.Name} has lines or strips: triangles only");
                    AddPrimitive(glb, node, skin, prim, boneOf, batches);
                }
            }
            var gm = new GmModel();
            var names = new List<string>();
            var indices = new List<ushort>();
            var materials = new List<GmMaterial>();
            var objects = new List<GmObject>();
            var buffers = new List<GmVertexBuffer>();
            var min = new Vector3(float.MaxValue); var max = new Vector3(float.MinValue);
            foreach (var b in batches)
            {
                if (b.Index.Count == 0) continue;
                int image = glb.BaseImage(b.Material);
                var m = new GmMaterial { Name = MaterialName(glb, b.Material) + (glb.Json["materials"][b.Material]["alphaMode"].Text("") == "BLEND" ? SoftMark : "") + (glb.Json["materials"][b.Material]["doubleSided"].Bool() ? TwoSidedMark : ""), Parameters = new Vector4(0.5f, 0, 0, 0), LayerTextures = new[] { -1, -1, -1, -1 } };
                if (image >= 0)
                {
                    string t = textures(image);
                    int ti = names.IndexOf(t);
                    if (ti < 0) { ti = names.Count; names.Add(t); }
                    m.LayerKinds[0] = 1;
                    m.LayerTextures[0] = ti;
                }
                var colors = new uint[b.Pos.Count];
                for (int i = 0; i < colors.Length; i++) colors[i] = 0xFFFFFFFF;
                var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
                foreach (var p in b.Pos) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                min = Vector3.Min(min, lo); max = Vector3.Max(max, hi);
                buffers.Add(new GmVertexBuffer
                {
                    Type = b.Skinned ? 4 : 0, Stride = GmVertexBuffer.StrideOf(b.Skinned ? 4 : 0), VertexCount = b.Pos.Count,
                    Positions = b.Pos.ToArray(), Normals = b.Nrm.ToArray(), Colors = colors, UVs = new[] { b.Uv.ToArray() },
                    BlendWeights = b.Skinned ? b.Weight.ToArray() : null, BoneIndices = b.Skinned ? b.Bones.ToArray() : null,
                    FourWeights = b.Skinned && b.MoreThanTwo ? b.Four.ToArray() : null,
                });
                objects.Add(new GmObject
                {
                    Name = m.Name, Flags = 1, BoundsCenter = (lo + hi) / 2f, BoundsRadius = (hi - lo).Length() / 2f, BufferIndex = buffers.Count - 1,
                    TriangleCount = b.Index.Count / 3, FirstTriangle = indices.Count / 3, VertexCount = b.Pos.Count, FirstVertex = 0, MaterialIndex = materials.Count,
                });
                materials.Add(m);
                indices.AddRange(b.Index);
            }
            gm.Textures = names.ToArray();
            gm.Materials = materials.ToArray();
            gm.Objects = objects.ToArray();
            gm.Buffers = buffers.ToArray();
            gm.Indices = indices.ToArray();
            if (objects.Count > 0) { gm.BoundsCenter = (min + max) / 2f; gm.BoundsSize = max - min; gm.BoundsRadius = gm.BoundsSize.Length() / 2f; }
            gm.Labels = labels.Select(n =>
            {
                var bone = boneOf != null ? glb.Up(n, a => joints.Contains(a.Index)) : null;
                return new GmLabel { Name = n.Name, NodeName = GroupOf(glb, n, joints), Matrix = IsFigure(n.Name) ? Matrix4x4.CreateScale(new Vector3(n.World.M11, n.World.M12, n.World.M13).Length()) * ToGm(n.World) : ToGm(n.World), BoneIndex = bone != null ? Math.Max(0, boneOf(bone)) : 0 };
            }).ToArray();
            return gm;
        }

        /// <summary>The one empty whose size counts: how large a hull carries its company's figurehead.</summary>
        static bool IsFigure(string label) => label.Equals("statuary", StringComparison.OrdinalIgnoreCase);

        /// <summary>Ends the name of a material whose glTF says doubleSided.</summary>
        internal const string TwoSidedMark = " (two-sided)", SoftMark = " (soft)";

        /// <summary>A material that shows its faces from the front only, as glTF has it without doubleSided: a lining modelled
        /// as reversed faces on the same spot would show through the cloth otherwise. (0.70 parts are always two-sided.)</summary>
        public static bool OneSided(GmMaterial material) => !material.Name.EndsWith(TwoSidedMark, StringComparison.Ordinal);

        /// <summary>glTF alphaMode BLEND: laid over what is behind it by its alpha (stains on a wall). Only our rooms draw it so.</summary>
        public static bool Soft(GmMaterial material) => material.Name.IndexOf(SoftMark, StringComparison.Ordinal) >= 0;

        /// <summary>The name the artist gave it.</summary>
        public static string PlainName(GmMaterial material)
        {
            string name = OneSided(material) ? material.Name : material.Name.Substring(0, material.Name.Length - TwoSidedMark.Length);
            return name.EndsWith(SoftMark, StringComparison.Ordinal) ? name.Substring(0, name.Length - SoftMark.Length) : name;
        }

        public static string MaterialName(GlbFile glb, int material) => GlbFile.CleanName(glb.Json["materials"][material]["name"].Text(""));

        static void AddPrimitive(GlbFile glb, GlbNode node, JsonValue skin, JsonValue prim, Func<GlbNode, int> boneOf, List<Batch> batches)
        {
            var at = prim["attributes"];
            if (!at["POSITION"].Exists) return;
            var pos = glb.Floats(at["POSITION"].Int(-1), 3);
            int count = pos.Length / 3;
            if (count > 65535) throw new FormatException($"mesh {node.Name} has {count} vertices in one part (at most 65,535)");
            var nrm = at["NORMAL"].Exists ? glb.Floats(at["NORMAL"].Int(-1), 3) : null;
            var uv = at["TEXCOORD_0"].Exists ? glb.Floats(at["TEXCOORD_0"].Int(-1), 2) : null;
            bool skinned = skin.Exists && at["JOINTS_0"].Exists && at["WEIGHTS_0"].Exists;
            if ((nrm != null && nrm.Length != pos.Length) || (uv != null && uv.Length != count * 2)) throw new FormatException($"mesh {node.Name}: attribute counts differ");
            int material = prim["material"].Int(-1);
            // two batches of one material only when one would pass the 16-bit index limit
            var b = batches.FindLast(x => x.Material == material && x.Skinned == skinned);
            if (b == null || b.Pos.Count + count > 65535) batches.Add(b = new Batch { Material = material, Skinned = skinned });
            int first = b.Pos.Count;
            Matrix4x4[] bind = null;
            int[] bones = null, joints = null;
            float[] weights = null;
            var strongest = new (int Bone, float Weight)[4];
            if (skinned)
            {
                var list = skin["joints"];
                var inverse = skin["inverseBindMatrices"].Exists ? glb.Matrices(skin["inverseBindMatrices"].Int(-1)) : null;
                bind = new Matrix4x4[list.Count];
                bones = new int[list.Count];
                for (int j = 0; j < bind.Length; j++)
                {
                    var jn = glb.Nodes[list[j].Int(-1)];
                    bind[j] = (inverse != null && j < inverse.Length ? inverse[j] : Matrix4x4.Identity) * jn.World;
                    bones[j] = boneOf(jn);
                }
                joints = glb.Ints(at["JOINTS_0"].Int(-1), 4);
                weights = glb.Floats(at["WEIGHTS_0"].Int(-1), 4);
                if (joints.Length != count * 4 || weights.Length != count * 4) throw new FormatException($"mesh {node.Name}: attribute counts differ");
            }
            bool flipped = !skinned && node.World.GetDeterminant() < 0f;
            for (int v = 0; v < count; v++)
            {
                var p = new Vector3(pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]);
                var n = nrm != null ? new Vector3(nrm[v * 3], nrm[v * 3 + 1], nrm[v * 3 + 2]) : Vector3.Zero;
                if (skinned)
                {
                    Vector3 sp = default, sn = default;
                    float total = 0f;
                    int held = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float w = weights[v * 4 + k];
                        int j = joints[v * 4 + k];
                        if (w <= 0f) continue;
                        if (j < 0 || j >= bind.Length) throw new FormatException($"mesh {node.Name}: joint {j} of {bind.Length}");
                        int bone = bones[j];
                        if (bone < 0 || bone > 255) throw new FormatException($"mesh {node.Name} is bound to \"{glb.Nodes[skin["joints"][j].Int()].Name}\", which is no bone of the rig");
                        sp += Vector3.Transform(p, bind[j]) * w;
                        sn += Vector3.TransformNormal(n, bind[j]) * w;
                        total += w;
                        // strongest first; one bone named twice counts once
                        int s = 0;
                        while (s < held && strongest[s].Bone != bone) s++;
                        if (s == held) strongest[held++] = (bone, w); else strongest[s].Weight += w;
                        for (; s > 0 && strongest[s].Weight > strongest[s - 1].Weight; s--) (strongest[s], strongest[s - 1]) = (strongest[s - 1], strongest[s]);
                    }
                    if (held == 0) throw new FormatException($"mesh {node.Name}: vertex {v} is bound to no bone");
                    p = sp / total; n = sn;
                    // the two strongest, as a 0.70 vertex holds them, and all four beside them
                    b.Weight.Add(held < 2 ? 1f : strongest[0].Weight / (strongest[0].Weight + strongest[1].Weight));
                    for (int k = 0; k < 4; k++)
                    {
                        b.Bones.Add((byte)(k < held ? strongest[k].Bone : k == 1 ? strongest[0].Bone : 0));
                        b.Four.Add(k < held ? strongest[k].Weight / total : 0f);
                    }
                    b.MoreThanTwo |= held > 2 && strongest[2].Weight / total > 0.004f;
                }
                else
                {
                    p = Vector3.Transform(p, node.World);
                    if (nrm != null && Matrix4x4.Invert(node.World, out var inv)) n = Vector3.TransformNormal(n, Matrix4x4.Transpose(inv));
                }
                b.Pos.Add(ToGm(p));
                b.Nrm.Add(n.LengthSquared() > 1e-12f ? ToGm(Vector3.Normalize(n)) : Vector3.Zero);
                b.Uv.Add(uv != null ? new Vector2(uv[v * 2], uv[v * 2 + 1]) : Vector2.Zero);
            }
            int[] idx = prim["indices"].Exists ? glb.Ints(prim["indices"].Int(-1), 1) : Enumerable.Range(0, count).ToArray();
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int a = idx[i], c = idx[i + 1], d = idx[i + 2];
                if ((uint)a >= count || (uint)c >= count || (uint)d >= count) throw new FormatException($"mesh {node.Name}: triangle index out of range");
                // the mirror turns the winding round
                if (!flipped) (c, d) = (d, c);
                b.Index.Add((ushort)(first + a)); b.Index.Add((ushort)(first + c)); b.Index.Add((ushort)(first + d));
            }
            // vertices without a normal: the mean of their faces
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int o = b.Index.Count - idx.Length / 3 * 3 + i;
                int a = b.Index[o], c = b.Index[o + 1], d = b.Index[o + 2];
                if (nrm != null) break;
                var face = Vector3.Cross(b.Pos[c] - b.Pos[a], b.Pos[d] - b.Pos[a]);
                b.Nrm[a] += face; b.Nrm[c] += face; b.Nrm[d] += face;
            }
            for (int i = first; i < b.Nrm.Count; i++) b.Nrm[i] = Unit(b.Nrm[i], Vector3.UnitY);
        }

        // ---- oars: a skeleton from the file's own joints and clips ------------------------------------------------

        public static readonly string[] OarClips = { "standing0", "walking0", "running0", "turning0_r", "turning0_l" };
        internal const float OarFps = 30f;

        /// <summary>The joints of the file's first skin, in skin order.</summary>
        public static List<GlbNode> SkinJoints(GlbFile glb) => glb.Json["skins"][0]["joints"].Items().Select(j => glb.Nodes[j.Int(-1)]).ToList();

        /// <summary>The oar bank's skeleton and clips as the .an / .ani of a 0.70 galley hold them: every clip sampled at 30
        /// frames a second into one track, frame 0 the bind pose. A missing running0 is walking0, a missing turn too.</summary>
        public static (Skeleton Skeleton, AniFile Clips) Oars(GlbFile glb)
        {
            var joints = SkinJoints(glb);
            if (joints.Count == 0 || joints.Count > 255) throw new FormatException($"oars: {joints.Count} bones");
            var parents = joints.Select(j => { var p = j.Parent >= 0 ? glb.Up(glb.Nodes[j.Parent], a => joints.Contains(a)) : null; return p != null ? joints.IndexOf(p) : -1; }).ToArray();
            var frames = new List<Matrix4x4[]> { Locals(glb.Nodes.Select(n => n.World).ToArray(), joints, parents) };
            var ani = new AniFile();
            var byName = new Dictionary<string, JsonValue>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in glb.Json["animations"].Items()) byName[GlbFile.CleanName(a["name"].Text(""))] = a;
            ani.Clips.Add(new AnimationClip { Name = "standing0", StartFrame = 0, EndFrame = 0 });
            foreach (string name in OarClips.Skip(1))
            {
                if (!byName.TryGetValue(name, out var anim) && !byName.TryGetValue("walking0", out anim)) continue;
                int start = frames.Count;
                Sample(glb, anim, joints, parents, frames);
                ani.Clips.Add(new AnimationClip { Name = name, StartFrame = start, EndFrame = frames.Count - 1 });
            }
            var an = new AnFile { FrameCount = frames.Count, BoneCount = joints.Count, FramesPerSecond = OarFps, Parents = parents };
            an.StartPositions = frames[0].Select(m => m.Translation).ToArray();
            an.RootPositions = frames.Select(f => f[0].Translation).ToArray();
            an.Rotations = Enumerable.Range(0, joints.Count).Select(b => frames.Select(f => Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(f[b]))).ToArray()).ToArray();
            return (new Skeleton(an, null), ani);
        }

        internal static Matrix4x4[] Locals(Matrix4x4[] world, List<GlbNode> joints, int[] parents)
        {
            var gm = joints.Select(j => ToGm(world[j.Index])).ToArray();
            var local = new Matrix4x4[gm.Length];
            for (int i = 0; i < gm.Length; i++) local[i] = parents[i] >= 0 && Matrix4x4.Invert(gm[parents[i]], out var inv) ? gm[i] * inv : gm[i];
            return local;
        }

        internal static void Sample(GlbFile glb, JsonValue anim, List<GlbNode> joints, int[] parents, List<Matrix4x4[]> frames)
        {
            var tracks = new List<(int Node, string Path, float[] Time, float[] Value, int Size, bool Step)>();
            float end = 0f;
            foreach (var c in anim["channels"].Items())
            {
                string path = c["target"]["path"].Text("");
                int size = path == "rotation" ? 4 : path == "translation" ? 3 : 0;
                if (size == 0) continue;
                var s = anim["samplers"][c["sampler"].Int(-1)];
                var time = glb.Floats(s["input"].Int(-1), 1);
                var value = glb.Floats(s["output"].Int(-1), size);
                string mode = s["interpolation"].Text("LINEAR");
                if (mode == "CUBICSPLINE")
                {
                    // value of each key without its tangents
                    var keys = new float[time.Length * size];
                    for (int k = 0; k < time.Length; k++) Array.Copy(value, (k * 3 + 1) * size, keys, k * size, size);
                    value = keys;
                }
                if (time.Length == 0 || value.Length < time.Length * size) continue;
                tracks.Add((c["target"]["node"].Int(-1), path, time, value, size, mode == "STEP"));
                end = Math.Max(end, time[time.Length - 1]);
            }
            int count = Math.Max(2, Math.Min(600, (int)Math.Round(end * OarFps) + 1));
            var order = new List<GlbNode>();
            void Walk(GlbNode n) { order.Add(n); foreach (int c in n.Children) Walk(glb.Nodes[c]); }
            foreach (var n in glb.Nodes) if (n.Parent < 0) Walk(n);
            for (int f = 0; f < count; f++)
            {
                float t = end * f / (count - 1);
                var local = glb.Nodes.Select(n => n.Local).ToArray();
                foreach (var track in tracks)
                {
                    if (track.Node < 0 || track.Node >= local.Length) continue;
                    int k = 0;
                    while (k + 1 < track.Time.Length && track.Time[k + 1] <= t) k++;
                    int k1 = Math.Min(k + 1, track.Time.Length - 1);
                    float u = k1 > k && !track.Step ? Math.Max(0f, Math.Min(1f, (t - track.Time[k]) / (track.Time[k1] - track.Time[k]))) : 0f;
                    int a = k * track.Size, b = k1 * track.Size;
                    var v = track.Value;
                    var m = local[track.Node];
                    if (track.Size == 4)
                    {
                        var q = Quaternion.Slerp(new Quaternion(v[a], v[a + 1], v[a + 2], v[a + 3]), new Quaternion(v[b], v[b + 1], v[b + 2], v[b + 3]), u);
                        var r = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(q));
                        r.Translation = m.Translation;
                        local[track.Node] = r;
                    }
                    else { m.Translation = Vector3.Lerp(new Vector3(v[a], v[a + 1], v[a + 2]), new Vector3(v[b], v[b + 1], v[b + 2]), u); local[track.Node] = m; }
                }
                var world = new Matrix4x4[local.Length];
                foreach (var n in order) world[n.Index] = n.Parent >= 0 ? local[n.Index] * world[n.Parent] : local[n.Index];
                frames.Add(Locals(world, joints, parents));
            }
        }
    }
}
