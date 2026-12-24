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
        int _sky = -1, _sky2 = -1;
        (Texture2D Side, Texture2D Up) _textures, _nextTextures;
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
            var material = new Material(Shader.Find("OpenVCO/Sky")) { name = "weather sky" };
            Part("side", SideMesh(), material);
            Part("up", TopMesh(), material);
        }

        void Part(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        const float Bottom = -0.08f, Top = 1f;

        static Mesh SideMesh()
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Vector3[] corners = { new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1) };
            for (int p = 0; p < 4; p++)
            {
                var a = corners[p]; var b = corners[(p + 1) % 4];
                int i = v.Count;
                v.Add(new Vector3(a.x, Bottom, a.z));
                v.Add(new Vector3(b.x, Bottom, b.z));
                v.Add(new Vector3(b.x, Top, b.z));
                v.Add(new Vector3(a.x, Top, a.z));
                t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            var m = new Mesh { name = "sky side" };
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        static Mesh TopMesh()
        {
            var m = new Mesh { name = "sky up" };
            m.vertices = new[] { new Vector3(-1, Top, 1), new Vector3(1, Top, 1), new Vector3(1, Top, -1), new Vector3(-1, Top, -1) };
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
                _textures = Load(skyA);
            }
            if (skyB != _sky2)
            {
                _sky2 = skyB;
                _nextTextures = Load(skyB);
            }
            // a missing picture of the next hour keeps this hour's
            float k = skyB == skyA || _nextTextures.Side == null || _nextTextures.Up == null ? 0f : Mathf.Clamp01(blend);
            Shader.SetGlobalTexture("_VcoSkySide2", k > 0f ? _nextTextures.Side : _textures.Side);
            Shader.SetGlobalTexture("_VcoSkyUp2", k > 0f ? _nextTextures.Up : _textures.Up);
            Shader.SetGlobalFloat("_VcoSkyBlend", k);
            var tint = Color.Lerp(Color.white, w.SkyColor, 0.5f) * 1.05f;
            // The sky dome and water reflections sample the same textures, tint and horizon fog.
            Shader.SetGlobalTexture("_VcoSkySide", _textures.Side);
            Shader.SetGlobalTexture("_VcoSkyUp", _textures.Up);
            Shader.SetGlobalColor("_VcoSkyTint", tint);
            Shader.SetGlobalColor("_VcoSkyFog", w.FogColor);
            Shader.SetGlobalFloat("_VcoSkySet", _textures.Side != null && _textures.Up != null ? 1f : 0f);
        }

        /// <summary>City weather: how far the 0.70 storm skies (30619 by day, 32005 by night) cover the hour's own, and how
        /// high the mist stands. Set after Apply; 0 everywhere else.</summary>
        public void Overcast(float clouds, float night, float mist)
        {
            if (clouds > 0.001f)
            {
                var day = Load(30619); var dark = Load(32005);
                if (day.Item1 == null || day.Item2 == null || dark.Item1 == null || dark.Item2 == null) clouds = 0f;
                else
                {
                    Shader.SetGlobalTexture("_VcoSkySide3", day.Item1);
                    Shader.SetGlobalTexture("_VcoSkyUp3", day.Item2);
                    Shader.SetGlobalTexture("_VcoSkySide4", dark.Item1);
                    Shader.SetGlobalTexture("_VcoSkyUp4", dark.Item2);
                }
            }
            Shader.SetGlobalFloat("_VcoOvercast", Mathf.Clamp01(clouds));
            Shader.SetGlobalFloat("_VcoOvercastNight", Mathf.Clamp01(night));
            Shader.SetGlobalFloat("_VcoSkyMist", Mathf.Clamp01(mist));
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
