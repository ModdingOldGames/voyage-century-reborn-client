using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.World
{
    /// <summary>
    /// A storm seen from the world map (OpenVCO; scene 1000xxx). The 2007 Weather.dll draws its rain in a box round a
    /// street-level camera and its lightning on the horizon; the world map's camera looks down on a 1/22 miniature from high
    /// above, where neither shows (audit-discoveries-sea, storm item). While the server keeps the ship in a storm cell
    /// (WeatherType 5, wind 4, SceneEnvironment.StormCell) this draws, between the 3D view and the game UI: the sky's grey
    /// over the sea (dark tint), cloud shadows drifting with the wind, a ragged cloud edge round the view, and two layers
    /// of rain streaks slanted by the wind. It fades in and out over a few seconds. Lightning flashes and thunder come
    /// from WeatherFx (its bolt is put inside the view on the world map). Procedural textures: no assets.
    /// </summary>
    public sealed class WorldMapStorm : MonoBehaviour
    {
        public bool Active;
        public float Level { get; private set; }
        GameObject _root;
        Image _tint;
        RawImage _clouds, _edge, _rainFar, _rainNear;
        static Texture2D _rainTex, _cloudTex, _edgeTex;

        void LateUpdate()
        {
            float target = Active ? 1f : 0f;
            Level = Mathf.MoveTowards(Level, target, Time.deltaTime / 3f);
            Shader.SetGlobalFloat("_VcoStorm", Level);
            if (Level <= 0f) { if (_root != null && _root.activeSelf) _root.SetActive(false); return; }
            if (_root == null) Build();
            if (!_root.activeSelf) _root.SetActive(true);
            float t = Time.time;
            var wind = ParticleFx.WindDirection;
            var w2 = new Vector2(wind.x, wind.z);
            if (w2.sqrMagnitude < 1e-4f) w2 = new Vector2(0.6f, -0.8f);
            w2.Normalize();
            // a low view (the player's own angle) shows the storm sky itself (SkyDome.Overcast): the painted cloud shadows and
            // the cloud wall, made for looking down, step back there, and the tint more so at night
            var cam = Camera.main;
            float pitch = cam != null ? Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x) : 60f;
            float low = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 34f, pitch));
            float dark = SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : 0f;
            _tint.color = new Color(0.07f, 0.09f, 0.12f, 0.42f * Level * Mathf.Lerp(1f, Mathf.Lerp(0.6f, 0.3f, dark), low));
            _clouds.color = new Color(1f, 1f, 1f, 0.55f * Level * Mathf.Lerp(1f, 0.15f, low));
            _clouds.uvRect = new Rect(-w2.x * t * 0.012f, -w2.y * t * 0.012f, 1.6f, 0.9f);
            _edge.color = new Color(1f, 1f, 1f, 0.9f * Level * Mathf.Lerp(1f, 0.2f, low));
            _rainFar.color = new Color(0.78f, 0.82f, 0.88f, 0.35f * Level);
            _rainNear.color = new Color(0.85f, 0.88f, 0.92f, 0.5f * Level);
            // the streaks fall down the screen and drift sideways with the wind's screen direction
            float side = Mathf.Clamp(w2.x, -1f, 1f);
            _rainFar.uvRect = new Rect(Mathf.Repeat(-side * t * 0.35f, 1f), Mathf.Repeat(t * 1.6f, 1f), 3f, 1.7f);
            _rainNear.uvRect = new Rect(Mathf.Repeat(-side * t * 0.6f, 1f), Mathf.Repeat(t * 2.6f, 1f), 1.6f, 0.9f);
            float tilt = -side * 14f;
            _rainFar.rectTransform.localRotation = Quaternion.Euler(0, 0, tilt);
            _rainNear.rectTransform.localRotation = Quaternion.Euler(0, 0, tilt);
        }

        void OnDisable() { Shader.SetGlobalFloat("_VcoStorm", 0f); if (_root != null) _root.SetActive(false); Level = 0f; }

        void Build()
        {
            _root = new GameObject("WorldMapStorm", typeof(Canvas));
            _root.transform.SetParent(transform, false);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -60; // under the lightning flash (-50) and every game UI canvas
            _tint = Layer<Image>("tint", 0f);
            _tint.sprite = null;
            _clouds = Layer<RawImage>("clouds", 0f); _clouds.texture = CloudTexture();
            _edge = Layer<RawImage>("edge", 0f); _edge.texture = EdgeTexture();
            _rainFar = Layer<RawImage>("rainFar", 0.25f); _rainFar.texture = RainTexture();
            _rainNear = Layer<RawImage>("rainNear", 0.25f); _rainNear.texture = RainTexture();
        }

        T Layer<T>(string name, float overscan) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(T));
            go.transform.SetParent(_root.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(-overscan, -overscan); rt.anchorMax = new Vector2(1f + overscan, 1f + overscan);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var g = go.GetComponent<T>();
            g.raycastTarget = false;
            return g;
        }

        static Texture2D RainTexture()
        {
            if (_rainTex != null) return _rainTex;
            const int n = 256;
            var px = new Color32[n * n];
            var rnd = new System.Random(2007);
            for (int s = 0; s < 70; s++)
            {
                int x = rnd.Next(n), y0 = rnd.Next(n), len = 18 + rnd.Next(40);
                byte a0 = (byte)(70 + rnd.Next(120));
                for (int k = 0; k < len; k++)
                {
                    int y = (y0 + k) % n;
                    byte a = (byte)(a0 * Mathf.Sin(Mathf.PI * k / len));
                    int i = y * n + x;
                    if (a > px[i].a) px[i] = new Color32(255, 255, 255, a);
                }
            }
            _rainTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "storm-rain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            _rainTex.SetPixels32(px); _rainTex.Apply();
            return _rainTex;
        }

        static float Fbm(float x, float y)
        {
            float v = 0f, a = 0.5f, f = 1f;
            for (int o = 0; o < 4; o++) { v += a * Mathf.PerlinNoise(x * f + 31.7f * o, y * f + 17.3f * o); a *= 0.5f; f *= 2f; }
            return v / 0.9375f;
        }

        // tileable cloud shadows: Perlin noise wrapped on a torus (4D-free trick: blend the four tile corners)
        static Texture2D CloudTexture()
        {
            if (_cloudTex != null) return _cloudTex;
            const int n = 256; const float s = 4f;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (float)x / n, v = (float)y / n;
                    float a = Fbm(u * s, v * s) * (1 - u) * (1 - v) + Fbm((u + 1) * s, v * s) * u * (1 - v)
                            + Fbm(u * s, (v + 1) * s) * (1 - u) * v + Fbm((u + 1) * s, (v + 1) * s) * u * v;
                    float d = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((a - 0.42f) * 3f));
                    px[y * n + x] = new Color32(16, 20, 26, (byte)(d * 200));
                }
            _cloudTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "storm-clouds", wrapMode = TextureWrapMode.Repeat };
            _cloudTex.SetPixels32(px); _cloudTex.Apply();
            return _cloudTex;
        }

        // the storm's ragged cloud wall round the edge of the view
        static Texture2D EdgeTexture()
        {
            if (_edgeTex != null) return _edgeTex;
            const int n = 256;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (n - 1f) * 2f - 1f, v = y / (n - 1f) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u * 0.8f + v * v);
                    float rag = (Fbm(x * 0.035f, y * 0.035f) - 0.5f) * 0.45f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((r + rag - 0.72f) / 0.45f));
                    px[y * n + x] = new Color32(22, 26, 32, (byte)(a * 235));
                }
            _edgeTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "storm-edge", wrapMode = TextureWrapMode.Clamp };
            _edgeTex.SetPixels32(px); _edgeTex.Apply();
            return _edgeTex;
        }
    }
}
