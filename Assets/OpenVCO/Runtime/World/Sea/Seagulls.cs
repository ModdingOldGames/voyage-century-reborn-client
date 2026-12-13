// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/animals/src/t_seagulls.cpp
// (TSeagulls::Add / Execute / Frighten), GPL-3.0
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Seagulls over the sea as Storm's TSeagulls (VCO Animals.dll, resource/ini/animals.ini [seagulls]): "add count" birds
    /// at 40 + rand("height") m over the water, centres spread over "distance" round the camera and anchored in the world,
    /// circling at "angle speed" micro-radians per ms; after rand("circle time") ms a bird re-circles on a new radius
    /// (inner tangent, or the outer one towards the camera 1 in "far choice"); gunfire frightens them (double speed, more
    /// screams of "scream file") for "relax time" ms. MODELS/seagull.gm with a procedural wing flap.
    /// </summary>
    public sealed class Seagulls : MonoBehaviour
    {
        sealed class Bird { public Transform T; public float Angle, Speed, Radius, Height, Phase; public Vector2 Centre; public float CircleTime, CirclePassed, ScreamTime; }
        readonly List<Bird> _birds = new List<Bird>();
        bool _built, _active;
        float _radius = 30f, _height = 20f, _angleSpeed = 300f, _distance = 150f;
        int _count = 3, _circleTime = 1000, _farChoice = 3, _relaxTime = 10000, _screamTime = 40000, _scream = 28;
        bool _frightened; float _frightenLeft;
        static Seagulls _instance;

        /// <summary>Storm TSeagulls::Frighten (gunfire): angular speed x2 and screams more often for "relax time" ms.</summary>
        public static void FrightenAll()
        {
            var s = _instance;
            if (s == null || s._frightened || !s._active) return;
            s._frightened = true;
            s._frightenLeft = s._relaxTime;
            foreach (var b in s._birds) { b.Speed *= 2f; b.ScreamTime /= 4f; }
            s._screamTime >>= 1;
        }

        void Awake() => _instance = this;
        void OnDestroy() { if (_instance == this) _instance = null; }

        public bool Active
        {
            get => _active;
            set { _active = value; foreach (var b in _birds) if (b.T) b.T.gameObject.SetActive(value); }
        }

        public static Seagulls Create(Transform parent)
        {
            var go = new GameObject("[OpenVCO Seagulls]");
            go.transform.SetParent(parent, false);
            return go.AddComponent<Seagulls>();
        }

        void Build()
        {
            _built = true;
            var s = VcoIni.Load("ini/animals.ini")?.GetSection("seagulls");
            _count = Mathf.Clamp(VcoIni.I(s, "add count", 3), 1, 12);
            _radius = VcoIni.F(s, "radius", 30f);
            _height = VcoIni.F(s, "height", 20f);
            _angleSpeed = VcoIni.F(s, "angle speed", 300f); // micro-radians per ms (Storm va / 1e6 x dt)
            _distance = VcoIni.F(s, "distance", 150f);
            _circleTime = Mathf.Max(20, VcoIni.I(s, "circle time", 1000));
            _farChoice = Mathf.Max(1, VcoIni.I(s, "far choice", 3));
            _relaxTime = VcoIni.I(s, "relax time", 10000);
            _screamTime = Mathf.Max(16, VcoIni.I(s, "scream time", 40000));
            string scream = s?.Get("scream file")?.Trim();
            if (scream != null && scream.StartsWith("SE", System.StringComparison.OrdinalIgnoreCase) && int.TryParse(scream.Substring(2), out int se)) _scream = se - 5000;
            var loc = VcoAssets.Instance.Locator;
            string file = loc.FindModel("seagull.GM") ?? loc.Find("MODELS/seagull.gm");
            if (file == null) return;
            Mesh mesh;
            Material[] mats;
            try
            {
                var gm = GmModel.Load(file);
                mesh = VcoAssets.BuildMesh(gm, "seagull", out var objMats, false);
                mats = new Material[objMats.Length];
                for (int i = 0; i < objMats.Length; i++)
                {
                    string tex = null;
                    int mi = objMats[i];
                    if (mi >= 0 && mi < gm.Materials.Length)
                    {
                        int ti = gm.Materials[mi].DiffuseTexture;
                        if (ti >= 0 && ti < gm.Textures.Length) tex = loc.FindTexture(gm.Textures[ti], new List<string> { "", "MODELS/" }) ?? NearTexture(file, gm.Textures[ti]);
                    }
                    mats[i] = VcoAssets.Instance.ActorMaterial(tex);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] seagull: " + e.Message); return; }
            for (int i = 0; i < _count; i++)
            {
                var go = new GameObject("seagull " + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _birds.Add(new Bird { T = go.transform, Phase = Random.value * 10f });
                go.SetActive(_active);
            }
        }

        static string NearTexture(string model, string tex)
        {
            string p = Path.Combine(Path.GetDirectoryName(model) ?? "", tex + ".tx");
            return File.Exists(p) ? p : null;
        }

        static float Centered(float x) => (Random.value - 0.5f) * x;
        static float Upper(float x) => x * (0.5f + 0.5f * Random.value);

        /// <summary>Storm TSeagulls::Add: centres spread around the camera and anchored in the world, height 40 + rand(height)
        /// over the sea, radius and speed in the upper half of their maxima, a random direction.</summary>
        void Spawn(Vector3 cam)
        {
            foreach (var b in _birds)
            {
                b.Centre = new Vector2(cam.x + Centered(_distance), cam.z + Centered(_distance));
                b.Height = OceanWaves.SeaLevel + 40f + Random.value * _height;
                b.Radius = Upper(_radius);
                float op = Upper(_angleSpeed);
                b.Speed = Random.value < 0.5f ? op : -op;
                b.Angle = Random.value * Mathf.PI * 2f;
                b.CircleTime = Random.Range(0, _circleTime);
                b.CirclePassed = 0f;
                b.ScreamTime = Random.Range(0, _screamTime >> 3) << 3;
            }
        }

        void Update()
        {
            if (!_active) return;
            if (!_built) { Build(); var c0 = Camera.main; if (c0 != null) Spawn(c0.transform.position); }
            var cam = Camera.main;
            if (cam == null) return;
            var cp = cam.transform.position;
            float dt = Mathf.Min(Time.deltaTime, 0.1f) * 1000f;
            // the flock stays where it was put; a camera that has sailed far beyond it gets a new one around it
            bool near = false;
            foreach (var b in _birds) if (Mathf.Abs(b.Centre.x - cp.x) + Mathf.Abs(b.Centre.y - cp.z) < _distance * 2f + _radius * 2f) { near = true; break; }
            if (!near) Spawn(cp);
            if (_frightened)
            {
                _frightenLeft -= dt;
                if (_frightenLeft <= 0f) { _frightened = false; _screamTime <<= 1; foreach (var b in _birds) b.Speed /= 2f; }
            }
            float t = Time.time;
            foreach (var b in _birds)
            {
                if (b.T == null) continue;
                if (b.ScreamTime > 0f) b.ScreamTime -= dt;
                else
                {
                    b.ScreamTime = Random.Range(0, _screamTime >> 1) + (_screamTime >> 1);
                    Audio.VcoAudio.Effect(_scream, b.T.position);
                }
                b.Angle = Mathf.Repeat(b.Angle + b.Speed / 1000000f * dt, Mathf.PI * 2f);
                if (b.CirclePassed < b.CircleTime) b.CirclePassed += dt;
                else NewCircle(b, cp);
                var p = new Vector3(b.Centre.x + Mathf.Sin(b.Angle) * b.Radius, b.Height, b.Centre.y + Mathf.Cos(b.Angle) * b.Radius);
                // heading: the tangent of the circle (Storm ang.y = a +- pi/2)
                float heading = b.Speed > 0f ? b.Angle + Mathf.PI / 2f : b.Angle - Mathf.PI / 2f;
                b.T.position = p;
                float flap = Mathf.Sin(t * 9f + b.Phase) * 0.25f;
                b.T.rotation = Quaternion.Euler(0, heading * Mathf.Rad2Deg, -25f * Mathf.Sign(b.Speed));
                b.T.localScale = new Vector3(1f + flap * 0.3f, 1f - flap * 0.5f, 1f);
            }
        }

        /// <summary>Storm TSeagulls::Execute new circle: a new radius and time; the bird keeps flying on the tangent and
        /// re-circles on the inner side, or (when that brings it nearer the camera, 1 in "far choice") on the outer side
        /// turning the other way; the angular speed is scaled to keep the speed along the path.</summary>
        void NewCircle(Bird b, Vector3 cam)
        {
            float oldR = b.Radius;
            b.Radius = 2f + Random.value * _radius;
            b.CirclePassed = 0f;
            b.CircleTime = Mathf.Max(_circleTime / 20f, Random.value * _circleTime);
            float sa = Mathf.Sin(b.Angle), ca = Mathf.Cos(b.Angle);
            var n1 = new Vector2(b.Centre.x + sa * (b.Radius + oldR), b.Centre.y + ca * (b.Radius + oldR));
            var n2 = new Vector2(b.Centre.x + sa * (oldR - b.Radius), b.Centre.y + ca * (oldR - b.Radius));
            float d1 = Mathf.Abs(cam.x - n1.x) + Mathf.Abs(cam.z - n1.y), d2 = Mathf.Abs(cam.x - n2.x) + Mathf.Abs(cam.z - n2.y);
            b.Speed *= oldR / b.Radius;
            float delta = Centered(_angleSpeed / 5f);
            if ((b.Speed + delta) * b.Speed < 0f) b.Speed -= delta; else b.Speed += delta;
            float minSpeed = _radius * _angleSpeed / b.Radius;
            if (Mathf.Abs(b.Speed) < minSpeed / 2f) b.Speed = b.Speed > 0f ? minSpeed / 2f : -minSpeed / 2f;
            if (d1 < d2 && Random.Range(0, _farChoice) == 1)
            {
                b.Centre = n1;
                b.Speed = -b.Speed;
                b.Angle = Mathf.Repeat(b.Angle + Mathf.PI, Mathf.PI * 2f);
            }
            else b.Centre = n2;
        }
    }
}
