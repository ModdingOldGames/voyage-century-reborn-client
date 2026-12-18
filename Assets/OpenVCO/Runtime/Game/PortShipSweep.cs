using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenVCO.Formats.Scenes;
using OpenVCO.Rendering;
using OpenVCO.World;
using OpenVCO.World.Town;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// Berth sweep for <see cref="PortShip"/>: measures every player hull (<see cref="PortShipBerths.PlayerShips"/>) and the
    /// 0.70 characters, then builds each listed port / city scene through the real <see cref="SceneBuilder"/>, gives every
    /// scene mesh a collider and searches (or, with mode=check, checks) the berth: a spot in the water where the envelope of
    /// all player hulls - every model's drawn parts (hull, masts, yards, sails, flags) in ship space, at
    /// <see cref="PortShipBerths.Scale"/> - clears every scene mesh by a margin (piers, quays, scenery ships, rocks,
    /// buildings, terrain, the seabed under the keel), with no land over any part of its footprint, some distance off the
    /// shore in front of the town. When the preferred band off the shore has no room the search moves further out. The
    /// largest and the smallest real hull are then checked at the berth too, and a top view and a view from the shore are
    /// rendered. Started in the Editor by Temp/openvco-agent/portshipsweep.txt before play mode (lines "out=dir",
    /// "scenes=id,id,..", "mode=search|check", "write=1" rewrites PortShipBerths' generated rows) or "-portShipSweep".
    /// Writes measure.txt, report.txt, rows.txt and pictures, then done.txt (PASS / FAIL counts).
    /// </summary>
    public sealed class PortShipSweep : MonoBehaviour
    {
        static string RequestFile => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "portshipsweep.txt");
        static readonly string[] Args = Environment.GetCommandLineArgs();

        public static bool Requested =>
            Array.Exists(Args, a => string.Equals(a, "-portShipSweep", StringComparison.OrdinalIgnoreCase))
            || (Application.isEditor && File.Exists(RequestFile));

        /// <summary>Clearance round the hull envelope (m): sideways and at the ends, and under the keel.</summary>
        public static float SideMargin = 3f, KeelMargin = 1f;
        /// <summary>Roll the rig may sway through in a harbour (deg) - widens the envelope with its height.</summary>
        public static float RollAllowance = 5f;
        /// <summary>Wanted open water between the shore and the hull's side (m).</summary>
        public static float WantedGap = 18f;
        const float Step = 3f;
        /// <summary>Extra clearance (m) the search asks for over the check, so a spot found at the edge still passes once rounded.</summary>
        const float SearchSlack = 1f;
        const int WaterLayer = 30, WalkLayer = 29;

        string _out;
        string _mode = "search";
        bool _write;
        readonly List<int> _scenes = new List<int>();
        Camera _cam;
        RenderTexture _rt;
        Texture2D _read;
        Material _waterMat;
        readonly StringBuilder _report = new StringBuilder();
        readonly List<string> _rows = new List<string>();
        int _pass, _fail;

        // measured
        Bounds _env;
        int _largest, _smallest;
        readonly Dictionary<int, Bounds> _shipBounds = new Dictionary<int, Bounds>();
        /// <summary>Envelopes of the hulls up to each <see cref="PortShipBerths.Classes"/> length (0: every hull).</summary>
        readonly List<(float Length, Bounds Env)> _classes = new List<(float, Bounds)>();

        void Start()
        {
            string req = null;
            if (Application.isEditor && File.Exists(RequestFile))
            {
                try { req = File.ReadAllText(RequestFile); File.Delete(RequestFile); } catch (IOException) { }
            }
            foreach (string line in (req ?? "").Split('\n'))
            {
                string l = line.Trim();
                if (l.StartsWith("out=")) _out = l.Substring(4).Trim();
                else if (l.StartsWith("mode=")) _mode = l.Substring(5).Trim();
                else if (l.StartsWith("write=")) _write = l.Substring(6).Trim() == "1";
                else if (l.StartsWith("scenes="))
                    foreach (string s in l.Substring(7).Split(','))
                        if (int.TryParse(s.Trim(), out int id)) _scenes.Add(id);
            }
            if (string.IsNullOrEmpty(_out)) _out = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "port-ship-sweep");
            Directory.CreateDirectory(_out);
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            yield return null;
            Setup();
            IEnumerator m = Measure();
            while (true)
            {
                bool next;
                try { next = m.MoveNext(); }
                catch (Exception e) { Finish("error measuring: " + e); yield break; }
                if (!next) break;
                yield return m.Current;
            }
            if (_scenes.Count == 0) _scenes.AddRange(PortShipBerths.Scenes);
            foreach (int id in _scenes)
            {
                IEnumerator s = Scene(id);
                while (true)
                {
                    bool next;
                    try { next = s.MoveNext(); }
                    catch (Exception e) { _fail++; Line($"{id}: FAIL error {e.Message}"); Debug.LogError("[OpenVCO] port ship sweep " + id + ": " + e); break; }
                    if (!next) break;
                    yield return s.Current;
                }
                foreach (var r in transform.Cast<Transform>().Where(t => t.name.StartsWith("Scene ")).ToList()) Destroy(r.gameObject);
                yield return null;
                yield return Resources.UnloadUnusedAssets();
            }
            File.WriteAllText(Path.Combine(_out, "rows.txt"), string.Join("\n", _rows) + "\n");
            if (_write && _mode == "search") WriteRows();
            Finish($"PASS {_pass} FAIL {_fail}");
        }

        void Finish(string summary)
        {
            _report.AppendLine(summary);
            File.WriteAllText(Path.Combine(_out, "report.txt"), _report.ToString());
            File.WriteAllText(Path.Combine(_out, "done.txt"), summary);
            Debug.Log("[OpenVCO] port ship sweep: " + summary + " -> " + _out);
        }

        void Line(string s)
        {
            _report.AppendLine(s);
            Debug.Log("[OpenVCO] port ship sweep: " + s);
        }

        void Setup()
        {
            var cg = new GameObject("sweep camera");
            cg.transform.SetParent(transform, false);
            _cam = cg.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.62f, 0.72f, 0.82f);
            _cam.nearClipPlane = 0.5f;
            _cam.farClipPlane = 4000f;
            _cam.enabled = false;
            _rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _cam.targetTexture = _rt;
            _read = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var lg = new GameObject("sweep sun");
            lg.transform.SetParent(transform, false);
            lg.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var light = lg.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            _waterMat = new Material(sh) { name = "sweep water" };
            _waterMat.SetColor("_BaseColor", new Color(0.16f, 0.36f, 0.52f));
        }

        static Func<string, int?> Props(int[] row) => n =>
        {
            switch (n)
            {
                case "S/MastFront": return row[1];
                case "S/MastMiddle": return row[2];
                case "S/MastBack": return row[3];
                case "S/SailTex": return 2900000;
                case "RatioSailHP": return 100;
                case "S/Level": return 0;
                default: return null;
            }
        };

        IEnumerator Measure()
        {
            var sb = new StringBuilder();
            sb.AppendLine("model  length beam height(top) draft deck  | drawn bounds min..max (ship space, m)");
            bool any = false;
            float maxLen = 0f, minLen = float.MaxValue;
            foreach (var row in PortShipBerths.PlayerShips)
            {
                GameObject go = null;
                try { go = ShipFactory.Instantiate(row[0], Props(row), transform); }
                catch (Exception e) { sb.AppendLine(row[0] + " NOT BUILT " + e.Message); }
                if (go == null) { sb.AppendLine(row[0] + " NOT BUILT"); continue; }
                yield return null;
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var info = go.GetComponent<ShipModel>();
                var b = PortShipBerths.ShipSpaceBounds(go);
                b = new Bounds(b.center * PortShipBerths.Scale, b.size * PortShipBerths.Scale);
                _shipBounds[row[0]] = b;
                if (!any) { _env = b; any = true; } else _env.Encapsulate(b);
                float len = b.size.z;
                if (len > maxLen) { maxLen = len; _largest = row[0]; }
                if (len < minLen) { minLen = len; _smallest = row[0]; }
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} {1,6:0.0} {2,5:0.0} {3,6:0.0} {4,5:0.0} {5,5:0.0} | {6} .. {7}",
                    row[0], info.Length, info.Beam, info.Height, -info.Bounds.min.y, info.Bounds.max.y, V(b.min), V(b.max)));
                Destroy(go);
            }
            foreach (float l in PortShipBerths.Classes)
            {
                bool f = false; var e = new Bounds();
                foreach (var b in _shipBounds.Values.Where(b => l <= 0f || b.size.z <= l)) { if (!f) { e = b; f = true; } else e.Encapsulate(b); }
                if (f) _classes.Add((l, e));
            }
            sb.AppendLine("envelope " + V(_env.min) + " .. " + V(_env.max) + " largest " + _largest + " smallest " + _smallest);
            // the characters: the two 0.70 player bodies as the game builds them
            foreach (int body in new[] { 3001001, 3001002 })
            {
                var task = ActorFactory.Instance.GetAsync(body, new Dictionary<string, int> { ["Face"] = body == 3001001 ? 3101001 : 3101002, ["Hair"] = ActorFactory.Instance.HairStyle(body == 3001001 ? 3101001 : 3101002, 0) });
                while (!task.IsCompleted) yield return null;
                if (task.Exception != null || task.Result == null || !task.Result.Drawable) { sb.AppendLine(body + " character not built: " + (task.Exception?.GetBaseException().Message ?? (task.Result == null ? "null" : string.Join("; ", task.Result.Recipe.Notes)))); continue; }
                var go = ActorFactory.Instance.Instantiate(task.Result, transform);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                yield return null;
                yield return null;
                // the posed vertices (baked skins), not the renderers' cached bounds
                Bounds cb = default; bool c0 = false;
                var baked = new Mesh();
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    Mesh mesh = null; Matrix4x4 m;
                    if (r is SkinnedMeshRenderer sk) { sk.BakeMesh(baked, true); mesh = baked; m = sk.transform.localToWorldMatrix; }
                    else if (r.TryGetComponent<MeshFilter>(out var mf)) { mesh = mf.sharedMesh; m = r.transform.localToWorldMatrix; }
                    else continue;
                    if (mesh == null || !mesh.isReadable) continue;
                    foreach (var v in mesh.vertices)
                    {
                        var p = m.MultiplyPoint3x4(v);
                        if (!c0) { cb = new Bounds(p, Vector3.zero); c0 = true; } else cb.Encapsulate(p);
                    }
                }
                Destroy(baked);
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "character {0}: height {1:0.00} m (feet {2:0.00}, top {3:0.00})", body, cb.size.y, cb.min.y, cb.max.y));
                Destroy(go);
            }
            File.WriteAllText(Path.Combine(_out, "measure.txt"), sb.ToString());
            _report.Append(sb);
        }

        static string V(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "({0:0.0},{1:0.0},{2:0.0})", v.x, v.y, v.z);

        // ---- one scene ----

        sealed class Grid
        {
            public int W, H;
            public float X0, Z0;
            public bool[] Land, Water, Walk;
            public float[] Dist, WalkDist, EyeY;
            public Vector3 Point(int i, float y) => new Vector3(X0 + (i % W) * Step, y, Z0 + (i / W) * Step);
        }

        IEnumerator Scene(int id)
        {
            string ini = VcoAssets.Instance.Locator.FindScene(id);
            if (ini == null) { Line($"{id}: SKIP no scene ini"); yield break; }
            var def = SceneDefinition.Load(ini);
            var build = SceneBuilder.BuildAsync(id);
            while (!build.IsCompleted) yield return null;
            var root = build.Result;
            if (root == null) { _fail++; Line($"{id}: FAIL scene not built"); yield break; }
            root.transform.SetParent(transform, true);
            // every drawn mesh collides; water meshes go on their own layer (water, not an obstacle)
            var water = new List<Renderer>();
            Bounds area = default; bool a0 = false;
            Vector3 walkSum = Vector3.zero; int walkN = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var r = mf.GetComponent<Renderer>();
                bool isWater = mf.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0 || mf.gameObject.layer == EnhancedWaterLayer;
                if (isWater)
                {
                    if (r != null) water.Add(r);
                    mf.gameObject.layer = WaterLayer;
                }
                if (mf.GetComponent<Collider>() == null)
                {
                    try { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh; }
                    catch (Exception) { continue; }
                }
            }
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                if (c.gameObject.layer == WaterLayer) continue;
                if (!a0) { area = c.bounds; a0 = true; } else area.Encapsulate(c.bounds);
                if (c.GetComponent<WalkSurface>() != null) { walkSum += c.bounds.center; walkN++; c.gameObject.layer = WalkLayer; }
            }
            Physics.SyncTransforms();
            bool sea = def.IsSea;
            float waterY = 0f;
            if (!sea)
            {
                if (water.Count == 0) { Line($"{id}: SKIP {def.Header?.Get("NAME")} no sea and no water mesh"); yield break; }
                // the largest water sheet's level
                var big = water.OrderByDescending(w => w.bounds.size.x * w.bounds.size.z).First();
                waterY = big.bounds.center.y;
                foreach (var w in water) if (w.GetComponent<MeshCollider>() == null) w.gameObject.AddComponent<MeshCollider>().sharedMesh = w.GetComponent<MeshFilter>().sharedMesh;
            }
            if (!a0) { _fail++; Line($"{id}: FAIL no colliders"); yield break; }
            Vector3 walkCentre = walkN > 0 ? walkSum / walkN : area.center;

            // grid of columns over the scene (at most 700 m round the walk centre)
            var g = new Grid();
            float half = 700f;
            float pad = sea ? 250f : 20f;
            float xmin = Mathf.Max(area.min.x, walkCentre.x - half) - pad, xmax = Mathf.Min(area.max.x, walkCentre.x + half) + pad;
            float zmin = Mathf.Max(area.min.z, walkCentre.z - half) - pad, zmax = Mathf.Min(area.max.z, walkCentre.z + half) + pad;
            g.X0 = xmin; g.Z0 = zmin;
            g.W = Mathf.CeilToInt((xmax - xmin) / Step) + 1; g.H = Mathf.CeilToInt((zmax - zmin) / Step) + 1;
            int n = g.W * g.H;
            g.Land = new bool[n]; g.Water = new bool[n]; g.Walk = new bool[n]; g.Dist = new float[n]; g.WalkDist = new float[n]; g.EyeY = new float[n];
            float top = area.max.y + 20f;
            int landMask = ~(1 << WaterLayer), waterMask = 1 << WaterLayer;
            for (int i = 0; i < n; i++)
            {
                var p = g.Point(i, top);
                if (Physics.Raycast(p, Vector3.down, out var hit, top - waterY + 400f, landMask, QueryTriggerInteraction.Ignore) && hit.point.y > waterY - 0.4f)
                {
                    g.Land[i] = true;
                    // walkable: the walk patch lies at the top surface here (the drawn ground mesh is usually a little
                    // over or under it; a roof or wall top over the patch is not)
                    g.Walk[i] = Physics.Raycast(p, Vector3.down, out var wh, top - waterY + 400f, 1 << WalkLayer, QueryTriggerInteraction.Ignore)
                        && wh.point.y > hit.point.y - 1.5f;
                    g.EyeY[i] = g.Walk[i] ? Mathf.Max(hit.point.y, wh.point.y) + 1.7f : -1e9f;
                }
                else g.Water[i] = sea || Physics.Raycast(p, Vector3.down, top - waterY + 2f, waterMask, QueryTriggerInteraction.Collide);
                if ((i & 8191) == 0) yield return null;
            }
            // land also wherever there is no water (city scenes: off the water sheet)
            for (int i = 0; i < n; i++) if (!g.Water[i]) g.Land[i] = true;
            Chamfer(g.Land, g.Dist, g.W, g.H);
            Chamfer(g.Walk, g.WalkDist, g.W, g.H);

            // the waterfront: walkable land next to the water (where the player stands and looks out)
            Vector3 front = Vector3.zero; int frontN = 0;
            for (int i = 0; i < n; i++)
            {
                if (!g.Walk[i]) continue;
                int x = i % g.W, z = i / g.W;
                bool near = false;
                for (int dz = -3; dz <= 3 && !near; dz++)
                    for (int dx = -3; dx <= 3 && !near; dx++)
                    {
                        int xx = x + dx, zz = z + dz;
                        if (xx >= 0 && zz >= 0 && xx < g.W && zz < g.H && g.Water[zz * g.W + xx]) near = true;
                    }
                if (near) { front += g.Point(i, 0); frontN++; }
            }
            Vector3 focus = frontN > 0 ? front / frontN : walkCentre;
            focus.y = waterY;

            // berths: in search mode one per size class (smallest first, near the walkable waterfront); a bigger class that
            // cannot fit there is moved further out. Check mode: the table's rows.
            var berths = new List<(Vector3 P, float Yaw, float MaxLength, Bounds Env)>();
            int tested = 0, candidates = 0;
            if (_mode == "check")
            {
                foreach (var b in PortShipBerths.All(id))
                {
                    var cls = _classes.FirstOrDefault(c => Mathf.Approximately(c.Length, b.MaxLength));
                    if (cls.Length == 0f && b.MaxLength > 0f) cls = (b.MaxLength, _classes.Last().Env);
                    berths.Add((new Vector3(b.X, waterY, b.Z), b.Yaw, b.MaxLength, b.MaxLength > 0f ? cls.Env : _env));
                }
                if (berths.Count == 0) { Line($"{id}: SKIP no berth in the table"); yield break; }
            }
            else
            {
                Vector3? last = null; float lastYaw = 0f;
                foreach (var cls in _classes)
                {
                    // the previous (smaller) class's spot first: one berth for both when it fits
                    if (last.HasValue && Clear(cls.Env, last.Value, lastYaw, waterY, sea, out _, true, SearchSlack))
                    {
                        var prev = berths[berths.Count - 1];
                        berths[berths.Count - 1] = (prev.P, prev.Yaw, cls.Length, cls.Env);
                        continue;
                    }
                    var search = Search(g, cls.Env, waterY, sea, focus);
                    while (search.MoveNext()) yield return null;
                    tested += _tested; candidates = Math.Max(candidates, _candidates);
                    if (_capped) Line($"{id}: NOTE search for hulls up to {cls.Length:0} m stopped after {MaxTests} placements");
                    if (!_found) continue;
                    berths.Add((_best, _bestYaw, cls.Length, cls.Env));
                    last = _best; lastYaw = _bestYaw;
                }
                if (berths.Count == 0) { _fail++; Line($"{id}: FAIL no spot fits even the smallest hull ({candidates} candidates, {tested} tested, {g.Water.Count(w => w)} water cells, water meshes {string.Join(", ", water.Select(w => w.name + " " + V(w.bounds.size)))})"); yield break; }
                if (berths[berths.Count - 1].MaxLength > 0f)
                    Line($"{id}: NOTE no spot for hulls over {berths[berths.Count - 1].MaxLength:0} m: those are not shown here");
            }

            foreach (var (best, bestYaw, maxLength, env) in berths)
            {
                float halfBeam = Mathf.Max(-env.min.x, env.max.x);
                var inClass = _shipBounds.Where(kv => maxLength <= 0f || kv.Value.size.z <= maxLength).ToList();
                int largest = inClass.OrderByDescending(kv => kv.Value.size.z).First().Key;
                int smallest = inClass.OrderBy(kv => kv.Value.size.z).First().Key;
                // final checks: the class envelope, its largest and its smallest hull at the berth
                bool okEnv = Clear(env, best, bestYaw, waterY, sea, out string whyEnv);
                bool okBig = Clear(_shipBounds[largest], best, bestYaw, waterY, sea, out string whyBig, false);
                bool okSmall = Clear(_shipBounds[smallest], best, bestYaw, waterY, sea, out string whySmall, false);
                int bi = Index(g, best);
                float gap = bi >= 0 ? g.Dist[bi] - halfBeam : -1f;
                float walkGap = bi >= 0 && g.WalkDist[bi] < 1e8f ? g.WalkDist[bi] - halfBeam : -1f;
                float depth = Depth(best, waterY);
                bool ok = okEnv && okBig && okSmall;
                if (ok) _pass++; else _fail++;
                Line(string.Format(CultureInfo.InvariantCulture, "{0}: {1} berth ({2:0.0}, {3:0.0}) yaw {4:0} water {5:0.00} sea {6} hulls {7} (largest {8}), gap to land {9:0} m, to the walkable shore {10:0} m, seabed {11}, hidden {13:0}/{14:0}{12}",
                    id, ok ? "PASS" : "FAIL", best.x, best.z, bestYaw, waterY, sea, maxLength > 0f ? "up to " + maxLength.ToString("0", CultureInfo.InvariantCulture) + " m" : "all", largest, gap, walkGap,
                    float.IsInfinity(depth) ? "none" : depth.ToString("0.0", CultureInfo.InvariantCulture) + " m",
                    ok ? "" : " [" + whyEnv + whyBig + whySmall + "]", Hidden(g, best, waterY), HiddenPenalty));
                _rows.Add(string.Format(CultureInfo.InvariantCulture, "            new Berth({0}, {1:0.00}f, {2:0.00}f, {3:0.0}f, {4:0.00}f, {5}, {6:0}f),",
                    id, best.x, best.z, bestYaw, waterY, sea ? "true" : "false", maxLength));

                // pictures: the class's largest and smallest hull at the berth
                foreach (int model in new[] { largest, smallest }.Distinct())
                {
                    var row = PortShipBerths.PlayerShips.First(r => r[0] == model);
                    var ship = ShipFactory.Instantiate(model, Props(row), root.transform);
                    if (ship == null) continue;
                    ship.transform.localScale = Vector3.one * PortShipBerths.Scale;
                    ship.transform.SetPositionAndRotation(best, Quaternion.Euler(0, bestYaw, 0));
                    var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                    Destroy(plane.GetComponent<Collider>());
                    plane.transform.SetParent(root.transform, false);
                    plane.transform.position = new Vector3(best.x, waterY, best.z);
                    plane.transform.localScale = new Vector3(200f, 1f, 200f);
                    plane.GetComponent<Renderer>().sharedMaterial = _waterMat;
                    if (!sea) plane.SetActive(false);
                    yield return null;
                    string tag = id + "_" + (maxLength > 0f ? "L" + maxLength.ToString("0", CultureInfo.InvariantCulture) : "all") + "_" + model;
                    _cam.orthographic = true;
                    _cam.orthographicSize = Mathf.Max(60f, env.size.z * 1.3f);
                    _cam.transform.SetPositionAndRotation(best + Vector3.up * 600f, Quaternion.Euler(90f, 0f, 0f));
                    Shoot(Path.Combine(_out, tag + "_top.png"));
                    _cam.orthographic = false;
                    _cam.fieldOfView = 50f;
                    var look = best + Vector3.up * 8f;
                    var eye = ShoreEye(g, look, waterY);
                    _cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look + Vector3.up * 10f - eye));
                    Shoot(Path.Combine(_out, tag + "_shore.png"));
                    Destroy(ship);
                    Destroy(plane);
                }
            }
        }

        static int EnhancedWaterLayer => WaterQuality.WaterLayer;

        bool _found;
        Vector3 _best;
        float _bestYaw;
        int _tested, _candidates;
        bool _capped;
        /// <summary>Placements tried per class before the search settles for the best so far.</summary>
        public static int MaxTests = 150000;

        /// <summary>The best clear spot for an envelope: water cells off the shore, nearest the wanted gap and the waterfront
        /// first, then ever further out; at each the hull lies along the shore (side to it), then turned a little, then
        /// end on.</summary>
        IEnumerator Search(Grid g, Bounds env, float waterY, bool sea, Vector3 focus)
        {
            _found = false; _tested = 0; _candidates = 0; _capped = false;
            float sway = Mathf.Max(0f, env.max.y) * Mathf.Sin(RollAllowance * Mathf.Deg2Rad);
            float halfBeam = Mathf.Max(-env.min.x, env.max.x);
            float minR = sea ? halfBeam + SideMargin + sway : halfBeam;
            float want = halfBeam + WantedGap;
            float bestScore = float.MaxValue;
            int n = g.W * g.H;
            var cand = new List<(int I, float S)>();
            for (int i = 0; i < n; i++)
            {
                if (!g.Water[i] || g.Dist[i] < minR) continue;
                var p = g.Point(i, waterY);
                // near the walkable waterfront (where the player stands and looks out), the wanted gap off it
                float walk = g.WalkDist[i] < 1e8f ? g.WalkDist[i] : g.Dist[i] + 200f;
                float s = Mathf.Abs(walk - want) + 0.01f * Vector3.Distance(p, focus);
                cand.Add((i, s));
            }
            cand.Sort((x, y) => x.S.CompareTo(y.S));
            _candidates = cand.Count;
            foreach (var (i, s0) in cand)
            {
                if (s0 >= bestScore) break;
                var p = g.Point(i, waterY);
                int x = i % g.W, z = i / g.W;
                float gx = D(g, x + 1, z) - D(g, x - 1, z), gz = D(g, x, z + 1) - D(g, x, z - 1);
                var nrm = new Vector2(gx, gz);
                if (nrm.sqrMagnitude < 1e-6f) nrm = new Vector2(p.x - focus.x, p.z - focus.z);
                float shoreYaw = Mathf.Atan2(nrm.x, nrm.y) * Mathf.Rad2Deg + 90f;
                foreach (float off in Offsets)
                {
                    float yaw = Mathf.Repeat(shoreYaw + off, 360f);
                    float pen = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(0f, off)), Mathf.Abs(Mathf.DeltaAngle(180f, off))) / 45f * 4f;
                    float s = s0 + pen;
                    if (s >= bestScore) continue;
                    _tested++;
                    // a little extra room while searching: the table keeps the spot rounded (0.01 m, 0.1 deg)
                    if (!Clear(env, p, yaw, waterY, sea, out _, true, SearchSlack)) continue;
                    // seen from the town: a hull nobody on the walkable ground can see (behind a fort, round a headland)
                    // scores worse
                    s += Hidden(g, p, waterY);
                    if (s < bestScore) { _best = p; _bestYaw = yaw; bestScore = s; _found = true; }
                    break;
                }
                if ((_tested & 63) == 0) yield return null;
                if (_tested > MaxTests) { _capped = true; break; }
            }
        }

        /// <summary>Score of a berth nobody on the walkable ground can see: worth moving that much further from the wanted gap.</summary>
        public static float HiddenPenalty = 90f;
        /// <summary>How far (m) from a walkable point a hull still counts as seen.</summary>
        public static float SightRange = 350f;

        /// <summary>Visibility penalty (0..HiddenPenalty) of a hull at p: how few walkable points within SightRange (every 6 m) have a clear
        /// line from eye height to the ship's side 5 m over the water; 25 or more is full marks.</summary>
        static float Hidden(Grid g, Vector3 p, float waterY)
        {
            var target = new Vector3(p.x, waterY + 5f, p.z);
            int mask = ~(1 << WaterLayer), seen = 0;
            int cx = Mathf.RoundToInt((p.x - g.X0) / Step), cz = Mathf.RoundToInt((p.z - g.Z0) / Step);
            int r = Mathf.CeilToInt(SightRange / Step);
            for (int z = Mathf.Max(0, cz - r); z < Mathf.Min(g.H, cz + r) && seen < 25; z += 2)
                for (int x = Mathf.Max(0, cx - r); x < Mathf.Min(g.W, cx + r) && seen < 25; x += 2)
                {
                    int i = z * g.W + x;
                    if (!g.Walk[i] || g.EyeY[i] < -1e8f) continue;
                    var eye = new Vector3(g.X0 + x * Step, g.EyeY[i], g.Z0 + z * Step);
                    if ((eye - target).sqrMagnitude > SightRange * SightRange) continue;
                    if (!Physics.Linecast(eye, target, mask, QueryTriggerInteraction.Ignore)) seen++;
                }
            return HiddenPenalty * (1f - seen / 25f);
        }

        static readonly float[] Offsets = { 0f, 180f, 20f, -20f, 200f, 160f, 45f, -45f, 225f, 135f, 90f, -90f };

        static string ScenesName(int id)
        {
            try
            {
                string ini = VcoAssets.Instance.Locator.FindScene(id);
                return ini != null ? Path.GetFileNameWithoutExtension(ini) : id.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception) { return id.ToString(CultureInfo.InvariantCulture); }
        }

        /// <summary>
        /// The ship (drawn-part bounds b in ship space) clears the scene at p / yaw: no scene collider in the box grown by the
        /// side margin plus the roll sway and the keel margin, no land over any part of its footprint, and on a city's water
        /// sheet the whole footprint over the water.
        /// </summary>
        bool Clear(Bounds b, Vector3 p, float yaw, float waterY, bool sea, out string why, bool envelope = true, float extra = 0f)
        {
            why = "";
            var rot = Quaternion.Euler(0f, yaw, 0f);
            float sway = Mathf.Max(0f, b.max.y) * Mathf.Sin(RollAllowance * Mathf.Deg2Rad);
            var ext = b.extents + new Vector3(SideMargin + sway + extra, 0f, SideMargin + extra);
            ext.y += KeelMargin * 0.5f;
            var centre = new Vector3(b.center.x, b.center.y - KeelMargin * 0.5f, b.center.z);
            int landMask = ~(1 << WaterLayer);
            var hits = Physics.OverlapBox(new Vector3(p.x, waterY, p.z) + rot * centre, ext, rot, landMask, QueryTriggerInteraction.Ignore);
            if (hits.Length > 0) { why = (envelope ? "env" : "ship") + " hits " + string.Join(", ", hits.Select(h => h.name).Distinct().Take(3)) + "; "; return false; }
            // footprint columns: nothing at or over the water, nothing under it shallower than the keel
            float keel = waterY + b.min.y - KeelMargin;
            for (float x = -ext.x; x <= ext.x + 0.01f; x += 2f)
                for (float z = -ext.z; z <= ext.z + 0.01f; z += 2f)
                {
                    var q = new Vector3(p.x, 0f, p.z) + rot * new Vector3(b.center.x + x, 0f, b.center.z + z);
                    q.y = waterY + 400f;
                    if (Physics.Raycast(q, Vector3.down, out var h, 1200f, landMask, QueryTriggerInteraction.Ignore) && h.point.y > keel)
                    { why = $"{(envelope ? "env" : "ship")} column at ({q.x:0},{q.z:0}) meets {h.collider.name} at y {h.point.y:0.0}; "; return false; }
                    if (!sea && Mathf.Abs(x) <= b.extents.x && Mathf.Abs(z) <= b.extents.z
                        && !Physics.Raycast(q, Vector3.down, 1200f, 1 << WaterLayer, QueryTriggerInteraction.Collide))
                    { why = $"{(envelope ? "env" : "ship")} off the water sheet at ({q.x:0},{q.z:0}); "; return false; }
                }
            return true;
        }

        static float Depth(Vector3 p, float waterY)
        {
            int landMask = ~(1 << WaterLayer);
            return Physics.Raycast(new Vector3(p.x, waterY - 0.01f, p.z), Vector3.down, out var h, 1000f, landMask, QueryTriggerInteraction.Ignore)
                ? waterY - h.point.y : float.PositiveInfinity;
        }

        static float D(Grid g, int x, int z)
        {
            x = Mathf.Clamp(x, 0, g.W - 1); z = Mathf.Clamp(z, 0, g.H - 1);
            return g.Dist[z * g.W + x];
        }

        static int Index(Grid g, Vector3 p)
        {
            int x = Mathf.RoundToInt((p.x - g.X0) / Step), z = Mathf.RoundToInt((p.z - g.Z0) / Step);
            return x < 0 || z < 0 || x >= g.W || z >= g.H ? -1 : z * g.W + x;
        }

        /// <summary>A standing eye (1.7 m) on the walkable waterfront with a clear line to the ship, nearest it first.</summary>
        static Vector3 ShoreEye(Grid g, Vector3 look, float waterY)
        {
            var list = new List<(float D, int I)>();
            for (int i = 0; i < g.Walk.Length; i++)
            {
                if (!g.Walk[i]) continue;
                var q = g.Point(i, 0);
                list.Add(((q.x - look.x) * (q.x - look.x) + (q.z - look.z) * (q.z - look.z), i));
            }
            list.Sort((a, b) => a.D.CompareTo(b.D));
            int mask = ~(1 << WaterLayer);
            foreach (var (_, i) in list.Take(400))
            {
                var q = g.Point(i, 0);
                if (!Physics.Raycast(new Vector3(q.x, 500f, q.z), Vector3.down, out var h, 1000f, mask)) continue;
                var eye = h.point + Vector3.up * 1.7f;
                if (!Physics.Linecast(eye, look, mask)) return eye;
            }
            return look + new Vector3(0f, 20f, -120f);
        }

        static Vector3 NearestWalk(Grid g, Vector3 p)
        {
            float best = float.MaxValue; Vector3 at = p + Vector3.back * 40f;
            for (int i = 0; i < g.Walk.Length; i++)
            {
                if (!g.Walk[i]) continue;
                var q = g.Point(i, 0);
                float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z);
                if (d < best) { best = d; at = q; }
            }
            if (Physics.Raycast(new Vector3(at.x, 500f, at.z), Vector3.down, out var h, 1000f, ~(1 << WaterLayer))) at.y = h.point.y;
            return at;
        }

        /// <summary>Distance (m) of every cell to the nearest seed cell (land, or walkable land): two-pass chamfer.</summary>
        static void Chamfer(bool[] seed, float[] d, int w, int h)
        {
            const float Inf = 1e9f;
            for (int i = 0; i < d.Length; i++) d[i] = seed[i] ? 0f : Inf;
            float a = Step, b = Step * 1.41421f;
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    int i = z * w + x;
                    float v = d[i];
                    if (x > 0) v = Mathf.Min(v, d[i - 1] + a);
                    if (z > 0)
                    {
                        v = Mathf.Min(v, d[i - w] + a);
                        if (x > 0) v = Mathf.Min(v, d[i - w - 1] + b);
                        if (x < w - 1) v = Mathf.Min(v, d[i - w + 1] + b);
                    }
                    d[i] = v;
                }
            for (int z = h - 1; z >= 0; z--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = z * w + x;
                    float v = d[i];
                    if (x < w - 1) v = Mathf.Min(v, d[i + 1] + a);
                    if (z < h - 1)
                    {
                        v = Mathf.Min(v, d[i + w] + a);
                        if (x < w - 1) v = Mathf.Min(v, d[i + w + 1] + b);
                        if (x > 0) v = Mathf.Min(v, d[i + w - 1] + b);
                    }
                    d[i] = v;
                }
        }

        void Shoot(string path)
        {
            _cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _read.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, _read.EncodeToPNG());
        }

        /// <summary>Puts the searched rows between PortShipBerths' generated markers (Editor only).</summary>
        void WriteRows()
        {
            string file = Path.Combine(Application.dataPath, "OpenVCO", "Runtime", "World", "Town", "PortShipBerths.cs");
            if (!File.Exists(file)) return;
            string text = File.ReadAllText(file);
            const string Open = "static readonly Berth[] Rows =\n        {\n", Close = "        };\n        // ---- end of generated rows ----";
            int a = text.IndexOf(Open, StringComparison.Ordinal), b = text.IndexOf(Close, StringComparison.Ordinal);
            if (a < 0 || b < a) { Line("rows not written: markers not found"); return; }
            string merged = text.Substring(0, a + Open.Length) + string.Join("\n", _rows) + "\n" + text.Substring(b);
            File.WriteAllText(file, merged);
            Line("rows written to " + file);
        }
    }
}
