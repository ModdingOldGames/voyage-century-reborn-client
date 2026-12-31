using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.Rooms
{
    /// <summary>What a danger spot of a small map does when its time is up. Ice, stones, snow or full buckets: the trail file has them lying, and
    /// each time their state begins they drop there from above, with a splash or a cloud of dust. Logs roll in from
    /// the side their spot lies on. A shot flashes at the nearest enemy's gun and throws up earth. A flood sprays, a glare burns white, steam, fumes and sand come as long as the state lasts. Nothing here hurts; that is the server's.</summary>
    public sealed class FallingThings : MonoBehaviour
    {
        const float Time0 = .32f; // seconds of the fall
        public static bool Is(string kind) => kind == "ice" || kind == "stones" || kind == "buckets" || kind == "snow" || kind == "logs" || kind == "shot" || Lasts(kind);
        static bool Lasts(string kind) => kind == "flood" || kind == "glare" || kind == "steam" || kind == "fumes" || kind == "sand";

        static Material _mat, _bright;
        readonly List<Transform> _things = new List<Transform>();
        ParticleSystem _burst;
        Func<bool> _on;
        string _kind;
        float _radius, _since = -1f;
        bool _was, _down;

        internal static void Attach(Transform under, Vector3 at, string kind, float radius, Func<bool> on, IEnumerable<Transform> things)
        {
            var go = new GameObject("falling " + kind);
            go.transform.SetParent(under, false);
            go.transform.localPosition = at;
            var f = go.AddComponent<FallingThings>();
            f._on = on; f._kind = kind; f._radius = radius; f._things.AddRange(things);
        }

        // under a roof they come from the roof, not through it
        float Height()
        {
            float most = _kind == "buckets" ? 4.4f : 6f;
            var from = transform.position + Vector3.up * .8f;
            return Physics.Raycast(from, Vector3.up, out var hit, most) ? Mathf.Max(1.5f, hit.distance + .3f) : most;
        }

        float _from, _due;

        void Update()
        {
            bool on = _on();
            if (Lasts(_kind))
            {
                if (!on || Time.time < _due) return;
                _due = Time.time + .03f;
                if (_kind == "flood") Flood(); else if (_kind == "glare") Glare(); else Cloud();
                return;
            }
            if (_kind == "shot")
            {
                if (on && !_was) Shot();
                _was = on;
                return;
            }
            if (on && !_was) { _since = 0f; _down = false; _from = Height(); }
            _was = on;
            if (_since < 0f) return;
            _since += Time.deltaTime;
            float t = Mathf.Clamp01(_since / Time0);
            foreach (var thing in _things)
                if (!thing) continue;
                else if (_kind == "logs") Roll(thing, 1f - t);
                else thing.localPosition = Vector3.up * (_from * (1f - t * t));
            if (t < 1f || _down) return;
            _down = true; _since = -1f;
            Burst();
        }

        // the enemy who stands nearest fires: flash, bang and smoke at his gun, and earth flies up at the spot
        void Shot()
        {
            World.EntityView who = null;
            float best = 40f * 40f;
            var views = Game.WorldController.Instance ? Game.WorldController.Instance.Views : null;
            if (views != null)
                foreach (var view in views.Values)
                {
                    if (!view || view.Entity == null || view.Entity.Category != OpenVCO.Client.World.EntityCategory.Monster || view.IsCorpse) continue;
                    float far = (view.transform.position - transform.position).sqrMagnitude;
                    if (far < best) { best = far; who = view; }
                }
            Ready(.1f, 80);
            float light = Daylight();
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            if (who)
            {
                var way = transform.position - who.transform.position; way.y = 0f;
                way = way.sqrMagnitude > .01f ? way.normalized : who.transform.forward;
                var points = who.GetComponentInChildren<World.ActorPoints>();
                if (points == null || !points.TryWorld("gun1", out var muzzle) && !points.TryWorld("blade1_e", out muzzle) && !points.TryWorld("s_weapon", out muzzle))
                    muzzle = who.transform.position + Vector3.up * 1.35f + way * .6f;
                Audio.VcoAudio.Effect(19, muzzle); // 0.70's pistol shot
                foreach (string fire in new[] { "gunfire", "gunfire2" }) if (World.ParticleFx.Exists(fire)) World.ParticleFx.Spawn(fire, muzzle, Quaternion.LookRotation(way));
                p.startColor = new Color(.8f * light, .8f * light, .78f * light, .45f);
                for (int i = 0; i < 9; i++)
                {
                    p.position = muzzle + way * (.12f * i);
                    p.velocity = way * Random.Range(.3f, 1.4f) + Vector3.up * Random.Range(.1f, .5f);
                    p.startLifetime = Random.Range(.9f, 1.7f);
                    p.startSize = Random.Range(.3f, .75f);
                    _burst.Emit(p, 1);
                }
            }
            p.startColor = new Color(.46f * light, .38f * light, .28f * light, .7f);
            for (int i = 0; i < 16; i++)
            {
                var aside = Random.insideUnitCircle;
                p.position = transform.position + new Vector3(aside.x * .25f, .08f, aside.y * .25f);
                p.velocity = new Vector3(aside.x * .9f, Random.Range(.8f, 2.6f), aside.y * .9f);
                p.startLifetime = Random.Range(.3f, .7f);
                p.startSize = Random.Range(.12f, .4f);
                _burst.Emit(p, 1);
            }
        }

        // the trunk's points are those of the map, so it turns about its own middle
        void Roll(Transform thing, float left)
        {
            const float way = 5f, thick = .31f;
            var shape = thing.GetComponentInChildren<MeshFilter>();
            if (!shape || !shape.sharedMesh) return;
            var middle = shape.sharedMesh.bounds.center;
            float side = transform.localPosition.x < 0f ? -1f : 1f;
            var turn = Quaternion.AngleAxis(-side * left * way / thick * Mathf.Rad2Deg, Vector3.forward);
            thing.localRotation = turn;
            thing.localPosition = middle + Vector3.right * (side * left * way) - turn * middle;
        }

        // steam shoots up white, fumes creep yellow over the ground, sand trickles down on its heap
        void Cloud()
        {
            bool steam = _kind == "steam", sand = _kind == "sand";
            Ready(sand ? 1f : steam ? -.05f : 0f, 160);
            float light = Daylight();
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < (sand ? 5 : 2); i++)
            {
                var aside = Random.insideUnitCircle;
                p.position = transform.position + new Vector3(aside.x, 0f, aside.y) * (_radius * (steam ? .35f : .7f)) + Vector3.up * (sand ? 2.4f : .15f);
                p.velocity = sand ? Vector3.down * Random.Range(.5f, 2f) : steam ? new Vector3(aside.x, Random.Range(2.5f, 4.5f), aside.y) : new Vector3(aside.x * .8f, Random.Range(.1f, .4f), aside.y * .8f);
                p.startLifetime = sand ? .55f : steam ? Random.Range(.5f, .9f) : Random.Range(.9f, 1.5f);
                p.startSize = sand ? Random.Range(.12f, .4f) : steam ? Random.Range(.7f, 1.3f) : Random.Range(1f, 1.8f);
                p.startColor = sand ? new Color(.86f * light, .74f * light, .5f * light, .55f) : steam ? new Color(.92f * light, .94f * light, .95f * light, .4f) : new Color(.78f * light, .76f * light, .34f * light, .34f);
                _burst.Emit(p, 1);
            }
        }

        static float Daylight()
        {
            float hour = World.SceneEnvironment.Instance ? World.SceneEnvironment.Instance.HourF : 12f;
            return Mathf.Lerp(.35f, .9f, Mathf.Clamp01(Mathf.Min((hour - 5f) / 3f, (20.5f - hour) / 3f)));
        }

        void Flood()
        {
            Ready(1f, 200);
            float light = Daylight();
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 5; i++)
            {
                var aside = Random.insideUnitCircle; bool foam = i == 0;
                p.position = transform.position + new Vector3(aside.x, 0f, aside.y) * (_radius * .45f) + Vector3.up * .15f;
                p.velocity = new Vector3(aside.x * 3f, foam ? .4f : Random.Range(1.5f, 4f), aside.y * 3f);
                p.startLifetime = foam ? .5f : Random.Range(.35f, .75f);
                p.startSize = foam ? Random.Range(.8f, 1.5f) : Random.Range(.1f, .32f);
                p.startColor = new Color(.74f * light, .84f * light, .88f * light, foam ? .35f : .65f);
                _burst.Emit(p, 1);
            }
        }

        void Glare()
        {
            if (!_bright)
            {
                _bright = new Material(Shader.Find("OpenVCO/Particle")) { name = "glare" };
                _bright.SetTexture("_BaseMap", World.TobaccoSmoke.Soft("glare", 0f));
                _bright.SetFloat("_DstBlend", 1f); // added to the picture
            }
            if (!_burst) _burst = CampFire.System(transform, "glare", _bright, AnimationCurve.Linear(0f, 1f, 1f, .7f), CampFire.Fade(new Color(1f, .97f, .86f), new Color(1f, .9f, .7f), .3f, .5f), 60);
            var aside = Random.insideUnitCircle * (_radius * .5f);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, startColor = Color.white };
            p.position = transform.position + new Vector3(aside.x, Random.Range(.1f, .9f), aside.y);
            p.startLifetime = Random.Range(.2f, .35f);
            p.startSize = _radius * Random.Range(.5f, .9f);
            _burst.Emit(p, 1);
        }

        void Ready(float gravity, int most)
        {
            if (!_mat)
            {
                _mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "falling things" };
                _mat.SetTexture("_BaseMap", World.TobaccoSmoke.Soft("falling things", 0f));
            }
            if (!_burst) _burst = CampFire.System(transform, "burst", _mat, AnimationCurve.Linear(0f, .5f, 1f, 1f), CampFire.Fade(Color.white, Color.white, .1f, 1f), most);
            var main = _burst.main; main.gravityModifier = gravity;
        }

        void Burst()
        {
            bool water = _kind == "buckets", ice = _kind == "ice", snow = _kind == "snow";
            Ready(water ? 1f : ice ? .7f : .1f, 80);
            float light = Daylight();
            var tint = water ? new Color(.72f, .86f, .92f, .6f) : ice ? new Color(.9f, .97f, 1f, .7f) : snow ? new Color(.95f, .97f, 1f, .55f) : new Color(.72f, .66f, .56f, .4f);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false, startColor = new Color(tint.r * light, tint.g * light, tint.b * light, tint.a) };
            for (int i = 0; i < (_kind == "logs" ? 12 : 40); i++)
            {
                var aside = Random.insideUnitCircle * (_radius * .75f);
                p.position = transform.position + new Vector3(aside.x, .15f, aside.y);
                p.velocity = new Vector3(aside.x * .7f, water ? Random.Range(1.5f, 3.6f) : ice ? Random.Range(1f, 2.8f) : Random.Range(.2f, .8f), aside.y * .7f);
                p.startLifetime = water || ice ? Random.Range(.35f, .7f) : Random.Range(.8f, 1.5f);
                p.startSize = water ? Random.Range(.1f, .3f) : ice ? Random.Range(.07f, .2f) : Random.Range(.7f, 1.4f);
                _burst.Emit(p, 1);
            }
        }
    }
}
