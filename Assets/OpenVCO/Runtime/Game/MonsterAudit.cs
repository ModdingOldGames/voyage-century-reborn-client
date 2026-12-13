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
    /// Creature / NPC model audit: builds every 0.70 creature (ini/objects/33*.ini: monsters, bosses, treasure guardians,
    /// instance mobs, pets, NPC creatures), each texture variant of its TPnADJUST (CapColor / TexColor) and any extra model
    /// ids asked for (the server's NPC models), through the real actor path (ActorFactory.GetAsync + Instantiate, as
    /// EntityView does), poses it in its idle clip and renders a side and a three-quarter front view, twice: once with the
    /// alpha rule before ActorFactory.TechniqueAlpha ("before", ActorFactory.LegacyAlpha) and once with the current one
    /// ("after"). Started in the Editor by Temp/openvco-agent/monsteraudit.txt (lines "out=&lt;dir&gt;", "only=&lt;id,id&gt;",
    /// "extra=&lt;id,id&gt;", "passes=before,after") before entering play mode, or by "-monsterAudit [dir]".
    /// Writes &lt;dir&gt;/&lt;pass&gt;/&lt;case&gt;_side.png, _q.png, &lt;pass&gt;/report.json, report.txt, then done.txt.
    /// Flags: MOSTLY_TRANSPARENT (a part keeps under half of the pixels it covers when drawn opaque), UNTEXTURED,
    /// MISSING_FILE, SCALE (drawn height against the ini HEIGHT), FACING (the s_head label off the +Z front), DETACHED
    /// (a part's posed bounds apart from the rest), EXPLODED (posed far larger than the bind pose), NO_IDLE (bind pose /
    /// T-pose), NO_RUN / NO_ATTACK / NO_HIT / NO_DIE (the clips EntityView asks for), LABEL_LOW / LABEL_HIGH (name plate
    /// at HEIGHT + 0.15 against the drawn top), FLOATING / SUNK (lowest posed vertex against the ground at y 0).
    /// </summary>
    public sealed class MonsterAudit : MonoBehaviour
    {
        const int Layer = 31;
        static string RequestFile => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "monsteraudit.txt");
        static readonly string[] Args = Environment.GetCommandLineArgs();

        public static bool Requested =>
            Array.Exists(Args, a => string.Equals(a, "-monsterAudit", StringComparison.OrdinalIgnoreCase))
            || (Application.isEditor && File.Exists(RequestFile));

        sealed class Case
        {
            public string Name;
            public int Model;
            public Dictionary<string, int> Props = new Dictionary<string, int>();
        }

        sealed class Result
        {
            public string Name, Note = "", Clips = "", Textures = "";
            public int Model, Renderers;
            public float IniHeight, IniRadius, Top, Bottom, Length, Width, Label, Coverage = 1f;
            public bool Built;
            public List<string> Flags = new List<string>();
        }

        string _out;
        HashSet<int> _only;
        readonly List<int> _extra = new List<int>();
        string[] _passes = { "before", "after" };
        Camera _cam;
        RenderTexture _rt;
        Texture2D _read;
        GameObject _ground;
        readonly Dictionary<Material, Material> _opaque = new Dictionary<Material, Material>();

        void Start()
        {
            string req = null;
            if (Application.isEditor && File.Exists(RequestFile))
            {
                try { req = File.ReadAllText(RequestFile); File.Delete(RequestFile); } catch (IOException) { }
            }
            int ai = Array.FindIndex(Args, a => string.Equals(a, "-monsterAudit", StringComparison.OrdinalIgnoreCase));
            if (ai >= 0 && ai + 1 < Args.Length && !Args[ai + 1].StartsWith("-")) _out = Args[ai + 1];
            foreach (string line in (req ?? "").Split('\n'))
            {
                string l = line.Trim();
                if (l.StartsWith("out=")) _out = l.Substring(4).Trim();
                else if (l.StartsWith("only=")) _only = new HashSet<int>(Ids(l.Substring(5)));
                else if (l.StartsWith("extra=")) _extra.AddRange(Ids(l.Substring(6)));
                else if (l.StartsWith("passes=")) _passes = l.Substring(7).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            }
            if (string.IsNullOrEmpty(_out)) _out = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "monster-audit");
            Directory.CreateDirectory(_out);
            StartCoroutine(Run());
        }

        static IEnumerable<int> Ids(string s) => s.Split(',').Select(x => int.TryParse(x.Trim(), out int v) ? v : 0).Where(v => v != 0);

        void SetupStage()
        {
            var cg = new GameObject("monster audit camera");
            cg.transform.SetParent(transform, false);
            _cam = cg.AddComponent<Camera>();
            _cam.cullingMask = 1 << Layer;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.62f, 0.72f, 0.82f);
            _cam.fieldOfView = 30f;
            _cam.nearClipPlane = 0.05f;
            _cam.enabled = false;
            _rt = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _cam.targetTexture = _rt;
            _read = new Texture2D(640, 480, TextureFormat.RGB24, false);
            var lg = new GameObject("monster audit sun");
            lg.transform.SetParent(transform, false);
            lg.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            var light = lg.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = 1 << Layer;
            light.intensity = 1.1f;
            // ground at y 0 (a sunk model is cut by it, a floating one hangs over it)
            _ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(_ground.GetComponent<Collider>());
            _ground.name = "monster audit ground";
            _ground.transform.SetParent(transform, false);
            _ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _ground.layer = Layer;
            var gm = new Material(VcoAssets.Instance.ActorMaterial(null)) { name = "audit ground" };
            if (gm.HasProperty("_BaseColor")) gm.SetColor("_BaseColor", new Color(0.55f, 0.5f, 0.42f));
            _ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
        }

        List<Case> Cases()
        {
            var list = new List<Case>();
            var loc = VcoAssets.Instance.Locator;
            string dir = loc.Find("ini/objects");
            var ids = Directory.GetFiles(dir, "33*.ini")
                .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out int v) ? v : 0)
                .Where(v => v >= 3300000 && v < 3400000).OrderBy(v => v).ToList();
            foreach (int e in _extra) if (!ids.Contains(e)) ids.Add(e);
            foreach (int id in ids)
            {
                list.Add(new Case { Name = id.ToString(CultureInfo.InvariantCulture), Model = id });
                var ini = VcoIni.Load("ini/objects/" + id + ".ini");
                if (ini == null) continue;
                var adjusts = new List<string>();
                foreach (IniSection s in ini.Sections)
                    for (int i = 1; i <= 3; i++)
                    {
                        string a = s.Get("TP" + i + "ADJUST")?.Trim();
                        if (!string.IsNullOrEmpty(a) && (s.Get("TEX" + i) ?? "").Contains("%d") && !adjusts.Contains(a)) adjusts.Add(a);
                    }
                foreach (string a in adjusts)
                    for (int v = 1; v <= 14; v++)
                        list.Add(new Case { Name = id + "_" + a.Replace("/", "") + v, Model = id, Props = new Dictionary<string, int> { [a] = v } });
            }
            if (_only != null) list = list.Where(c => _only.Contains(c.Model)).ToList();
            return list;
        }

        IEnumerator Run()
        {
            yield return null;
            var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture; // flags read 0.25, not 0,25
            SetupStage();
            List<Case> cases;
            try { cases = Cases(); }
            catch (Exception e) { Debug.LogError("[OpenVCO] monster audit: " + e); File.WriteAllText(Path.Combine(_out, "done.txt"), "error " + e.Message); yield break; }
            Debug.Log($"[OpenVCO] monster audit: {cases.Count} cases x {_passes.Length} passes -> {_out}");
            var summary = new StringBuilder();
            foreach (string pass in _passes)
            {
                string dir = Path.Combine(_out, pass);
                Directory.CreateDirectory(dir);
                ActorFactory.LegacyAlpha = pass == "before";
                var factory = new ActorFactory(VcoAssets.Instance);
                var results = new List<Result>();
                foreach (var c in cases)
                {
                    var r = new Result { Name = c.Name, Model = c.Model };
                    var task = factory.GetAsync(c.Model, c.Props);
                    while (!task.IsCompleted) yield return null;
                    ActorFactory.ActorData data = null;
                    if (task.Exception != null) r.Note = task.Exception.GetBaseException().Message;
                    else data = task.Result;
                    if (data == null || !data.Drawable)
                    {
                        if (c.Props.Count > 0) continue; // a variant value the ini has no texture for
                        r.Flags.Add("NOT_BUILT");
                        if (data != null) r.Note = string.Join("; ", data.Recipe.Notes);
                        results.Add(r);
                        continue;
                    }
                    // a variant is kept only when it draws other textures than the plain model
                    string texKey = string.Join(",", data.Parts.SelectMany(p => p.Materials).Select(m => m != null ? m.name : "-"));
                    if (c.Props.Count > 0 && results.Any(x => x.Model == c.Model && x.Textures == texKey)) continue;
                    r.Textures = texKey;
                    results.Add(r);
                    r.Built = true;
                    r.IniHeight = data.Recipe.Height;
                    r.IniRadius = data.Recipe.Radius;
                    // "[Cap]: no value for Hat": an optional slot (a hat item) the creature is not given, as on the server
                    foreach (string n in data.Recipe.Notes)
                        if (n.Contains("no value for")) r.Note += (r.Note.Length > 0 ? "; " : "") + n; else r.Flags.Add("MISSING_FILE " + n);
                    GameObject go = null;
                    try
                    {
                        go = factory.Instantiate(data, transform);
                        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                    }
                    catch (Exception e) { r.Flags.Add("INSTANTIATE " + e.Message); }
                    if (go == null) continue;
                    var anim = go.GetComponent<ActorAnimator>();
                    var points = ActorPoints.Attach(go, data);
                    string idle = null;
                    if (anim != null)
                    {
                        idle = anim.Play(true, "standing0", "wait0", "stand0");
                        Clips(anim, data, r);
                        if (idle == null) r.Flags.Add("NO_IDLE (bind / T-pose)");
                    }
                    else if (data.Skeleton == null && data.Recipe.HasSkeleton) r.Flags.Add("NO_SKELETON");
                    for (int f = 0; f < 3; f++) yield return null; // the animator poses the bones in LateUpdate
                    try
                    {
                        Check(go, data, points, r);
                        Shoot(go, Path.Combine(dir, c.Name + "_side.png"), false, true);
                        Shoot(go, Path.Combine(dir, c.Name + "_q.png"), true, true);
                    }
                    catch (Exception e) { r.Flags.Add("AUDIT_ERROR " + e.Message); }
                    Destroy(go);
                    if (results.Count % 10 == 0) { WriteReport(dir, results, false); yield return null; }
                }
                WriteReport(dir, results, true);
                summary.Append(pass).Append(": ").Append(results.Count).Append(" cases, ").Append(results.Count(x => x.Flags.Count > 0)).Append(" flagged\n");
                foreach (var g in results.SelectMany(x => x.Flags.Select(f => f.Split(' ')[0]).Distinct()).GroupBy(x => x).OrderBy(g => g.Key))
                    summary.Append("  ").Append(g.Key).Append(' ').Append(g.Count()).Append('\n');
            }
            ActorFactory.LegacyAlpha = false;
            System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            File.WriteAllText(Path.Combine(_out, "done.txt"), summary.ToString());
            Debug.Log("[OpenVCO] monster audit done:\n" + summary);
        }

        static void Clips(ActorAnimator anim, ActorFactory.ActorData data, Result r)
        {
            var names = data.Skeleton?.Clips?.Clips?.Select(k => k.Name).ToList() ?? new List<string>();
            r.Clips = string.Join(" ", names);
            bool Has(params string[] n) => n.Any(x => !string.IsNullOrEmpty(x) && anim.HasClip(x));
            // EntityView's run / walk fallbacks (swimming0 for the sea creatures)
            if (!Has("running0", "walking0", "swimming0")) r.Flags.Add("NO_RUN");
            if (!Has(ActGroup.ClipForCode("307", 0), ActGroup.ClipForCode("308", 0), "attack0_1", "attacking0", "attack0_2")) r.Flags.Add("NO_ATTACK");
            if (!Has(ActGroup.ClipForCode("304", 0), "wound0", "injured0")) r.Flags.Add("NO_HIT");
            if (!Has(ActGroup.ClipForCode("403", 0), "die0", ActGroup.ClipForCode("101", 0), "death0")) r.Flags.Add("NO_DIE");
        }

        /// <summary>World positions of a renderer's vertices in the current pose (skinned by hand: bones x bindposes).</summary>
        static List<Vector3> Posed(Renderer rr)
        {
            var list = new List<Vector3>();
            if (rr is SkinnedMeshRenderer sk && sk.sharedMesh != null)
            {
                var mesh = sk.sharedMesh;
                var v = mesh.vertices;
                var used = Used(mesh);
                var w = mesh.boneWeights;
                var bp = mesh.bindposes;
                var bones = sk.bones;
                var m = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++) m[b] = bones[b].localToWorldMatrix * (b < bp.Length ? bp[b] : Matrix4x4.identity);
                for (int i = 0; i < v.Length; i++)
                {
                    if (!used[i]) continue;
                    if (i >= w.Length) { list.Add(sk.transform.TransformPoint(v[i])); continue; }
                    var bw = w[i];
                    Vector3 p = m[bw.boneIndex0].MultiplyPoint3x4(v[i]) * bw.weight0;
                    if (bw.weight1 > 0f) p += m[bw.boneIndex1].MultiplyPoint3x4(v[i]) * bw.weight1;
                    float sum = bw.weight0 + bw.weight1;
                    list.Add(sum > 0f ? p / sum : p);
                }
            }
            else if (rr.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            {
                var v = mf.sharedMesh.vertices;
                var used = Used(mf.sharedMesh);
                for (int i = 0; i < v.Length; i++) if (used[i]) list.Add(rr.transform.TransformPoint(v[i]));
            }
            return list;
        }

        /// <summary>Vertices some triangle uses (GM buffers carry unreferenced ones: 3205139, the honey bee, has some
        /// 2 m under its body).</summary>
        static bool[] Used(Mesh mesh)
        {
            var used = new bool[mesh.vertexCount];
            foreach (int i in mesh.triangles) used[i] = true;
            return used;
        }

        static Bounds BoundsOf(List<Vector3> pts)
        {
            var b = new Bounds(pts.Count > 0 ? pts[0] : Vector3.zero, Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            return b;
        }

        static float Gap(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        void Check(GameObject go, ActorFactory.ActorData data, ActorPoints points, Result r)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled).ToArray();
            r.Renderers = rs.Length;
            var posed = rs.Select(Posed).ToList();
            var all = posed.SelectMany(x => x).ToList();
            if (all.Count == 0) { r.Flags.Add("NO_VERTICES"); return; }
            var b = BoundsOf(all);
            r.Top = b.max.y; r.Bottom = b.min.y; r.Length = b.size.z; r.Width = b.size.x;
            float h = Mathf.Max(b.size.y, 0.05f);
            // bind pose size (raw mesh bounds) against the posed size: a broken skin flies apart
            var bind = new Bounds();
            bool first = true;
            foreach (var rr in rs)
            {
                var mesh = rr is SkinnedMeshRenderer s ? s.sharedMesh : rr.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                if (first) { bind = mesh.bounds; first = false; } else bind.Encapsulate(mesh.bounds);
            }
            if (!first && b.size.magnitude > 3f * Mathf.Max(bind.size.magnitude, 0.1f)) r.Flags.Add($"EXPLODED posed {b.size.magnitude:0.0} m vs bind {bind.size.magnitude:0.0} m");
            // untextured materials
            foreach (var rr in rs)
                foreach (var m in rr.sharedMaterials)
                {
                    if (m == null) r.Flags.Add("NULL_MATERIAL " + rr.name);
                    else if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") == null) r.Flags.Add("UNTEXTURED " + rr.name + " (" + m.name + ")");
                }
            // scale against the ini HEIGHT (the name plate / pick height of the 0.70 ini)
            if (r.IniHeight > 0.2f)
            {
                float ratio = b.max.y / r.IniHeight;
                if (ratio > 3f || ratio < 0.33f) r.Flags.Add($"SCALE drawn top {b.max.y:0.00} m vs ini HEIGHT {r.IniHeight:0.00}");
            }
            // name plate (EntityView: HEIGHT + 0.15, 1.8 without one)
            r.Label = (r.IniHeight > 0.2f ? r.IniHeight : 1.8f) + 0.15f;
            if (r.Label < b.max.y * 0.6f) r.Flags.Add($"LABEL_LOW plate {r.Label:0.00} m in a body {b.max.y:0.00} m tall");
            else if (r.Label > b.max.y + Mathf.Max(1.2f, b.max.y)) r.Flags.Add($"LABEL_HIGH plate {r.Label:0.00} m over a body {b.max.y:0.00} m tall");
            // ground
            if (b.min.y > 0.12f + 0.05f * h) r.Flags.Add($"FLOATING lowest point {b.min.y:0.00} m over the ground");
            else if (b.min.y < -0.12f - 0.1f * h) r.Flags.Add($"SUNK lowest point {b.min.y:0.00} m under the ground");
            // facing: the head label should lead towards +Z on a long body
            // (long bodies only: on an upright one a held weapon moves the bounds' centre off the head)
            if (b.size.z > 1.5f * h && points != null && (points.TryWorld("s_head", out var head) || points.TryWorld("Bip01 Head", out head)))
            {
                var off = new Vector2(head.x - b.center.x, head.z - b.center.z);
                float len = Mathf.Max(b.size.x, b.size.z);
                if (off.magnitude > 0.2f * len && len > 0.3f)
                {
                    float ang = Mathf.Atan2(off.x, off.y) * Mathf.Rad2Deg;
                    if (Mathf.Abs(ang) > 50f) r.Flags.Add($"FACING head at {ang:0} deg from +Z");
                }
            }
            // detached parts
            if (rs.Length > 1)
                for (int i = 0; i < rs.Length; i++)
                {
                    if (posed[i].Count == 0) continue;
                    var others = posed.Where((p, j) => j != i && p.Count > 0).SelectMany(p => p).ToList();
                    if (others.Count == 0) continue;
                    float gap = Gap(BoundsOf(posed[i]), BoundsOf(others));
                    if (gap > 0.25f + 0.05f * h) r.Flags.Add($"DETACHED {rs[i].name} {gap:0.00} m from the rest");
                }
            // coverage: each part drawn as built against drawn opaque
            float covAll = 0f, covAllOpaque = 0f;
            var was = rs.Select(x => x.enabled).ToArray();
            try
            {
                Frame(rs, false);
                _ground.SetActive(false);
                foreach (var rr in rs) rr.enabled = true;
                covAll = Coverage();
                var mats = rs.Select(x => x.sharedMaterials).ToArray();
                for (int i = 0; i < rs.Length; i++) rs[i].sharedMaterials = mats[i].Select(Opaque).ToArray();
                covAllOpaque = Coverage();
                for (int i = 0; i < rs.Length; i++) rs[i].sharedMaterials = mats[i];
                for (int i = 0; i < rs.Length; i++)
                {
                    for (int j = 0; j < rs.Length; j++) rs[j].enabled = j == i;
                    float n = Coverage();
                    rs[i].sharedMaterials = mats[i].Select(Opaque).ToArray();
                    float o = Coverage();
                    rs[i].sharedMaterials = mats[i];
                    if (o > 0.002f && n < 0.5f * o)
                        r.Flags.Add($"MOSTLY_TRANSPARENT {rs[i].name} {n / o * 100f:0}% drawn ({string.Join(",", mats[i].Where(m => m != null).Select(m => m.name))})");
                }
            }
            finally
            {
                for (int i = 0; i < rs.Length; i++) rs[i].enabled = was[i];
                _ground.SetActive(true);
            }
            r.Coverage = covAllOpaque > 0f ? covAll / covAllOpaque : 1f;
        }

        Material Opaque(Material m)
        {
            if (m == null) return null;
            if (_opaque.TryGetValue(m, out var o)) return o;
            o = new Material(m) { name = m.name + " (opaque)" };
            o.SetFloat("_Cutoff", 0f);
            _opaque[m] = o;
            return o;
        }

        Bounds _frame;

        void Frame(Renderer[] rs, bool quarter)
        {
            var pts = rs.SelectMany(Posed).ToList();
            var b = BoundsOf(pts);
            b.Encapsulate(new Vector3(b.center.x, 0f, b.center.z));
            _frame = b;
            var dir = quarter ? new Vector3(0.75f, 0.4f, 0.85f).normalized : new Vector3(1f, 0.08f, 0f).normalized;
            float radius = Mathf.Max(b.extents.magnitude, 0.2f);
            float dist = radius / Mathf.Sin(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.9f;
            _cam.transform.position = b.center + dir * dist;
            _cam.transform.LookAt(b.center);
            _cam.farClipPlane = dist + radius * 2f + 10f;
            _ground.transform.position = new Vector3(b.center.x, 0f, b.center.z);
            _ground.transform.localScale = Vector3.one * radius * 3f;
        }

        float Coverage()
        {
            _cam.Render();
            Read();
            var px = _read.GetPixels32();
            var bg = (Color32)_cam.backgroundColor;
            int covered = 0;
            foreach (var p in px) if (Mathf.Abs(p.r - bg.r) + Mathf.Abs(p.g - bg.g) + Mathf.Abs(p.b - bg.b) > 24) covered++;
            return covered / (float)px.Length;
        }

        void Read()
        {
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _read.Apply(false);
            RenderTexture.active = prev;
        }

        void Shoot(GameObject go, string path, bool quarter, bool ground)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled).ToArray();
            if (rs.Length == 0) return;
            Frame(rs, quarter);
            _ground.SetActive(ground);
            _cam.Render();
            Read();
            File.WriteAllBytes(path, _read.EncodeToPNG());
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

        static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static void WriteReport(string dir, List<Result> results, bool done)
        {
            var sb = new StringBuilder("[\n");
            var tx = new StringBuilder();
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                sb.Append("  {\"name\":\"").Append(Esc(r.Name)).Append("\",\"model\":").Append(r.Model)
                  .Append(",\"built\":").Append(r.Built ? "true" : "false").Append(",\"renderers\":").Append(r.Renderers)
                  .Append(",\"iniHeight\":").Append(F(r.IniHeight)).Append(",\"iniRadius\":").Append(F(r.IniRadius))
                  .Append(",\"top\":").Append(F(r.Top)).Append(",\"bottom\":").Append(F(r.Bottom))
                  .Append(",\"length\":").Append(F(r.Length)).Append(",\"width\":").Append(F(r.Width))
                  .Append(",\"label\":").Append(F(r.Label)).Append(",\"coverage\":").Append(F(r.Coverage))
                  .Append(",\"textures\":\"").Append(Esc(r.Textures)).Append("\",\"clips\":\"").Append(Esc(r.Clips))
                  .Append("\",\"note\":\"").Append(Esc(r.Note)).Append("\",\"flags\":[")
                  .Append(string.Join(",", r.Flags.Select(f => "\"" + Esc(f) + "\""))).Append("]}")
                  .Append(i + 1 < results.Count ? ",\n" : "\n");
                tx.Append(r.Name).Append(": top ").Append(F(r.Top)).Append(" m, ini HEIGHT ").Append(F(r.IniHeight))
                  .Append(", coverage ").Append((r.Coverage * 100f).ToString("0", CultureInfo.InvariantCulture)).Append('%')
                  .Append(r.Flags.Count == 0 ? " OK" : " | " + string.Join(" | ", r.Flags)).Append(r.Note.Length > 0 ? " (" + r.Note + ")" : "").Append('\n');
            }
            sb.Append("]\n");
            File.WriteAllText(Path.Combine(dir, "report.json"), sb.ToString());
            File.WriteAllText(Path.Combine(dir, "report.txt"), tx.ToString());
        }
    }
}
