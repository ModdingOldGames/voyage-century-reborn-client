using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.World;
using UnityEngine;
using SN = System.Numerics;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// Assembles a ship from resource/ini/objects/&lt;20xxxxx&gt;.ini the way the client's Rigging.dll data is laid out:
    /// the hull GM (MODELTYPE 8), masts (MODELTYPE 2, MDADJUST S/MastFront|S/MastMiddle|S/MastBack) at the hull labels
    /// mast1..3, yards &lt;mast&gt;_reyNN_MM.gm at the mast's "geometry/reyNN_MM" labels, sails between the yard's corner labels
    /// (sfNNN_1..4 square, stNNN_1..3 triangular) textured from TEXTURES/object/sails/&lt;S/SailTex&gt; (3x2 damage states per
    /// shape), ropes between matching rbX/reX labels and shrouds from vant/vNNb|f|u. Static after building; ShipView moves it.
    /// </summary>
    public static class ShipFactory
    {
        static readonly Dictionary<string, GameObject> Prototypes = new Dictionary<string, GameObject>();
        static GameObject _holder;

        public static readonly string[] Properties = { "S/MastFront", "S/MastMiddle", "S/MastBack", "S/SailTex", "S/Level", "RatioSailHP" };
        public const int PearlWhiteSailCloth = 2920001;
        public const int PirateBlackSailCloth = 2920003;

        public static string Key(int model, Func<string, int?> prop, bool npc = false)
        {
            int sail = prop("RatioSailHP") ?? 100;
            return model + "|" + string.Join(",", Properties.Take(5).Select(p => (prop(p) ?? -1).ToString())) + "|" + SailDamage(sail)
                + "|" + string.Join(",", EffectProperties.Select(p => (prop(p) ?? 0).ToString()))
                + "|" + string.Join(",", FlagProperties.Select(p => (prop(p) ?? 0).ToString()))
                + "|" + (prop(WorldFlagProperty)?.ToString() ?? "-") + "|" + (prop(ArmorProperty) ?? 0) + (npc ? "|npc" : "");
        }

        static int SailDamage(int ratio) => Mathf.Clamp((100 - ratio) / 17, 0, 5);

        public static bool IsShipModel(int model) => model / 100000 == 20;

        /// <summary>INCLUDEADJ properties of the ship inis that attach effect models (ini/objects/effect/&lt;value&gt;/...):
        /// HaveConsTask puts the guangHuan halo ring on the water around the hull at the "halo" label, the others are
        /// ram / speed / fire-anchor buff glows at "bumping". Value 0 is the invisible placeholder. S/ArmStatuary is the
        /// figurehead (ini/objects/statuary/&lt;item&gt;.ini: a solid model at the "statuary" label).</summary>
        public static readonly string[] EffectProperties = { "HaveConsTask", "SDamageReduce", "SDamageAdd", "FireAnchor", "RotSpeedAdd", "S/ArmStatuary" };

        /// <summary>The ship's armour item (GameProj.dll: "S/ArmArmor" -&gt; resource\models\object\armor\armor&lt;id&gt;.gm on every
        /// label of the hull's armorNN group). 0 or missing: no plates.</summary>
        public const string ArmorProperty = "S/ArmArmor";

        /// <summary>A new instance of the ship, or null when the model cannot be resolved.</summary>
        public static GameObject Instantiate(int model, Func<string, int?> prop, Transform parent, bool npc = false)
        {
            string key = Key(model, prop, npc);
            if (!Prototypes.TryGetValue(key, out var proto))
            {
                try { proto = Build(model, prop, npc); }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship {model}: {e.Message}"); proto = null; }
                Prototypes[key] = proto;
            }
            if (proto == null) return null;
            var go = UnityEngine.Object.Instantiate(proto, parent, false);
            go.name = proto.name;
            go.SetActive(true);
            return go;
        }

        sealed class Part
        {
            public string Name;
            public GmModel Model;
            public string File;
            public Transform Transform;
        }

        static GameObject Build(int model, Func<string, int?> prop, bool npc)
        {
            var assets = VcoAssets.Instance;
            var loc = assets.Locator;
            string iniPath = loc.Find($"ini/objects/{model}.ini");
            if (iniPath == null) return null;
            var ini = IniFile.Load(iniPath);
            if (_holder == null) { _holder = new GameObject("[OpenVCO ship prototypes]"); _holder.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(_holder); }

            var root = new GameObject($"ship {model}");
            root.transform.SetParent(_holder.transform, false);
            var info = root.AddComponent<ShipModel>();
            var parts = new List<Part>();
            var usedMasts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Part hull = null;
            string hullFolder = null;

            foreach (IniSection s in ini.Sections)
            {
                string mp = s.Get("MODEL");
                if (string.IsNullOrWhiteSpace(mp) || s.Get("INCLUDE") != null) continue;
                if (VcoIni.I(s, "MODVISIBLE", 1) == 0) continue;
                int type = VcoIni.I(s, "MODELTYPE", 8);
                string adjust = s.Get("MDADJUST");
                int requested = 0;
                if (!string.IsNullOrWhiteSpace(adjust))
                {
                    requested = prop(adjust.Trim()) ?? DefaultMast(adjust.Trim());
                    mp = mp.Replace("%d", requested.ToString());
                }
                var tex = TextureFolders(s, prop);
                string point = s.Get("POINT")?.Trim();

                if (hull == null && type != 2 && string.IsNullOrEmpty(point))
                {
                    string file = loc.FindModel(mp + ".GM");
                    if (file == null) return Fail(root, $"hull {mp} not found");
                    hull = MakePart(s.Name.Length > 0 ? s.Name : "hull", file, tex, root.transform);
                    hullFolder = Path.GetDirectoryName(file);
                    parts.Add(hull);
                    continue;
                }
                // the galleys' animated oar bank ([S/oar]: MODELTYPE 1 with ANIMATION / BONE at the hull's "oar" label)
                if (hull != null && type == 1 && !string.IsNullOrWhiteSpace(s.Get("ANIMATION")))
                {
                    try { ShipOars.Build(s, hull.Model, hull.Transform, tex); }
                    catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship {model} {s.Name}: {e.Message}"); }
                    continue;
                }
                // MODELTYPE 9 without a POINT: a fixed part modelled in hull space, drawn with the hull (the carved railings
                // [luokong] of 2011047 / 2011048 / 2011049, 2011061's [GUANG] glow, TECHNIC 4); skipped before
                if (hull != null && type == 9 && string.IsNullOrEmpty(point))
                {
                    string fixedFile = loc.FindModel(mp + ".GM");
                    if (fixedFile == null) continue;
                    var fixedPart = MakePart(s.Name, fixedFile, tex, hull.Transform);
                    if (VcoIni.I(s, "ISTRANSPARENCY", 0) != 0 || VcoIni.I(s, "TECHNIC", 2) != 2) Glow(fixedPart, mp);
                    continue;
                }
                if (hull == null || type != 2 || string.IsNullOrEmpty(point)) continue;
                // Login.ini Mast1=-1 / Mast3=-1: no mast at this step
                if (!string.IsNullOrWhiteSpace(adjust) && requested <= 0) continue;
                var label = hull.Model.Labels.FirstOrDefault(l => string.Equals(l.Name, point, StringComparison.OrdinalIgnoreCase));
                string mastFile = ResolveMast(loc.FindModel(mp + ".GM"), hullFolder, adjust);
                // one mast model per step: a two-master asked for its fore mast id again as S/MastBack (ships.json 2011001
                // / 2011017) keeps two masts
                if (mastFile == null || !usedMasts.Add(mastFile)) continue;
                var mast = MakePart(s.Name, mastFile, tex, hull.Transform);
                // 2011009 / 2011064 / 2011065 / 2011069 carry no mast1..3 step labels at all: their masts are modelled in
                // hull space, so the label is not needed (before, these hulls drew no masts, yards or sails, only the
                // hull's own shrouds hanging in the air). A mast modelled at its own origin still needs its step.
                if (label == null && !ModelledInHullSpace(mast, null))
                {
                    UnityEngine.Object.Destroy(mast.Transform.gameObject);
                    usedMasts.Remove(mastFile);
                    continue;
                }
                // Mast GMs are modelled in their hull's space: the foot of the mesh sits at the step label's height (2011001
                // main mast foot y 0.87 vs mast2 y 1.01; the 0.70 login rig 2211400 foot 7.54 = mast2 7.54, its spritsail yard
                // at the bow tip). Such a mast stays at the hull origin; placing it at the label too doubled the offset (the
                // login ship's whole rig floated 7.5 m over the deck and 11 m aft). A mast modelled at its own origin (foot
                // near y 0) is placed at the label.
                if (label != null && !ModelledInHullSpace(mast, label)) Place(mast.Transform, label);
                parts.Add(mast);
                // Yards hang at the mast's geometry labels.
                foreach (var g in mast.Model.Labels.Where(l => l.NodeName.Equals("geometry", StringComparison.OrdinalIgnoreCase)))
                {
                    string yardFile = FindSibling(mastFile, Path.GetFileNameWithoutExtension(mastFile) + "_" + g.Name);
                    if (yardFile == null) continue;
                    var yard = MakePart(g.Name, yardFile, tex, mast.Transform);
                    Place(yard.Transform, g);
                    parts.Add(yard);
                }
            }
            if (hull == null) return Fail(root, "no hull part");
            BuildEffects(ini, prop, hull, model);
            BuildArmor(prop, hull);
            BuildHaloAnchor(model, hull, info);
            info.Seafoam = BuildSeafoam(model, hull);

            // Collect labels in ship space.
            var labels = new List<(string Node, string Name, Vector3 Pos)>();
            foreach (var p in parts)
            {
                var m = root.transform.worldToLocalMatrix * p.Transform.localToWorldMatrix;
                foreach (var l in p.Model.Labels) labels.Add((l.NodeName, l.Name, m.MultiplyPoint3x4(new Vector3(l.Position.X, l.Position.Y, l.Position.Z))));
            }

            BuildSails(root.transform, labels, prop, npc);
            BuildFlags(root.transform, labels, prop);
            ShipRigging.Build(root.transform, labels);

            var hb = hull.Transform.GetComponent<MeshFilter>().sharedMesh.bounds;
            info.Bounds = hb;
            info.Length = Mathf.Max(4f, hb.size.z);
            info.Beam = Mathf.Max(2f, hb.size.x);
            info.Height = labels.Count > 0 ? Mathf.Max(hb.max.y, labels.Max(l => l.Pos.y)) : hb.max.y;
            foreach (var l in labels)
            {
                if (l.Node.StartsWith("cannonl", StringComparison.OrdinalIgnoreCase)) info.LeftGuns.Add(l.Pos);
                else if (l.Node.StartsWith("cannonr", StringComparison.OrdinalIgnoreCase)) info.RightGuns.Add(l.Pos);
                else if (l.Node.Equals("langhua", StringComparison.OrdinalIgnoreCase)) info.Bow = l.Pos;
            }
            if (info.Bow == Vector3.zero) info.Bow = new Vector3(0, 0, hb.max.z);
            info.ComputeWaterline(hull.Transform.GetComponent<MeshFilter>().sharedMesh, root.transform.worldToLocalMatrix * hull.Transform.localToWorldMatrix);
            if (info.LeftGuns.Count == 0) info.LeftGuns.Add(new Vector3(hb.min.x, hb.center.y, hb.center.z));
            if (info.RightGuns.Count == 0) info.RightGuns.Add(new Vector3(hb.max.x, hb.center.y, hb.center.z));
            root.name = $"ship {model} ({parts.Count} parts)";
            return root;
        }

        /// <summary>
        /// Where the ship stance models ride (GameProj.dll FUN_1007d730 / FUN_1007d4xx, 0.70): the hull's "halo" label matrix
        /// (kept at this+0x5088 when the hull labels are read), scaled by shipinfo.ini [&lt;model&gt;] ShipSize (this+0x504c) and
        /// carried by the ship's own matrix every frame. An empty child of the hull at that label; the hull origin when the
        /// hull has no such label (the original keeps an identity matrix then).
        /// </summary>
        static void BuildHaloAnchor(int model, Part hull, ShipModel info)
        {
            var anchor = new GameObject("halo anchor").transform;
            anchor.SetParent(hull.Transform, false);
            var label = hull.Model.Labels.FirstOrDefault(l => string.Equals(l.Name, "halo", StringComparison.OrdinalIgnoreCase))
                ?? hull.Model.Labels.FirstOrDefault(l => string.Equals(l.NodeName, "halo", StringComparison.OrdinalIgnoreCase));
            if (label != null) Place(anchor, label);
            info.Halo = anchor;
            info.ShipSize = 1f;
            try
            {
                string path = VcoAssets.Instance.Locator.Find("ini/shipinfo.ini");
                var s = path != null ? IniFile.Load(path).GetSection(model.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
                string v = s?.Get("ShipSize")?.Trim();
                if (v != null && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float size) && size > 0.01f)
                    info.ShipSize = size;
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] shipinfo {model}: {e.Message}"); }
        }

        static GameObject Fail(GameObject root, string why)
        {
            Debug.LogWarning("[OpenVCO] ship: " + why);
            UnityEngine.Object.Destroy(root);
            return null;
        }

        static int DefaultMast(string adjust) => adjust.EndsWith("Front", StringComparison.OrdinalIgnoreCase) ? 2211101
            : adjust.EndsWith("Back", StringComparison.OrdinalIgnoreCase) ? 2211101 : 2211401;

        /// <summary>Mast step of a 0.70 mast model name 2211KNN (K at index 4): 1..3 fore (2211101, 2211208, 2211216),
        /// 4..6 main (2211401, 2211400 login), 7..9 mizzen (2211701); 0 when the name is not of that form.</summary>
        static int MastStep(string file)
        {
            string n = file != null ? Path.GetFileNameWithoutExtension(file) : null;
            if (n == null || n.Length != 7 || !n.StartsWith("2211") || !char.IsDigit(n[4])) return 0;
            int k = n[4] - '0';
            return k >= 1 && k <= 3 ? 1 : k >= 4 && k <= 6 ? 2 : k >= 7 ? 3 : 0;
        }

        static int StepOf(string adjust) => adjust == null ? 0 : adjust.EndsWith("Front", StringComparison.OrdinalIgnoreCase) ? 1
            : adjust.EndsWith("Middle", StringComparison.OrdinalIgnoreCase) ? 2 : adjust.EndsWith("Back", StringComparison.OrdinalIgnoreCase) ? 3 : 0;

        /// <summary>
        /// The mast model of one step. The requested id (S/MastFront|Middle|Back) wins when the hull folder has it and it
        /// is a mast of that step; otherwise the folder's own mast of the step. The server sends one generic set
        /// (2211101 / 2211401 / 2211101) for NPC ships and most hulls, while every hull folder has its own 2211KNN masts;
        /// before, the fallback compared the wrong digit, so only the fore mast was found and main / mizzen masts were
        /// missing on every hull but 2011001. A step the folder has no mast for (two-masters, 2011004 without a fore
        /// mast) stays empty.
        /// </summary>
        static string ResolveMast(string requestedFile, string folder, string adjust)
        {
            int step = StepOf(adjust);
            if (requestedFile != null && (step == 0 || MastStep(requestedFile) == step || MastStep(requestedFile) == 0)) return requestedFile;
            if (step == 0 || folder == null || !Directory.Exists(folder)) return null;
            return Directory.GetFiles(folder)
                .Where(f => Path.GetExtension(f).Equals(".gm", StringComparison.OrdinalIgnoreCase) && MastStep(f) == step)
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        static string FindSibling(string file, string nameNoExt)
        {
            string dir = Path.GetDirectoryName(file);
            foreach (string f in Directory.GetFiles(dir))
                if (Path.GetFileNameWithoutExtension(f).Equals(nameNoExt, StringComparison.OrdinalIgnoreCase)
                    && Path.GetExtension(f).Equals(".gm", StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }

        static List<string> TextureFolders(IniSection s, Func<string, int?> prop)
        {
            var list = new List<string>();
            for (int i = 1; i <= 3; i++)
            {
                string t = s.Get("TEX" + i);
                if (string.IsNullOrWhiteSpace(t)) continue;
                string adj = s.Get($"TP{i}ADJUST");
                if (t.Contains("%d")) t = t.Replace("%d", (string.IsNullOrWhiteSpace(adj) ? 0 : prop(adj.Trim()) ?? 0).ToString());
                list.Add(t.Trim());
            }
            if (!list.Contains("object\\ship\\0\\")) list.Add("object\\ship\\0\\");
            return list;
        }

        static Part MakePart(string name, string file, List<string> texFolders, Transform parent)
        {
            var gm = GmModel.Load(file);
            var mesh = VcoAssets.BuildMesh(gm, Path.GetFileNameWithoutExtension(file), out var objMats, false);
            var go = new GameObject(name + ":" + Path.GetFileNameWithoutExtension(file));
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mats = new Material[objMats.Length];
            string modelFolder = Path.GetDirectoryName(file);
            // A diffuse paired with an environment layer (layer kind 2, env.tga: the 2011047 / 2011048 / 2011049 "new"
            // hulls, 2011061's Qingtiejia, 2211463's qinglans) keeps the reflection mask in its alpha, ~0 over the whole
            // image: drawn with the alpha cut-out those hulls vanished. Such a texture is opaque wherever this model uses it.
            var envMasked = new HashSet<int>();
            foreach (var m in gm.Materials)
                if (m.LayerKinds != null && Array.IndexOf(m.LayerKinds, 2) >= 0 && m.DiffuseTexture >= 0) envMasked.Add(m.DiffuseTexture);
            for (int i = 0; i < objMats.Length; i++)
            {
                string texPath = null;
                bool opaque = false;
                int mi = objMats[i];
                if (mi >= 0 && mi < gm.Materials.Length)
                {
                    int ti = gm.Materials[mi].DiffuseTexture;
                    opaque = envMasked.Contains(ti);
                    if (ti >= 0 && ti < gm.Textures.Length)
                    {
                        string t = gm.Textures[ti];
                        texPath = FindShipTexture(t, texFolders, modelFolder);
                    }
                }
                mats[i] = VcoAssets.Instance.ActorMaterial(texPath, 0f, opaque);
            }
            mr.sharedMaterials = mats;
            OpenVCO.World.LitShadows.Register(mr);
            return new Part { Name = name, Model = gm, File = file, Transform = go.transform };
        }

        /// <summary>
        /// A GM texture name in the ship's TEX folders, then next to the model. When the install has the image under
        /// another extension only (2011069.gm names sea1yblship020.tga, 0.70 ships sea1yblship020.bmp.tx), that file is
        /// used rather than drawing the hull untextured (white).
        /// </summary>
        static string FindShipTexture(string t, List<string> texFolders, string modelFolder)
        {
            var loc = VcoAssets.Instance.Locator;
            foreach (string name in TextureNames(t))
            {
                string hit = loc.FindTexture(name, texFolders);
                if (hit != null) return hit;
                string near = Path.Combine(modelFolder, name + ".tx");
                if (File.Exists(near)) return near;
            }
            return null;
        }

        static readonly string[] TextureExtensions = { ".tga", ".bmp", ".dds" };

        static IEnumerable<string> TextureNames(string t)
        {
            yield return t;
            string ext = Path.GetExtension(t);
            if (string.IsNullOrEmpty(ext)) yield break;
            string stem = t.Substring(0, t.Length - ext.Length);
            foreach (string e in TextureExtensions)
                if (!e.Equals(ext, StringComparison.OrdinalIgnoreCase)) yield return stem + e;
        }

        /// <summary>INCLUDE sections with a non-zero INCLUDEADJ value: the included effect ini's MODEL at the hull label
        /// named by POINT, drawn additively (TECHNIC 8 / ISTRANSPARENCY 1 effects such as effect\guangHuan03s).</summary>
        static Material _foamMat;

        /// <summary>
        /// The bow / side splash band of the original (Seafoam.dll: GameProj loads "object\ship\seafoam\&lt;id&gt;f" for every ship,
        /// 63 files): a V of quads hugging the bow and both sides at the waterline in the hull's own space, textured pena2
        /// (foam), drawn by ShipView with a scrolling texture and an alpha that follows the ship's speed. The particle systems
        /// Seafoam.dll names (seafoam_front at the bow, seafoam / seafoam2 along the sides, particles.ini) are spawned by
        /// ShipView as well.
        /// </summary>
        static MeshRenderer BuildSeafoam(int model, Part hull)
        {
            var loc = VcoAssets.Instance.Locator;
            string file = loc.FindModel($"object/ship/seafoam/{model}f.GM") ?? loc.FindModel($"object\\ship\\seafoam\\{model}f.GM");
            if (file == null) return null;
            try
            {
                var gm = GmModel.Load(file);
                var mesh = VcoAssets.BuildMesh(gm, Path.GetFileNameWithoutExtension(file), out var objMats, false);
                var go = new GameObject("seafoam:" + Path.GetFileNameWithoutExtension(file));
                go.transform.SetParent(hull.Transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                if (_foamMat == null)
                {
                    _foamMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "seafoam band" };
                    string tex = loc.Find("TEXTURES/pena2.tga.tx") ?? loc.Find("TEXTURES/WEATHER/SEA/PENA/pena.tga.tx");
                    if (tex != null) _foamMat.SetTexture("_BaseMap", VcoAssets.Instance.Texture(tex));
                    _foamMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _foamMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    _foamMat.SetFloat("_LumAlpha", 1f);
                    _foamMat.renderQueue = 3040;
                }
                var mats = new Material[Math.Max(1, objMats.Length)];
                for (int i = 0; i < mats.Length; i++) mats[i] = _foamMat;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return mr;
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] seafoam {model}: {e.Message}"); return null; }
        }

        static void BuildEffects(IniFile ini, Func<string, int?> prop, Part hull, int shipModel)
        {
            var loc = VcoAssets.Instance.Locator;
            foreach (IniSection s in ini.Sections)
            {
                string inc = s.Get("INCLUDE"), adj = s.Get("INCLUDEADJ")?.Trim();
                if (string.IsNullOrWhiteSpace(inc) || string.IsNullOrEmpty(adj)) continue;
                int value = prop(adj) ?? 0;
                if (value == 0) continue;
                try
                {
                    string rel = inc.Trim().Replace("%d", value.ToString()).Replace('\\', '/');
                    if (rel.StartsWith("resource/", StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(9);
                    string path = loc.Find(rel);
                    if (path == null) continue;
                    var fx = IniFile.Load(path);
                    var g = fx.Global;
                    if (VcoIni.I(g, "MODVISIBLE", 1) == 0) continue;
                    string mp = g.Get("MODEL")?.Trim();
                    // a figurehead's MODEL is object\ship\%d\23300nn with MDADJUST ShipModel: the one carved for this hull
                    string mdAdjust = g.Get("MDADJUST")?.Trim();
                    if (mp != null && mp.Contains("%d") && !string.IsNullOrEmpty(mdAdjust))
                        mp = mp.Replace("%d", (mdAdjust.Equals("ShipModel", StringComparison.OrdinalIgnoreCase) ? shipModel : prop(mdAdjust) ?? 0).ToString());
                    string point = (s.Get("POINT") ?? g.Get("POINT"))?.Trim();
                    if (string.IsNullOrEmpty(mp) || string.IsNullOrEmpty(point)) continue;
                    var label = hull.Model.Labels.FirstOrDefault(l => string.Equals(l.Name, point, StringComparison.OrdinalIgnoreCase));
                    string file = loc.FindModel(mp + ".GM");
                    if (label == null || file == null) continue;
                    var part = MakePart(s.Name, file, TextureFolders(g, prop), hull.Transform);
                    Place(part.Transform, label);
                    // TECHNIC 2 / ISTRANSPARENCY 0 (the hull's own values; every statuary ini) is a solid, lit model; the
                    // glows (guangHuan halo, buff rings: ISTRANSPARENCY 1) are drawn additively
                    if (VcoIni.I(g, "ISTRANSPARENCY", 0) == 0 && VcoIni.I(g, "TECHNIC", 2) == 2) continue;
                    Glow(part, mp);
                }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship effect {s.Name}: {e.Message}"); }
            }
        }

        /// <summary>Draws a part additively (the glow effects: TECHNIC other than 2 or ISTRANSPARENCY 1).</summary>
        static void Glow(Part part, string name)
        {
            var mr = part.Transform.GetComponent<MeshRenderer>();
            var mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = new Material(Shader.Find("OpenVCO/Particle")) { name = "effect " + name };
                if (mats[i] != null && mats[i].HasProperty("_BaseMap")) m.SetTexture("_BaseMap", mats[i].GetTexture("_BaseMap"));
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_LumAlpha", 1f);
                m.renderQueue = 3100;
                mats[i] = m;
            }
            mr.sharedMaterials = mats;
            part.Transform.gameObject.AddComponent<NightGlow>();
        }

        /// <summary>
        /// Armour plates (GameProj.dll: S/ArmArmor n loads resource\models\object\armor\armor&lt;n&gt;.gm and draws it at every
        /// label of the hull node named armorNN, the plates standing along both rails). The plate mesh is modelled at its
        /// own origin, facing +x, and the labels carry the side's rotation.
        /// </summary>
        static void BuildArmor(Func<string, int?> prop, Part hull)
        {
            int id = prop(ArmorProperty) ?? 0;
            if (id <= 0) return;
            var loc = VcoAssets.Instance.Locator;
            string file = loc.FindModel($"object/armor/armor{id}.GM");
            if (file == null) return;
            var tex = new List<string> { "object/armor/", "object/" };
            foreach (var l in hull.Model.Labels)
            {
                if (!l.NodeName.StartsWith("armor", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var part = MakePart("armor " + l.Name, file, tex, hull.Transform);
                    Place(part.Transform, l);
                }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship armour {id}: {e.Message}"); return; }
            }
        }

        /// <summary>True when the mast mesh is in hull space (its foot is not at y 0).</summary>
        static bool ModelledInHullSpace(Part mast, GmLabel label)
        {
            var mf = mast.Transform.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return false;
            // 146 of the 148 0.70 hull-folder masts have their foot at a deck height (0.8..4.8, near the step labels);
            // only a foot at y ~ 0 means a mast modelled at its own origin
            float foot = mf.sharedMesh.bounds.min.y;
            return Mathf.Abs(foot) >= 0.35f || (label != null && label.Position.Y < 0.35f);
        }

        static void Place(Transform t, GmLabel label)
        {
            var m = ActorFactory.ToUnity(label.Matrix);
            t.localPosition = m.GetColumn(3);
            var fwd = (Vector3)m.GetColumn(2); var up = (Vector3)m.GetColumn(1);
            if (fwd.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f) t.localRotation = Quaternion.LookRotation(fwd, up);
            var sc = new Vector3(((Vector3)m.GetColumn(0)).magnitude, up.magnitude, fwd.magnitude);
            t.localScale = sc.x > 0.01f ? sc : Vector3.one;
        }

        // ---- sails ------------------------------------------------------------------------------------------------

        static void BuildSails(Transform root, List<(string Node, string Name, Vector3 Pos)> labels, Func<string, int?> prop, bool npc)
        {
            var groups = new Dictionary<string, SortedDictionary<int, Vector3>>();
            foreach (var l in labels)
            {
                if (!l.Node.StartsWith("sail", StringComparison.OrdinalIgnoreCase)) continue;
                int us = l.Name.LastIndexOf('_');
                if (us < 2 || !int.TryParse(l.Name.Substring(us + 1), out int corner)) continue;
                string key = l.Name.Substring(0, us);
                if (!groups.TryGetValue(key, out var g)) groups[key] = g = new SortedDictionary<int, Vector3>();
                g[corner] = l.Pos;
            }
            if (groups.Count == 0) return;
            // a ship without a sail item (S/SailTex 0) shows bare masts and yards, as the original does
            int? sailItem = prop("S/SailTex");
            if (sailItem.HasValue && sailItem.Value <= 0) return;
            int tex = sailItem ?? 2900000;
            bool pearlWhite = npc && tex == PearlWhiteSailCloth;
            // NPCs use the square and triangular sheets for their standard mast rig. The wire dyes have junk-sheet UVs.
            if (pearlWhite) tex = 2910001;
            else if (npc && tex == PirateBlackSailCloth) tex = 2910002;
            var loc = VcoAssets.Instance.Locator;
            string texPath = loc.Find($"TEXTURES/object/sails/{tex}.tga.tx") ?? loc.Find("TEXTURES/object/sails/2900000.tga.tx") ?? loc.Find("TEXTURES/parusall.tga.tx");
            var mat = VcoAssets.Instance.ActorMaterial(texPath, pearlWhite ? 1.55f : 0f);
            int damage = SailDamage(prop("RatioSailHP") ?? 100);
            bool junk = JunkCloth(tex);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            var cloth = new List<Vector4>(); // SailFlutter data per vertex (column, weight, square, height)
            foreach (var g in groups)
            {
                if (g.Value.Count >= 4 && g.Value.ContainsKey(1) && g.Value.ContainsKey(2) && g.Value.ContainsKey(3) && g.Value.ContainsKey(4))
                    Square(g.Value[1], g.Value[2], g.Value[3], g.Value[4], damage, junk, v, uv, t, cloth);
                else if (g.Value.Count == 3 && g.Value.ContainsKey(1) && g.Value.ContainsKey(2) && g.Value.ContainsKey(3))
                    Triangle(g.Value[1], g.Value[2], g.Value[3], damage, junk, v, uv, t, cloth);
            }
            if (t.Count == 0) return;
            var mesh = new Mesh { name = "sails" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(2, cloth); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("sails");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<SailFlutter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            OpenVCO.World.LitShadows.Register(mr);
        }

        const int SailGrid = 8;

        /// <summary>
        /// The two sail sheet layouts of 0.70 TEXTURES/object/sails (512x512, damage 0..5 left to right, top row first):
        /// the European cloths 2900000..2910009 hold the square sails in two rows of a third of the image each and the
        /// triangular sails in two rows of a sixth below them (the lower left half of each triangle cell is empty); the
        /// battened junk cloths 2910010 and 2920000..2920010 hold one shape in two rows of half the image. Measured from
        /// all 32 sheets' alpha. Before, both shapes read quarter rows (squares from the top half, triangles from the
        /// bottom half), so lateen sails showed the torn row-2 squares even at full sail HP.
        /// </summary>
        static bool JunkCloth(int item) => item >= 2910010;
        const float Inset = 0.006f;

        static Vector3 Belly(Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(n, Vector3.forward) < 0) n = -n; // wind from astern fills the sails forward
            return n;
        }

        /// <summary>Square sail: 1 top-left, 2 top-right, 3 bottom-right, 4 bottom-left; a square cell of the sheet (<see cref="JunkCloth"/>).</summary>
        /// <summary>Storm GoVWave's bulge down a cloth column: 13 columns, profile k 0 at the leeches .. 0.46 mid, the column
        /// deflection integrated over the 17 rows (b = 0 at the yard, 1 at the foot).</summary>
        static Vector4 Cloth(float across, float down, bool square, float height)
        {
            float col = across * 12f;
            int ix = Mathf.RoundToInt(col);
            float k = ix <= 6 ? ix / 13f : (13 - ix - 1) / 13f;
            float w = (k + 1f / 13f) * 17f * Mathf.Max(0f, down - (2f - k) * down * down * 0.5f);
            return new Vector4(col, w, square ? 1f : 0f, height);
        }

        static void Square(Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4, int damage, bool junk, List<Vector3> v, List<Vector2> uv, List<int> t, List<Vector4> cloth)
        {
            float height = 0.5f * ((p4 - p1).magnitude + (p3 - p2).magnitude);
            var n = Belly(p1, p2, p4);
            float depth = 0.12f * Mathf.Max((p2 - p1).magnitude, (p3 - p4).magnitude);
            int col = damage % 3, row = damage / 3;
            float rowH = junk ? 0.5f : 1f / 3f;
            float u0 = col / 3f + Inset, u1 = (col + 1) / 3f - Inset, i0 = row * rowH + Inset, i1 = (row + 1) * rowH - Inset;
            int start = v.Count;
            for (int y = 0; y <= SailGrid; y++)
            for (int x = 0; x <= SailGrid; x++)
            {
                float a = x / (float)SailGrid, b = y / (float)SailGrid;
                var top = Vector3.Lerp(p1, p2, a); var bot = Vector3.Lerp(p4, p3, a);
                var p = Vector3.Lerp(top, bot, b) + n * depth * Mathf.Sin(Mathf.PI * a) * Mathf.Sin(Mathf.PI * Mathf.Min(1f, b * 0.9f + 0.05f));
                v.Add(p);
                uv.Add(new Vector2(Mathf.Lerp(u0, u1, a), 1f - Mathf.Lerp(i0, i1, b))); // image top at v = 1 (VcoAssets.Upload)
                cloth.Add(Cloth(a, b, true, height));
            }
            int w = SailGrid + 1;
            for (int y = 0; y < SailGrid; y++)
            for (int x = 0; x < SailGrid; x++)
            {
                int i = start + y * w + x;
                t.Add(i); t.Add(i + 1); t.Add(i + w);
                t.Add(i + 1); t.Add(i + w + 1); t.Add(i + w);
            }
        }

        /// <summary>Triangular (lateen) sail: 1 head, 2 tack, 3 clew; texture triangle (top-right, bottom-left, bottom-right) of a triangle cell (<see cref="JunkCloth"/>).</summary>
        static void Triangle(Vector3 p1, Vector3 p2, Vector3 p3, int damage, bool junk, List<Vector3> v, List<Vector2> uv, List<int> t, List<Vector4> cloth)
        {
            float height = Mathf.Max((p2 - p1).magnitude, (p3 - p1).magnitude);
            var n = Belly(p1, p2, p3);
            float depth = 0.1f * Mathf.Max((p2 - p1).magnitude, (p3 - p2).magnitude);
            int col = damage % 3, row = damage / 3;
            float top = junk ? 0f : 2f / 3f, rowH = junk ? 0.5f : 1f / 6f;
            float u0 = col / 3f + Inset, u1 = (col + 1) / 3f - Inset, i0 = top + row * rowH + Inset, i1 = top + (row + 1) * rowH - Inset;
            var t1 = new Vector2(u1, i0); var t2 = new Vector2(u0, i1); var t3 = new Vector2(u1, i1);
            int start = v.Count;
            var index = new int[SailGrid + 1, SailGrid + 1];
            for (int i = 0; i <= SailGrid; i++)
            for (int j = 0; j <= SailGrid - i; j++)
            {
                float a = i / (float)SailGrid, b = j / (float)SailGrid;
                float c = 1 - a - b;
                var p = p1 + (p2 - p1) * a + (p3 - p1) * b + n * depth * 27f / 4f * a * b * c * 0.6f;
                var tx = t1 + (t2 - t1) * a + (t3 - t1) * b;
                index[i, j] = v.Count;
                v.Add(p);
                uv.Add(new Vector2(tx.x, 1f - tx.y));
                // lateen: the head is the top of every column, columns run from tack to clew
                float down = a + b, across = down > 1e-4f ? b / down : 0.5f;
                var cw = Cloth(across, Mathf.Clamp01(down), false, height);
                cloth.Add(cw);
            }
            for (int i = 0; i < SailGrid; i++)
            for (int j = 0; j < SailGrid - i; j++)
            {
                t.Add(index[i, j]); t.Add(index[i + 1, j]); t.Add(index[i, j + 1]);
                if (j + 1 <= SailGrid - i - 1) { t.Add(index[i + 1, j]); t.Add(index[i + 1, j + 1]); t.Add(index[i, j + 1]); }
            }
        }

        // ---- flags ------------------------------------------------------------------------------------------------

        /// <summary>Flag textures (TEXTURES/object/flags/flags/&lt;id&gt;.tga) of a ship that flies them: the login ships'
        /// Login.ini Flag0..2.</summary>
        public static readonly string[] FlagProperties = { "S/Flag0", "S/Flag1", "S/Flag2" };

        /// <summary>A world ship's flag (GameProj.dll sends S/Flag to Rigging.dll's FLAG object, message "lili" 0x9d08, which
        /// textures every flag of the rig with object\flags\flags\&lt;S/Flag&gt;.tga; 0 is a flag too, the red cross on white).</summary>
        public const string WorldFlagProperty = "S/Flag";

        /// <summary>
        /// Flags on the rig's flag/fNNN_1..4 labels (1 pole foot, 2 pole head, 3 fly head, 4 fly foot: the pairs 1-2 share
        /// the mast's z). Flag k of the ship's list goes to the k-th label group in name order, wrapping [assumed]; a group
        /// lying far outside the rig (2211400 f403 at x 66) is left out. Gently waved, both faces drawn.
        /// </summary>
        static void BuildFlags(Transform root, List<(string Node, string Name, Vector3 Pos)> labels, Func<string, int?> prop)
        {
            var ids = FlagProperties.Select(p => prop(p) ?? 0).Where(id => id > 0).ToList();
            if (ids.Count == 0 && prop(WorldFlagProperty) is int world && world >= 0) ids.Add(world);
            if (ids.Count == 0) return;
            var groups = new SortedDictionary<string, SortedDictionary<int, Vector3>>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in labels)
            {
                // flag, flag02, flag03 (2211464 / 2211764 name the node after their mast)
                if (!l.Node.StartsWith("flag", StringComparison.OrdinalIgnoreCase)) continue;
                int us = l.Name.LastIndexOf('_');
                if (us < 2 || !int.TryParse(l.Name.Substring(us + 1), out int corner)) continue;
                string key = l.Name.Substring(0, us);
                if (!groups.TryGetValue(key, out var g)) groups[key] = g = new SortedDictionary<int, Vector3>();
                g[corner] = l.Pos;
            }
            var loc = VcoAssets.Instance.Locator;
            int k = 0;
            foreach (var g in groups)
            {
                var c = g.Value;
                if (!(c.ContainsKey(1) && c.ContainsKey(2) && c.ContainsKey(3) && c.ContainsKey(4))) continue;
                if (c.Values.Any(p => Mathf.Abs(p.x) > 30f)) continue;
                int id = ids[k++ % ids.Count];
                string texPath = loc.Find($"TEXTURES/object/flags/flags/{id}.tga.tx");
                if (texPath == null) continue;
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                var fly = new List<Vector4>();
                const int n = 6;
                var side = Vector3.Cross(c[2] - c[1], c[4] - c[1]).normalized;
                float len = (c[4] - c[1]).magnitude;
                for (int y = 0; y <= 1; y++)
                for (int x = 0; x <= n; x++)
                {
                    float a = x / (float)n;
                    var top = Vector3.Lerp(c[2], c[3], a); var bot = Vector3.Lerp(c[1], c[4], a);
                    var p = (y == 0 ? bot : top) + side * Mathf.Sin(a * Mathf.PI * 1.5f) * 0.06f * len * a;
                    v.Add(p);
                    uv.Add(new Vector2(a, y));
                    fly.Add(new Vector4(a, len, 0, 0));
                }
                for (int x = 0; x < n; x++)
                {
                    int i = x, j = x + n + 1;
                    t.Add(i); t.Add(j); t.Add(i + 1); t.Add(i + 1); t.Add(j); t.Add(j + 1);
                    t.Add(i); t.Add(i + 1); t.Add(j); t.Add(i + 1); t.Add(j + 1); t.Add(j);
                }
                var mesh = new Mesh { name = "flag " + g.Key };
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(2, fly); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
                var go = new GameObject("flag " + g.Key + " " + id);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<FlagWave>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = VcoAssets.Instance.ActorMaterial(texPath);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }

    /// <summary>Facts about an assembled ship, in ship space (+Z bow, +X starboard, y 0 = waterline).</summary>
    public sealed class ShipModel : MonoBehaviour
    {
        public Bounds Bounds;
        public float Length, Beam, Height;
        public Vector3 Bow;
        /// <summary>The bow / side splash band (seafoam/&lt;id&gt;f.gm), null when the install has none for this ship.</summary>
        public MeshRenderer Seafoam;
        /// <summary>The hull's "halo" label (an empty child placed there): where the MarineStrategy stance models ride.</summary>
        public Transform Halo;
        /// <summary>shipinfo.ini [&lt;model&gt;] ShipSize (1 when missing): the stance models' scale.</summary>
        public float ShipSize = 1f;
        public List<Vector3> LeftGuns = new List<Vector3>(), RightGuns = new List<Vector3>();

        /// <summary>Stations of the waterline profile (stern to stem).</summary>
        public const int Stations = 8;
        /// <summary>Waterline footprint of the hull (ship space): the stem (frontmost waterline point, not the bowsprit or
        /// figurehead), the stern, and the half beam at <see cref="Stations"/> evenly spaced stations from stern to stem.
        /// The water effects (bow wave, hull-side foam, wake) start at the stem and hug this outline.</summary>
        public float WaterStem, WaterStern;
        // (serialized: ship templates are cloned with Object.Instantiate)
        public float[] HalfBeams = new float[Stations];
        public float WaterLength => Mathf.Max(1f, WaterStem - WaterStern);
        public float WaterBeam { get { float m = 0.5f; foreach (float h in HalfBeams) m = Mathf.Max(m, h); return m * 2f; } }

        /// <summary>Slices the hull mesh at the waterline (y = 0.1, ship space): every triangle edge crossing it gives a point of
        /// the outline; the stem / stern are its extreme z and each station the largest |x| near it. A hull whose keel stays
        /// above the slice uses its lowest fifth instead.</summary>
        public void ComputeWaterline(Mesh mesh, Matrix4x4 toShip)
        {
            WaterStem = Bounds.max.z; WaterStern = Bounds.min.z;
            if (HalfBeams == null || HalfBeams.Length != Stations) HalfBeams = new float[Stations];
            for (int i = 0; i < Stations; i++) HalfBeams[i] = Beam * 0.5f;
            if (mesh == null || !mesh.isReadable) return;
            var v = mesh.vertices; var t = mesh.triangles;
            for (int i = 0; i < v.Length; i++) v[i] = toShip.MultiplyPoint3x4(v[i]);
            var pts = new List<Vector2>();
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in v) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            float cut = minY < 0.1f ? 0.1f : minY + (maxY - minY) * 0.2f;
            void Edge(Vector3 a, Vector3 b)
            {
                if ((a.y - cut) * (b.y - cut) > 0f || Mathf.Approximately(a.y, b.y)) return;
                float s = (cut - a.y) / (b.y - a.y);
                pts.Add(new Vector2(a.x + (b.x - a.x) * s, a.z + (b.z - a.z) * s));
            }
            for (int i = 0; i + 2 < t.Length; i += 3) { Edge(v[t[i]], v[t[i + 1]]); Edge(v[t[i + 1]], v[t[i + 2]]); Edge(v[t[i + 2]], v[t[i]]); }
            if (pts.Count < 6) return;
            float stem = float.MinValue, stern = float.MaxValue;
            foreach (var p in pts) { stem = Mathf.Max(stem, p.y); stern = Mathf.Min(stern, p.y); }
            if (stem - stern < 1f) return;
            WaterStem = stem; WaterStern = stern;
            var hb = new float[Stations];
            float len = stem - stern;
            foreach (var p in pts)
            {
                float f = (p.y - stern) / len * (Stations - 1);
                int a = Mathf.Clamp(Mathf.FloorToInt(f), 0, Stations - 1), b = Mathf.Clamp(a + 1, 0, Stations - 1);
                float w = Mathf.Abs(p.x);
                if (f - a < 0.75f) hb[a] = Mathf.Max(hb[a], w);
                if (f - a > 0.25f) hb[b] = Mathf.Max(hb[b], w);
            }
            for (int i = 0; i < Stations; i++)
                if (hb[i] <= 0f) hb[i] = i > 0 ? hb[i - 1] : 0.3f;
            for (int i = 0; i < Stations; i++) HalfBeams[i] = Mathf.Max(0.15f, hb[i]);
        }
    }
}
