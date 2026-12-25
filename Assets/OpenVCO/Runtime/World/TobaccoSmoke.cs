using System;
using OpenVCO.Core;
using OpenVCO.Formats.Actors;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World
{
    /// <summary>Tobacco smoke of everybody who smokes, townsfolk (Town/TownSmoking) and players (PlayerSmoke): one small particle system
    /// for all, thinner with fewer weather effects in the settings, and the glow in the bowl after dark.</summary>
    public static class TobaccoSmoke
    {
        /// <summary>When a smoker's next bit of smoke is due.</summary>
        public sealed class Plume { internal float NextWisp, NextPuff; }

        static ParticleSystem _smoke;
        static Material _smokeMat, _emberMat;
        static Mesh _emberQuad;
        static int _drifted;
        /// <summary>Smoke is drawn this near to the camera (m).</summary>
        public static float Range = 20f;
        public static int Alive => _smoke ? _smoke.particleCount : 0;
        public static void Clear() { if (_smoke) _smoke.Clear(); }

        internal static Texture2D Soft(string name, float core)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Clamp01(1f - new Vector2((x + .5f) / n * 2f - 1f, (y + .5f) / n * 2f - 1f).magnitude);
                    float v = Mathf.SmoothStep(0f, 1f, r) * r + core * Mathf.Pow(r, 6f);
                    byte a = (byte)(255f * Mathf.Clamp01(v));
                    px[y * n + x] = core > 0f ? new Color32(a, a, a, 255) : new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }

        static ParticleSystem Smokes()
        {
            if (_smoke) return _smoke;
            var go = new GameObject("[OpenVCO Tobacco smoke]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _smoke = go.AddComponent<ParticleSystem>();
            _smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _smoke.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true; main.playOnAwake = false; main.maxParticles = 240; main.startSpeed = 0f;
            var emission = _smoke.emission; emission.enabled = false;
            var shape = _smoke.shape; shape.enabled = false;
            var size = _smoke.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .12f), new Keyframe(.35f, .5f), new Keyframe(1f, 1f)));
            var colour = _smoke.colorOverLifetime; colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(.55f, .5f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;
            var drag = _smoke.limitVelocityOverLifetime; drag.enabled = true; drag.limit = 10f; drag.drag = 1.7f; drag.multiplyDragByParticleSize = false; drag.multiplyDragByParticleVelocity = false;
            var force = _smoke.forceOverLifetime; force.enabled = true; force.space = ParticleSystemSimulationSpace.World;
            if (!_smokeMat)
            {
                _smokeMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "tobacco smoke" };
                _smokeMat.SetTexture("_BaseMap", Soft("tobacco smoke", 0f));
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _smokeMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _smoke.Play();
            return _smoke;
        }

        /// <summary>How much smoke the settings leave, 0..1: none with the weather effects off, half with few.</summary>
        internal static float Share => ClientConfig.Current.WeatherEffects <= 0 ? 0f : (ClientConfig.Current.WeatherEffects == 1 ? .5f : 1f) * Mathf.Clamp01(ClientConfig.Current.FxParticles / 100f);

        static bool Near(Vector3 at)
        {
            var cam = Camera.main;
            return cam && (cam.transform.position - at).sqrMagnitude < Range * Range;
        }

        /// <summary>A thread of smoke from the bowl, and what he breathes out: it starts thin at the lips, a little to the side (degrees), and drifts off with the wind.</summary>
        public static void Emit(Plume plume, Vector3? ember, Vector3 lips, Vector3 ahead, float aside, in Smoking.Moment m, float size, float hour)
        {
            float share = Share;
            if (share <= 0f || !Near(lips)) return;
            Drift();
            float light = Mathf.Lerp(.30f, .86f, Mathf.Clamp01(Mathf.Min((hour - 5f) / 3f, (20.5f - hour) / 3f)));
            var tone = new Color(light, light * 1.01f, light * 1.03f, 1f);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            if (ember.HasValue && Time.time >= plume.NextWisp)
            {
                plume.NextWisp = Time.time + Random.Range(.15f, .22f) / share;
                p.position = ember.Value; p.velocity = new Vector3(Random.Range(-.02f, .02f), Random.Range(.20f, .27f), Random.Range(-.02f, .02f));
                p.startLifetime = Random.Range(2f, 2.8f); p.startSize = Random.Range(.09f, .13f);
                tone.a = .15f + .08f * m.Draw; p.startColor = tone;
                Smokes().Emit(p, 1);
            }
            if (m.Breath <= .05f || Time.time < plume.NextPuff) return;
            plume.NextPuff = Time.time + .055f / share;
            var way = Quaternion.AngleAxis(aside, Vector3.up) * ahead;
            p.position = lips + way * .015f;
            p.velocity = way * Random.Range(.48f, .66f) + new Vector3(Random.Range(-.03f, .03f), Random.Range(-.10f, -.02f), Random.Range(-.03f, .03f));
            p.startLifetime = Random.Range(2.1f, 3.1f); p.startSize = Random.Range(.20f, .30f) * size;
            tone.a = .11f * m.Breath; p.startColor = tone;
            Smokes().Emit(p, 1);
        }

        static void Drift()
        {
            if (!_smoke || _drifted == Time.frameCount) return;
            _drifted = Time.frameCount;
            var force = _smoke.forceOverLifetime;
            var wind = CityWeather.Indoors ? Vector3.zero : ParticleFx.WindDirection * (.05f + .16f * Mathf.Clamp01(CityWeather.Now.Wind));
            force.x = wind.x; force.y = .07f; force.z = wind.z;
        }

        /// <summary>A faint glow over tobacco or coals after dark, stronger while he draws.</summary>
        public static void Glow(ref Transform glow, Transform on, Vector3 at, float size, float draw, bool dark)
        {
            bool lit = dark && Near(on.position);
            if (!lit) { if (glow) glow.gameObject.SetActive(false); return; }
            var cam = Camera.main;
            if (!glow)
            {
                if (!_emberMat)
                {
                    _emberMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "ember glow" };
                    _emberMat.SetTexture("_BaseMap", Soft("ember glow", .5f));
                    _emberMat.SetFloat("_SrcBlend", 1f); _emberMat.SetFloat("_DstBlend", 1f);
                    _emberMat.SetColor("_BaseColor", new Color(.62f, .20f, .05f, 1f));
                    _emberQuad = new Mesh { name = "ember glow", vertices = new[] { new Vector3(-1, -1), new Vector3(-1, 1), new Vector3(1, 1), new Vector3(1, -1) },
                        uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }, colors = new[] { Color.white, Color.white, Color.white, Color.white }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
                }
                var go = new GameObject("ember glow");
                go.transform.SetParent(on, false);
                go.AddComponent<MeshFilter>().sharedMesh = _emberQuad;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = _emberMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                glow = go.transform;
            }
            glow.gameObject.SetActive(true);
            glow.localPosition = at;
            glow.rotation = cam.transform.rotation;
            glow.position -= cam.transform.forward * .02f;
            glow.localScale = Vector3.one * (size * (1f + .7f * draw + .06f * Mathf.Sin(Time.time * 5.3f)));
        }
    }
}
