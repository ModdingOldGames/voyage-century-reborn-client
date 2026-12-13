using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// Ship model audit: builds every ship the game can show through the real <see cref="ShipFactory.Instantiate"/> path
    /// (and the world-map 60110nn ships through <see cref="ActorFactory"/>, as EntityView does), checks each build against
    /// the ship ini and its model folder and renders a side and a three-quarter view. Started by "-shipAudit [dir]" on
    /// the command line, or in the Editor by Temp/openvco-agent/shipaudit.txt (lines "out=&lt;dir&gt;", "only=&lt;id,id&gt;")
    /// before entering play mode. Writes &lt;dir&gt;/&lt;case&gt;_side.png, _q.png, report.json and report.txt, then done.txt.
    /// No game state, server or scene: the ships stand on layer 31 in front of a plain sky.
    /// Flags left by the 0.70 data itself (2026-12, all 845 cases otherwise clean): 2011025's hull 2011025.bmp and its
    /// masts' textures are not in the install (hull white; no ship or NPC uses 2011025); 2211730 (2011030 mizzen) names
    /// 2011009.bmp and 2211468 (2011068 main mast) 10shang.bmp, neither shipped; world-map 6011063 / 6011069 name
    /// qinglans.tga / sea1yblship020.tga outside their ini texture folders; 2011038's fore flag f101 hangs 2 m past the bow.
    /// </summary>
    public sealed class ShipAudit : MonoBehaviour
    {
        const int Layer = 31;
        static string RequestFile => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "shipaudit.txt");
        static readonly string[] Args = Environment.GetCommandLineArgs();

        public static bool Requested =>
            Array.Exists(Args, a => string.Equals(a, "-shipAudit", StringComparison.OrdinalIgnoreCase))
            || (Application.isEditor && File.Exists(RequestFile));

        sealed class Case
        {
            public string Name;
            public int Model;
            public bool Ocean;
            public bool Render = true;
            public Dictionary<string, int> Props = new Dictionary<string, int>();
            public int? Prop(string p) => Props.TryGetValue(p, out int v) ? v : (int?)null;
        }

        sealed class Result
        {
            public string Name, Note = "";
            public int Model, MastsExpected, MastsBuilt, Yards, HullCount, Renderers;
            public bool Sails, Rigging, Vants, Built;
            public List<string> Flags = new List<string>();
            public List<string> Parts = new List<string>();
        }

        string _out;
        HashSet<int> _only;
        Camera _cam;
        RenderTexture _rt;
        Texture2D _read;
        readonly List<Result> _results = new List<Result>();

        // Server values (vco-server-emulator): NPC / pirate / patrol ships and every hull without a ships.json entry get
        // S/MastFront 2211101, S/MastMiddle 2211401, S/MastBack 2211101 (ClientSession.SeaCombat / Scene, ShipCatalog
        // defaults); the eight shipyard hulls of data/game/ships.json send their own masts.
        static readonly int[][] Shipyard =
        {
            new[] { 2011001, 2211101, 2211401, 2211101 }, new[] { 2011006, 2211106, 2211406, 2211706 },
            new[] { 2011002, 2211102, 2211402, 2211702 }, new[] { 2011014, 2211114, 2211414, 2211714 },
            new[] { 2011013, 2211113, 2211413, 2211713 }, new[] { 2011017, 2211117, 2211417, 2211117 },
            new[] { 2011019, 2211119, 2211419, 2211719 }, new[] { 2011008, 2211208, 2211408, 2211708 },
        };

        void Start()
        {
            string req = null;
            if (Application.isEditor && File.Exists(RequestFile))
            {
                try { req = File.ReadAllText(RequestFile); File.Delete(RequestFile); } catch (IOException) { }
            }
            int ai = Array.FindIndex(Args, a => string.Equals(a, "-shipAudit", StringComparison.OrdinalIgnoreCase));
            if (ai >= 0 && ai + 1 < Args.Length && !Args[ai + 1].StartsWith("-")) _out = Args[ai + 1];
            foreach (string line in (req ?? "").Split('\n'))
            {
                string l = line.Trim();
                if (l.StartsWith("out=")) _out = l.Substring(4).Trim();
                else if (l.StartsWith("only=")) _only = new HashSet<int>(l.Substring(5).Split(',').Select(x => int.TryParse(x.Trim(), out int v) ? v : 0).Where(v => v != 0));
            }
            if (string.IsNullOrEmpty(_out)) _out = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "ship-audit");
            Directory.CreateDirectory(_out);
            StartCoroutine(Run());
        }

        void SetupStage()
        {
            var cg = new GameObject("ship audit camera");
            cg.transform.SetParent(transform, false);
            _cam = cg.AddComponent<Camera>();
            _cam.cullingMask = 1 << Layer;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.62f, 0.72f, 0.82f);
            _cam.fieldOfView = 30f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 3000f;
            _cam.enabled = false;
            _rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _cam.targetTexture = _rt;
            _read = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var lg = new GameObject("ship audit sun");
            lg.transform.SetParent(transform, false);
            lg.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            var light = lg.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = 1 << Layer;
            light.intensity = 1.1f;
        }

        List<Case> Cases()
        {
            var list = new List<Case>();
            var loc = VcoAssets.Instance.Locator;
            string dir = loc.Find("ini/objects");
            var ids = Directory.GetFiles(dir, "*.ini")
                .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out int v) ? v : 0)
                .Where(ShipFactory.IsShipModel).OrderBy(v => v).ToList();
            Dictionary<string, int> Npc() => new Dictionary<string, int>
            {
                ["S/MastFront"] = 2211101, ["S/MastMiddle"] = 2211401, ["S/MastBack"] = 2211101, ["S/SailTex"] = 2900000,
                ["RatioSailHP"] = 100, ["S/Level"] = 0, ["S/Color"] = 0, ["S/Flag"] = 0, ["HaveConsTask"] = 0,
            };
            foreach (int id in ids)
            {
                if (id == 2011000) continue; // the login scene's ship: below, with Login.ini's masts
                list.Add(new Case { Name = id + "_npc", Model = id, Props = Npc() });
            }
            foreach (var s in Shipyard)
            {
                var p = Npc(); p["S/MastFront"] = s[1]; p["S/MastMiddle"] = s[2]; p["S/MastBack"] = s[3];
                list.Add(new Case { Name = s[0] + "_shipyard", Model = s[0], Props = p });
            }
            // the login scene (LoginStage.Ship: Login.ini [MainShip] / [TraceShip], S/Level 1, Mast -1 = none)
            string login = loc.Find("ini/scenes/Login.ini");
            if (login != null)
            {
                var ini = IniFile.Load(login);
                foreach (string sec in new[] { "MainShip", "TraceShip" })
                {
                    var s = ini.GetSection(sec);
                    if (s == null) continue;
                    int M(string k) { int v = VcoIni.I(s, k, -1); return v > 0 ? v : 0; }
                    list.Add(new Case
                    {
                        Name = VcoIni.I(s, "ID", 0) + "_login" + sec, Model = VcoIni.I(s, "ID", 0),
                        Props = new Dictionary<string, int>
                        {
                            ["S/MastFront"] = M("Mast1"), ["S/MastMiddle"] = M("Mast2"), ["S/MastBack"] = M("Mast3"),
                            ["S/SailTex"] = VcoIni.I(s, "Sail", 0), ["S/Flag0"] = VcoIni.I(s, "Flag0", 0),
                            ["S/Flag1"] = VcoIni.I(s, "Flag1", 0), ["S/Flag2"] = VcoIni.I(s, "Flag2", 0),
                            ["S/Level"] = 1, ["RatioSailHP"] = 100,
                        },
                    });
                }
            }
            // sail damage states (RatioSailHP -> 6 texture cells), bare masts, figurehead / armour / flag / halo
            foreach (int id in new[] { 2011001, 2011062, 2011064 })
                foreach (int ratio in new[] { 100, 83, 66, 49, 32, 15 })
                {
                    var p = Npc(); p["RatioSailHP"] = ratio;
                    list.Add(new Case { Name = id + "_sail" + ratio, Model = id, Props = p });
                }
            // sail cloth items of both sheet layouts (European 29000nn / 29100nn, junk 2910010 / 29200nn) on a lateen
            // rig, a square rig and a junk
            foreach (int id in new[] { 2011001, 2011062, 2011009 })
                foreach (int cloth in new[] { 2910005, 2920003 })
                {
                    var p = Npc(); p["S/SailTex"] = cloth;
                    list.Add(new Case { Name = id + "_cloth" + cloth, Model = id, Props = p });
                }
            foreach (int id in new[] { 2011001, 2011064 })
            {
                var bare = Npc(); bare["S/SailTex"] = 0;
                list.Add(new Case { Name = id + "_bare", Model = id, Props = bare });
            }
            int statuary = FirstId(loc.Find("ini/objects/statuary"), "*.ini");
            int armor = FirstId(loc.Find("MODELS/object/armor"), "armor*.gm", "armor");
            foreach (int id in new[] { 2011014, 2011062, 2011064, 2011068 })
            {
                var p = Npc(); p["S/ArmStatuary"] = statuary; p["S/ArmArmor"] = armor; p["S/Flag"] = 2900023; p["HaveConsTask"] = 1;
                list.Add(new Case { Name = id + "_fitted", Model = id, Props = p });
            }
            // the world map's ship actors (EntityView.OceanModel: 2011xxx -> 6011xxx)
            foreach (int id in ids.Where(i => i >= 2011001 && i < 2012000).Select(i => 6011000 + (i - 2011000)).Distinct())
                if (loc.Find("ini/objects/" + id + ".ini") != null)
                    list.Add(new Case { Name = id + "_worldmap", Model = id, Ocean = true, Props = new Dictionary<string, int> { ["S/Flag"] = 0, ["S/SailTex"] = 2900000 } });
            // texture variants: every value of the hull's TPnADJUST (S/Color dyes 0..14, S/Level 0..5): build only
            foreach (int id in ids)
            {
                var adj = TextureAdjusts(id);
                foreach (string a in adj)
                {
                    int max = a.Equals("S/Color", StringComparison.OrdinalIgnoreCase) ? 14 : 5;
                    for (int v = 1; v <= max; v++)
                    {
                        var p = Npc(); p[a] = v;
                        list.Add(new Case { Name = id + "_" + a.Replace("/", "") + v, Model = id, Props = p, Render = false });
                    }
                }
            }
            if (_only != null) list = list.Where(c => _only.Contains(c.Model) || _only.Contains(c.Model - 4000000)).ToList();
            return list;
        }

        static int FirstId(string dir, string pattern, string prefix = "")
        {
            if (dir == null || !Directory.Exists(dir)) return 0;
            return Directory.GetFiles(dir, pattern).Select(f => Path.GetFileNameWithoutExtension(f).Substring(prefix.Length))
                .Select(n => int.TryParse(n, out int v) ? v : 0).Where(v => v > 0).OrderBy(v => v).FirstOrDefault();
        }

        static IniFile ShipIni(int model)
        {
            string p = VcoAssets.Instance.Locator.Find("ini/objects/" + model + ".ini");
            return p != null ? IniFile.Load(p) : null;
        }

        static List<string> TextureAdjusts(int model)
        {
            var set = new List<string>();
            var ini = ShipIni(model);
            if (ini == null) return set;
            foreach (IniSection s in ini.Sections)
                for (int i = 1; i <= 3; i++)
                {
                    string a = s.Get("TP" + i + "ADJUST")?.Trim();
                    if (!string.IsNullOrEmpty(a) && (s.Get("TEX" + i) ?? "").Contains("%d") && !set.Contains(a)) set.Add(a);
                }
            return set;
        }

        /// <summary>Masts the data says this build should have: each MODELTYPE 2 section whose step the ship asks for
        /// (value &gt; 0) and whose model folder holds that model or a 2211KNN mast of that step (K 1-3 fore, 4-6 main,
        /// 7-9 mizzen), counted once per file. Independent of ShipFactory's own lookup.</summary>
        static int ExpectedMasts(int model, Case c)
        {
            var ini = ShipIni(model);
            if (ini == null) return 0;
            var loc = VcoAssets.Instance.Locator;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (IniSection s in ini.Sections)
            {
                if (VcoIni.I(s, "MODELTYPE", 8) != 2 || string.IsNullOrWhiteSpace(s.Get("POINT")) || VcoIni.I(s, "MODVISIBLE", 1) == 0) continue;
                string mp = s.Get("MODEL")?.Trim();
                if (string.IsNullOrEmpty(mp)) continue;
                string adj = s.Get("MDADJUST")?.Trim();
                int step = string.IsNullOrEmpty(adj) ? 0 : adj.EndsWith("Front") ? 1 : adj.EndsWith("Middle") ? 2 : adj.EndsWith("Back") ? 3 : 0;
                int req = string.IsNullOrEmpty(adj) ? 1 : c.Prop(adj) ?? 1;
                if (req <= 0) continue;
                string file = loc.FindModel(mp.Replace("%d", req.ToString()) + ".GM");
                if (file != null && step != 0 && Step(file) != step && Step(file) != 0) file = null;
                if (file == null && step != 0)
                {
                    string folder = loc.Find("MODELS/" + Path.GetDirectoryName(mp.Replace('\\', '/')));
                    if (folder != null && Directory.Exists(folder))
                        file = Directory.GetFiles(folder, "*.gm").FirstOrDefault(f => Step(f) == step);
                }
                if (file != null) used.Add(Path.GetFileNameWithoutExtension(file));
            }
            return used.Count;
        }

        static int Step(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file);
            if (n.Length != 7 || !n.StartsWith("2211")) return 0;
            int k = n[4] - '0';
            return k >= 1 && k <= 3 ? 1 : k >= 4 && k <= 6 ? 2 : k >= 7 && k <= 9 ? 3 : 0;
        }

        IEnumerator Run()
        {
            yield return null;
            SetupStage();
            List<Case> cases;
            try { cases = Cases(); }
            catch (Exception e) { Debug.LogError("[OpenVCO] ship audit: " + e); File.WriteAllText(Path.Combine(_out, "done.txt"), "error " + e.Message); yield break; }
            Debug.Log($"[OpenVCO] ship audit: {cases.Count} cases -> {_out}");
            int n = 0;
            foreach (var c in cases)
            {
                GameObject go = null;
                var r = new Result { Name = c.Name, Model = c.Model };
                _results.Add(r);
                if (c.Ocean)
                {
                    var task = ActorFactory.Instance.GetAsync(c.Model, c.Props);
                    while (!task.IsCompleted) yield return null;
                    try
                    {
                        if (task.Exception == null && task.Result != null && task.Result.Drawable)
                            go = ActorFactory.Instance.Instantiate(task.Result, transform);
                        else r.Note = task.Exception?.GetBaseException().Message ?? "not drawable";
                    }
                    catch (Exception e) { r.Note = e.Message; }
                }
                else
                {
                    try { go = ShipFactory.Instantiate(c.Model, c.Prop, transform); }
                    catch (Exception e) { r.Note = e.Message; }
                }
                if (go == null) { r.Flags.Add("NOT_BUILT"); continue; }
                r.Built = true;
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                yield return null; // let Start() of the flutter / flag components run once
                try
                {
                    if (c.Ocean) CheckOcean(go, r); else { CheckShip(go, c, r); CheckHullDrawn(go, r); }
                    if (c.Render)
                    {
                        Shoot(go, Path.Combine(_out, c.Name + "_side.png"), false);
                        Shoot(go, Path.Combine(_out, c.Name + "_q.png"), true);
                    }
                }
                catch (Exception e) { r.Flags.Add("AUDIT_ERROR " + e.Message); }
                Destroy(go);
                if (++n % 10 == 0) { WriteReport(false); yield return null; }
            }
            WriteReport(true);
            Debug.Log($"[OpenVCO] ship audit done: {_results.Count} cases, {_results.Count(x => x.Flags.Count > 0)} flagged");
        }

        static bool IsEffect(Renderer rr)
        {
            string n = rr.gameObject.name;
            return n.StartsWith("seafoam") || rr.GetComponent<NightGlow>() != null || rr is ParticleSystemRenderer;
        }

        static string Short(Transform t) => t.name.Length > 40 ? t.name.Substring(0, 40) : t.name;

        void CheckShip(GameObject go, Case c, Result r)
        {
            var info = go.GetComponent<ShipModel>();
            var root = go.transform;
            var ini = ShipIni(c.Model);
            var mastSections = new List<string>();
            if (ini != null)
                foreach (IniSection s in ini.Sections)
                    if (VcoIni.I(s, "MODELTYPE", 8) == 2 && !string.IsNullOrWhiteSpace(s.Get("POINT"))) mastSections.Add(s.Name);
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            r.Renderers = renderers.Length;
            var hullR = renderers.FirstOrDefault(x => x.transform.parent == root && x.GetComponent<ShipModel>() == null && x.name.Contains(":") && !x.name.StartsWith("sails"));
            Transform hullT = hullR != null ? hullR.transform : null;
            string hullMesh = MeshOf(hullR)?.name;
            r.HullCount = hullMesh == null ? 0 : renderers.Count(x => MeshOf(x)?.name == hullMesh);
            if (r.HullCount > 1) r.Flags.Add("DUPLICATE_HULL x" + r.HullCount);
            var masts = hullT == null ? new List<Transform>() : hullT.Cast<Transform>().Where(t => mastSections.Any(m => t.name.StartsWith(m + ":", StringComparison.OrdinalIgnoreCase))).ToList();
            r.MastsBuilt = masts.Count;
            r.Yards = masts.Sum(m => m.Cast<Transform>().Count(y => y.GetComponent<Renderer>() != null));
            r.MastsExpected = ExpectedMasts(c.Model, c);
            if (r.MastsBuilt < r.MastsExpected) r.Flags.Add($"MISSING_MAST {r.MastsBuilt}/{r.MastsExpected}");
            if (r.MastsBuilt > r.MastsExpected) r.Flags.Add($"EXTRA_MAST {r.MastsBuilt}/{r.MastsExpected}");
            var mastMeshes = masts.Select(m => MeshOf(m.GetComponent<Renderer>())?.name).ToList();
            if (mastMeshes.Count != mastMeshes.Distinct().Count()) r.Flags.Add("DUPLICATE_MAST " + string.Join(",", mastMeshes));
            r.Sails = root.Find("sails") != null;
            r.Rigging = root.Find("rigging") != null;
            r.Vants = root.Find("vants") != null;
            int sailTex = c.Prop("S/SailTex") ?? 2900000;
            // sails hang between the masts' sail* labels (the login rig 2211400 has its sails in the mesh, no labels)
            if (sailTex > 0 && !r.Sails && masts.Any(m => HasSailLabels(c.Model, MeshOf(m.GetComponent<Renderer>())?.name))) r.Flags.Add("NO_SAILS");
            if ((r.Rigging || r.Vants) && r.MastsBuilt == 0) r.Flags.Add("RIGGING_WITHOUT_MASTS");
            // parts far outside the hull (floating ladders, stray yards)
            var hb = info != null ? info.Bounds : new Bounds(Vector3.zero, Vector3.one * 10);
            float len = hb.size.z;
            // the rig may reach a beam's width past either side (yards), 40 % of the length past the stem or stern
            // (bowsprit, jib booms, spanker boom) and 1.6 lengths over the hull; past that a part is floating
            float sideReach = hb.size.x + 4f, endReach = len * 0.4f + 6f;
            var allowed = new Bounds();
            allowed.SetMinMax(new Vector3(hb.min.x - sideReach, hb.min.y - 3f, hb.min.z - endReach),
                new Vector3(hb.max.x + sideReach, hb.max.y + Mathf.Max(25f, len * 1.6f), hb.max.z + endReach));
            foreach (var rr in renderers)
            {
                if (IsEffect(rr)) continue;
                var mesh = MeshOf(rr);
                if (mesh == null || !mesh.isReadable) continue;
                var toRoot = root.worldToLocalMatrix * rr.transform.localToWorldMatrix;
                var v = mesh.vertices;
                int outside = 0; Vector3 worst = Vector3.zero; float worstD = 0f;
                foreach (var p in v)
                {
                    var q = toRoot.MultiplyPoint3x4(p);
                    if (allowed.Contains(q)) continue;
                    outside++;
                    float d = Mathf.Sqrt(allowed.SqrDistance(q));
                    if (d > worstD) { worstD = d; worst = q; }
                }
                if (outside > 0 && worstD > 2f)
                    r.Flags.Add($"FAR_PART {Short(rr.transform)} {outside}/{v.Length} verts, {worstD:0.0} m out at ({worst.x:0},{worst.y:0},{worst.z:0})");
                // untextured (white) materials
                foreach (var m in rr.sharedMaterials)
                {
                    if (m == null) { r.Flags.Add("NULL_MATERIAL " + Short(rr.transform)); continue; }
                    if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") == null)
                        r.Flags.Add("UNTEXTURED " + Short(rr.transform) + " (" + m.name + ")");
                }
                // scale / rotation of parts
                var ls = rr.transform.lossyScale;
                float lo = Mathf.Min(ls.x, Mathf.Min(ls.y, ls.z)), hi = Mathf.Max(ls.x, Mathf.Max(ls.y, ls.z));
                if (lo < 0.5f || hi > 2f || hi / Mathf.Max(lo, 1e-4f) > 1.1f) r.Flags.Add($"ODD_SCALE {Short(rr.transform)} ({ls.x:0.00},{ls.y:0.00},{ls.z:0.00})");
            }
            foreach (var m in masts)
            {
                float tilt = Vector3.Angle(m.up, Vector3.up);
                if (tilt > 20f) r.Flags.Add($"MAST_TILT {Short(m)} {tilt:0} deg");
                var mb = MeshOf(m.GetComponent<Renderer>())?.bounds;
                if (mb.HasValue)
                {
                    var foot = root.InverseTransformPoint(m.TransformPoint(new Vector3(mb.Value.center.x, mb.Value.min.y, mb.Value.center.z)));
                    if (foot.y < hb.min.y - 1f || foot.y > hb.max.y + 2f) r.Flags.Add($"MAST_FOOT {Short(m)} at y {foot.y:0.0} (hull {hb.min.y:0.0}..{hb.max.y:0.0})");
                }
            }
            foreach (Transform t in root) r.Parts.Add(t.name);
            if (hullT != null) foreach (Transform t in hullT) r.Parts.Add("  " + t.name + (t.childCount > 0 ? " +" + t.childCount : ""));
        }

        static Mesh MeshOf(Renderer r)
        {
            if (r == null) return null;
            if (r is SkinnedMeshRenderer sk) return sk.sharedMesh;
            return r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
        }

        /// <summary>True when the mast model (by file name, in the ship's model folders) carries sail corner labels.</summary>
        static bool HasSailLabels(int model, string meshName)
        {
            if (string.IsNullOrEmpty(meshName)) return false;
            var ini = ShipIni(model);
            if (ini == null) return false;
            var loc = VcoAssets.Instance.Locator;
            foreach (IniSection s in ini.Sections)
            {
                string mp = s.Get("MODEL")?.Trim();
                if (string.IsNullOrEmpty(mp)) continue;
                string folder = loc.Find("MODELS/" + Path.GetDirectoryName(mp.Replace('\\', '/')));
                if (folder == null || !Directory.Exists(folder)) continue;
                string file = Directory.GetFiles(folder).FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(meshName, StringComparison.OrdinalIgnoreCase)
                    && Path.GetExtension(f).Equals(".gm", StringComparison.OrdinalIgnoreCase));
                if (file != null)
                    return OpenVCO.Formats.Models.GmModel.Load(file).Labels.Any(l => l.NodeName.StartsWith("sail", StringComparison.OrdinalIgnoreCase));
            }
            return false;
        }

        void CheckOcean(GameObject go, Result r)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            r.Renderers = renderers.Length;
            if (renderers.Length == 0) r.Flags.Add("NO_RENDERERS");
            foreach (var rr in renderers)
                foreach (var m in rr.sharedMaterials)
                    if (m != null && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") == null)
                        r.Flags.Add("UNTEXTURED " + Short(rr.transform) + " (" + m.name + ")");
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) if (t.GetComponent<Renderer>() != null) r.Parts.Add(t.name);
        }

        /// <summary>Renders the hull alone from the side and counts the pixels it covers: a hull whose material discards
        /// everything (alpha cut-out on a texture whose alpha is not opacity) is flagged HULL_NOT_DRAWN.</summary>
        void CheckHullDrawn(GameObject go, Result r)
        {
            var root = go.transform;
            var all = go.GetComponentsInChildren<Renderer>(true);
            var hull = all.FirstOrDefault(x => x.transform.parent == root && x.name.Contains(":") && !x.name.StartsWith("sails"));
            if (hull == null) return;
            var was = all.Select(x => x.enabled).ToArray();
            foreach (var x in all) x.enabled = x == hull;
            try
            {
                Shoot(go, null, false);
                var px = _read.GetPixels32();
                var bg = (Color32)_cam.backgroundColor;
                int covered = 0;
                foreach (var p in px) if (Mathf.Abs(p.r - bg.r) + Mathf.Abs(p.g - bg.g) + Mathf.Abs(p.b - bg.b) > 24) covered++;
                float share = covered / (float)px.Length;
                if (share < 0.01f) r.Flags.Add($"HULL_NOT_DRAWN {Short(hull.transform)} covers {share * 100f:0.00}% of a side view");
            }
            finally { for (int i = 0; i < all.Length; i++) all[i].enabled = was[i]; }
        }

        void Shoot(GameObject go, string path, bool quarter)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled && !IsEffect(x)).ToArray();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var x in rs) b.Encapsulate(x.bounds);
            var dir = quarter ? new Vector3(0.75f, 0.4f, 0.85f).normalized : new Vector3(1f, 0.08f, 0f).normalized;
            float radius = b.extents.magnitude;
            float dist = radius / Mathf.Sin(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.85f;
            _cam.transform.position = b.center + dir * dist;
            _cam.transform.LookAt(b.center);
            _cam.farClipPlane = dist + radius * 2f + 10f;
            _cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _read.Apply(false);
            RenderTexture.active = prev;
            if (path != null) File.WriteAllBytes(path, _read.EncodeToPNG());
        }

        static string Esc(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (ch == '\\' || ch == '"') sb.Append('\\').Append(ch);
                else if (ch < ' ') sb.Append(' ');
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        void WriteReport(bool done)
        {
            var sb = new StringBuilder("[\n");
            var tx = new StringBuilder();
            for (int i = 0; i < _results.Count; i++)
            {
                var r = _results[i];
                sb.Append("  {\"name\":\"").Append(Esc(r.Name)).Append("\",\"model\":").Append(r.Model)
                  .Append(",\"built\":").Append(r.Built ? "true" : "false")
                  .Append(",\"masts\":").Append(r.MastsBuilt).Append(",\"mastsExpected\":").Append(r.MastsExpected)
                  .Append(",\"yards\":").Append(r.Yards).Append(",\"hulls\":").Append(r.HullCount)
                  .Append(",\"sails\":").Append(r.Sails ? "true" : "false").Append(",\"rigging\":").Append(r.Rigging ? "true" : "false")
                  .Append(",\"vants\":").Append(r.Vants ? "true" : "false").Append(",\"renderers\":").Append(r.Renderers)
                  .Append(",\"note\":\"").Append(Esc(r.Note)).Append("\",\"flags\":[")
                  .Append(string.Join(",", r.Flags.Select(f => "\"" + Esc(f) + "\""))).Append("],\"parts\":[")
                  .Append(string.Join(",", r.Parts.Select(f => "\"" + Esc(f) + "\""))).Append("]}")
                  .Append(i + 1 < _results.Count ? ",\n" : "\n");
                tx.Append(r.Name).Append(": masts ").Append(r.MastsBuilt).Append('/').Append(r.MastsExpected).Append(" yards ").Append(r.Yards)
                  .Append(r.Sails ? " sails" : "").Append(r.Rigging ? " ropes" : "").Append(r.Vants ? " vants" : "")
                  .Append(r.Flags.Count == 0 ? " OK" : " | " + string.Join(" | ", r.Flags)).Append(r.Note.Length > 0 ? " (" + r.Note + ")" : "").Append('\n');
            }
            sb.Append("]\n");
            File.WriteAllText(Path.Combine(_out, "report.json"), sb.ToString());
            File.WriteAllText(Path.Combine(_out, "report.txt"), tx.ToString());
            if (done) File.WriteAllText(Path.Combine(_out, "done.txt"), _results.Count + " cases, " + _results.Count(x => x.Flags.Count > 0) + " flagged\n");
        }
    }
}
