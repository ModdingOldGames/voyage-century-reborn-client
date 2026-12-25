using System;
using OpenVCO.World;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.Rooms
{
    /// <summary>The flames of an open fire in a camp of ours and the smoke over it, by day and night, while its state says that it
    /// burns. Its glow and light are SceneLights'. Less smoke with fewer weather effects in the settings, as tobacco.</summary>
    public sealed class CampFire : MonoBehaviour
    {
        const float Range = 90f;
        static Material _flameMat, _smokeMat;
        ParticleSystem _flames, _smoke;
        Func<bool> _on;
        float _size, _flameDue, _smokeDue;

        /// <param name="size">1 = a cooking fire of about half a metre.</param>
        internal static void Attach(Transform under, Vector3 at, float size, Func<bool> on)
        {
            var go = new GameObject("fire");
            go.transform.SetParent(under, false);
            go.transform.localPosition = at;
            var f = go.AddComponent<CampFire>();
            f._on = on; f._size = size;
        }

        static ParticleSystem System(Transform under, string name, Material mat, AnimationCurve grow, Gradient colours, int most)
        {
            var go = new GameObject(name);
            go.transform.SetParent(under, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true; main.playOnAwake = false; main.maxParticles = most; main.startSpeed = 0f;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, grow);
            var colour = ps.colorOverLifetime; colour.enabled = true; colour.color = colours;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        static Gradient Fade(Color from, Color to, float full, float peak)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, full), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        void Start()
        {
            if (!_flameMat)
            {
                _flameMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "camp flame" };
                _flameMat.SetTexture("_BaseMap", TobaccoSmoke.Soft("camp flame", 0f));
                _flameMat.SetFloat("_DstBlend", 1f); // added to the picture
                _smokeMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "camp smoke" };
                _smokeMat.SetTexture("_BaseMap", TobaccoSmoke.Soft("camp smoke", 0f));
            }
            _flames = System(transform, "flames", _flameMat, new AnimationCurve(new Keyframe(0f, .7f), new Keyframe(.25f, 1f), new Keyframe(1f, .15f)),
                Fade(new Color(1f, .72f, .30f), new Color(.85f, .18f, .03f), .15f, .9f), 60);
            _smoke = System(transform, "smoke", _smokeMat, new AnimationCurve(new Keyframe(0f, .25f), new Keyframe(1f, 1f)), Fade(Color.white, Color.white, .2f, 1f), 60);
        }

        void Update()
        {
            var cam = Camera.main;
            if (!cam || (cam.transform.position - transform.position).sqrMagnitude > Range * Range || !_on()) return;
            var wind = ParticleFx.WindDirection * (.1f + .5f * Mathf.Clamp01(CityWeather.Now.Wind));
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            if (Time.time >= _flameDue)
            {
                _flameDue = Time.time + Random.Range(.018f, .03f);
                var aside = Random.insideUnitCircle * (.16f * _size);
                p.position = transform.position + new Vector3(aside.x, .05f, aside.y);
                p.velocity = wind * .3f + Vector3.up * (Random.Range(1f, 1.7f) * Mathf.Sqrt(_size));
                p.startLifetime = Random.Range(.4f, .75f);
                p.startSize = Random.Range(.42f, .7f) * _size;
                p.startColor = Color.white;
                _flames.Emit(p, 1);
            }
            float share = TobaccoSmoke.Share;
            if (share <= 0f || Time.time < _smokeDue) return;
            _smokeDue = Time.time + Random.Range(.11f, .17f) / share;
            float hour = SceneEnvironment.Instance ? SceneEnvironment.Instance.HourF : 12f;
            float light = Mathf.Lerp(.16f, .72f, Mathf.Clamp01(Mathf.Min((hour - 5f) / 3f, (20.5f - hour) / 3f)));
            p.position = transform.position + Vector3.up * (.55f * _size);
            p.velocity = wind + new Vector3(Random.Range(-.08f, .08f), Random.Range(.6f, .9f), Random.Range(-.08f, .08f));
            p.startLifetime = Random.Range(3.5f, 5.5f);
            p.startSize = Random.Range(1.1f, 1.7f) * _size;
            p.startColor = new Color(light, light, light * 1.02f, .34f);
            _smoke.Emit(p, 1);
        }
    }
}
