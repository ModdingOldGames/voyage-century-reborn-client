// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/sea_ai/src/ai_balls.cpp
// (ballistic flight), GPL-3.0
using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Combat visuals driven by server script messages (docs/protocol.md):
    /// "3Dfd side shell balls x 0 z scatter speed seed" (object = firing ship, second = target): broadside — muzzle fire
    /// and smoke on that side's gun ports (CannonEffect.ini by S/ModelCannonL|R, specialeffectres part22) and cannonballs
    /// flying a ballistic arc to the scattered aim point;
    /// "3DA" (object = victim): floating text (info/colo), and for weff cannon the volley impact — round(chance x ammonum)
    /// hull hits (ShellEffect.ini [type] shiphited1 -&gt; SpecialEffect.ini effect -&gt; specialeffectres.ini particles) and
    /// water splashes for the misses; weff wound plays the victim's wound clip.
    /// </summary>
    public sealed class CombatFx : MonoBehaviour
    {
        public static CombatFx Instance { get; private set; }
        public Func<int, EntityView> Resolve;

        sealed class Text { public string Value; public Color Color; public Vector3 Pos; public float Born; }
        readonly List<Text> _texts = new List<Text>();
        static Material _ballMaterial;
        static Mesh _ballMesh;
        public int Broadsides { get; private set; }
        /// <summary>Floating text (value, colour, world position): drawn by the UI layer when someone listens, else by OnGUI.</summary>
        public static event Action<string, Color, Vector3> FloatingText;
        public int Volleys { get; private set; }

        public static CombatFx Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO CombatFx]");
            Instance = go.AddComponent<CombatFx>();
            return Instance;
        }

        public void OnScript(ScriptMessage m)
        {
            string cmd = m.Command;
            try
            {
                if (cmd == "3Dfd") Broadside(m);
                else if (cmd == "3DA") Impact(m);
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] combat fx '{cmd}': {e.Message}"); }
        }

        // ---- broadside -----------------------------------------------------------------------------------------------

        void Broadside(ScriptMessage m)
        {
            var w = m.Text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 10) return;
            int side = Int(w[1]), shell = Int(w[2]), shots = Mathf.Max(1, Int(w[3]));
            var aim = new Vector3(Flt(w[4]), 0, Flt(w[6]));
            float scatter = Mathf.Max(1f, Flt(w[7])), speed = Mathf.Max(1f, Flt(w[8]));
            var rng = new System.Random(Int(w[9]));
            var shooter = Resolve?.Invoke(m.ObjectId);
            if (shooter == null) return;
            Broadsides++;
            Seagulls.FrightenAll();
            var ship = shooter.GetComponentInChildren<ShipModel>();
            var motion = ship != null ? ship.transform : shooter.transform;
            var guns = ship != null ? (side == 0 ? ship.LeftGuns : ship.RightGuns) : new List<Vector3> { Vector3.zero };
            // BBO 203 DShipBase::_3dfd (GameProj 0xB1210): the shot count is capped at the side's gun mounts, then
            // n - floor(n² / (n + 10)) shells are drawn (18 shots on 18 mounts: 7), each with its own small delay
            if (ship != null && guns.Count >= 2) shots = Mathf.Min(shots, guns.Count);
            int balls = VolleyVisuals(shots, 10);
            string cannonFx = CannonParticles(shooter, side);
            int cannonSound = CannonSound(shooter, side);
            var target0 = Resolve?.Invoke(m.SecondObjectId);
            if ((shooter != null && shooter.IsSelf) || (target0 != null && target0.IsSelf)) Audio.VcoAudio.Ensure().NoteCombat();
            var outward = motion.right * (side == 0 ? -1f : 1f);
            var target = Resolve?.Invoke(m.SecondObjectId);
            if (target != null) aim = new Vector3(target.transform.position.x, 0, target.transform.position.z);
            // the shells' end height (same branch): the waterline, twice the firing ship's ShipSize for canister (type 3) and
            // four times for chain (type 4), which fly at the rigging
            float size = ship != null && ship.ShipSize > 0.01f ? ship.ShipSize : 1f;
            aim.y = OceanWaves.SeaLevel + (shell == 3 ? 2f * size : shell == 4 ? 4f * size : 0f);
            for (int i = 0; i < balls; i++)
            {
                // our own hulls: fewer shells than ports are spread along the whole side, not fired from the foremost ports only
                int port = ship != null && ship.Ours && balls > 1 && balls < guns.Count ? Mathf.RoundToInt(i * (guns.Count - 1f) / (balls - 1)) : i % guns.Count;
                var gun = motion.TransformPoint(guns[port] + new Vector3(0, 0, (i / guns.Count) * 0.8f));
                // particles.ini systems emit along the emitter's up axis: point it out of the gun port
                var rot = Quaternion.FromToRotation(Vector3.up, outward + Vector3.up * 0.1f);
                ParticleFx.Spawn(cannonFx, gun, rot, 0.6f);
                if (i < 4) { var at = gun; StartCoroutine(Later(i * 0.12f, () => Audio.VcoAudio.Effect(cannonSound, at))); }
                ParticleFx.Spawn("can_fire1,cancloud1", gun + outward * 0.5f, rot, 0.8f);
                var to = aim + new Vector3((float)(rng.NextDouble() * 2 - 1), 0, (float)(rng.NextDouble() * 2 - 1)) * scatter * 0.5f;
                // flight time T = horizontal distance / speed (DBallContainer 0xD1120)
                float dist = new Vector2(to.x - gun.x, to.z - gun.z).magnitude;
                StartCoroutine(Fly(gun, to, Mathf.Clamp(dist / speed, 0.3f, 4f), i * 0.06f));
            }
        }

        /// <summary>CannonEffect.ini [cannon model] sound = n (34: SE5034 ordinary cannon; heavy guns 29).</summary>
        static int CannonSound(EntityView shooter, int side)
        {
            int model = shooter.Entity.Int(side == 0 ? "S/ModelCannonL" : "S/ModelCannonR");
            var ini = _cannonIni ??= VcoIni.Load("ini/CannonEffect.ini");
            var s = model != 0 ? ini?.GetSection(model.ToString()) : null;
            return VcoIni.I(s, "sound", 34);
        }

        /// <summary>ShellEffect.ini [shell type] sound1 = n (35: SE5035 ball hits a ship).</summary>
        static int ShellSound(int type)
        {
            _shellIni ??= VcoIni.Load("ini/ShellEffect.ini");
            return VcoIni.I(_shellIni?.GetSection(type.ToString()), "sound1", 35);
        }

        static string CannonParticles(EntityView shooter, int side)
        {
            int model = shooter.Entity.Int(side == 0 ? "S/ModelCannonL" : "S/ModelCannonR");
            var ini = _cannonIni ??= VcoIni.Load("ini/CannonEffect.ini");
            var s = model != 0 ? ini?.GetSection(model.ToString()) : null;
            return s?.Get("particle") ?? "PuTongPao1";
        }

        static OpenVCO.Formats.Ini.IniFile _cannonIni, _shellIni, _specialIni, _resIni;

        System.Collections.IEnumerator Fly(Vector3 from, Vector3 to, float time, float delay)
        {
            if (delay > 0) yield return new WaitForSeconds(delay);
            var ball = new GameObject("cannonball");
            ball.AddComponent<MeshFilter>().sharedMesh = BallMesh();
            ball.AddComponent<MeshRenderer>().sharedMaterial = BallMaterial();
            ball.transform.localScale = Vector3.one * 0.35f;
            // ballistic flight (Storm sea_ai AIBalls: x = v0 t cos a, y = v0 t sin a - g t^2 / 2, g = 9.81): the launch
            // velocity that reaches the aim point in the flight time
            const float g = 9.81f;
            var flat = new Vector3(to.x - from.x, 0, to.z - from.z);
            Vector3 vh = flat / time;
            float vy = (to.y - from.y + 0.5f * g * time * time) / time;
            float t = 0;
            while (t < time)
            {
                t += Time.deltaTime;
                float s = Mathf.Min(t, time);
                ball.transform.position = from + vh * s + Vector3.up * (vy * s - 0.5f * g * s * s);
                yield return null;
            }
            Destroy(ball);
        }

        static Mesh BallMesh()
        {
            if (_ballMesh != null) return _ballMesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _ballMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            return _ballMesh;
        }

        static Material BallMaterial()
        {
            if (_ballMaterial != null) return _ballMaterial;
            _ballMaterial = new Material(Shader.Find("OpenVCO/Line")) { name = "cannonball" };
            _ballMaterial.SetColor("_Color", new Color(0.06f, 0.06f, 0.06f));
            return _ballMaterial;
        }

        // ---- impacts / floating text ---------------------------------------------------------------------------------

        void Impact(ScriptMessage m)
        {
            var victim = Resolve?.Invoke(m.ObjectId);
            // no colo: the 0.70 client draws the text red (0xffff0000, wn_3dwnd 0x3fd), whatever it says
            string info = null, effect = null; Color colour = Color.red;
            int type = 1, ammo = 0; float chance = 0;
            float ax = 0, ay = 0, az = 0; bool hasFrom = false;
            foreach (string raw in m.Text.Split('\n'))
            {
                string line = raw.Trim();
                int sp = line.IndexOf(' ');
                if (sp < 0) continue;
                string k = line.Substring(0, sp), v = line.Substring(sp + 1).Trim();
                switch (k)
                {
                    case "info": info = v; break;
                    case "colo": colour = Hex(v); break;
                    case "weff": effect = v; break;
                    case "type": type = Int(v); break;
                    case "ammonum": ammo = Int(v); break;
                    case "chance": chance = Flt(v); break;
                    case "x": ax = Flt(v); hasFrom = true; break;
                    case "y": ay = Flt(v); break;
                    case "z": az = Flt(v); hasFrom = true; break;
                }
            }
            if (victim == null) return;
            Color32 seen = colour;
            if (!GainNumbers.Drawn(info, seen.r << 16 | seen.g << 8 | seen.b, victim.IsSelf)) info = null;
            var from = hasFrom ? new Vector3(ax, ay, az) : (Vector3?)null;
            // the number and the hit of a special skill wait for its blow
            if (SkillHits.Hold(victim, info, colour, effect, from)) return;
            var head = victim.transform.position + Vector3.up * victim.LabelHeight;
            // The level-up sections are actor-relative 3D animations. A notice needs the same
            // fixed screen origin and vertical motion as the EXP that triggered it, even mid-turn.
            if (effect is "uplevel0" or "uplevel2" or "uplevel3" or "uplevel5")
            {
                if (string.IsNullOrEmpty(info))
                {
                    info = effect is "uplevel3" or "uplevel5" ? "Ship Level Up!" : "Level Up!";
                    colour = new Color(1f, 0.83f, 0.22f);
                }
                // FX-01 (Soldier96 2026-12-18): the character's level-up keeps its 0.70 glow round the actor as well
                // (uplevel0 / uplevel2 = specialeffectres spec85 effect\uplevel.drm, "人物升级特效"); the server sends it for the
                // character (vocation) level only. Ships keep the notice alone.
                if (effect is "uplevel3" or "uplevel5") effect = null;
            }
            if (!string.IsNullOrEmpty(info))
            {
                if (FloatingText != null) FloatingText(info, colour, head);
                else _texts.Add(new Text { Value = info, Color = colour, Pos = head, Born = Time.time });
            }
            // wound / ward: the section (geom1 hit flash + penxue / penxue1 blood) at the victim's s_body, pushed towards the
            // attacker (3DA x / z) by its CollideRadius (GameProj 0.70 RE); the other sections as named effects
            if (effect == "wound" || effect == "ward") Struck(victim, effect, from);
            else if (effect != null && effect != "cannon") SpecialEffects.Play(effect, victim.transform, victim.LabelHeight);
            else if (effect == "cannon")
            {
                Volleys++;
                if (victim.IsSelf) Audio.VcoAudio.Ensure().NoteCombat();
                int shellSound = ShellSound(type);
                // BBO 203 3DA (GameProj 0xA2875): a = trunc(ammonum x chance) hits and b = ammonum - a misses, drawn as
                // a - floor(a² / (a + 10)) hull hits and b - floor(b² / (b + 5)) splashes (18 at 0.5: 5 and 4)
                int a = Mathf.Max(0, (int)(Mathf.Max(0, ammo) * chance));
                int hits = VolleyVisuals(a, 10);
                int misses = VolleyVisuals(Mathf.Max(0, ammo - a), 5);
                var ship = victim.GetComponentInChildren<ShipModel>();
                var b = ship != null ? ship.Bounds : new Bounds(Vector3.up, new Vector3(4, 2, 10));
                var tr = ship != null ? ship.transform : victim.transform;
                string hitFx = ShellHitParticles(type) ?? "wy expYello";
                for (int i = 0; i < hits; i++)
                {
                    var local = new Vector3(UnityEngine.Random.Range(b.min.x, b.max.x) * 0.8f, UnityEngine.Random.Range(b.center.y, b.max.y), UnityEngine.Random.Range(b.min.z, b.max.z) * 0.8f);
                    if (ship != null && ship.SidePoints.Length > 0) local = ship.SidePoints[UnityEngine.Random.Range(0, ship.SidePoints.Length)];
                    StartCoroutine(Later(i * 0.08f, () =>
                    {
                        if (tr == null) return;
                        ParticleFx.Spawn(hitFx, tr.TransformPoint(local), Quaternion.identity, 0.25f);
                        Audio.VcoAudio.Effect(shellSound, tr.TransformPoint(local));
                    }));
                }
                for (int i = 0; i < misses; i++)
                {
                    var p = victim.transform.position + new Vector3(UnityEngine.Random.Range(-1f, 1f), 0, UnityEngine.Random.Range(-1f, 1f)) * (b.extents.z + 6f);
                    p.y = OceanWaves.Height(p.x, p.z);
                    StartCoroutine(Later(i * 0.07f, () => { BallSplash.Add(p); ParticleFx.Spawn("watersplash", p, Quaternion.identity, 1.6f); ParticleFx.Spawn("ball_splash_old", p, Quaternion.identity, 1.2f); Audio.VcoAudio.Effect(36, p); }));
                }
            }
        }

        static void Struck(EntityView victim, string effect, Vector3? from)
        {
            if (effect == "wound") victim.PlayWound();
            SpecialEffects.PlayHit(effect, victim, from);
        }

        /// <summary>Blows of special skills whose strike has not come yet.</summary>
        internal readonly SkillHits SkillHits = new SkillHits();

        /// <summary>How much more of his health a foe's bar still shows (0 to 1): blows on their way have not landed yet.</summary>
        internal static float Unseen(OpenVCO.Client.World.Entity foe) => Instance != null ? Instance.SkillHits.Unseen(foe) : 0f;

        void Update() => SkillHits.Tick(Time.time);

        /// <summary>A blow that waited: its number over the head, the hit on the body if that is still there.</summary>
        internal void ShowBlow(EntityView victim, Vector3 head, string info, Color colour, string effect, Vector3? from)
        {
            if (!string.IsNullOrEmpty(info)) Float(info, colour, head);
            if (victim && (effect == "wound" || effect == "ward")) Struck(victim, effect, from);
        }

        System.Collections.IEnumerator Later(float delay, Action a)
        {
            if (delay > 0) yield return new WaitForSeconds(delay);
            a();
        }

        /// <summary>ShellEffect.ini [type] shiphited1 -&gt; SpecialEffect.ini [name] effect N -&gt; specialeffectres.ini section N+1 "name".</summary>
        /// <summary>Hull-hit particles of a shell type (null when the install has none).</summary>
        public static string HitParticles(int type) => ShellHitParticles(type);

        /// <summary>Hull-hit sound of a shell type (SE5035 by default).</summary>
        public static int HitSound(int type) => ShellSound(type);

        /// <summary>Floating text over a point (UI layer when it listens, else OnGUI).</summary>
        public void Float(string value, Color colour, Vector3 at)
        {
            if (FloatingText != null) FloatingText(value, colour, at);
            else _texts.Add(new Text { Value = value, Color = colour, Pos = at, Born = Time.time });
        }

        public System.Collections.IEnumerator After(float delay, Action a) => Later(delay, a);

        static string ShellHitParticles(int type)
        {
            _shellIni ??= VcoIni.Load("ini/ShellEffect.ini");
            _specialIni ??= VcoIni.Load("ini/SpecialEffect.ini");
            _resIni ??= VcoIni.Load("ini/specialeffectres.ini");
            string name = _shellIni?.GetSection(type.ToString())?.Get("shiphited1")?.Trim();
            if (string.IsNullOrEmpty(name)) return null;
            int effect = VcoIni.I(_specialIni?.GetSection(name), "effect", -1);
            if (effect < 0 || _resIni == null) return null;
            string suffix = (effect + 1).ToString();
            foreach (var s in _resIni.Sections)
            {
                string n = s.Name.Trim();
                if (n.Length > suffix.Length && n.EndsWith(suffix, StringComparison.Ordinal) && !char.IsDigit(n[n.Length - suffix.Length - 1]))
                {
                    string parts = s.Get("name");
                    return parts != null && ParticleFx.Exists(parts.Split(',')[0]) ? parts : null;
                }
            }
            return null;
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var style = GUI.skin.label;
            for (int i = _texts.Count - 1; i >= 0; i--)
            {
                var t = _texts[i];
                float age = Time.time - t.Born;
                if (age > 1.6f) { _texts.RemoveAt(i); continue; }
                var sp = cam.WorldToScreenPoint(t.Pos + Vector3.up * age * 1.5f);
                if (sp.z < 0) continue;
                var c = t.Color; c.a = Mathf.Clamp01(1.6f - age);
                var old = GUI.color;
                GUI.color = c;
                var size = style.CalcSize(new GUIContent(t.Value));
                GUI.Label(new Rect(sp.x - size.x / 2, Screen.height - sp.y - size.y, size.x + 4, size.y), t.Value);
                GUI.color = old;
            }
        }

        /// <summary>Shells drawn for n shots: n - floor(n² / (n + k)) (BBO 203 GameProj 0xB1210 with k = 10, 0xA2875 with 10 for
        /// hits and 5 for misses); 0 for none.</summary>
        public static int VolleyVisuals(int n, int k) => n <= 0 ? 0 : n - n * n / (n + k);

        static int Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        static float Flt(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
        static Color Hex(string s)
        {
            if (int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
                return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1);
            return Color.white;
        }
    }
}
