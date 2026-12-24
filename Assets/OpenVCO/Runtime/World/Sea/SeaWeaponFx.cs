using System.Collections;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Sea weapons as the captain sees them (server docs/sea-combat.md 6d, SeaEvent kinds MineLaid / MineBlast / MineGone /
    /// Accident / Splash / Thrower): floating mines with their trigger ring (yellow own, red hostile), mine blasts (the client's
    /// shuileibaozha effect: "wy smoke_fire", "wy explosion" + water column, sound 8), burning / smoking / leaking ships for the
    /// accident's seconds, splash rings of water spouts around a volley's target, and the arc of a fire / smoke thrower.
    /// Particles come from the client's particles.ini through ParticleFx; mines and rings are drawn with OpenVCO/Line.
    /// </summary>
    public sealed class SeaWeaponFx : MonoBehaviour
    {
        public static SeaWeaponFx Instance { get; private set; }

        sealed class MineView
        {
            public GameObject Root;
            public Transform Body;
            public LineRenderer Ring;
            public float Fuse, Laid;
            public Vector3 At;
        }

        readonly Dictionary<int, MineView> _mines = new Dictionary<int, MineView>();
        static Material _iron, _own, _hostile;
        static Mesh _sphere, _spike;

        public int MinesShown => _mines.Count;
        public int Blasts { get; private set; }
        public int Accidents { get; private set; }
        public int Splashes { get; private set; }
        public int Throws { get; private set; }

        public static SeaWeaponFx Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO SeaWeaponFx]");
            Instance = go.AddComponent<SeaWeaponFx>();
            return Instance;
        }

        static Material Solid(Color colour, string name)
        {
            var m = new Material(Shader.Find("OpenVCO/Line")) { name = name };
            m.SetColor("_Color", colour);
            return m;
        }

        static void Meshes()
        {
            if (_sphere != null) return;
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _sphere = s.GetComponent<MeshFilter>().sharedMesh;
            Destroy(s);
            var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _spike = c.GetComponent<MeshFilter>().sharedMesh;
            Destroy(c);
            _iron = Solid(new Color(0.09f, 0.08f, 0.07f), "sea mine");
            _own = Solid(new Color(1f, 0.85f, 0.2f, 0.8f), "own mine ring");
            _hostile = Solid(new Color(1f, 0.2f, 0.15f, 0.8f), "hostile mine ring");
        }

        static GameObject Part(Mesh mesh, Material material, Transform parent, Vector3 position, Vector3 scale, Quaternion rotation)
        {
            var go = new GameObject("part");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>MineLaid &lt;id&gt; &lt;x&gt; &lt;z&gt; &lt;radius&gt; &lt;fuse&gt; &lt;series&gt; &lt;byNpc&gt;: an iron ball with spikes bobbing on the waves.</summary>
        public void Laid(int id, float x, float z, float radius, float fuse, bool hostile)
        {
            Meshes();
            Gone(id);
            var root = new GameObject("sea mine " + id);
            var body = new GameObject("body").transform;
            body.SetParent(root.transform, false);
            Part(_sphere, _iron, body, Vector3.zero, Vector3.one * 1.1f, Quaternion.identity);
            for (int i = 0; i < 6; i++)
            {
                var dir = i < 4 ? Quaternion.Euler(0, i * 90f, 0) * Vector3.forward : (i == 4 ? Vector3.up : Vector3.down);
                Part(_spike, _iron, body, dir * 0.62f, new Vector3(0.12f, 0.22f, 0.12f), Quaternion.FromToRotation(Vector3.up, dir));
            }
            var ring = new GameObject("trigger ring").AddComponent<LineRenderer>();
            ring.transform.SetParent(root.transform, false);
            ring.sharedMaterial = hostile ? _hostile : _own;
            ring.widthMultiplier = 0.12f;
            ring.loop = true;
            ring.useWorldSpace = true;
            ring.positionCount = 48;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var at = new Vector3(x, OceanWaves.Height(x, z), z);
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                float px = x + Mathf.Cos(a) * radius, pz = z + Mathf.Sin(a) * radius;
                ring.SetPosition(i, new Vector3(px, OceanWaves.Height(px, pz) + 0.15f, pz));
            }
            ParticleFx.Spawn("watersplash", at, Quaternion.identity, 0.6f);
            _mines[id] = new MineView { Root = root, Body = body, Ring = ring, Fuse = fuse, Laid = Time.time, At = at };
        }

        public void Gone(int id)
        {
            if (!_mines.TryGetValue(id, out var mine)) return;
            if (mine.Root) Destroy(mine.Root);
            _mines.Remove(id);
        }

        /// <summary>MineBlast &lt;id&gt; &lt;x&gt; &lt;z&gt; &lt;radius&gt;: the client's mine explosion (SpecialEffect.ini shuileibaozha1) and a water column.</summary>
        public void Blast(int id, float x, float z, float radius)
        {
            Gone(id);
            Blasts++;
            var at = new Vector3(x, OceanWaves.Height(x, z), z);
            ParticleFx.Spawn("wy smoke_fire,wy smoke_inv,wy explosion", at + Vector3.up, Quaternion.identity, Mathf.Clamp(radius / 10f, 1.5f, 4f));
            ParticleFx.Spawn("watersplash,ball_splash", at, Quaternion.identity, Mathf.Clamp(radius / 8f, 2f, 5f));
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                var p = new Vector3(x + Mathf.Cos(a) * radius * 0.6f, 0, z + Mathf.Sin(a) * radius * 0.6f);
                p.y = OceanWaves.Height(p.x, p.z);
                StartCoroutine(After(0.08f * i, () => ParticleFx.Spawn("watersplash", p, Quaternion.identity, 1.4f)));
            }
            Flotsam.Scatter(at, 3f, 6);
            Audio.VcoAudio.Effect(8, at);
            var me = Game.WorldController.Instance?.ViewOf(OpenVCO.Protocol.ProtocolConstants.SelfObjectId);
            if (me != null && (me.transform.position - at).sqrMagnitude < (radius + 30f) * (radius + 30f)) CameraRig.OrbitCamera.Shake(0.8f, 0.5f);
        }

        /// <summary>Accident &lt;buff&gt; &lt;stacks&gt; &lt;seconds&gt; on a ship: fire, smoke, a leak spout or splinters for the seconds it runs.</summary>
        public void Accident(EntityView ship, string key, int stacks, float seconds)
        {
            if (ship == null) return;
            Accidents++;
            string fx = key switch
            {
                "BF2052" or "Fire" => "ship_fire,ship_smoke",
                "BF2051" => "smallsmoke01",
                "BF2053" => "watersplash",
                "BF2054" or "BF2055" => "ship_smoke",
                "BF2056" or "SmokeCloud" => "yanwu",
                _ => null,
            };
            if (fx == null) return;
            StartCoroutine(OnShip(ship, fx, Mathf.Clamp(seconds, 1f, 40f), Mathf.Clamp(stacks, 1, 5), key == "BF2053"));
        }

        IEnumerator OnShip(EntityView ship, string fx, float seconds, int stacks, bool waterline)
        {
            float end = Time.time + seconds;
            while (Time.time < end && ship != null)
            {
                var model = ship.GetComponentInChildren<ShipModel>();
                var b = model != null ? model.Bounds : new Bounds(Vector3.up, new Vector3(4, 2, 10));
                var tr = model != null ? model.transform : ship.transform;
                var local = new Vector3(Random.Range(b.min.x, b.max.x) * 0.7f, waterline ? 0.3f : Random.Range(b.center.y, b.max.y), Random.Range(b.min.z, b.max.z) * 0.7f);
                if (!waterline && model != null && model.DeckPoints.Length > 0) local = model.DeckPoints[Random.Range(0, model.DeckPoints.Length)];
                var p = tr.TransformPoint(local);
                ParticleFx.Spawn(fx, p, Quaternion.identity, 0.5f + 0.15f * stacks, ship.transform);
                yield return new WaitForSeconds(Mathf.Lerp(0.9f, 0.35f, (stacks - 1) / 4f));
            }
        }

        /// <summary>Splash &lt;x&gt; &lt;z&gt; &lt;radius&gt;: water spouts in a ring around the volley's target.</summary>
        public void Splash(float x, float z, float radius)
        {
            Splashes++;
            int n = Mathf.Clamp(Mathf.RoundToInt(radius), 6, 16);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var p = new Vector3(x + Mathf.Cos(a) * radius, 0, z + Mathf.Sin(a) * radius);
                p.y = OceanWaves.Height(p.x, p.z);
                StartCoroutine(After(0.04f * i, () => ParticleFx.Spawn("watersplash,ball_splash_old", p, Quaternion.identity, 1.1f)));
            }
        }

        /// <summary>Thrower &lt;Fire|Smoke&gt; &lt;fromX&gt; &lt;fromZ&gt; &lt;seconds&gt; &lt;throwerId&gt;: a fire pot or smoke pot arcs over to the target.</summary>
        public void Thrower(EntityView target, EntityView thrower, string kind, float fromX, float fromZ, float seconds)
        {
            if (target == null) return;
            Throws++;
            var from = thrower != null ? thrower.transform.position + Vector3.up * 3f : new Vector3(fromX, OceanWaves.Height(fromX, fromZ) + 3f, fromZ);
            // Mechanical Hook ("Slow") and Tracer Thrower ("Tracer"): a thrown line / burning marker, no cloud on the ship
            if (kind == "Slow" || kind == "Tracer")
            {
                StartCoroutine(Arc(from, target, kind == "Tracer" ? "can_fire1" : "yanwu", null, 0f, false));
                return;
            }
            StartCoroutine(Arc(from, target, kind == "Fire" ? "can_fire1" : "yanwu", kind == "Fire" ? "fire_big,ship_smoke" : "yanwu,fort_gray_smoke", seconds, kind == "Fire"));
        }

        IEnumerator Arc(Vector3 from, EntityView target, string trail, string impact, float seconds, bool fire)
        {
            const float Flight = 0.8f;
            float start = Time.time;
            while (Time.time - start < Flight && target != null)
            {
                float t = (Time.time - start) / Flight;
                var to = target.transform.position + Vector3.up * 2f;
                var p = Vector3.Lerp(from, to, t) + Vector3.up * (8f * 4f * t * (1f - t));
                ParticleFx.Spawn(trail, p, Quaternion.identity, 0.4f);
                yield return null;
            }
            if (target == null || impact == null) yield break;
            ParticleFx.Spawn(impact, target.transform.position + Vector3.up * 2f, Quaternion.identity, 1.2f, target.transform);
            if (target.Entity == null || target.Entity.Kind == OpenVCO.Protocol.ObjectKind.SeaNpc || target.Entity.Kind == OpenVCO.Protocol.ObjectKind.OceanNpc) yield break;
            // A player's ship gets no Accident event for a burn: show it here for its seconds.
            yield return OnShip(target, fire ? "ship_fire,ship_smoke" : "yanwu", seconds, 2, false);
        }

        void Update()
        {
            foreach (var mine in _mines.Values)
            {
                if (mine.Body == null) continue;
                float h = OceanWaves.Height(mine.At.x, mine.At.z);
                mine.Body.position = new Vector3(mine.At.x, h + 0.15f + Mathf.Sin(Time.time * 2f + mine.At.x) * 0.12f, mine.At.z);
                mine.Body.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.3f) * 8f, Time.time * 10f, Mathf.Cos(Time.time * 1.1f) * 8f);
                if (mine.Ring != null && mine.Fuse > 0)
                {
                    // a timed mine's ring blinks faster as the fuse burns down
                    float left = mine.Fuse - (Time.time - mine.Laid);
                    float rate = left > 5f ? 2f : 8f;
                    mine.Ring.enabled = left < 0f || Mathf.Repeat(Time.time * rate, 1f) < 0.6f;
                }
            }
        }

        /// <summary>A scene change drops every mine (the server sends the new scene's afresh).</summary>
        public void Clear()
        {
            foreach (var mine in _mines.Values) if (mine.Root) Destroy(mine.Root);
            _mines.Clear();
        }

        static IEnumerator After(float seconds, System.Action action)
        {
            yield return new WaitForSeconds(seconds);
            action();
        }
    }
}
