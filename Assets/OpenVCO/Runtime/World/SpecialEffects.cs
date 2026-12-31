using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Named effects of ini/SpecialEffect.ini, as the server asks for them with the "3DA" verb's weff key (the 0.70 client's
    /// effect pipeline; wound / cannon have their own handling in CombatFx). A section gives
    /// <c>effect = N</c> (specialeffectres.ini section number N + 1: geomN with MODEL + MOTIVE, specN with a MODEL, partN with
    /// particle names), <c>isfollow</c> (rides on the object) and <c>event</c> lines: <c>s,&lt;n&gt;,..</c> a sound (SE5000+n),
    /// <c>p,&lt;particles&gt;,..</c> a particle burst. Level-ups: uplevel0 / uplevel2 (character on land / at sea, effect 84 =
    /// spec85 effect\uplevel), uplevel1 (geom8 effect\uplevel1), ships uplevel3 / uplevel5 (spec86 effect\resume),
    /// uplevel4 (geom9 effect\uplevel2). DRM models play from the GM of the same name with its motive [approx].
    /// </summary>
    public static class SpecialEffects
    {
        static IniFile _special, _res;
        static Dictionary<int, IniSection> _byNumber;

        /// <summary>Longest an effect model stays; one motive cycle otherwise (a 120-frame cycle at its rate).</summary>
        public static float MaxSeconds = 3f, MinSeconds = 1.5f;

        /// <summary>
        /// A melee / gun hit (3DA weff wound or ward, GameProj 0.70 RE): the effect stands at the victim's s_body label pushed
        /// towards the attacker by the victim's CollideRadius, turned to face the attacker. Its section ([wound] and the monster
        /// variants: effect 0 = geom1, the effect\shine hit flash with its shine motive, and "p,penxue,1,shoot" /
        /// "p,penxue1,1,shoot": blood spray and glow emitted at the effect model's shoot label, its origin) plays there. The
        /// original plays it only while the victim has fewer effects running than system_set.ini SpecialEffectCount
        /// (Control Panel "Special effects count", ClientConfig.FxOthers); particles also follow the particle quality.
        /// </summary>
        public static bool PlayHit(string name, EntityView victim, Vector3? attacker)
        {
            if (string.IsNullOrEmpty(name) || victim == null) return false;
            _special ??= VcoIni.Load("ini/SpecialEffect.ini");
            var s = _special?.GetSection(name.Trim());
            if (s == null) return false;
            if (!Admit(victim)) return true;
            Vector3 at = victim.transform.position + Vector3.up * victim.LabelHeight * 0.6f;
            var points = victim.GetComponentInChildren<ActorPoints>();
            if (points != null && points.TryWorld("s_body", out var body)) at = body;
            // without the attacker's position: as if hit from the front
            var d = victim.transform.forward;
            d.y = 0f;
            if (attacker.HasValue)
            {
                // 0.70: the 3D direction to the attacker's position (the server sends the ground height under him), so
                // the frame pitches by -asin(dy / |d|) and the push by CollideRadius follows it; BBO 1.9 drops the pitch
                var to = attacker.Value - at;
                if (to.sqrMagnitude > 1e-4f) d = to;
            }
            if (d.sqrMagnitude < 1e-4f) d = Vector3.forward;
            d.Normalize();
            if (attacker.HasValue) at += d * CollideRadius(victim);
            var frame = HitFrame(d);
            PlaySection(s, victim.transform, victim.LabelHeight, at, SprayFrame(s, frame), frame);
            return true;
        }

        static readonly Dictionary<EntityView, List<float>> Running = new Dictionary<EntityView, List<float>>();

        /// <summary>Per-entity running-effect count against ClientConfig.FxOthers (an effect counts for 1 s).</summary>
        static bool Admit(EntityView victim)
        {
            int limit = Core.ClientConfig.Current != null ? Core.ClientConfig.Current.FxOthers : 20;
            if (limit <= 0) return false;
            if (!Running.TryGetValue(victim, out var list)) Running[victim] = list = new List<float>();
            float now = Time.time;
            list.RemoveAll(t => now - t > 1f);
            if (list.Count >= limit) return false;
            list.Add(now);
            if (Running.Count > 256)
            {
                var stale = new List<EntityView>();
                foreach (var kv in Running) if (kv.Key == null || kv.Value.Count == 0 || now - kv.Value[kv.Value.Count - 1] > 1f) stale.Add(kv.Key);
                foreach (var k in stale) Running.Remove(k);
            }
            return true;
        }

        /// <summary>
        /// A particle event of an actor's .ani clip ("zskill4_4", "pat39", "eft03", "z_tsjr"): its resource/ini/sound.ini
        /// section names the label (point) and the effects (effect = a SpecialEffect.ini section such as sub_yyshine02, or
        /// particle names such as gunfire,gunfire2) and the chance in percent (random). The stunt clips carry their effect
        /// this way (skill4_4 Sword Dance: zskill4_4 -> sub_yyshine02 -> effect 47; skill5_1 Wounding Shot: pat39 gunfire
        /// at gun1), as do the gun shots of the attack clips.
        /// </summary>
        public static void PlayAniEvent(IniSection s, Transform actor, EntityView view)
        {
            if (s == null || actor == null) return;
            int chance = VcoIni.I(s, "random", 100);
            if (chance < 100 && UnityEngine.Random.Range(0, 100) >= chance) { Note(s.Name, "skipped by chance"); return; }
            if (view != null && !Admit(view)) { Note(s.Name, "over the FxOthers limit"); return; }
            string effects = Clean(s.Get("effect"));
            if (string.IsNullOrEmpty(effects)) return;
            Transform body = view != null ? view.transform : actor;
            float height = view != null ? Mathf.Max(1f, view.LabelHeight) : 2f;
            Vector3 at = body.position + Vector3.up * height * 0.6f;
            var points = actor.GetComponentInParent<ActorPoints>() ?? body.GetComponentInChildren<ActorPoints>();
            string point = Clean(s.Get("point"));
            if (points != null && !string.IsNullOrEmpty(point))
            {
                // gun1 is the gun model's muzzle label. Our own guns have no such label: their blade1_e is the muzzle
                // (docs/item-models.md). The actor's weapon label stands in when the gun's labels are not loaded.
                if (points.TryWorld(point, out var p)) at = p;
                else if (point.StartsWith("gun", StringComparison.OrdinalIgnoreCase) && points.TryWorld("blade1_e", out var muzzle)) at = muzzle;
                else if (point.StartsWith("gun", StringComparison.OrdinalIgnoreCase) && points.TryWorld("s_weapon", out var weapon)) at = weapon;
            }
            _special ??= VcoIni.Load("ini/SpecialEffect.ini");
            foreach (string raw in effects.Split(','))
            {
                string e = raw.Trim();
                if (e.Length == 0) continue;
                var sec = _special?.GetSection(e);
                if (sec != null) { Note(s.Name, e + " -> " + PlaySection(sec, body, height, null, Quaternion.identity)); continue; }
                if (ParticleFx.Exists(e)) { ParticleFx.Spawn(e, at, body.rotation, 1f, null); Note(s.Name, e + " -> particles"); }
                else Note(s.Name, e + " -> not found");
            }
        }

        static float CollideRadius(EntityView v)
        {
            if (v.Entity != null && v.Entity.Properties.TryGetValue("CollideRadius", out object r) && r != null)
                try { return Mathf.Clamp(Convert.ToSingle(r, System.Globalization.CultureInfo.InvariantCulture), 0f, 3f); } catch (Exception) { }
            return 0.5f;
        }

        /// <summary>Plays the section on the object (height: its name plate height, for particles at mid body); without
        /// <paramref name="sound"/> its sound events are left out, without <paramref name="seen"/> all others.</summary>
        public static bool Play(string name, Transform target, float height, bool sound = true, bool seen = true)
        {
            if (string.IsNullOrEmpty(name) || target == null) return false;
            _special ??= VcoIni.Load("ini/SpecialEffect.ini");
            var s = _special?.GetSection(name.Trim());
            if (s == null) return false;
            PlaySection(s, target, height, null, Quaternion.identity, null, sound, seen);
            return true;
        }

        /// <summary>QA trace of the .ani particle events (zskill*, pat*, eft*): "zskill1_1: sub_yyshine01 -> spec40 yyshine01
        /// built", newest last; each new line is also logged once.</summary>
        public static readonly List<string> AniTrace = new List<string>();
        public static void Note(string evt, string what)
        {
            string line = evt + ": " + what;
            if (!AniTrace.Contains(line)) Debug.Log("[OpenVCO] ani effect " + line);
            AniTrace.Add(line);
            if (AniTrace.Count > 40) AniTrace.RemoveAt(0);
        }

        /// <summary>Events and resource of a section; at / rot place a hit effect (particles at the effect's origin, emitting
        /// along its up axis; the effect model turned by modelRot, rot when not given), else it plays on the target
        /// (particles at 0.6 x height).</summary>
        static string PlaySection(IniSection s, Transform target, float height, Vector3? hit, Quaternion rot, Quaternion? modelRot = null, bool sounds = true, bool seen = true)
        {
            // isfollow (GameProj.dll's effect update, by the section's mode): 1 = the actor's world matrix (feet, facing);
            // 2 = the followpoint label's matrix; 3 = that matrix with the actor's height (ship cannon fire, lipao*);
            // 4 = no rotation (world axes), the label's x / z and the actor's height (sub_yyshine02 Sword Dance, sub_tx03,
            // sub_gHRS02 ...): the matrix is rebuilt each frame from identity, the label's translation and the actor's y.
            // 2 and 3 play as 1 here [approx: labels carry positions only].
            int mode = VcoIni.I(s, "isfollow", 0);
            bool follow = mode != 0 && hit == null;
            string ground = follow && mode == 4 ? Clean(s.Get("followpoint")) : null;
            Vector3 at = hit ?? target.position;
            Vector3 burst = hit ?? at + Vector3.up * height * 0.6f;
            foreach (var e in s.Entries)
            {
                if (e.Value == null || !e.Key.Trim().Equals("event", StringComparison.OrdinalIgnoreCase)) continue;
                var p = Clean(e.Value).Split(',');
                if (p.Length < 2) continue;
                string kind = p[0].Trim().ToLowerInvariant();
                if (kind == "s" && int.TryParse(p[1].Trim(), out int sound)) { if (sounds) Audio.VcoAudio.Effect(sound, at, follow ? target : null); }
                else if (!seen) continue;
                else if (kind == "p" && ParticleFx.Exists(p[1].Trim()))
                    ParticleFx.Spawn(p[1].Trim(), burst, hit != null ? rot : Quaternion.identity, 1f, follow ? target : null);
                // "f,<particles>,n,<label>": particles that ride on the object ([heal] / [excite] buxue3, [toxic] zhongdu)
                else if (kind == "f" && ParticleFx.Exists(p[1].Trim()))
                    ParticleFx.Spawn(p[1].Trim(), burst, Quaternion.identity, 1f, target);
            }
            int effect = seen ? VcoIni.I(s, "effect", -1) : -1;
            return effect >= 0 ? PlayResource(effect + 1, target, height, follow, hit, modelRot ?? rot, ground) : "no effect";
        }

        /// <summary>
        /// Frame of a hit effect, from the direction victim -> attacker (from the s_body point to the attacker's position on
        /// the ground): local +Z points at the attacker, +Y up, no roll. The 0.70 wound handler
        /// (GameProj.dll, the "wound" branch before DSpecialEffect::AddSpecicalEffect) passes the effect the Euler angles
        /// pitch = -asin(dy / |d|), yaw = acos(dz / |d_xz|) (2 pi - yaw when dx < 0), roll 0, and AddSpecicalEffect builds
        /// the D3DX yaw-pitch-roll matrix from them: that is LookRotation(d, up). BBO 1.9 passes pitch 0. The hit flash
        /// effect\shine.gm then gets its motive's rest matrix and scale keys (ObjectEffects.ReadNodeKeys, as MotiveEffect.dll
        /// plays them: 0.125 growing to 1.59, the dish's axis turned from +Y onto -Z), so the dish stands upright between the
        /// victim and the attacker, its rim facing him, as in the BBO captures (a standing white arc on the attacker's side).
        /// Round 2 used the scale keys' quaternions, which the player never reads, and laid the dish flat.
        /// </summary>
        static Quaternion HitFrame(Vector3 towardAttacker) => Quaternion.LookRotation(towardAttacker, Vector3.up);

        /// <summary>
        /// Frame of the hit's particles ([wound] "p,penxue,1,shoot" / "p,penxue1,1,shoot"): Particles.dll emits along the
        /// emitter's +Y (CreateParticleSystem's default dir_y = 1, jittered by ddeviation per axis), and these are linked to
        /// the shoot label of the effect model, which sits at its origin (matrix: Z mirrored, Y unchanged) and moves with the
        /// model's matrix. So the spray leaves along the model's +Y turned by the motive's rest matrix (shine: Y -> -Z, straight
        /// away from the attacker, level). Without node keys the effect frame's +Y (up) [approx: Particles.dll's label link
        /// read in part, LinkDir taken as +Y].
        /// </summary>
        static Quaternion SprayFrame(IniSection s, Quaternion frame)
        {
            int effect = VcoIni.I(s, "effect", -1);
            var r = effect >= 0 ? Resource(effect + 1) : null;
            string motive = r != null ? Clean(r.Get("MOTIVE")) : null;
            if (string.IsNullOrEmpty(motive) || !ObjectEffects.RestDirection(motive, Vector3.up, out var dir)) return frame;
            return frame * Quaternion.FromToRotation(Vector3.up, dir);
        }

        static string PlayResource(int number, Transform target, float height, bool follow, Vector3? hit = null, Quaternion rot = default, string ground = null)
        {
            var r = Resource(number);
            if (r == null) return "no spec" + number;
            string model = Clean(r.Get("MODEL"));
            if (!string.IsNullOrEmpty(model))
            {
                if (DrmEffect.Is(model))
                {
                    // the stunt effects of the actor clips (spec40 .. spec64: tx05 Power's column, yyshine03 Stab, ...)
                    string drm = VcoAssets.Instance.Locator.FindModel(model.Replace('/', '\\'));
                    if (drm == null) return "spec" + number + " " + model + " missing";
                    var dfolders = new List<string>();
                    for (int i = 1; i <= 3; i++) { string t = Clean(r.Get("TEX" + i)); if (!string.IsNullOrEmpty(t)) dfolders.Add(t); }
                    dfolders.Add("effect\\");
                    dfolders.Add("particles\\");
                    var dh = new GameObject("special effect " + Path.GetFileNameWithoutExtension(drm));
                    if (follow && ground != null) GroundFollow.Attach(dh, target, ground);
                    else if (follow) dh.transform.SetParent(target, false);
                    else if (hit != null) dh.transform.SetPositionAndRotation(hit.Value, rot);
                    else dh.transform.SetPositionAndRotation(target.position, target.rotation);
                    if (DrmEffect.Build(drm, dfolders, dh.transform) == null) { UnityEngine.Object.Destroy(dh); return "spec" + number + " " + model + " failed to build"; }
                    var df = dh.AddComponent<Fade>(); df.Seconds = Mathf.Max(0.1f, DrmEffect.Seconds(drm)); df.Dim = false;
                    return "spec" + number + " " + model + " built, " + df.Seconds.ToString("0.00") + " s";
                }
                string stem = Path.ChangeExtension(model.Replace('/', '\\'), null);
                string file = VcoAssets.Instance.Locator.FindModel(stem + ".GM");
                if (file == null) return "spec" + number + " " + model + " missing";
                string motive = Clean(r.Get("MOTIVE"));
                if (string.IsNullOrEmpty(motive))
                {
                    string own = Path.GetFileName(stem);
                    if (VcoAssets.Instance.Locator.Find("motive/" + own + ".tsx") != null) motive = own;
                }
                var folders = new List<string>();
                for (int i = 1; i <= 3; i++) { string t = Clean(r.Get("TEX" + i)); if (!string.IsNullOrEmpty(t)) folders.Add(t); }
                folders.Add("effect\\");
                folders.Add("particles\\");
                var holder = new GameObject("special effect " + Path.GetFileName(stem));
                if (follow && ground != null) GroundFollow.Attach(holder, target, ground);
                else if (follow) holder.transform.SetParent(target, false);
                else if (hit != null) holder.transform.SetPositionAndRotation(hit.Value, rot);
                else holder.transform.position = target.position;
                try { ObjectEffects.Build(file, folders, motive, holder.transform); }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] special effect " + stem + ": " + e.Message); UnityEngine.Object.Destroy(holder); return "spec" + number + " failed: " + e.Message; }
                float cycle = ObjectEffects.MotiveSeconds(motive);
                // a motive with its own alpha track (shine) plays once and fades itself
                if (cycle > 0f && ObjectEffects.MotiveFades(motive)) { var f = holder.AddComponent<Fade>(); f.Seconds = cycle; f.Dim = false; }
                else holder.AddComponent<Fade>().Seconds = Mathf.Clamp(cycle > 0f ? cycle : MaxSeconds, MinSeconds, MaxSeconds);
                return "spec" + number + " " + model + " built";
            }
            string particles = Clean(r.Get("name"));
            if (!string.IsNullOrEmpty(particles) && ParticleFx.Exists(particles.Split(',')[0].Trim()))
            {
                ParticleFx.Spawn(particles, hit ?? target.position + Vector3.up * height * 0.6f, hit != null ? rot : Quaternion.identity, 1f, follow ? target : null);
                return "spec" + number + " particles " + particles;
            }
            return "spec" + number + " has nothing to show";
        }

        static IniSection Resource(int number)
        {
            if (_byNumber == null)
            {
                _byNumber = new Dictionary<int, IniSection>();
                _res ??= VcoIni.Load("ini/specialeffectres.ini");
                if (_res != null)
                    foreach (var s in _res.Sections)
                    {
                        string n = s.Name.Trim();
                        int d = n.Length;
                        while (d > 0 && char.IsDigit(n[d - 1])) d--;
                        if (d == 0 || d == n.Length || !int.TryParse(n.Substring(d), out int k)) continue;
                        if (!_byNumber.ContainsKey(k)) _byNumber[k] = s;
                    }
            }
            return _byNumber.TryGetValue(number, out var r) ? r : null;
        }

        static string Clean(string v)
        {
            if (v == null) return null;
            int c = v.IndexOf(';');
            if (c >= 0) v = v.Substring(0, c);
            c = v.IndexOf("//", StringComparison.Ordinal);
            if (c >= 0) v = v.Substring(0, c);
            return v.Trim();
        }

        /// <summary>Additive effect: fades its materials to black over the last 40 % of its life (unless Dim is off: the
        /// motive fades it), then removes itself.</summary>
        sealed class Fade : MonoBehaviour
        {
            public float Seconds = 2f;
            public bool Dim = true;
            float _born;
            readonly List<(Material Mat, Color Base)> _mats = new List<(Material, Color)>();

            void Start()
            {
                _born = Time.time;
                // Renderer.materials makes copies: the effect's own player (DrmEffect, the motive alpha track) would go on
                // animating the originals while the copies stay frozen at their first frame (tx05's sunburst kept alpha 0)
                if (!Dim) return;
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.materials)
                        if (m.HasProperty("_BaseColor")) _mats.Add((m, m.GetColor("_BaseColor")));
            }

            void Update()
            {
                float age = Time.time - _born;
                if (age >= Seconds) { Destroy(gameObject); return; }
                if (!Dim) return;
                float k = Mathf.Clamp01((Seconds - age) / (Seconds * 0.4f));
                foreach (var (m, c) in _mats) if (m != null) m.SetColor("_BaseColor", c * k);
            }
        }
    }

    /// <summary>isfollow 4: each frame the effect sits at its label's x / z and the actor's height, unturned (world axes).</summary>
    sealed class GroundFollow : MonoBehaviour
    {
        Transform _actor;
        string _label;
        ActorPoints _points;

        public static void Attach(GameObject effect, Transform actor, string label)
        {
            var f = effect.AddComponent<GroundFollow>();
            f._actor = actor;
            f._label = label;
            f.Place();
        }

        void LateUpdate() => Place();

        void Place()
        {
            if (_actor == null) return;
            if (_points == null) _points = _actor.GetComponentInChildren<ActorPoints>();
            Vector3 at = _actor.position;
            if (_points != null && !string.IsNullOrEmpty(_label) && _points.TryWorld(_label, out var p)) at = new Vector3(p.x, at.y, p.z);
            transform.SetPositionAndRotation(at, Quaternion.identity);
        }
    }
}
