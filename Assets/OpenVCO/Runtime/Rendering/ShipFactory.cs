using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;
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
                + "|" + (prop(WorldFlagProperty)?.ToString() ?? "-") + "|" + (prop(ArmorProperty) ?? 0)
                + "|c" + (prop(ColorProperty) ?? 0) + (npc ? "|npc" : "") + "|k" + CompanyShips.Company(prop(CompanyShips.Property)) + "|";
        }

        /// <summary>The hull's colour: its texture folder (TEX2 = object\ship\%d\, TP2ADJUST), or the dye of one of our own.</summary>
        public const string ColorProperty = "S/Color";
        const string SailProperty = "S/SailTex";

        /// <summary>The sail cloth when it is one of ours (docs/item-models.md), else null.</summary>
        static int? OurSail(Func<string, int?> prop) => prop(SailProperty) is int s && ItemModelIds.Kind(s) == ItemModelKind.Sail ? s : (int?)null;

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
            ItemModel ours = null;
            if (ItemModelIds.IsOurs(model) && (ours = ItemModelLibrary.LoadNow(model, prop(ColorProperty) ?? 0)) == null) model = ItemModelLibrary.Fallback(model);
            if (Figurehead(prop) is int figure) ItemModelLibrary.LoadNow(figure);
            if (OurSail(prop) is int sail && (ItemModelLibrary.LoadNow(sail, SailBadge) == null || ItemModelLibrary.LoadNow(sail, SailBadgeBack) == null))
            {
                var asked = prop;
                int cloth = ItemModelLibrary.Fallback(sail);
                prop = n => n == SailProperty ? cloth : asked(n);
            }
            string key = Key(model, prop, npc);
            if (!Prototypes.TryGetValue(key, out var proto))
            {
                try { proto = ours != null ? BuildOurs(ours, prop, npc) : Build(model, prop, npc); }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship {model}: {e.Message}"); proto = null; }
                Prototypes[key] = proto;
            }
            if (proto == null) return null;
            var go = UnityEngine.Object.Instantiate(proto, parent, false);
            go.name = proto.name;
            go.SetActive(true);
            return go;
        }

        /// <summary>True when <see cref="Instantiate"/> has all it needs in memory: always for a 0.70 ship, for one of our own
        /// once its files are read (the first call starts that). Callers that ask every frame keep what they show until then.</summary>
        public static bool Ready(int model, Func<string, int?> prop) => (!ItemModelIds.IsOurs(model) && OurSail(prop) == null && Figurehead(prop) == null) || PrepareAsync(model, prop).IsCompleted;

        public static System.Threading.Tasks.Task PrepareAsync(int model, Func<string, int?> prop)
        {
            var hull = ItemModelIds.IsOurs(model) ? ItemModelLibrary.LoadAsync(model, prop(ColorProperty) ?? 0) : null;
            var sail = OurSail(prop) is int s ? ItemModelLibrary.LoadAsync(s, SailBadge) : null;
            var back = sail != null ? ItemModelLibrary.LoadAsync(OurSail(prop).Value, SailBadgeBack) : null;
            var figure = Figurehead(prop) is int f ? ItemModelLibrary.LoadAsync(f) : null;
            var all = new System.Threading.Tasks.Task[] { hull, sail, back, figure }.Where(t => t != null).ToArray();
            return all.Length == 0 ? System.Threading.Tasks.Task.CompletedTask : all.Length == 1 ? all[0] : System.Threading.Tasks.Task.WhenAll(all);
        }

        /// <summary>The company's figurehead for this ship, or null for a ship of no company.</summary>
        static int? Figurehead(Func<string, int?> prop) => CompanyShips.Company(prop(CompanyShips.Property)) is int c && c > 0 ? CompanyShips.Figurehead(c) : (int?)null;

        /// <summary>Drops the prototypes of one of our ships, sail cloths or figureheads (ItemModelLibrary, at a scene change).</summary>
        internal static void Forget(int itemModel)
        {
            string company = ItemModelIds.Kind(itemModel) == ItemModelKind.Figurehead ? "|k" + itemModel % 1000 + "|" : null;
            foreach (string k in Prototypes.Keys.Where(k => k.StartsWith(itemModel + "|", StringComparison.Ordinal) || k.Contains("," + itemModel + ",") || (company != null && k.Contains(company))).ToList())
            {
                if (Prototypes[k] != null) UnityEngine.Object.Destroy(Prototypes[k]);
                Prototypes.Remove(k);
            }
        }

        static GameObject Holder()
        {
            if (_holder == null) { _holder = new GameObject("[OpenVCO ship prototypes]"); _holder.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(_holder); }
            return _holder;
        }

        /// <summary>
        /// One of our own ships (docs/item-models.md): the parts of its .glb where a 0.70 ship has files. Masts, yards and
        /// labels were modelled in place on the hull; a mast or yard modelled at its own origin instead goes to its label, as
        /// a 0.70 one does. Everything after that (sails, flags, rigging, guns, water line) is <see cref="Finish"/>.
        /// </summary>
        static GameObject BuildOurs(ItemModel m, Func<string, int?> prop, bool npc)
        {
            var root = new GameObject($"ship {m.Id}");
            root.transform.SetParent(Holder().transform, false);
            int color = prop(ColorProperty) ?? 0;
            Part Make(string name, GmModel gm, Transform parent) => MakePart(name, gm, m.Id.ToString(), t => m.Dyed(t, color), parent);
            var hull = Make("hull", m.Main, root.transform);
            var parts = new List<Part> { hull };
            foreach (var mast in m.Masts)
            {
                string adjust = mast.Step == 1 ? "S/MastFront" : mast.Step == 2 ? "S/MastMiddle" : "S/MastBack";
                if ((prop(adjust) ?? 1) <= 0) continue; // no mast at this step
                var part = Make(mast.Name, mast.Model, hull.Transform);
                var label = m.Main.Labels.FirstOrDefault(l => string.Equals(l.Name, "mast" + mast.Step, StringComparison.OrdinalIgnoreCase));
                if (label != null && mast.Model.TriangleCount > 0 && !ModelledInHullSpace(part, label)) Place(part.Transform, label);
                parts.Add(part);
                foreach (var (name, gm) in mast.Yards)
                {
                    var yard = Make(name, gm, part.Transform);
                    var at = mast.Model.Labels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (at != null && gm.BoundsCenter.LengthSquared() < (gm.BoundsCenter - at.Position).LengthSquared()) Place(yard.Transform, at);
                    parts.Add(yard);
                }
            }
            if (m.Oars != null)
            {
                try { ShipOars.BuildOurs(m, hull.Transform); }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship {m.Id} oars: {e.Message}"); }
            }
            // the buff glows, the quest ring and the figurehead hang on every ship ini the same way: the fallback's list them
            int stock = ItemModelLibrary.Fallback(m.Id);
            string iniPath = VcoAssets.Instance.Locator.Find($"ini/objects/{stock}.ini");
            return Finish(root, m.Id, stock, hull, parts, iniPath != null ? IniFile.Load(iniPath) : null, m, prop, npc);
        }

        sealed class Part
        {
            public string Name;
            public GmModel Model;
            public Transform Transform;
        }

        static GameObject Build(int model, Func<string, int?> prop, bool npc)
        {
            var assets = VcoAssets.Instance;
            var loc = assets.Locator;
            string iniPath = loc.Find($"ini/objects/{model}.ini");
            if (iniPath == null) return null;
            var ini = IniFile.Load(iniPath);

            var root = new GameObject($"ship {model}");
            root.transform.SetParent(Holder().transform, false);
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
            return Finish(root, model, model, hull, parts, ini, null, prop, npc);
        }

        /// <summary>What every ship gets once its hull, masts and yards stand: effects, armour, foam band, sails, flags, ropes and
        /// the measures ShipView works with. <paramref name="stock"/> is the 0.70 model whose ini this is; <paramref name="ours"/>
        /// one of our own models, else null.</summary>
        static GameObject Finish(GameObject root, int model, int stock, Part hull, List<Part> parts, IniFile ini, ItemModel ours, Func<string, int?> prop, bool npc)
        {
            var info = root.AddComponent<ShipModel>();
            bool carved = BuildFigurehead(model, ours, prop, hull);
            if (ini != null) BuildEffects(ini, carved ? n => n == "S/ArmStatuary" ? 0 : prop(n) : prop, hull, stock);
            BuildArmor(prop, hull);
            BuildHaloAnchor(model, hull, info);
            if (ours != null) info.ShipSize = Mathf.Clamp(ours.Info.Json["ShipSize"].Float(1f), 0.5f, 2f);
            info.Seafoam = ours == null ? BuildSeafoam(model, hull) : ours.Seafoam != null ? FoamBand(ours.Seafoam, model + "f", hull) : null;

            // Collect labels in ship space.
            var labels = new List<(string Node, string Name, Vector3 Pos)>();
            var owners = new List<int>(); // the part each label belongs to (SailGroups)
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var p = parts[pi];
                var m = root.transform.worldToLocalMatrix * p.Transform.localToWorldMatrix;
                foreach (var l in p.Model.Labels)
                {
                    labels.Add((l.NodeName, l.Name, m.MultiplyPoint3x4(new Vector3(l.Position.X, l.Position.Y, l.Position.Z))));
                    owners.Add(pi);
                }
            }

            Badge = (parts.Select(StepOf).ToArray(), ours?.Info.Json["emblem_sail"].Text(""));
            var clews = new List<(string Name, Vector3 Set, Vector3 Furled)>();
            BuildSails(root.transform, labels, prop, npc, ours?.Sails, owners, clews);
            BuildFlags(root.transform, labels, prop);
            ShipRigging.Build(root.transform, labels, clews);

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
            info.Ours = ours != null;
            if (ours != null) info.ComputeSurface(hull.Transform.GetComponent<MeshFilter>().sharedMesh, root.transform.worldToLocalMatrix * hull.Transform.localToWorldMatrix);
            if (info.LeftGuns.Count == 0) info.LeftGuns.Add(new Vector3(hb.min.x, hb.center.y, hb.center.z));
            if (info.RightGuns.Count == 0) info.RightGuns.Add(new Vector3(hb.max.x, hb.center.y, hb.center.z));
            root.name = $"ship {model} ({parts.Count} parts)";
            return root;
        }

        /// <summary>A company's own figurehead. On a 0.70 hull at its "statuary" label, upright and sized by our table whatever the
        /// label's own turn and scale. On a hull of our own as its "statuary" label says (place, turn, size); without that label the
        /// figure is part of the hull. False: none is drawn, and the fitted 0.70 one shows.</summary>
        static bool BuildFigurehead(int model, ItemModel ours, Func<string, int?> prop, Part hull)
        {
            if (!(Figurehead(prop) is int id)) return false;
            var label = hull.Model.Labels.FirstOrDefault(l => string.Equals(l.Name, "statuary", StringComparison.OrdinalIgnoreCase));
            if (ours != null && label == null) return true;
            if (label == null || !(ItemModelLibrary.Ready(id) is ItemModel m)) return false;
            if (ours != null)
            {
                var own = MakePart("figurehead", m.Main, id.ToString(), t => t, hull.Transform).Transform;
                Place(own, label);
                own.localScale *= CompanyShips.OwnFigureSize;
                return true;
            }
            if (!CompanyShips.TryPlace(model, out var place)) return false;
            var part = MakePart("figurehead", m.Main, id.ToString(), t => t, hull.Transform);
            part.Transform.localPosition = new Vector3(label.Position.X, label.Position.Y + place.Up, label.Position.Z + place.Forward);
            part.Transform.localRotation = Quaternion.Euler(-place.Tilt, 0f, 0f);
            part.Transform.localScale = Vector3.one * (place.Height / m.Main.BoundsSize.Y);
            return true;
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
            string modelFolder = Path.GetDirectoryName(file);
            return MakePart(name, GmModel.Load(file), Path.GetFileNameWithoutExtension(file), t => FindShipTexture(t, texFolders, modelFolder), parent);
        }

        static Part MakePart(string name, GmModel gm, string meshName, Func<string, string> texture, Transform parent)
        {
            var mesh = VcoAssets.BuildMesh(gm, meshName, out var objMats, false);
            var go = new GameObject(name + ":" + meshName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mats = new Material[objMats.Length];
            // A diffuse paired with an environment layer (layer kind 2, env.tga: the 2011047 / 2011048 / 2011049 "new"
            // hulls, 2011061's Qingtiejia, 2211463's qinglans) keeps the reflection mask in its alpha, ~0 over the whole
            // image: drawn with the alpha cut-out those hulls vanished. Such a texture is opaque wherever this model uses it.
            var envMasked = new HashSet<int>();
            foreach (var m in gm.Materials)
                if (m.LayerKinds != null && Array.IndexOf(m.LayerKinds, 2) >= 0 && m.DiffuseTexture >= 0) envMasked.Add(m.DiffuseTexture);
            for (int i = 0; i < objMats.Length; i++)
            {
                string texPath = null;
                bool opaque = false, oneSided = false;
                int mi = objMats[i];
                if (mi >= 0 && mi < gm.Materials.Length)
                {
                    int ti = gm.Materials[mi].DiffuseTexture;
                    opaque = envMasked.Contains(ti);
                    if (ti >= 0 && ti < gm.Textures.Length)
                    {
                        texPath = texture(gm.Textures[ti]);
                        if (ItemModelLibrary.IsKey(texPath)) { opaque = ItemModelLibrary.Opaque(texPath); oneSided = GlbModels.OneSided(gm.Materials[mi]); }
                    }
                }
                mats[i] = VcoAssets.Instance.ActorMaterial(texPath, 0f, opaque, -1f, oneSided);
            }
            mr.sharedMaterials = mats;
            OpenVCO.World.LitShadows.Register(mr);
            return new Part { Name = name, Model = gm, Transform = go.transform };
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
            try { return FoamBand(GmModel.Load(file), Path.GetFileNameWithoutExtension(file), hull); }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] seafoam {model}: {e.Message}"); return null; }
        }

        static MeshRenderer FoamBand(GmModel gm, string name, Part hull)
        {
            var loc = VcoAssets.Instance.Locator;
            var mesh = VcoAssets.BuildMesh(gm, name, out var objMats, false);
            var go = new GameObject("seafoam:" + name);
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

        static void BuildSails(Transform root, List<(string Node, string Name, Vector3 Pos)> labels, Func<string, int?> prop, bool npc, GmModel modelled = null, List<int> owners = null, List<(string Name, Vector3 Set, Vector3 Furled)> clews = null)
        {
            var groups = new Dictionary<string, SortedDictionary<int, Vector3>>();
            var sailLabels = new List<(int Part, string Name)>();
            var sailIndex = new List<int>();
            for (int i = 0; i < labels.Count; i++)
                if (labels[i].Node.StartsWith("sail", StringComparison.OrdinalIgnoreCase))
                {
                    sailLabels.Add((owners != null && i < owners.Count ? owners[i] : 0, labels[i].Name));
                    sailIndex.Add(i);
                }
            string[] keys = SailGroups.Keys(sailLabels);
            for (int s = 0; s < sailIndex.Count; s++)
            {
                var l = labels[sailIndex[s]];
                int us = l.Name.LastIndexOf('_');
                if (keys[s] == null || !int.TryParse(l.Name.Substring(us + 1), out int corner)) continue;
                string key = keys[s];
                if (!groups.TryGetValue(key, out var g)) groups[key] = g = new SortedDictionary<int, Vector3>();
                g[corner] = l.Pos;
            }
            if (groups.Count == 0 && modelled == null) return;
            RiggingIni.Ensure();
            // a ship without a sail item (S/SailTex 0) shows bare masts and yards, as the original does
            int? sailItem = prop("S/SailTex");
            if (sailItem.HasValue && sailItem.Value <= 0) return;
            int tex = sailItem ?? 2900000;
            bool pearlWhite = npc && tex == PearlWhiteSailCloth;
            // NPCs use the square and triangular sheets for their standard mast rig. The wire dyes have junk-sheet UVs.
            if (pearlWhite) tex = 2910001;
            else if (npc && tex == PirateBlackSailCloth) tex = 2910002;
            var loc = VcoAssets.Instance.Locator;
            string texPath = ItemModelIds.IsOurs(tex) ? ItemModelLibrary.Ready(tex)?.Key("", 0) : loc.Find($"TEXTURES/object/sails/{tex}.tga.tx") ?? loc.Find("TEXTURES/object/sails/2900000.tga.tx") ?? loc.Find("TEXTURES/parusall.tga.tx");
            var mat = VcoAssets.Instance.ActorMaterial(texPath, pearlWhite ? 1.55f : 0f);
            int damage = SailDamage(prop("RatioSailHP") ?? 100);
            bool junk = JunkCloth(tex);
            if (modelled != null) ModelledSails(root, modelled, mat, damage, junk, CompanyShips.PlainField(tex));
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            var cloth = new List<Vector4>(); // SailFlutter data per vertex (column, weight, square, height)
            var roll = new List<Vector3>(); var rollN = new List<Vector3>(); // the same vertices with the sails furled
            string badge = ItemModelIds.IsOurs(tex) ? BadgeSail(groups, labels, owners) : null;
            int badgeFrom = 0; // the sail with the badge comes last: its triangles start here
            foreach (var g in groups.OrderBy(g => g.Key == badge))
            {
                if (g.Key == badge) badgeFrom = t.Count;
                string sailNo = g.Key.Substring(g.Key.LastIndexOf('/') + 3);
                // 2011009 counts the corners of its sails from the foot up: our cloths have a top
                if (ItemModelIds.IsOurs(tex) && g.Value.Count == 4 && g.Value.ContainsKey(1) && g.Value.ContainsKey(2) && g.Value.ContainsKey(3) && g.Value.ContainsKey(4) && g.Value[1].y + g.Value[2].y < g.Value[3].y + g.Value[4].y)
                {
                    Square(g.Value[4], g.Value[3], g.Value[2], g.Value[1], damage, junk, v, uv, t, cloth, roll, rollN);
                    Clews(sailNo, g.Value, clews);
                    continue;
                }
                if (g.Value.Count >= 4 && g.Value.ContainsKey(1) && g.Value.ContainsKey(2) && g.Value.ContainsKey(3) && g.Value.ContainsKey(4))
                {
                    Square(g.Value[1], g.Value[2], g.Value[3], g.Value[4], damage, junk, v, uv, t, cloth, roll, rollN);
                    Clews(sailNo, g.Value, clews);
                }
                else if (g.Value.Count == 3 && g.Value.ContainsKey(1) && g.Value.ContainsKey(2) && g.Value.ContainsKey(3))
                {
                    Triangle(g.Value[1], g.Value[2], g.Value[3], damage, junk, v, uv, t, cloth, roll, rollN);
                    Clews(sailNo, g.Value, clews);
                }
            }
            if (t.Count == 0) return;
            var mesh = new Mesh { name = "sails" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(2, cloth); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (badge != null) BadgeFaces(mesh, v, uv, t, cloth, damage, badgeFrom, roll, rollN);
            mesh.SetUVs(SailFlutter.FurledPlace, roll); mesh.SetUVs(SailFlutter.FurledNormal, rollN);
            var go = new GameObject("sails");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<SailFlutter>();
            var mr = go.AddComponent<MeshRenderer>();
            if (badge != null) mr.sharedMaterials = new[] { mat, VcoAssets.Instance.ActorMaterial(ItemModelLibrary.Ready(tex)?.Dyed(texPath, SailBadge), 0f, false, -1f, true), VcoAssets.Instance.ActorMaterial(ItemModelLibrary.Ready(tex)?.Dyed(texPath, SailBadgeBack), 0f, false, -1f, true) };
            else mr.sharedMaterial = mat;
            OpenVCO.World.LitShadows.Register(mr);
        }

        /// <summary>The pictures of one of our cloths besides the plain one: with the company's badge (textures/&lt;id&gt;_c1.png), and
        /// the same for the back of a triangular sail (_c2.png).</summary>
        const int SailBadge = 1, SailBadgeBack = 2;

        /// <summary>For the ship being put together: the mast step of each part (0: none), and the sail its .json names for the
        /// badge ("emblem_sail": "sf401").</summary>
        static (int[] Steps, string Sail) Badge;

        /// <summary>The mast step a part stands on: its own model's number 2211KNN or that of the mast it hangs on; 0 for the hull.</summary>
        static int StepOf(Part part)
        {
            for (var t = part.Transform; t != null; t = t.parent)
            {
                int at = t.name.LastIndexOf(':');
                string n = at >= 0 ? t.name.Substring(at + 1) : t.name;
                if (MastStep(n) is int s && s > 0) return s;
                n = t.name.Split(':')[0]; // one of our own ships: the part carries the mast's name, the mesh the ship's
                if (MastStep(n) is int o && o > 0) return o;
            }
            return 0;
        }

        /// <summary>The one sail of a ship that carries the badge (<see cref="CompanyShips.EmblemSail"/>), or null.</summary>
        static string BadgeSail(Dictionary<string, SortedDictionary<int, Vector3>> groups, List<(string Node, string Name, Vector3 Pos)> labels, List<int> owners)
        {
            if (!string.IsNullOrEmpty(Badge.Sail) && groups.ContainsKey(Badge.Sail)) return Badge.Sail;
            var step = new Dictionary<string, int>();
            for (int i = 0; owners != null && i < labels.Count; i++)
                if (labels[i].Node.StartsWith("sail", StringComparison.OrdinalIgnoreCase) && labels[i].Name.LastIndexOf('_') is int us && us > 1)
                {
                    string name = labels[i].Name.Substring(0, us), split = owners[i] + "/" + name; // SailGroups: a name two parts share
                    step[groups.ContainsKey(split) ? split : name] = Badge.Steps[owners[i]];
                }
            var sails = new List<EmblemSail>(); var keys = new List<string>();
            foreach (var g in groups)
            {
                var c = g.Value;
                if (!c.ContainsKey(1) || !c.ContainsKey(2) || !c.ContainsKey(3) || (c.Count > 3 && !c.ContainsKey(4))) continue;
                float area = Vector3.Cross(c[2] - c[1], c[3] - c[1]).magnitude * 0.5f + (c.Count > 3 ? Vector3.Cross(c[3] - c[1], c[4] - c[1]).magnitude * 0.5f : 0f);
                sails.Add(new EmblemSail(c.Count > 3, step.TryGetValue(g.Key, out int s) ? s : 0, area)); keys.Add(g.Key);
            }
            int best = CompanyShips.EmblemSail(sails);
            return best < 0 ? null : keys[best];
        }

        /// <summary>
        /// A badge must read the right way round from both sides; a 0.70 cloth is one sheet seen from behind. The sail with the badge
        /// gets a face for each side: a square one turns its cell round for the back, a triangular one takes the second picture (same
        /// cloth and holes, the badge turned round), because its cell has only one half. Both faces keep the normals of the one sheet,
        /// so light and flutter stay those of any other sail. Submesh 0 is the plain sails, 1 the badge, 2 its triangular back.
        /// </summary>
        static void BadgeFaces(Mesh mesh, List<Vector3> v, List<Vector2> uv, List<int> t, List<Vector4> cloth, int damage, int from, List<Vector3> roll, List<Vector3> rollN)
        {
            var normals = new List<Vector3>(mesh.normals);
            float turn = (damage % 3 * 2 + 1) / 3f; // u of the cell's two edges added up
            int first = t.Skip(from).DefaultIfEmpty(v.Count).Min(), n = v.Count - first;
            bool square = n > 0 && cloth[first].z > 0.5f;
            for (int i = first; i < first + n; i++)
            {
                v.Add(v[i]); normals.Add(normals[i]); cloth.Add(cloth[i]); roll.Add(roll[i]); rollN.Add(rollN[i]);
                uv.Add(square ? new Vector2(turn - uv[i].x, uv[i].y) : uv[i]);
            }
            var face = new List<int>(); var back = new List<int>();
            for (int i = from; i < t.Count; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                // Square's corners run clockwise in the picture, Triangle's the other way
                if (square) { face.Add(a); face.Add(b); face.Add(c); face.Add(a + n); face.Add(c + n); face.Add(b + n); }
                else { face.Add(a); face.Add(c); face.Add(b); back.Add(a + n); back.Add(b + n); back.Add(c + n); }
            }
            mesh.SetVertices(v); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetUVs(2, cloth);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(t.GetRange(0, from), 0); mesh.SetTriangles(face, 1); mesh.SetTriangles(back, 2);
        }

        /// <summary>Sails one of our ships brings as meshes (gaff and battened shapes the corner labels cannot describe). Their UVs
        /// lie in the undamaged cell of a 3 x 2 sheet (u 0..1/3, v 0..1/2) and move to the damage state's cell; on a European
        /// cloth, whose square sails take a third of the height a row, v is squeezed to fit.</summary>
        static void ModelledSails(Transform root, GmModel gm, Material mat, int damage, bool junk, (float From, float To) field)
        {
            var mesh = VcoAssets.BuildMesh(gm, "modelled sails", out var parts, false);
            float rowH = junk ? 0.5f : 1f / 3f;
            var uv = mesh.uv;
            var furled = new SN.Vector3[uv.Length]; var normals = new SN.Vector3[uv.Length];
            SailRoll.FurlGrids(mesh.vertices.Select(Sn).ToList(), uv.Select(p => new SN.Vector2(p.x * 3f, (1f - p.y) * 2f)).ToList(), mesh.triangles, furled, normals);
            mesh.SetUVs(SailFlutter.FurledPlace, furled.Select(Un).ToList()); mesh.SetUVs(SailFlutter.FurledNormal, normals.Select(Un).ToList());
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2((Mathf.Lerp(field.From, field.To, uv[i].x * 3f) + damage % 3) / 3f, 1f - ((1f - uv[i].y) * rowH * 2f + damage / 3 * rowH));
            mesh.uv = uv;
            var go = new GameObject("modelled sails");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<SailFlutter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = Enumerable.Repeat(mat, Math.Max(1, parts.Length)).ToArray();
            OpenVCO.World.LitShadows.Register(mr);
        }

        static SN.Vector3 Sn(Vector3 v) => new SN.Vector3(v.x, v.y, v.z);
        static Vector3 Un(SN.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>The corners of a sail that come up to its yard: 3 and 4, or 1 and 2 where the corners count from the foot up.</summary>
        static void Clews(string sail, SortedDictionary<int, Vector3> c, List<(string Name, Vector3 Set, Vector3 Furled)> clews)
        {
            if (clews == null) return;
            if (c.Count == 3) { clews.Add((sail + "_3", c[3], c[2])); return; }
            bool fromFoot = c[1].y + c[2].y < c[3].y + c[4].y;
            foreach (int low in fromFoot ? new[] { 1, 2 } : new[] { 3, 4 }) clews.Add((sail + "_" + low, c[low], c[5 - low]));
        }

        /// <summary>Adds the place and the normal a vertex has with the sail furled to the yard a-b (<see cref="SailRoll"/>).</summary>
        static void Furl(Vector3 a, Vector3 b, Vector3 foot, float t, float s, float height, List<Vector3> roll, List<Vector3> rollN)
        {
            var down = SailRoll.Down(Sn(a), Sn(b), Sn(foot), out var along);
            roll.Add(Un(SailRoll.Furled(Sn(Vector3.Lerp(a, b, t)), along, down, t, s, height, out var n)));
            rollN.Add(Un(n));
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
        static bool JunkCloth(int item) => item >= 2910010 && !ItemModelIds.IsOurs(item);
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

        static void Square(Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4, int damage, bool junk, List<Vector3> v, List<Vector2> uv, List<int> t, List<Vector4> cloth, List<Vector3> roll, List<Vector3> rollN)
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
                // the yard is the upper edge, also where the corners count from the foot up (2011009)
                if (p1.y + p2.y >= p3.y + p4.y) Furl(p1, p2, (p3 + p4) * 0.5f, a, b, height, roll, rollN);
                else Furl(p4, p3, (p1 + p2) * 0.5f, a, 1f - b, height, roll, rollN);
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
        static void Triangle(Vector3 p1, Vector3 p2, Vector3 p3, int damage, bool junk, List<Vector3> v, List<Vector2> uv, List<int> t, List<Vector4> cloth, List<Vector3> roll, List<Vector3> rollN)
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
                // furled to the yard from head to tack; the cloth comes in along the foot, as in Rigging.dll
                Furl(p1, p2, p3, down, down > 1e-4f ? across : 0f, (p3 - p2).magnitude, roll, rollN);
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

        static readonly Dictionary<string, Material> CompanyFlags = new Dictionary<string, Material>();
        static readonly string[] CompanyKeys = { "", "eic", "astrolabe", "blackpennant" };

        /// <summary>The company's cloth on the sails of 0.70's small world-map ship and of its mirror image.</summary>
        internal static void DressMapShip(GameObject ship, int company)
        {
            var cloth = Resources.Load<Texture2D>("OpenVCO/Companies/map_" + CompanyKeys[company]);
            if (cloth == null) return;
            foreach (var r in ship.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = VcoAssets.Instance.WithCloth(mats[i], cloth);
                r.sharedMaterials = mats;
            }
        }

        /// <summary>Where a pennant's swallow tail is cut, along its length; the same number as in tools/company-art/make_flags.py.</summary>
        const float TailCut = 0.68f;

        /// <summary>
        /// A company's flag (ours; 0.70 has none such) at one label group of the rig: a squat one, as on a stern, is the flag with
        /// the emblem, which reads right from both sides; a long one is a pennant, longer than the label's, narrowing to a
        /// swallow tail. It hangs from the same pole and moves by the same FlagWave as a 0.70 flag.
        /// </summary>
        static void CompanyFlag(Transform root, string key, Vector3 foot, Vector3 head, Vector3 flyHead, Vector3 flyFoot, int company)
        {
            Vector3 pole = head - foot, along = ((flyFoot - foot) + (flyHead - head)) / 2f;
            float high = pole.magnitude, len = along.magnitude;
            if (high < 0.01f || len < 0.01f) return;
            bool pennant = len > high * 2.2f;
            if (pennant) { along *= Mathf.Max(1f, Mathf.Clamp(len * 1.6f, high * 5f, high * 9f) / len); len = along.magnitude; }
            string name = (pennant ? "pennant_" : "flag_") + CompanyKeys[company];
            if (!CompanyFlags.TryGetValue(name, out var mat) || !mat)
            {
                var tex = Resources.Load<Texture2D>("OpenVCO/Companies/" + name);
                if (tex == null) return;
                mat = new Material(VcoAssets.Instance.ActorMaterial(null, 0f, true, -1f, true)) { name = "company " + name };
                mat.SetTexture("_BaseMap", tex);
                CompanyFlags[name] = mat;
            }
            var side = Vector3.Cross(pole, along).normalized;
            var middle = (foot + head) / 2f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var fly = new List<Vector4>(); var normals = new List<Vector3>(); var t = new List<int>();
            // one strip of cloth from the pole to the fly, drawn on both faces; low and top run from -1 to 1 over its height
            void Strip(float from, Func<float, float> low, Func<float, float> top)
            {
                const int n = 18;
                foreach (bool back in new[] { false, true })
                {
                    int first = v.Count;
                    for (int x = 0; x <= n; x++)
                        foreach (var edge in new[] { low, top })
                        {
                            float a = Mathf.Lerp(from, 1f, x / (float)n), e = edge(a), wide = pennant ? 1f - 0.62f * a : 1f;
                            v.Add(middle + along * a + pole * (e * wide / 2f) + side * (Mathf.Sin(a * Mathf.PI * (pennant ? 4f : 2.2f)) * 0.03f * len * a));
                            uv.Add(new Vector2(back && !pennant ? 1f - a : a, (e + 1f) / 2f));
                            fly.Add(new Vector4(a, len, 0, 0));
                            normals.Add(side); // both faces: FlagWave moves the cloth along it
                        }
                    for (int x = 0; x < n; x++)
                    {
                        int i = first + x * 2;
                        t.AddRange(back ? new[] { i, i + 2, i + 1, i + 2, i + 3, i + 1 } : new[] { i, i + 1, i + 2, i + 2, i + 1, i + 3 });
                    }
                }
            }
            if (!pennant) Strip(0f, a => -1f, a => 1f);
            else
            {
                float Notch(float a) => Mathf.Clamp01((a - TailCut) / (1f - TailCut)) * 0.8f;
                Strip(0f, a => Notch(a), a => 1f);
                Strip(0f, a => -1f, a => -Notch(a));
            }
            var mesh = new Mesh { name = "flag " + key };
            mesh.SetVertices(v); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetUVs(2, fly); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            var go = new GameObject("flag " + key + " " + name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<FlagWave>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Flags on the rig's flag/fNNN_1..4 labels (1 pole foot, 2 pole head, 3 fly head, 4 fly foot: the pairs 1-2 share
        /// the mast's z). Flag k of the ship's list goes to the k-th label group in name order, wrapping [assumed]; a group
        /// lying far outside the rig (2211400 f403 at x 66) is left out. Gently waved, both faces drawn.
        /// </summary>
        static void BuildFlags(Transform root, List<(string Node, string Name, Vector3 Pos)> labels, Func<string, int?> prop)
        {
            var ids = FlagProperties.Select(p => prop(p) ?? 0).Where(id => id > 0).ToList();
            if (ids.Count == 0 && prop(WorldFlagProperty) is int world && world >= 0) ids.Add(world);
            int company = CompanyShips.Company(prop(CompanyShips.Property));
            if (company > 0) ids = new List<int> { 0 };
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
                if (company > 0) { CompanyFlag(root, g.Key, c[1], c[2], c[3], c[4], company); continue; }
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
        /// <summary>One of our own hulls (docs/item-models.md): its water spray, shot marks and gun smoke follow the modelled hull
        /// instead of its bounding box, which a long bowsprit or a high stern makes much larger.</summary>
        public bool Ours;

        /// <summary>Half the hull's width at the waterline there (ship space z), 0 ahead of the stem and behind the stern.</summary>
        public float HalfBeamAt(float z)
        {
            float f = (z - WaterStern) / WaterLength * (Stations - 1);
            if (f < 0f || f > Stations - 1) return 0f;
            int a = Mathf.Min((int)f, Stations - 2);
            return Mathf.Lerp(HalfBeams[a], HalfBeams[a + 1], f - a);
        }

        /// <summary>One of our own hulls: points spread over its sides above the water and over its decks (ship space), where
        /// shots strike and fires burn. Empty for a 0.70 hull, which keeps the upper half of its bounding box.</summary>
        public Vector3[] SidePoints = Array.Empty<Vector3>(), DeckPoints = Array.Empty<Vector3>();
        const int SurfacePoints = 96;

        /// <summary>Spreads the points of <see cref="SidePoints"/> and <see cref="DeckPoints"/> over the hull mesh, by area.</summary>
        public void ComputeSurface(Mesh mesh, Matrix4x4 toShip)
        {
            if (mesh == null || !mesh.isReadable) return;
            var v = mesh.vertices; var t = mesh.triangles;
            for (int i = 0; i < v.Length; i++) v[i] = toShip.MultiplyPoint3x4(v[i]);
            // the bowsprit and other parts beyond the waterline ends are no target
            float fore = WaterStem + Length * 0.04f, aft = WaterStern - Length * 0.08f;
            var rng = new System.Random(mesh.vertexCount);
            Vector3[] Spread(Func<Vector3, bool> wanted)
            {
                var ends = new List<float>(); var tris = new List<int>(); float sum = 0f;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], n = Vector3.Cross(v[t[i + 1]] - a, v[t[i + 2]] - a);
                    float area = n.magnitude;
                    if (area < 1e-5f || !wanted(n / area)) continue;
                    sum += area; ends.Add(sum); tris.Add(i);
                }
                var points = new List<Vector3>();
                for (int k = 0; k < SurfacePoints * 6 && points.Count < SurfacePoints && tris.Count > 0; k++)
                {
                    int at = ends.BinarySearch((float)rng.NextDouble() * sum);
                    int i = tris[Mathf.Clamp(at < 0 ? ~at : at, 0, tris.Count - 1)];
                    float p = (float)rng.NextDouble(), q = (float)rng.NextDouble();
                    if (p + q > 1f) { p = 1f - p; q = 1f - q; }
                    var point = v[t[i]] + (v[t[i + 1]] - v[t[i]]) * p + (v[t[i + 2]] - v[t[i]]) * q;
                    if (point.y > 0.4f && point.z < fore && point.z > aft) points.Add(point);
                }
                return points.ToArray();
            }
            SidePoints = Spread(n => Mathf.Abs(n.x) > 0.6f);
            DeckPoints = Spread(n => Mathf.Abs(n.y) > 0.8f);
        }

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
