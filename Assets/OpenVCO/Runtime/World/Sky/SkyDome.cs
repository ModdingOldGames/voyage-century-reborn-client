using System.Collections.Generic;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Sky box around the camera from TEXTURES/WEATHER/SKIES/&lt;n&gt;/: sky_side holds the four side panels stacked
    /// vertically (horizon at the bottom of each panel), sky_up the zenith. Drawn behind everything at the far plane.
    /// </summary>
    public sealed class SkyDome : MonoBehaviour
    {
        Material _side, _up;
        int _sky = -1, _sky2 = -1;
        MeshRenderer _sideRenderer, _upRenderer;
        static readonly Dictionary<int, (Texture2D side, Texture2D up)> Cache = new Dictionary<int, (Texture2D, Texture2D)>();

        public static SkyDome Create(Transform parent)
        {
            var go = new GameObject("[OpenVCO Sky]");
            go.transform.SetParent(parent, false);
            var d = go.AddComponent<SkyDome>();
            d.Build();
            return d;
        }

        void Build()
        {
            var shader = Shader.Find("OpenVCO/Sky");
            _side = new Material(shader) { name = "sky side" };
            _up = new Material(shader) { name = "sky up" };
            _sideRenderer = Part("side", SideMesh(), _side);
            _upRenderer = Part("up", TopMesh(), _up);
        }

        MeshRenderer Part(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        const float Bottom = -0.08f, Top = 1f;

        // Panels in file order around the horizon, clockwise from +Z seen from above (order inferred from the panels' seams).
        static Mesh SideMesh()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3[] corners = { new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1) };
            for (int p = 0; p < 4; p++)
            {
                var a = corners[p]; var b = corners[(p + 1) % 4];
                // VcoAssets uploads every .tx with the image top at v = 1 (DXT as-is, uncompressed row-flipped): v = 1 - image row fraction.
                float vTop = 1f - p / 4f, vBottom = 1f - (p + 1) / 4f;
                int i = v.Count;
                v.Add(new Vector3(a.x, Bottom, a.z)); uv.Add(new Vector2(0, vBottom));
                v.Add(new Vector3(b.x, Bottom, b.z)); uv.Add(new Vector2(1, vBottom));
                v.Add(new Vector3(b.x, Top, b.z)); uv.Add(new Vector2(1, vTop));
                v.Add(new Vector3(a.x, Top, a.z)); uv.Add(new Vector2(0, vTop));
                t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            var m = new Mesh { name = "sky side" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        static Mesh TopMesh()
        {
            var m = new Mesh { name = "sky up" };
            m.vertices = new[] { new Vector3(-1, Top, 1), new Vector3(1, Top, 1), new Vector3(1, Top, -1), new Vector3(-1, Top, -1) };
            m.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        public void Apply(WeatherHour w) => Apply(w, w.SkyNumber, w.SkyNumber, 0f);

        /// <summary>The hour's sky picture skyA cross-faded into the next hour's skyB by blend (0..1, the smooth clock's
        /// progress through the hour); the 0.70 client switched pictures at once, here they dissolve, and the sea's
        /// reflection of the sky (globals _VcoSkySide2 / _VcoSkyUp2 / _VcoSkyBlend) fades with them.</summary>
        public void Apply(WeatherHour w, int skyA, int skyB, float blend)
        {
            if (skyA != _sky)
            {
                _sky = skyA;
                var (side, up) = Load(_sky);
                _side.SetTexture("_BaseMap", side);
                _up.SetTexture("_BaseMap", up);
            }
            if (skyB != _sky2)
            {
                _sky2 = skyB;
                var (side2, up2) = Load(_sky2);
                _side.SetTexture("_BaseMap2", side2);
                _up.SetTexture("_BaseMap2", up2);
            }
            // a missing picture of the next hour keeps this hour's
            float k = skyB == skyA || _side.GetTexture("_BaseMap2") == null || _up.GetTexture("_BaseMap2") == null ? 0f : Mathf.Clamp01(blend);
            _side.SetFloat("_Blend", k);
            _up.SetFloat("_Blend", k);
            Shader.SetGlobalTexture("_VcoSkySide2", k > 0f ? _side.GetTexture("_BaseMap2") : _side.GetTexture("_BaseMap"));
            Shader.SetGlobalTexture("_VcoSkyUp2", k > 0f ? _up.GetTexture("_BaseMap2") : _up.GetTexture("_BaseMap"));
            Shader.SetGlobalFloat("_VcoSkyBlend", k);
            var tint = Color.Lerp(Color.white, w.SkyColor, 0.5f) * 1.05f;
            foreach (var m in new[] { _side, _up })
            {
                m.SetColor("_Tint", tint);
                m.SetColor("_FogColor", w.FogColor);
                m.SetFloat("_HorizonFade", 0.12f);
            }
            _up.SetFloat("_HorizonFade", 0.001f);
            // the ocean reflects this sky picture (Sea.dll reflects its sky cube): same textures, tint and horizon fog
            Shader.SetGlobalTexture("_VcoSkySide", _side.GetTexture("_BaseMap"));
            Shader.SetGlobalTexture("_VcoSkyUp", _up.GetTexture("_BaseMap"));
            Shader.SetGlobalColor("_VcoSkyTint", tint);
            Shader.SetGlobalColor("_VcoSkyFog", w.FogColor);
            Shader.SetGlobalFloat("_VcoSkySet", _side.GetTexture("_BaseMap") != null && _up.GetTexture("_BaseMap") != null ? 1f : 0f);
        }

        static (Texture2D, Texture2D) Load(int sky)
        {
            if (Cache.TryGetValue(sky, out var c)) return c;
            var loc = VcoAssets.Instance.Locator;
            Texture2D T(string n)
            {
                string p = loc.Find($"TEXTURES/WEATHER/SKIES/{sky}/{n}.tga.tx");
                var tex = p != null ? VcoAssets.Instance.Texture(p) : null;
                if (tex != null) { tex.wrapMode = TextureWrapMode.Clamp; tex.mipMapBias = -1.5f; } // keep the 1-pixel stars of the night skies
                return tex;
            }
            c = (T("sky_side"), T("sky_up"));
            Cache[sky] = c;
            return c;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            transform.position = cam.transform.position;
            float s = cam.farClipPlane * 0.5f;
            transform.localScale = new Vector3(s, s, s);
        }
    }
}
