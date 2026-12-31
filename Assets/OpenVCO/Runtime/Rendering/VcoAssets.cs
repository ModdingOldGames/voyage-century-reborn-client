using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Textures;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.Rendering
{
    /// <summary>Runtime bridge from the original client's files (read in place) to Unity objects.
    /// Caches textures and materials by absolute path.</summary>
    public sealed class VcoAssets
    {
        public readonly ResourceLocator Locator;
        readonly string _clientPath;
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        readonly Shader _sceneShader, _litShader;
        public int MissingTextures { get; private set; }

        static VcoAssets _instance;
        public static VcoAssets Instance => _instance ??= new VcoAssets(Core.ClientConfig.Current.ClientPath);

        /// <summary>Forgets the loaded install (after the first-run setup changed ClientPath).</summary>
        public static void Reset() => _instance = null;

        public VcoAssets(string clientPath)
        {
            _clientPath = clientPath;
            Locator = new ResourceLocator(clientPath);
            // 0.70: system_set.ini [game] OldAction = 0 selects the animation_new action set (shipped value 1 = old set)
            Locator.NewActions = Locator.ReadNewActionsSetting();
            int old = Core.ClientConfig.Current.OldAction;
            if (old >= 0 && Locator.HasNewActionSet) Locator.NewActions = old == 0;
            if (Locator.HasNewActionSet) Debug.Log("[OpenVCO] 0.70 action set " + (Locator.NewActions ? "animation_new (OldAction = 0)" : "animation (OldAction = 1)"));
            _sceneShader = Shader.Find("OpenVCO/SceneUnlit");
            _litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (_sceneShader == null) Debug.LogError("[OpenVCO] shader OpenVCO/SceneUnlit not found");
        }

        public Texture2D Texture(string path)
        {
            if (path == null) return null;
            // our own models keep their pictures themselves (no HD override; ReloadTextures asks them too)
            if (ItemModels.ItemModelLibrary.IsKey(path)) return ItemModels.ItemModelLibrary.Texture(path);
            if (Rooms.RoomLibrary.IsKey(path)) return Rooms.RoomLibrary.Texture(path);
            if (_textures.TryGetValue(path, out var cached)) return cached;
            Texture2D tex = null;
            // upscaled override (VCO/hd-pipeline output) when the Graphics option "HD textures" is on and one exists
            if (HdTextures.Enabled) tex = HdTextures.TryLoad(path, _clientPath);
            if (tex == null)
            {
                try { tex = Upload(TxTexture.Load(path), Path.GetFileName(path)); }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] texture {path}: {e.Message}"); }
            }
            if (BoardPapers.For(path) is string papers) tex = BoardPapers.Cover(tex, path, papers);
            _textures[path] = tex;
            return tex;
        }

        /// <summary>
        /// Live switch between the HD overrides and the original textures (Control Panel "HD textures"): every cached
        /// texture is loaded again under the current ClientConfig.HdTextures (overrides that do not exist yet fall back to
        /// the original), every loaded material (scene, actors, ships, particles, sky) that pointed at an old texture is
        /// pointed at the new one, our own models change between full and half size, and old textures no sprite or raw image still uses are destroyed. Returns the number of
        /// textures swapped.
        /// </summary>
        public int ReloadTextures()
        {
            var swap = new Dictionary<Texture, Texture2D>();
            foreach (var path in new List<string>(_textures.Keys))
            {
                var old = _textures[path];
                _textures.Remove(path);
                var fresh = Texture(path);
                if (old != null && fresh != null && old != fresh) swap[old] = fresh;
            }
            ItemModels.ItemModelLibrary.ReloadTextures(swap);
            if (swap.Count == 0) return 0;
            var ids = new List<int>();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null) continue;
                ids.Clear();
                m.GetTexturePropertyNameIDs(ids);
                foreach (int id in ids)
                {
                    var t = m.GetTexture(id);
                    if (t != null && swap.TryGetValue(t, out var n)) m.SetTexture(id, n);
                }
            }
            var kept = new HashSet<Texture>();
            foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>()) if (s != null && s.texture != null) kept.Add(s.texture);
            foreach (var ri in Resources.FindObjectsOfTypeAll<UnityEngine.UI.RawImage>())
                if (ri != null && ri.texture != null && swap.TryGetValue(ri.texture, out var n)) ri.texture = n;
            foreach (var old in swap.Keys) if (!kept.Contains(old)) UnityEngine.Object.Destroy(old);
            Debug.Log($"[OpenVCO] textures reloaded ({(HdTextures.Enabled ? "HD" : "original")}): {swap.Count} swapped, HD overrides loaded {HdTextures.Loaded}");
            return swap.Count;
        }

        /// <summary>Drops the materials whose texture path starts with this (one of our own models, when it is released).</summary>
        internal void Forget(string texturePrefix)
        {
            foreach (string k in new List<string>(_materials.Keys))
                if (k.IndexOf("|" + texturePrefix, StringComparison.Ordinal) >= 0) _materials.Remove(k);
        }

        public static Texture2D Upload(TxTexture tx, string name)
        {
            int levels = tx.LevelCount;
            switch (tx.Format)
            {
                case TxFormat.Dxt1:
                case TxFormat.Dxt3:
                case TxFormat.Dxt5:
                {
                    // Every level the file has: the shipped chains stop at 4x4 (DX8Render creates the texture with the file's
                    // level count). Keeping only full chains (the old rule) dropped the mips of nearly every DXT texture, so
                    // distant ground and walls shimmered at level 0 with bilinear filtering.
                    var vf = tx.Format == TxFormat.Dxt1 ? VcoTextureFormat.Dxt1 : tx.Format == TxFormat.Dxt3 ? VcoTextureFormat.Dxt3 : VcoTextureFormat.Dxt5;
                    int used = Math.Max(1, Math.Min(levels, MipCount(tx.Width, tx.Height)));
                    var data = Concat(tx, used, tx.Format);
                    return DxtTextures.Create(tx.Width, tx.Height, vf, data, used, false, name);
                }
                default:
                {
                    var rgba = tx.DecodeRgba32();
                    // Uncompressed levels must be row-flipped to match the DXT path's orientation (raw DXT blocks
                    // upload as-is and display correctly with uv.y = 1 - v); without this, R5G6B5 faces render upside down.
                    int rowBytes = tx.Width * 4;
                    var flipped = new byte[rgba.Length];
                    for (int y = 0; y < tx.Height; y++)
                        Buffer.BlockCopy(rgba, y * rowBytes, flipped, (tx.Height - 1 - y) * rowBytes, rowBytes);
                    rgba = flipped;
                    var t = new Texture2D(tx.Width, tx.Height, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
                    t.SetPixelData(rgba, 0); // top level only; Apply(true) builds the mip chain
                    t.Apply(true, true);
                    return t;
                }
            }
        }

        static int MipCount(int w, int h) { int n = 1; while (w > 1 || h > 1) { w = Math.Max(1, w >> 1); h = Math.Max(1, h >> 1); n++; } return n; }

        static byte[] Concat(TxTexture tx, int levels, TxFormat format)
        {
            int total = 0;
            for (int i = 0; i < levels; i++) total += tx.GetLevel(i).Length;
            var all = new byte[total];
            int at = 0;
            for (int i = 0; i < levels; i++)
            {
                var l = FlipDxt(tx.GetLevel(i), Math.Max(1, tx.Width >> i), Math.Max(1, tx.Height >> i), format);
                Buffer.BlockCopy(l, 0, all, at, l.Length); at += l.Length;
            }
            return all;
        }

        /// <summary>
        /// Vertically flips one DXT level (block rows reversed, texel rows reversed inside each block) so compressed
        /// textures get the same orientation as the row-flipped uncompressed ones: image top at v = 1, matching the
        /// meshes' uv.y = 1 - v. Without it DXT faces (most NPC heads) render upside down.
        /// </summary>
        static byte[] FlipDxt(byte[] src, int w, int h, TxFormat format)
        {
            int blockSize = format == TxFormat.Dxt1 ? 8 : 16;
            int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4);
            if (src.Length < bw * bh * blockSize) return src;
            int rows = Math.Min(4, h); // texel rows actually used in a block (levels 2x2 / 1x1 use fewer)
            var dst = new byte[src.Length];
            Buffer.BlockCopy(src, bw * bh * blockSize, dst, bw * bh * blockSize, src.Length - bw * bh * blockSize);
            for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int s = (by * bw + bx) * blockSize, d = ((bh - 1 - by) * bw + bx) * blockSize;
                Buffer.BlockCopy(src, s, dst, d, blockSize);
                int color = d + blockSize - 8;
                if (format == TxFormat.Dxt3 || format == TxFormat.Dxt2)
                    FlipRows(dst, d, 2, rows); // 4 rows x 16 bits of explicit alpha
                else if (format == TxFormat.Dxt5 || format == TxFormat.Dxt4)
                {
                    ulong bits = 0;
                    for (int k = 0; k < 6; k++) bits |= (ulong)dst[d + 2 + k] << (8 * k);
                    ulong outBits = bits;
                    for (int r = 0; r < rows; r++)
                    {
                        ulong row = (bits >> (12 * r)) & 0xFFF;
                        int to = rows - 1 - r;
                        outBits &= ~(0xFFFUL << (12 * to));
                        outBits |= row << (12 * to);
                    }
                    for (int k = 0; k < 6; k++) dst[d + 2 + k] = (byte)(outBits >> (8 * k));
                }
                FlipRows(dst, color + 4, 1, rows); // colour indices: one byte per texel row
            }
            return dst;
        }

        static void FlipRows(byte[] b, int at, int rowBytes, int rows)
        {
            for (int r = 0; r < rows / 2; r++)
                for (int k = 0; k < rowBytes; k++)
                {
                    int x = at + r * rowBytes + k, y = at + (rows - 1 - r) * rowBytes + k;
                    (b[x], b[y]) = (b[y], b[x]);
                }
        }

        public Material SceneMaterial(string texturePath, bool vertexColors, bool gamma2x = false) =>
            SceneMaterial(texturePath, vertexColors, gamma2x, null);

        /// <summary>Scene material with an optional detail layer (GM material layer 2, drawn with UV set 1): see
        /// <see cref="DetailTexturePath"/> and SceneUnlit's _DetailMap.</summary>
        public Material SceneMaterial(string texturePath, bool vertexColors, bool gamma2x, string detailPath)
        {
            string key = (texturePath ?? "<none>") + "|" + vertexColors + (gamma2x ? "|g2x" : "") + (detailPath != null ? "|d:" + detailPath : "");
            if (_materials.TryGetValue(key, out var m)) return m;
            var tex = Texture(texturePath);
            if (texturePath != null && tex == null) MissingTextures++;
            m = new Material(_sceneShader) { name = tex != null ? tex.name : "untextured" };
            if (tex != null) m.SetTexture("_BaseMap", tex);
            var detail = detailPath != null ? Texture(detailPath) : null;
            if (detail != null)
            {
                m.SetTexture("_DetailMap", detail);
                m.SetFloat("_UseDetail", 1f);
                m.name += " + " + detail.name;
            }
            m.SetFloat("_UseVertexColor", vertexColors ? 1f : 0f);
            if (gamma2x) m.SetFloat("_Gamma2x", 1f);
            _materials[key] = m;
            return m;
        }

        /// <summary>
        /// The detail layer of a GM material, or null. Geometry.dll's material setup (docs/formats.md "GM material layers")
        /// binds layer 1 to texture stage 1 whenever its kind is non-zero: stage 0 then selects the base texture alone,
        /// stage 1 adds the layer signed (ADDSIGNED) with texture coordinate set 1, stage 2 multiplies by the baked colour
        /// x2. Terrain uses it: Athens Suburb's ground is a 2048 colour map over ~470 m plus a 512 grey detail every 8.7 m.
        /// </summary>
        public string DetailTexturePath(GmModel model, int materialIndex, IEnumerable<string> textureFolders, string modelFolder, string modelFolderAbs)
        {
            if (model == null || materialIndex < 0 || materialIndex >= model.Materials.Length) return null;
            var mat = model.Materials[materialIndex];
            if (mat.LayerKinds[0] == 0 || mat.LayerKinds[1] == 0) return null;
            int ti = mat.LayerTextures[1];
            if (ti < 0 || ti >= model.Textures.Length) return null;
            string t = model.Textures[ti];
            string path = Locator.FindTexture(t, textureFolders, modelFolder);
            if (path == null && modelFolderAbs != null)
            {
                string near = Path.Combine(modelFolderAbs, t + ".tx");
                if (File.Exists(near)) path = near;
            }
            return path;
        }

        /// <summary>A surface of a room of our own: picture x the light in its vertex colours, by the rule of the 0.70 scenes.</summary>
        public Material RoomMaterial(string texturePath, bool cutout, bool twoSided, bool soft = false)
        {
            string key = "room|" + (texturePath ?? "<none>") + (cutout ? "|c" : "") + (twoSided ? "|2" : "") + (soft ? "|s" : "");
            if (_materials.TryGetValue(key, out var m) && m) return m;
            var tex = Texture(texturePath);
            if (texturePath != null && tex == null) MissingTextures++;
            m = new Material(_sceneShader) { name = "room " + (tex != null ? tex.name : "untextured") };
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_UseVertexColor", 1f);
            if (!cutout) m.SetFloat("_Cutoff", 0f);
            m.SetFloat("_Cull", (float)(twoSided ? CullMode.Off : CullMode.Back));
            if (soft)
            {
                m.SetFloat("_Cutoff", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = 2900;
            }
            return _materials[key] = m;
        }

        /// <summary>A picture laid softly over the ground below it, as much as each corner's alpha says (outdoor maps of our own). The layers
        /// draw one after the other with the solid scenery, so that everything transparent comes on top.</summary>
        /// <param name="side">Above 0: a cliff, its picture comes from the sides and is this many metres wide.</param>
        public Material GroundLayer(string texturePath, int layer, float side = 0f)
        {
            string key = "ground|" + texturePath + "|" + layer + "|" + side;
            if (_materials.TryGetValue(key, out var m) && m) return m;
            m = new Material(RoomMaterial(texturePath, false, false)) { name = "ground " + layer };
            m.SetFloat("_SideMetres", side);
            m.SetFloat("_AlphaFactor", -2f); // the corners' alpha instead of the picture's (-1 is solid)
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
            m.SetShaderPassEnabled("ShadowCaster", false); m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("DepthNormals", false);
            m.renderQueue = 2460 + layer;
            return _materials[key] = m;
        }

        /// <summary>Material for characters/creatures: diffuse texture, alpha-tested, no baked light, both sides.</summary>
        /// <param name="opaque">No alpha test: the texture's alpha is not coverage (TECHNIC 4 garments of 0.70 keep a gloss mask
        /// there, mostly 0, so the default 0.5 cutoff dropped the whole armour / gown).</param>
        /// <param name="cutoff">Alpha-test reference 0..1 of the part's technique (AlphaRef / 255); below 0 the shader's 0.5.</param>
        /// <param name="oneSided">Front faces only (our own models, GlbModels.OneSided).</param>
        public Material ActorMaterial(string texturePath, float gammaScale = 0f, bool opaque = false, float cutoff = -1f, bool oneSided = false)
        {
            string key = "actor|" + (texturePath ?? "<none>") + (gammaScale > 0 ? "|g" + gammaScale.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + (opaque ? "|o" : "")
                + (!opaque && cutoff >= 0f ? "|c" + cutoff.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "") + (oneSided ? "|1" : "");
            if (_materials.TryGetValue(key, out var m)) return m;
            var tex = Texture(texturePath);
            if (texturePath != null && tex == null) MissingTextures++;
            m = new Material(_sceneShader) { name = "actor " + (tex != null ? tex.name : "untextured") };
            m.SetFloat("_VcoModelFade", 0f); // ModelOccluder overrides the whole actor only when obstructing.
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_UseVertexColor", 0f);
            m.SetFloat("_ColorScale", 0.95f);
            if (gammaScale > 0) m.SetFloat("_GammaScale", gammaScale);
            if (opaque) { m.SetFloat("_Cutoff", 0f); m.SetFloat("_AlphaFactor", -1f); }
            else if (cutoff >= 0f) m.SetFloat("_Cutoff", cutoff);
            if (oneSided) m.SetFloat("_Cull", (float)CullMode.Back);
            _materials[key] = m;
            return m;
        }

        /// <summary>The same actor material with another picture where it shows a sail cloth (object/sails/...); any other as it is.</summary>
        internal Material WithCloth(Material from, Texture2D cloth)
        {
            if (from == null) return null;
            if (_dyed.TryGetValue((from, cloth.name), out var made) && made) return made;
            made = from;
            foreach (var kv in _materials)
                if (kv.Value == from && kv.Key.Replace('\\', '/').IndexOf("object/sails/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    made = new Material(from) { name = from.name + " " + cloth.name };
                    made.SetTexture("_BaseMap", cloth);
                    break;
                }
            return _dyed[(from, cloth.name)] = made;
        }

        readonly Dictionary<(Material, string), Material> _dyed = new Dictionary<(Material, string), Material>();

        /// <summary>The same actor material with the blue, violet and wine cloth of its texture in another colour (Formats ClothDye),
        /// made in memory from the user's own texture; the material itself where there is nothing to dye.</summary>
        internal Material Dyed(Material from, string dye)
        {
            if (from == null || string.IsNullOrEmpty(dye)) return from;
            if (_dyed.TryGetValue((from, dye), out var made) && made) return made;
            string path = null;
            foreach (var kv in _materials) if (kv.Value == from && kv.Key.StartsWith("actor|", StringComparison.Ordinal)) { path = kv.Key.Split('|')[1]; break; }
            made = from;
            if (path != null && File.Exists(path))
                try
                {
                    var tx = TxTexture.Load(path);
                    var rgba = tx.DecodeRgba32();
                    OpenVCO.Formats.Actors.ClothDye.Dye(rgba, dye);
                    int row = tx.Width * 4;
                    FlipRows(rgba, 0, row, tx.Height);
                    var t = new Texture2D(tx.Width, tx.Height, TextureFormat.RGBA32, true) { name = Path.GetFileName(path) + " " + dye, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
                    t.SetPixelData(rgba, 0);
                    t.Apply(true, true);
                    made = new Material(from) { name = from.name + " " + dye };
                    made.SetTexture("_BaseMap", t);
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] dye " + dye + ": " + e.Message); }
            _dyed[(from, dye)] = made;
            return made;
        }

        // TECHNIC 8 MotiveBlend. Particle applies the source alpha before the gamma-space add.
        internal Material WeaponGlow(string texturePath)
        {
            string key = "weapon-glow|" + texturePath;
            if (_materials.TryGetValue(key, out var cached)) return cached;
            var tex = Texture(texturePath);
            var mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "weapon glow " + tex?.name };
            mat.SetTexture("_BaseMap", tex);
            if (tex == null) mat.SetColor("_BaseColor", Color.clear);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            _materials[key] = mat;
            return mat;
        }

        /// <summary>Vertex colours (baked COL) in the vertex order BuildMesh produces.</summary>
        public static Color32[] MeshColors(GmModel model)
        {
            var col = new List<Color32>(model.VertexCount);
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0 || !Drawn(obj)) continue;
                var b = model.Buffers[obj.BufferIndex];
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    uint c = b.Colors.Length > v ? b.Colors[v] : 0xFFFFFFFF;
                    col.Add(new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24)));
                }
            }
            return col.ToArray();
        }

        /// <summary>
        /// GM object flag 0x1 = visible (Storm RDF: geometry skips drawing objects without it). The 0.70 install has 142
        /// such objects with triangles, all named *_nv: invisible collision walls (0xC1E / 0x41E) in locator, light and
        /// sound helpers and props (firelight Box04_nv, night_deng Box01_nv, the 40001xx yu_nv boxes).
        /// </summary>
        public static bool Drawn(OpenVCO.Formats.Models.GmObject obj) => obj.IsVisible;

        /// <summary>Builds one Unity mesh for a GM model: vertices of each object are copied, one submesh per object.
        /// Data is D3D left-handed Y-up like Unity; only V is flipped.</summary>
        public static Mesh BuildMesh(GmModel model, string name, out int[] objectMaterials, bool vertexColors)
        {
            var pos = new List<Vector3>(model.VertexCount);
            var nrm = new List<Vector3>(model.VertexCount);
            var uv = new List<Vector2>(model.VertexCount);
            // second texture coordinate set (detail layers of terrain materials); copied from set 0 where a buffer has one set
            bool twoSets = false;
            foreach (var obj in model.Objects)
                if (obj.TriangleCount > 0 && obj.VertexCount > 0 && model.Buffers[obj.BufferIndex].UVs.Length > 1) { twoSets = true; break; }
            var uv1 = twoSets ? new List<Vector2>(model.VertexCount) : null;
            var col = vertexColors ? new List<Color32>(model.VertexCount) : null;
            var subs = new List<int[]>();
            var mats = new List<int>();
            int hidden = 0;
            foreach (var obj in model.Objects) if (obj.TriangleCount > 0 && !Drawn(obj)) hidden++;
            if (hidden > 0) Debug.Log($"[OpenVCO] GM {name}: {hidden} object(s) without the visible flag 0x1 not drawn");
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0 || !Drawn(obj)) continue;
                var b = model.Buffers[obj.BufferIndex];
                int baseIndex = pos.Count;
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    var p = b.Positions[v]; pos.Add(new Vector3(p.X, p.Y, p.Z));
                    if (b.Normals.Length > v) { var n = b.Normals[v]; nrm.Add(new Vector3(n.X, n.Y, n.Z)); } else nrm.Add(Vector3.up);
                    if (b.UVs.Length > 0 && b.UVs[0].Length > v) { var t = b.UVs[0][v]; uv.Add(float.IsFinite(t.X) && float.IsFinite(t.Y) ? new Vector2(t.X, 1f - t.Y) : Vector2.zero); } else uv.Add(Vector2.zero);
                    if (uv1 != null)
                    {
                        if (b.UVs.Length > 1 && b.UVs[1].Length > v) { var t = b.UVs[1][v]; uv1.Add(float.IsFinite(t.X) && float.IsFinite(t.Y) ? new Vector2(t.X, 1f - t.Y) : Vector2.zero); }
                        else uv1.Add(uv[uv.Count - 1]);
                    }
                    if (col != null)
                    {
                        uint c = b.Colors.Length > v ? b.Colors[v] : 0xFFFFFFFF; // D3DCOLOR = A R G B (high to low)
                        col.Add(new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24)));
                    }
                }
                var tris = new int[obj.TriangleCount * 3];
                int i = 0;
                for (int t = 0; t < obj.TriangleCount; t++)
                {
                    int at = (obj.FirstTriangle + t) * 3; // GM indices are relative to the object's first vertex
                    tris[i++] = baseIndex + model.Indices[at];
                    tris[i++] = baseIndex + model.Indices[at + 1];
                    tris[i++] = baseIndex + model.Indices[at + 2];
                }
                subs.Add(tris);
                mats.Add(obj.MaterialIndex);
            }
            var mesh = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            if (uv1 != null) mesh.SetUVs(1, uv1);
            if (col != null) mesh.SetColors(col);
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
            mesh.RecalculateBounds();
            objectMaterials = mats.ToArray();
            return mesh;
        }
    }
}
