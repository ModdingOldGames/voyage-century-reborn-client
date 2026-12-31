using OpenVCO.Core;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Control Panel SET DISPLAY options (ClientConfig, system_set.ini [display]) as rendering switches:
    /// brightness (SceneEnvironment light multiplier), "Effects of particles" (ParticleFx / rain density), "Dynamic light
    /// effects" (night glows, ship halos), "Inverted image on the water" + "Quantity of inverted image" (ocean reflection),
    /// "Water bubbles" (ocean bump), "Ripple on water surface" (ship wakes), "Character's shadow amount" + "Scene
    /// Projection" (actor ground shadows: own / everyone else), "Environment model display distance" (camera far plane and
    /// how far other characters are drawn). Name plates follow GAME FUNCTIONS "permanently display player names".
    /// </summary>
    public static class DisplayOptions
    {
        static ClientConfig C => ClientConfig.Current;

        /// <summary>Bumped on every Apply so components can re-read cheaply.</summary>
        public static int Version { get; private set; }

        public static float Particles => Mathf.Clamp01(C.FxParticles / 100f);
        public static bool Glows => C.DynamicLight;
        /// <summary>OpenVCO dynamic lighting: sun / moon key light on characters and ships, lamps as point lights (SceneUnlit
        /// VcoLight). The original's "Dynamic light effects" checkbox (and the login Settings) switches it with the glows.</summary>
        public static bool Lighting => C.DynamicLight;
        /// <summary>Key light strength (0 = flat, as the original) and the lamps' gain.</summary>
        public static float KeyStrength = 0.85f, LampGain = 1f, Relief = 0.012f, Spec = 0.35f, ShadowDark = 0.6f, BakedShadow = 0.55f, Ao = 1f;

        /// <summary>Shader globals of the dynamic lighting; SceneEnvironment sets the key direction and colour per hour.</summary>
        public static void ApplyLighting(Vector3 keyDir, Color keyColor)
        {
            Shader.SetGlobalFloat("_VcoLighting", Lighting ? 1f : 0f);
            Shader.SetGlobalVector("_VcoKeyDir", keyDir.normalized);
            Shader.SetGlobalColor("_VcoKeyColor", keyColor);
            Shader.SetGlobalFloat("_VcoKeyStrength", KeyStrength);
            Shader.SetGlobalFloat("_VcoLampGain", LampGain);
            Shader.SetGlobalFloat("_VcoBump", Relief);
            Shader.SetGlobalFloat("_VcoSpec", Spec);
            Shader.SetGlobalFloat("_VcoShadow", ShadowDark);
            Shader.SetGlobalFloat("_VcoBakedShadow", BakedShadow);
            Shader.SetGlobalFloat("_VcoAo", Ao);
        }
        public static float Reflection => C.WaterReflection ? Mathf.Clamp01(C.ReflectionAmount / 100f) : 0f;
        public static bool Bump => C.WaterBubbles;
        public static bool ShipTrails => C.WaterRipple;
        /// <summary>"Special effects for player" (UseStatusEffect): what poison, healing and strengthening show on a body. They are still heard.</summary>
        public static bool StatusEffects => C.FxPlayer;
        public static float OwnShadow => Mathf.Clamp01(C.RoleShadow / 100f);
        public static float OtherShadow => C.SceneShadow ? OwnShadow : 0f;
        /// <summary>0.35 .. 1 of the fog-derived far plane.</summary>
        public static float FarScale => Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(C.ModelDistance / 100f));
        /// <summary>Distance (m) up to which other characters are drawn (ships x4).</summary>
        public static float ActorRange => Mathf.Lerp(45f, 260f, Mathf.Clamp01(C.ModelDistance / 100f));

        /// <summary>Spawn gate for optional particle effects: none at 0, all at 100.</summary>
        public static bool AllowParticle() => Particles >= 0.999f || (Particles > 0f && Random.value < Particles);

        public static void Apply()
        {
            Version++;
            LitShadows.Refresh();
            // until a scene sets the hour's key light: a late-afternoon sun from the front left (login and select stages)
            if (SceneEnvironment.Instance == null) ApplyLighting(new Vector3(0.45f, -0.6f, 0.65f), Color.white);
            if (SceneEnvironment.Instance != null) SceneEnvironment.Instance.Refresh();
        }
    }

    /// <summary>
    /// Renderers that cast the sun's / moon's shadow while dynamic lighting is on (characters, ships, scenery); off, they
    /// cast none, as the original (blob shadows only). DisplayOptions.Apply re-applies the switch to the living ones.
    /// </summary>
    public static class LitShadows
    {
        static readonly System.Collections.Generic.List<Renderer> Renderers = new System.Collections.Generic.List<Renderer>();
        static int _applied = -1;

        public static void Register(Renderer r)
        {
            if (r == null) return;
            Set(r);
            Renderers.Add(r);
            if (Renderers.Count % 512 == 0) Renderers.RemoveAll(x => x == null);
        }

        static void Set(Renderer r)
        {
            bool on = DisplayOptions.Lighting;
            r.shadowCastingMode = on ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = on;
        }

        public static void Refresh()
        {
            if (_applied == DisplayOptions.Version) return;
            _applied = DisplayOptions.Version;
            Renderers.RemoveAll(x => x == null);
            foreach (var r in Renderers) Set(r);
        }
    }

    /// <summary>A soft dark disc under an actor (the client's role shadow), faded by the shadow options.</summary>
    public sealed class BlobShadow : MonoBehaviour
    {
        static Material _mat;
        static Mesh _quad;
        public bool Own;
        public float Radius = 0.5f;
        /// <summary>Extra opacity factor (a corpse fading out, EntityView).</summary>
        public float Fade = 1f;
        MeshRenderer _r;
        MaterialPropertyBlock _block;

        public static BlobShadow Attach(Transform actor, float radius, bool own)
        {
            var t = actor.Find("blob shadow");
            var s = t != null ? t.GetComponent<BlobShadow>() : null;
            if (s == null)
            {
                var go = new GameObject("blob shadow");
                go.transform.SetParent(actor, false);
                s = go.AddComponent<BlobShadow>();
                go.AddComponent<MeshFilter>().sharedMesh = Quad();
                s._r = go.AddComponent<MeshRenderer>();
                s._r.sharedMaterial = Material();
                s._r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s._block = new MaterialPropertyBlock();
            }
            s.Own = own;
            s.Radius = Mathf.Clamp(radius, 0.25f, 2f);
            s.transform.localPosition = new Vector3(0, 0.04f, 0);
            s.transform.localRotation = Quaternion.Euler(90, 0, 0);
            s.transform.localScale = Vector3.one * s.Radius * 2.6f;
            return s;
        }

        void LateUpdate()
        {
            float a = (Own ? DisplayOptions.OwnShadow : DisplayOptions.OtherShadow) * 0.5f;
            if (SceneEnvironment.Instance != null) a *= Mathf.Lerp(1f, 0.55f, SceneEnvironment.Instance.Darkness);
            a *= Fade;
            _r.enabled = a > 0.01f;
            if (!_r.enabled) return;
            _block.SetColor("_BaseColor", new Color(1, 1, 1, a));
            _r.SetPropertyBlock(_block);
        }

        static Mesh Quad()
        {
            if (_quad != null) return _quad;
            _quad = new Mesh { name = "blob" };
            _quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
            _quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quad.RecalculateBounds();
            return _quad;
        }

        static Material Material()
        {
            if (_mat != null) return _mat;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "blob" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    byte al = (byte)(255 * Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 1f, d)));
                    px[y * n + x] = new Color32(0, 0, 0, al);
                }
            tex.SetPixels32(px);
            tex.Apply();
            _mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "blob shadow", renderQueue = 2990 };
            _mat.SetTexture("_BaseMap", tex);
            return _mat;
        }
    }
}
