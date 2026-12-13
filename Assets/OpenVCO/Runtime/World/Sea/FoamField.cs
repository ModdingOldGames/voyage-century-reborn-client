using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Enhanced water: persistent ship foam. A toroidal world-space field (size x size metres round the camera, R32 float,
    /// 512 texels Enhanced / 1024 High) that every moving ship of <see cref="ShipWakes"/> stamps each frame (stern churn,
    /// hull-side shedding, bow crest, Kelvin cusps; shader OpenVCO/FoamField) and that decays with an e-folding time of
    /// <see cref="Decay"/> seconds while it spreads slowly, so a wake stays where it was laid down (also after a turn or a
    /// stop) and dissolves over ~15-20 s instead of following the ship and fading by distance. The ocean shader
    /// (OceanEnhanced) reads it at frac(xz / size) as _VcoFoamField with _VcoFoamCenter (centre xz, size, on).
    /// </summary>
    public static class FoamField
    {
        public const float Size = 512f;
        /// <summary>E-folding time of the foam in seconds (12 % left after 15 s, 6 % after 20 s).</summary>
        public static float Decay = 7f;
        /// <summary>Spreading of the trail, m^2/s (sigma ~4 m after 15 s).</summary>
        public static float Diffusion = 0.5f;
        static RenderTexture _a, _b;
        static Material _mat;
        static Vector2 _prev;
        static bool _live;
        static float _pending;
        /// <summary>Update rate of the field (decay, spreading and stamps), independent of the frame rate.</summary>
        public const float StepSeconds = 1f / 60f;
        public static int Frames { get; private set; }

        public static bool Active => _live;

        static RenderTexture Make(int res)
        {
            // 32-bit float: a half-float target loses up to one ulp (~5e-4) per write when the GPU truncates, which at
            // hundreds of frames a second ate the trail in ~2 s (player at 1000 fps); the field also steps at 60 Hz
            var fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat) ? RenderTextureFormat.RFloat
                : SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf) ? RenderTextureFormat.RHalf : RenderTextureFormat.ARGBHalf;
            var rt = new RenderTexture(res, res, 0, fmt, RenderTextureReadWrite.Linear)
            {
                name = "foam field", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, useMipMap = false,
                autoGenerateMips = false,
            };
            rt.Create();
            return rt;
        }

        static void Clear(RenderTexture rt)
        {
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = old;
        }

        public static void Release()
        {
            if (_a != null) { _a.Release(); Object.Destroy(_a); _a = null; }
            if (_b != null) { _b.Release(); Object.Destroy(_b); _b = null; }
            _live = false;
            Shader.SetGlobalVector("_VcoFoamCenter", Vector4.zero);
        }

        /// <summary>Called by the ocean every frame after ShipWakes.Publish (the stamps read the same ship arrays).</summary>
        public static void Tick(Camera cam)
        {
            if (!WaterQuality.IsEnhanced || cam == null)
            {
                if (_live || _a != null) Release();
                return;
            }
            if (_mat == null)
            {
                var sh = Shader.Find("OpenVCO/FoamField");
                if (sh == null) return;
                _mat = new Material(sh) { name = "foam field" };
            }
            int res = WaterQuality.IsHigh ? 1024 : 512;
            if (_a == null || _a.width != res)
            {
                Release();
                _a = Make(res); _b = Make(res);
                Clear(_a); Clear(_b);
            }
            var p = cam.transform.position;
            var c = new Vector2(p.x, p.z);
            if (!_live) { _prev = c; _live = true; }
            _pending += Time.deltaTime;
            if (_pending < StepSeconds && Frames > 0)
            {
                Shader.SetGlobalTexture("_VcoFoamField", _a);
                Shader.SetGlobalVector("_VcoFoamCenter", new Vector4(_prev.x, _prev.y, Size, 1f));
                return;
            }
            float dt = Mathf.Clamp(_pending, 0f, 0.2f);
            _pending = 0f;
            float h = Size / res;
            _mat.SetVector("_FoamCenter", new Vector4(c.x, c.y, _prev.x, _prev.y));
            _mat.SetVector("_FoamParams", new Vector4(Size, res, dt, Mathf.Exp(-dt / Mathf.Max(0.1f, Decay))));
            _mat.SetFloat("_FoamDiff", Mathf.Clamp(Diffusion * dt / (h * h), 0f, 0.24f));
            Graphics.Blit(_a, _b, _mat, 0);
            (_a, _b) = (_b, _a);
            _prev = c;
            Frames++;
            Shader.SetGlobalTexture("_VcoFoamField", _a);
            Shader.SetGlobalVector("_VcoFoamCenter", new Vector4(c.x, c.y, Size, 1f));
        }
    }
}
