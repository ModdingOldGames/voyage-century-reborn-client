using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenVCO.World
{
    /// <summary>
    /// Graphics option "Water quality" (Control Panel SET DISPLAY, openvco.json WaterQuality): 0 Original = the faithful
    /// Sea.dll look (OpenVCO/Ocean, the world map's SeaMap sheet), 1 Enhanced (default) and 2 Enhanced High = OpenVCO/OceanEnhanced:
    /// wind-driven Gerstner waves, planar reflection, depth absorption / refraction, caustics, crest / shore / contact foam, an
    /// animated swash and wet sand on the beaches (ShoreField + SceneUnlit). High renders the reflection at full resolution, more
    /// waves, a denser grid and further detail.
    /// </summary>
    public static class WaterQuality
    {
        public const int Original = 0, Enhanced = 1, High = 2;
        public static readonly string[] Names = { "Original", "Enhanced", "Enhanced High" };
        public static int Level => Mathf.Clamp(ClientConfig.Current.WaterQuality, Original, High);
        public static bool IsEnhanced => Level >= Enhanced;
        public static bool IsHigh => Level >= High;
        public static string Name => Names[Level];
        /// <summary>Unity's built-in "Water" layer: the sea surface and the world map's sheet (kept out of the reflection).</summary>
        public const int WaterLayer = 4;
        /// <summary>Bumped when the option changes (the ocean rebuilds its material and grid).</summary>
        public static int Version { get; private set; }
        public static void Set(int level)
        {
            level = Mathf.Clamp(level, Original, High);
            if (ClientConfig.Current.WaterQuality == level) return;
            ClientConfig.Current.WaterQuality = level;
            Version++;
            Shader.SetGlobalFloat("_VcoWaterQuality", level);
        }
        public static void Publish() => Shader.SetGlobalFloat("_VcoWaterQuality", Level);
    }

    /// <summary>
    /// Procedural, tileable water textures (made once at run time, nothing from the install): a detail normal map (RG = slope,
    /// B = height, A = a second noise for foam break-up) from a sum of integer-wavenumber sines, and a caustics map made by
    /// refracting a fine grid through those slopes and accumulating where the rays converge.
    /// </summary>
    public static class WaterTextures
    {
        const int N = 256;
        static Texture2D _normal, _caustic;
        public static Texture2D Normal { get { if (_normal == null) Build(); return _normal; } }
        public static Texture2D Caustic { get { if (_caustic == null) Build(); return _caustic; } }

        static void Field(int seed, int count, int kmax, float power, float[] h, float[] gx, float[] gy)
        {
            var rnd = new System.Random(seed);
            var kx = new int[count]; var ky = new int[count]; var amp = new float[count]; var ph = new float[count];
            for (int i = 0; i < count; i++)
            {
                int a, b;
                do { a = rnd.Next(-kmax, kmax + 1); b = rnd.Next(-kmax, kmax + 1); } while ((a == 0 && b == 0) || a * a + b * b > kmax * kmax);
                float kl = Mathf.Sqrt(a * a + b * b);
                kx[i] = a; ky[i] = b;
                amp[i] = (0.6f + 0.8f * (float)rnd.NextDouble()) / Mathf.Pow(kl, power);
                ph[i] = (float)(rnd.NextDouble() * Math.PI * 2);
            }
            float w = 2 * Mathf.PI / N;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float hh = 0, ddx = 0, ddy = 0;
                for (int i = 0; i < count; i++)
                {
                    float t = (kx[i] * x + ky[i] * y) * w + ph[i];
                    float s = Mathf.Sin(t), c = Mathf.Cos(t);
                    hh += amp[i] * s; ddx += amp[i] * kx[i] * c; ddy += amp[i] * ky[i] * c;
                }
                int k = y * N + x;
                h[k] = hh; gx[k] = ddx; gy[k] = ddy;
            }
        }

        static void Build()
        {
            var h = new float[N * N]; var gx = new float[N * N]; var gy = new float[N * N];
            Field(20071, 72, 16, 1.5f, h, gx, gy);
            var h2 = new float[N * N]; var g2x = new float[N * N]; var g2y = new float[N * N];
            Field(70020, 40, 24, 0.9f, h2, g2x, g2y);
            float gmax = 1e-5f, hmin = 1e9f, hmax = -1e9f, n2min = 1e9f, n2max = -1e9f;
            for (int i = 0; i < h.Length; i++)
            {
                gmax = Mathf.Max(gmax, Mathf.Abs(gx[i]), Mathf.Abs(gy[i]));
                hmin = Mathf.Min(hmin, h[i]); hmax = Mathf.Max(hmax, h[i]);
                n2min = Mathf.Min(n2min, h2[i]); n2max = Mathf.Max(n2max, h2[i]);
            }
            var px = new Color32[N * N];
            for (int i = 0; i < px.Length; i++)
            {
                byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
                px[i] = new Color32(B(0.5f + 0.5f * gx[i] / gmax), B(0.5f + 0.5f * gy[i] / gmax), B((h[i] - hmin) / (hmax - hmin)), B((h2[i] - n2min) / (n2max - n2min)));
            }
            _normal = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "water detail (procedural)", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            _normal.SetPixels32(px);
            _normal.Apply(true, true);

            // caustics: 3 x 3 rays per texel bent by the slopes, accumulated (bilinear splat, wrapped)
            var acc = new float[N * N];
            const int S = 3;
            float bend = 7f / gmax;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            for (int sy = 0; sy < S; sy++)
            for (int sx = 0; sx < S; sx++)
            {
                int k = y * N + x;
                float fx = x + (sx + 0.5f) / S + gx[k] * bend, fy = y + (sy + 0.5f) / S + gy[k] * bend;
                int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                float tx = fx - x0, ty = fy - y0;
                void Add(int ax, int ay, float wgt) { ax = ((ax % N) + N) % N; ay = ((ay % N) + N) % N; acc[ay * N + ax] += wgt; }
                Add(x0, y0, (1 - tx) * (1 - ty)); Add(x0 + 1, y0, tx * (1 - ty)); Add(x0, y0 + 1, (1 - tx) * ty); Add(x0 + 1, y0 + 1, tx * ty);
            }
            float mean = S * S;
            var cpx = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                // light blur of the splat (3 x 3 tent)
                float s = 0, ws = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    float wgt = (dx == 0 ? 2 : 1) * (dy == 0 ? 2 : 1);
                    s += acc[((y + dy + N) % N) * N + (x + dx + N) % N] * wgt; ws += wgt;
                }
                float c = s / ws / mean;
                float v = Mathf.Pow(Mathf.Clamp01((c - 0.75f) * 0.9f), 1.4f);
                byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
                cpx[y * N + x] = new Color32(b, b, b, 255);
            }
            _caustic = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "water caustics (procedural)", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
            _caustic.SetPixels32(cpx);
            _caustic.Apply(true, true);
            Shader.SetGlobalTexture("_VcoWaterDetail", _normal);
            Shader.SetGlobalTexture("_VcoCaustics", _caustic);
        }

        public static void Publish()
        {
            Shader.SetGlobalTexture("_VcoWaterDetail", Normal);
            Shader.SetGlobalTexture("_VcoCaustics", Caustic);
        }
    }

    /// <summary>
    /// Planar reflection of the sea plane for the enhanced water: a second camera mirrored about the sea level renders the
    /// scene (ships, coast, sky dome; not the water layer or the UI) into a texture before the main camera, with an oblique
    /// near plane at the water so nothing below it shows. The projection is also flipped vertically, which undoes the mirror's
    /// winding change (no GL.invertCulling); the shaders read the texture at (u, 1 - v). Half resolution at Enhanced, full
    /// resolution and a longer reach at Enhanced High; off with "Inverted image on the water" off (sky-box reflection only).
    /// (The vertical projection flip variant is kept as a QA switch: with it the reflection showed the seabed, the oblique
    /// plane then clipping the wrong side.) The mirrored view's winding is reversed with GL.invertCulling around it.
    /// </summary>
    public sealed class PlanarReflection : MonoBehaviour
    {
        public static PlanarReflection Instance { get; private set; }
        Camera _cam;
        RenderTexture _rt;
        bool _on;
        public static int Renders { get; private set; }

        public static void Ensure()
        {
            if (Instance != null) return;
            var go = new GameObject("[OpenVCO Water Reflection]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PlanarReflection>();
        }

        void Awake()
        {
            _cam = gameObject.AddComponent<Camera>();
            _cam.enabled = false;
            _cam.depth = -100;
            _cam.allowHDR = true;
            _cam.allowMSAA = false;
            var data = _cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.None;
        }

        /// <summary>QA (AgentBridge "refl"): false keeps the sky-box reflection only.</summary>
        public static bool Allowed = true;
        /// <summary>Flip the projection vertically (keeps the winding of the mirrored view).</summary>
        public static bool FlipProjection = false;

        void OnEnable()
        {
            RenderPipelineManager.beginContextRendering += Prepare;
            RenderPipelineManager.beginCameraRendering += BeginCam;
            RenderPipelineManager.endCameraRendering += EndCam;
        }

        void BeginCam(ScriptableRenderContext ctx, Camera cam) { if (cam == _cam && !FlipProjection) GL.invertCulling = true; }
        void EndCam(ScriptableRenderContext ctx, Camera cam) { if (cam == _cam) GL.invertCulling = false; }

        void OnDisable()
        {
            RenderPipelineManager.beginContextRendering -= Prepare;
            RenderPipelineManager.beginCameraRendering -= BeginCam;
            RenderPipelineManager.endCameraRendering -= EndCam;
            GL.invertCulling = false;
            Shader.SetGlobalFloat("_VcoReflOn", 0f);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
        }

        static bool Wanted()
        {
            if (!Allowed || !WaterQuality.IsEnhanced || DisplayOptions.Reflection <= 0.01f) return false;
            var env = SceneEnvironment.Instance;
            return env != null && env.SeaScene;
        }

        void Prepare(ScriptableRenderContext ctx, List<Camera> cameras)
        {
            var main = Camera.main;
            bool want = main != null && Wanted() && main.isActiveAndEnabled;
            if (!want)
            {
                if (_on) { _cam.enabled = false; _on = false; Shader.SetGlobalFloat("_VcoReflOn", 0f); }
                return;
            }
            float scale = WaterQuality.IsHigh ? 1f : 0.5f;
            int w = Mathf.Max(64, Mathf.RoundToInt(main.pixelWidth * scale)), h = Mathf.Max(64, Mathf.RoundToInt(main.pixelHeight * scale));
            if (_rt == null || _rt.width != w || _rt.height != h)
            {
                if (_rt != null) { _rt.Release(); Destroy(_rt); }
                _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf) { name = "water reflection", useMipMap = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                _rt.Create();
                _cam.targetTexture = _rt;
            }
            float sea = OceanWaves.SeaLevel;
            var mt = main.transform;
            _cam.fieldOfView = main.fieldOfView;
            _cam.aspect = main.aspect;
            _cam.nearClipPlane = main.nearClipPlane;
            _cam.farClipPlane = Mathf.Min(main.farClipPlane, WaterQuality.IsHigh ? 4000f : 1500f);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = main.backgroundColor;
            _cam.cullingMask = main.cullingMask & ~(1 << WaterQuality.WaterLayer) & ~(1 << 5);
            var p = mt.position;
            _cam.transform.position = new Vector3(p.x, 2 * sea - p.y, p.z);
            var f = mt.forward; var u = mt.up;
            _cam.transform.rotation = Quaternion.LookRotation(new Vector3(f.x, -f.y, f.z), new Vector3(-u.x, u.y, -u.z));
            // mirror about y = sea
            var R = Matrix4x4.identity;
            R.m11 = -1f; R.m13 = 2f * sea;
            _cam.worldToCameraMatrix = main.worldToCameraMatrix * R;
            var proj = FlipProjection ? Matrix4x4.Scale(new Vector3(1f, -1f, 1f)) * main.projectionMatrix : main.projectionMatrix;
            Shader.SetGlobalFloat("_VcoReflFlipY", FlipProjection ? 1f : 0f);
            _cam.projectionMatrix = proj;
            // oblique near plane at the water (camera space), a little below so the waterline closes
            var wtc = _cam.worldToCameraMatrix;
            var cpos = wtc.MultiplyPoint(new Vector3(0, sea - 0.05f, 0));
            var cnorm = wtc.MultiplyVector(Vector3.up).normalized;
            var plane = new Vector4(cnorm.x, cnorm.y, cnorm.z, -Vector3.Dot(cpos, cnorm));
            _cam.projectionMatrix = _cam.CalculateObliqueMatrix(plane);
            _cam.enabled = true;
            _on = true;
            Renders++;
            Shader.SetGlobalTexture("_VcoReflTex", _rt);
            Shader.SetGlobalFloat("_VcoReflOn", 1f);
        }
    }

    /// <summary>
    /// Per-scene shore field for the enhanced water: the scene's upward-facing geometry near sea level (terrain, beaches, quays,
    /// visible island / coast GMs and the walk patch) is rasterised into a height grid; land = above the sea level. A vector
    /// distance transform gives each cell its distance to the waterline (R: + over water, - on land, metres) and G keeps the
    /// surface height (seabed depth under the water). Built once per scene in the background and cached in
    /// persistentDataPath/shore. The ocean shader rolls swash / breaker bands and shoals the waves with it; SceneUnlit wets
    /// the beach band and draws the swash film.
    /// </summary>
    public static class ShoreField
    {
        public static bool Ready { get; private set; }
        public static int Scene { get; private set; }
        public static string Info { get; private set; } = "none";
        static float[] _dist;
        static int _w, _h;
        static float _x0, _z0, _cell;
        static Texture2D _tex;
        static int _generation;
        public const float Range = 80f;

        public static void Clear()
        {
            _generation++;
            Ready = false; _dist = null; Info = "none";
            Shader.SetGlobalFloat("_VcoShoreOn", 0f);
        }

        /// <summary>Distance (m) from the waterline on the water side; large where unknown or open sea, negative on land.</summary>
        public static float WaterDistance(float x, float z) => Sample(_dist, x, z, Range);

        static float Sample(float[] values, float x, float z, float fallback)
        {
            if (!Ready || values == null) return fallback;
            float fx = (x - _x0) / _cell - 0.5f, fz = (z - _z0) / _cell - 0.5f;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            if (ix < 0 || iz < 0 || ix >= _w - 1 || iz >= _h - 1) return fallback;
            float tx = fx - ix, tz = fz - iz;
            int k = iz * _w + ix;
            return Mathf.Lerp(Mathf.Lerp(values[k], values[k + 1], tx), Mathf.Lerp(values[k + _w], values[k + _w + 1], tx), tz);
        }

        /// <summary>Wave height factor near the shore (shoaling damps the swell into the swash), same rule as the shader.</summary>
        public static float WaveScale(float x, float z)
        {
            if (!Ready) return 1f;
            float d = WaterDistance(x, z);
            return Mathf.Clamp01(0.12f + d / 25f);
        }

        static GameObject _root;
        static float _rootSea;

        /// <summary>Builds the field for the last scene again when the enhanced water is switched on later.</summary>
        public static void EnsureBuilt()
        {
            if (Ready || _building || _root == null || !WaterQuality.IsEnhanced) return;
            Build(Scene, _root, _rootSea, _window);
        }

        /// <summary>World map: the field covers a window round the ship (the map is ~10 x 17 km of 1/22-scale coast, too big
        /// for one fine grid); the ocean asks for a new window when the ship nears its edge.</summary>
        static Rect? _window;
        public const float WindowHalf = 240f;
        public static void FollowWindow(Vector3 p)
        {
            if (_root == null || _building || !WaterQuality.IsEnhanced || _window == null) return;
            var w = _window.Value;
            if (Ready && Mathf.Abs(p.x - w.center.x) < WindowHalf * 0.5f && Mathf.Abs(p.z - w.center.y) < WindowHalf * 0.5f) return;
            Build(Scene, _root, _rootSea, new Rect(p.x - WindowHalf, p.z - WindowHalf, WindowHalf * 2f, WindowHalf * 2f));
        }

        static bool _building;
        /// <summary>The shore field is being computed or read (the scene entry waits for it before the reveal).</summary>
        public static bool Building => _building;

        public static async void Build(int sceneId, GameObject root, float seaLevel, Rect? window = null)
        {
            Clear();
            _root = root; _rootSea = seaLevel; _window = window;
            int gen = _generation;
            Scene = sceneId;
            if (root == null || !WaterQuality.IsEnhanced) return;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var buf = new List<Vector3>();
            var idx = new List<int>();
            void Collect(Mesh m, Matrix4x4 l2w)
            {
                if (m == null || !m.isReadable) return;
                buf.Clear(); m.GetVertices(buf);
                int start = verts.Count;
                for (int i = 0; i < buf.Count; i++) verts.Add(l2w.MultiplyPoint3x4(buf[i]));
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                    idx.Clear(); m.GetTriangles(idx, s);
                    for (int i = 0; i + 2 < idx.Count; i += 3)
                    {
                        Vector3 a = verts[start + idx[i]], b = verts[start + idx[i + 1]], c = verts[start + idx[i + 2]];
                        float lo = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), hi = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                        if (lo > seaLevel + 8f || hi < seaLevel - 150f) continue;
                        if (window != null)
                        {
                            var wr = window.Value;
                            if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < wr.xMin || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > wr.xMax
                                || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < wr.yMin || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > wr.yMax) continue;
                        }
                        var n = Vector3.Cross(b - a, c - a);
                        float len = n.magnitude;
                        if (len < 1e-6f || Mathf.Abs(n.y) / len < 0.12f) continue;
                        tris.Add(start + idx[i]); tris.Add(start + idx[i + 1]); tris.Add(start + idx[i + 2]);
                    }
                }
            }
            var seen = new HashSet<Mesh>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                // trees, palms, grass and lights overhang the water: only the ground / coast models define the shore
                string gn = mf.gameObject.name.ToLowerInvariant();
                if (gn.Contains("tree") || gn.Contains("yuezi") || gn.Contains("grass") || gn.Contains(":gr0") || gn.Contains("light") || gn.Contains("night") || gn.Contains("flower")) continue;
                if (mf.GetComponent<Renderer>() is Renderer r && r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == "OpenVCO/SeaMap") continue;
                if (seen.Add(mf.sharedMesh)) Collect(mf.sharedMesh, mf.transform.localToWorldMatrix);
            }
            // (the world map's walk patch is a flat sheet at y 0 over the whole sea: not ground)
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                if (!(window != null && mc.gameObject.name.ToLowerInvariant().Contains("walk")) && seen.Add(mc.sharedMesh)) Collect(mc.sharedMesh, mc.transform.localToWorldMatrix);
            if (tris.Count == 0) { Info = "no shore geometry"; return; }
            // extent: triangles that reach the waterline, plus a margin for the breaker bands
            float minX = 1e9f, minZ = 1e9f, maxX = -1e9f, maxZ = -1e9f;
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                float lo = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), hi = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (lo > seaLevel + 2f || hi < seaLevel - 2f) continue;
                minX = Mathf.Min(minX, Mathf.Min(a.x, Mathf.Min(b.x, c.x))); maxX = Mathf.Max(maxX, Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
                minZ = Mathf.Min(minZ, Mathf.Min(a.z, Mathf.Min(b.z, c.z))); maxZ = Mathf.Max(maxZ, Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
            }
            if (minX > maxX && window == null) { Info = "no waterline"; return; }
            if (window != null)
            {
                var wr = window.Value;
                minX = wr.xMin; minZ = wr.yMin; maxX = wr.xMax; maxZ = wr.yMax;
            }
            else { minX -= Range; minZ -= Range; maxX += Range; maxZ += Range; }
            float size = Mathf.Max(maxX - minX, maxZ - minZ);
            int res = WaterQuality.IsHigh ? 1536 : 1024;
            float cell = Mathf.Max(0.5f, size / res);
            int w = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / cell), 8, 2048), h = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / cell), 8, 2048);
            uint key = 2166136261u;
            void Mix(float v) { key = (key ^ (uint)BitConverter.SingleToInt32Bits(v)) * 16777619u; }
            Mix(tris.Count); Mix(verts.Count); Mix(minX); Mix(minZ); Mix(cell); Mix(seaLevel); Mix(w); Mix(h); Mix(8); // 8 = field format version
            string dir = Path.Combine(Application.persistentDataPath, "shore");
            string path = Path.Combine(dir, $"{sceneId}-{key:x8}.bin");
            var vArr = verts.ToArray(); var tArr = tris.ToArray();
            float x0 = minX, z0 = minZ;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool cached = false;
            _building = true;
            (float[] dist, float[] height) result = await Task.Run(() =>
            {
                try
                {
                    if (File.Exists(path))
                    {
                        var bytes = File.ReadAllBytes(path);
                        if (bytes.Length == w * h * 8)
                        {
                            var d = new float[w * h]; var hh = new float[w * h];
                            Buffer.BlockCopy(bytes, 0, d, 0, w * h * 4);
                            Buffer.BlockCopy(bytes, w * h * 4, hh, 0, w * h * 4);
                            cached = true;
                            return (d, hh);
                        }
                    }
                }
                catch (Exception) { }
                var r = Compute(vArr, tArr, x0, z0, cell, w, h, seaLevel);
                try
                {
                    Directory.CreateDirectory(dir);
                    var bytes = new byte[w * h * 8];
                    Buffer.BlockCopy(r.dist, 0, bytes, 0, w * h * 4);
                    Buffer.BlockCopy(r.height, 0, bytes, w * h * 4, w * h * 4);
                    File.WriteAllBytes(path, bytes);
                }
                catch (Exception) { }
                return r;
            });
            _building = false;
            if (gen != _generation) return;
            _dist = result.dist; _w = w; _h = h; _x0 = x0; _z0 = z0; _cell = cell;
            if (_tex == null || _tex.width != w || _tex.height != h)
            {
                if (_tex != null) UnityEngine.Object.Destroy(_tex);
                _tex = new Texture2D(w, h, TextureFormat.RGHalf, false, true) { name = "shore field", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            }
            var halves = new ushort[w * h * 2];
            for (int i = 0; i < w * h; i++) { halves[i * 2] = Mathf.FloatToHalf(result.dist[i]); halves[i * 2 + 1] = Mathf.FloatToHalf(result.height[i]); }
            _tex.SetPixelData(halves, 0);
            _tex.Apply(false, false);
            Shader.SetGlobalTexture("_VcoShoreTex", _tex);
            Shader.SetGlobalVector("_VcoShoreRect", new Vector4(x0, z0, 1f / (w * cell), 1f / (h * cell)));
            Ready = true;
            Shader.SetGlobalFloat("_VcoShoreOn", WaterQuality.IsEnhanced ? 1f : 0f);
            Info = $"scene {sceneId} {w}x{h} cell {cell:0.00} m from ({x0:0},{z0:0}) tris {tArr.Length / 3} {(cached ? "cache" : "built")} {sw.ElapsedMilliseconds} ms";
            Debug.Log("[OpenVCO] shore field " + Info);
        }

        /// <summary>Rasterises the top surface heights and runs a two-pass vector distance transform (8 neighbours).</summary>
        static (float[] dist, float[] height) Compute(Vector3[] v, int[] t, float x0, float z0, float cell, int w, int h, float sea)
        {
            var top = new float[w * h];
            for (int i = 0; i < top.Length; i++) top[i] = float.NegativeInfinity;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                float ax = (a.x - x0) / cell - 0.5f, az = (a.z - z0) / cell - 0.5f;
                float bx = (b.x - x0) / cell - 0.5f, bz = (b.z - z0) / cell - 0.5f;
                float cx = (c.x - x0) / cell - 0.5f, cz = (c.z - z0) / cell - 0.5f;
                int ix0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)))), ix1 = Math.Min(w - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx))));
                int iz0 = Math.Max(0, (int)Math.Ceiling(Math.Min(az, Math.Min(bz, cz)))), iz1 = Math.Min(h - 1, (int)Math.Floor(Math.Max(az, Math.Max(bz, cz))));
                float den = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
                if (Math.Abs(den) < 1e-9f)
                {
                    // degenerate in plan (a vertical face): mark its cells with its top height
                    if (ix0 <= ix1 && iz0 <= iz1) continue;
                    int px = Mathf.Clamp(Mathf.RoundToInt(ax), 0, w - 1), pz = Mathf.Clamp(Mathf.RoundToInt(az), 0, h - 1);
                    top[pz * w + px] = Math.Max(top[pz * w + px], Math.Max(a.y, Math.Max(b.y, c.y)));
                    continue;
                }
                for (int z = iz0; z <= iz1; z++)
                for (int x = ix0; x <= ix1; x++)
                {
                    float l1 = ((bz - cz) * (x - cx) + (cx - bx) * (z - cz)) / den;
                    float l2 = ((cz - az) * (x - cx) + (ax - cx) * (z - cz)) / den;
                    float l3 = 1 - l1 - l2;
                    if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                    float y = l1 * a.y + l2 * b.y + l3 * c.y;
                    int k = z * w + x;
                    if (y > top[k]) top[k] = y;
                }
                // small triangles that cover no cell centre still mark their cell
                if (ix0 > ix1 || iz0 > iz1)
                {
                    int px = Mathf.Clamp(Mathf.RoundToInt((ax + bx + cx) / 3f), 0, w - 1), pz = Mathf.Clamp(Mathf.RoundToInt((az + bz + cz) / 3f), 0, h - 1);
                    float y = (a.y + b.y + c.y) / 3f;
                    if (y > top[pz * w + px]) top[pz * w + px] = y;
                }
            }
            var land = new bool[w * h];
            // flat underwater skirts that reach the sheet's level (world-map island GMs) are not land: a margin above the sea
            float margin = cell >= 0.45f && sea > 0.01f ? 0.3f : 0.05f;
            for (int i = 0; i < land.Length; i++) land[i] = top[i] > sea + margin;
            var toLand = Transform(land, w, h, true);
            var toWater = Transform(land, w, h, false);
            var dist = new float[w * h]; var height = new float[w * h];
            for (int i = 0; i < dist.Length; i++)
            {
                dist[i] = land[i] ? -Mathf.Max(0f, toWater[i] - 0.5f) * cell : Mathf.Max(0f, toLand[i] - 0.5f) * cell;
                dist[i] = Mathf.Clamp(dist[i], -Range, Range);
                height[i] = float.IsNegativeInfinity(top[i]) ? sea - 60f : Mathf.Clamp(top[i], sea - 60f, sea + 60f);
            }
            // soften the cell steps: two box passes (radius 2) on both channels; bilinear sampling does the rest
            Blur(dist, w, h, 2); Blur(dist, w, h, 2);
            // heights: a wide blur (the island GMs end in underwater skirts whose rims would show as polygon edges)
            Blur(height, w, h, 6); Blur(height, w, h, 6); Blur(height, w, h, 6);
            return (dist, height);
        }

        static void Blur(float[] a, int w, int h, int r)
        {
            var t = new float[a.Length];
            for (int z = 0; z < h; z++)
            {
                float s = 0; int n = 0;
                for (int x = -r; x <= r; x++) if (x >= 0 && x < w) { s += a[z * w + x]; n++; }
                for (int x = 0; x < w; x++)
                {
                    t[z * w + x] = s / n;
                    int xo = x - r, xi = x + r + 1;
                    if (xo >= 0) { s -= a[z * w + xo]; n--; }
                    if (xi < w) { s += a[z * w + xi]; n++; }
                }
            }
            for (int x = 0; x < w; x++)
            {
                float s = 0; int n = 0;
                for (int z = -r; z <= r; z++) if (z >= 0 && z < h) { s += t[z * w + x]; n++; }
                for (int z = 0; z < h; z++)
                {
                    a[z * w + x] = s / n;
                    int zo = z - r, zi = z + r + 1;
                    if (zo >= 0) { s -= t[zo * w + x]; n--; }
                    if (zi < h) { s += t[zi * w + x]; n++; }
                }
            }
        }

        /// <summary>Distance (cells) from every cell to the nearest cell whose land flag equals <paramref name="target"/>.</summary>
        static float[] Transform(bool[] land, int w, int h, bool target)
        {
            const int Far = 1 << 14;
            var ox = new int[w * h]; var oz = new int[w * h];
            for (int i = 0; i < land.Length; i++) { bool hit = land[i] == target; ox[i] = hit ? 0 : Far; oz[i] = hit ? 0 : Far; }
            void Try(int k, int nk, int dx, int dz)
            {
                int cx = ox[nk] + dx, cz = oz[nk] + dz;
                if (ox[nk] >= Far) return;
                long cur = (long)ox[k] * ox[k] + (long)oz[k] * oz[k], cand = (long)cx * cx + (long)cz * cz;
                if (cand < cur) { ox[k] = cx; oz[k] = cz; }
            }
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int k = z * w + x;
                    if (x > 0) Try(k, k - 1, 1, 0);
                    if (z > 0) { Try(k, k - w, 0, 1); if (x > 0) Try(k, k - w - 1, 1, 1); if (x < w - 1) Try(k, k - w + 1, 1, 1); }
                }
                for (int x = w - 2; x >= 0; x--) Try(z * w + x, z * w + x + 1, 1, 0);
            }
            for (int z = h - 1; z >= 0; z--)
            {
                for (int x = w - 1; x >= 0; x--)
                {
                    int k = z * w + x;
                    if (x < w - 1) Try(k, k + 1, 1, 0);
                    if (z < h - 1) { Try(k, k + w, 0, 1); if (x < w - 1) Try(k, k + w + 1, 1, 1); if (x > 0) Try(k, k + w - 1, 1, 1); }
                }
                for (int x = 1; x < w; x++) Try(z * w + x, z * w + x - 1, 1, 0);
            }
            var d = new float[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = ox[i] >= Far ? 4096f : Mathf.Sqrt((float)ox[i] * ox[i] + (float)oz[i] * oz[i]);
            return d;
        }
    }
}

namespace OpenVCO.World
{
    /// <summary>
    /// Ship-water interaction for the enhanced sea: each frame the nearest moving ships (up to 8, own and NPC) are handed to
    /// the ocean shader (_VcoShipA: position xz, heading xz; _VcoShipB: wake speed, waterline length, waterline beam, stem
    /// offset; _VcoShipC/D: half beams of the waterline outline at 8 stations, Shaders/VcoShipHull.hlsl), which adds
    /// an analytic bow pressure ridge, a hull-side trough, a Kelvin wake (transverse waves of length 2 pi U^2 / g inside the
    /// 19.47 deg wedge plus diverging waves strongest at the cusp lines) to the Gerstner surface, and foam on the breaking
    /// bow crest, along the waterline, in the stern churn and along the wake's cusps, fading with the distance behind the
    /// ship (the trail lingers; ShipView.WakeSpeed decays after a stop).
    /// </summary>
    public static class ShipWakes
    {
        public const int Max = 8;
        /// <summary>Points of each ship's wake path sent to the shader (the stem now, then the past path).</summary>
        public const int TrailPoints = 12;
        static readonly Vector4[] A = new Vector4[Max], B = new Vector4[Max], C = new Vector4[Max], D = new Vector4[Max];
        static readonly Vector4[] T = new Vector4[Max * TrailPoints];
        static readonly float[] TU = new float[Max * TrailPoints];
        static readonly List<(float d, ShipView s)> Pick = new List<(float, ShipView)>();
        public static int Count { get; private set; }
        /// <summary>Overall wave height scale (AgentBridge "global _VcoWakeAmp").</summary>
        public static float Amplitude = 1f;
        /// <summary>Age e-folding of the Kelvin wake at port scale (s); toy ships on the world map use less (by hull length).</summary>
        public static float WakeTau = 4.5f;

        /// <summary>The path a ship's stem has sailed (world xz, time, speed), newest last; the Kelvin wake is laid along it
        /// in world space, so a turning ship leaves a curved wake that stays where it was made and fades with its age.</summary>
        sealed class Trail
        {
            public readonly List<(Vector2 P, float Time, float U)> Points = new List<(Vector2, float, float)>();
            public float LastMove;
        }
        static readonly Dictionary<ShipView, Trail> Trails = new Dictionary<ShipView, Trail>();
        static readonly List<ShipView> Dead = new List<ShipView>();

        static (Vector2 Stem, Vector3 Fwd, float K) Frame(ShipView s)
        {
            var t = s.transform;
            var m = s.Model;
            var f = t.forward; f.y = 0; f = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            float k = Mathf.Abs(m.transform.lossyScale.x);
            var stem = t.position + f * (m.WaterStem * k);
            return (new Vector2(stem.x, stem.z), f, k);
        }

        static void Record(float now)
        {
            foreach (var s in ShipView.All)
            {
                if (s == null || s.Model == null) continue;
                var (stem, _, k) = Frame(s);
                if (!Trails.TryGetValue(s, out var tr)) Trails[s] = tr = new Trail();
                float spacing = Mathf.Max(0.05f, s.Model.WaterLength * k * 0.4f);
                var pts = tr.Points;
                if (pts.Count == 0 || (pts[pts.Count - 1].P - stem).magnitude >= spacing)
                {
                    if (pts.Count > 0 && (pts[pts.Count - 1].P - stem).magnitude > spacing * 20f) pts.Clear(); // teleport / scene change
                    pts.Add((stem, now, s.WakeSpeed));
                    if (pts.Count > TrailPoints - 1) pts.RemoveAt(0);
                    if (s.WakeSpeed > 0.15f) tr.LastMove = now;
                }
            }
            Dead.Clear();
            foreach (var kv in Trails) if (kv.Key == null) Dead.Add(kv.Key);
            foreach (var d in Dead) Trails.Remove(d);
        }

        public static void Publish(Camera cam)
        {
            float now = Time.time;
            Record(now);
            Pick.Clear();
            if (WaterQuality.IsEnhanced && DisplayOptions.ShipTrails && cam != null)
            {
                var cp = cam.transform.position;
                foreach (var s in ShipView.All)
                {
                    if (s == null || s.Model == null) continue;
                    bool fresh = Trails.TryGetValue(s, out var tr) && now - tr.LastMove < WakeTau * 3f;
                    if (s.WakeSpeed < 0.15f && !fresh) continue;
                    var p = s.transform.position;
                    float d = (p - cp).sqrMagnitude;
                    if (d > 1500f * 1500f) continue;
                    Pick.Add((d, s));
                }
                Pick.Sort((x, y) => x.d.CompareTo(y.d));
            }
            int n = Mathf.Min(Pick.Count, WaterQuality.IsHigh ? Max : 4);
            for (int i = 0; i < Max; i++)
            {
                for (int j = 0; j < TrailPoints; j++) { T[i * TrailPoints + j] = Vector4.zero; TU[i * TrailPoints + j] = 0f; }
                if (i >= n) { A[i] = B[i] = C[i] = D[i] = Vector4.zero; continue; }
                var s = Pick[i].s;
                var t = s.transform;
                var m = s.Model;
                // the waterline footprint (ShipModel.ComputeWaterline), scaled like the drawn hull (world-map toy ships)
                var (stem, f, k) = Frame(s);
                var hb = m.HalfBeams;
                float L = Mathf.Max(0.2f, m.WaterLength * k);
                A[i] = new Vector4(t.position.x, t.position.z, f.x, f.z);
                B[i] = new Vector4(s.WakeSpeed, L, Mathf.Max(0.1f, m.WaterBeam * k), m.WaterStem * k);
                C[i] = new Vector4(hb[0], hb[1], hb[2], hb[3]) * k;
                D[i] = new Vector4(hb[4], hb[5], hb[6], hb[7]) * k;
                // wake path: the stem now, then the recorded points newest first; w = path length from the stem, age in z
                // (packed: x, z, path length, age); the speed each point was laid at goes in _VcoTrailU
                float tau = WakeTau * Mathf.Clamp(L / 15f, 0.3f, 1f);
                int baseIdx = i * TrailPoints;
                T[baseIdx] = new Vector4(stem.x, stem.y, 0f, 0f);
                TU[baseIdx] = s.WakeSpeed;
                float acc = 0f; var prev = stem; int c = 1;
                if (Trails.TryGetValue(s, out var tr))
                    for (int j = tr.Points.Count - 1; j >= 0 && c < TrailPoints; j--)
                    {
                        var (pp, time, u) = tr.Points[j];
                        acc += (pp - prev).magnitude;
                        prev = pp;
                        if (acc < 1e-3f) continue;
                        T[baseIdx + c] = new Vector4(pp.x, pp.y, acc, (now - time) / tau);
                        TU[baseIdx + c] = u;
                        c++;
                    }
                // count of valid points in the stem slot's age field is not needed: unused slots have path length 0
            }
            Count = n;
            Shader.SetGlobalVectorArray("_VcoShipA", A);
            Shader.SetGlobalVectorArray("_VcoShipB", B);
            Shader.SetGlobalVectorArray("_VcoShipC", C);
            Shader.SetGlobalVectorArray("_VcoShipD", D);
            Shader.SetGlobalVectorArray("_VcoTrail", T);
            Shader.SetGlobalFloatArray("_VcoTrailU", TU);
            Shader.SetGlobalFloat("_VcoShipCount", n);
            Shader.SetGlobalFloat("_VcoWakeAmp", Amplitude);
        }
    }
}
