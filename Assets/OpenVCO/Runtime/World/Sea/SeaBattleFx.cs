using System;
using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// NPC sea combat as the captain sees it (server docs/sea-combat.md). The server sends nothing Unity-specific: NPC ships
    /// sail with 0x27 legs (EntityView draws them like player ships), broadsides and hits come as 3Dfd / 3DA (CombatFx), the
    /// bribe is a ShowQBox (MessageBoxPanel). The rest arrives as system lines, read here:
    /// ambush / hunter / navy / engagement lines raise the red sea alert; "rams your ship" throws splinters and hull hits at
    /// the side facing the rammer and jolts the camera; "board your ship" lays grappling lines between the hulls with
    /// musket smoke on the decks; "Salvaged from" opens the [Information] popup; a boss sinking goes to the System
    /// Broadcast. Sea Battle experience gains (Skill table, SKILL_SEABATTLE row, column 2) are tracked in LastExpGain; the
    /// floating "+N EXP" comes from the server.
    /// </summary>
    public sealed class SeaBattleFx : MonoBehaviour
    {
        public static SeaBattleFx Instance { get; private set; }
        GameClient _hooked;
        long _seaExp = -1;
        int _seaLevel = -1;
        public int Rams { get; private set; }
        public int Boardings { get; private set; }
        public int Alerts { get; private set; }
        public string LastAlert { get; private set; } = "";

        static Material _ropeMaterial;

        float _nextAttach;

        void Update()
        {
            // every ship view gets the ram glow (ShipBumpFx reads its Bumping property)
            if (Time.time < _nextAttach) return;
            _nextAttach = Time.time + 0.5f;
            var wc = Game.WorldController.Instance;
            if (wc == null) return;
            foreach (var v in wc.Views.Values)
                if (v != null && v.IsShip) ShipBumpFx.Attach(v.gameObject);
        }

        public static SeaBattleFx Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO SeaBattleFx]");
            Instance = go.AddComponent<SeaBattleFx>();
            return Instance;
        }

        public void Hook(GameClient c)
        {
            if (c == null || c == _hooked) return;
            _hooked = c;
            _seaExp = -1; _seaLevel = -1;
            _structured = false;
            c.SystemMessageReceived += m => { try { OnSystem(c, m.Text ?? ""); } catch (Exception e) { Debug.LogWarning("[OpenVCO] sea fx: " + e.Message); } };
            c.ScriptReceived += m => { try { if (m.Command == "SeaEvent") OnSeaEvent(c, m); } catch (Exception e) { Debug.LogWarning("[OpenVCO] sea event: " + e.Message); } };
            c.TableChanged += t => { try { OnTable(c, t); } catch (Exception e) { Debug.LogWarning("[OpenVCO] sea exp: " + e.Message); } };
            c.SceneLeft += _ => { if (SeaWeaponFx.Instance != null) SeaWeaponFx.Instance.Clear(); };
        }

        // ---- structured sea events (server docs/protocol.md "Sea events", SeaEvent <kind> <arg>..., object = the NPC ship) -----

        /// <summary>True once the server sent a SeaEvent: rams and boardings are then drawn from the events (by ship id), the
        /// English lines only feed the alert text (a server without SeaEvent keeps the text matching below).</summary>
        bool _structured;
        public int SeaEvents { get; private set; }
        public string LastSeaEvent { get; private set; } = "";

        static float Num(string[] words, int i) =>
            i < words.Length && float.TryParse(words[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;

        void OnSeaEvent(GameClient c, ScriptMessage m)
        {
            var words = (m.Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) return;
            _structured = true;
            SeaEvents++;
            string kind = ScriptText.Untoken(words[1]);
            LastSeaEvent = kind;
            var wc = Game.WorldController.Instance;
            EntityView ship = m.ObjectId != 0 && wc != null ? wc.ViewOf(m.ObjectId) : null;
            switch (kind)
            {
                case "Ambush":
                case "Fight":
                case "Aggro":
                case "Engaged":
                    Audio.VcoAudio.Ensure().NoteCombat();
                    break;
                case "Rammed":
                    Ram(c, ship);
                    break;
                case "Arc":
                {
                    // Arc <fireAngle> <range> <slack>: auto fire aims with the fitted guns' arc and range
                    float arc = Num(words, 2), range = Num(words, 3);
                    wc?.SetFireArc(arc, range);
                    break;
                }
                case "Grapple":
                {
                    // Grapple <thrown> <seconds>: hooks fly (1: from our ship at the NPC/player object, 0: from it at us); the
                    // server hauls both ships alongside meanwhile and "Boarded" follows on the same lines
                    var me = Self(c);
                    if (me == null || ship == null) break;
                    float seconds = Mathf.Max(2f, Num(words, 3));
                    if (Num(words, 2) > 0) Lines(ship, me, ship.Entity.Id, seconds);
                    else Lines(me, ship, ship.Entity.Id, seconds);
                    break;
                }
                case "Boarded":
                    Board(c, ship);
                    break;
                // Sea weapons (server docs/sea-combat.md 6d): mines, accidents, splash, throwers.
                case "MineLaid":
                    SeaWeaponFx.Ensure().Laid((int)Num(words, 2), Num(words, 3), Num(words, 4), Num(words, 5), Num(words, 6), Num(words, 8) > 0);
                    break;
                case "MineBlast":
                    SeaWeaponFx.Ensure().Blast((int)Num(words, 2), Num(words, 3), Num(words, 4), Num(words, 5));
                    break;
                case "MineGone":
                    SeaWeaponFx.Ensure().Gone((int)Num(words, 2));
                    break;
                case "Accident":
                {
                    // Ammunition accidents (BF2051-2056) and, on NPC ships, a thrower's Fire / SmokeCloud (after its Thrower arc).
                    string key = words.Length > 2 ? ScriptText.Untoken(words[2]) : "";
                    SeaWeaponFx.Ensure().Accident(ship, key, Mathf.Max(1, (int)Num(words, 3)), Num(words, 4));
                    break;
                }
                case "Splash":
                    SeaWeaponFx.Ensure().Splash(Num(words, 2), Num(words, 3), Num(words, 4));
                    break;
                case "Thrower":
                {
                    EntityView thrower = wc != null ? wc.ViewOf((int)Num(words, 6)) : null;
                    SeaWeaponFx.Ensure().Thrower(ship, thrower, words.Length > 2 ? ScriptText.Untoken(words[2]) : "Fire", Num(words, 3), Num(words, 4), Num(words, 5));
                    break;
                }
            }
        }

        // ---- system lines -----------------------------------------------------------------------------------------------

        void OnSystem(GameClient c, string text)
        {
            // recognised by its English words; shown as the server sent it (the player's language, docs/i18n.md)
            string shown = text;
            text = OpenVCO.Core.Loc.ToEnglish(text);
            if (_structured)
            {
                // effects come from SeaEvent; the lines give the alert its words
                if (text.StartsWith("Pirates!", StringComparison.Ordinal) || text.StartsWith("A navy patrol has found you", StringComparison.Ordinal)
                    || text.IndexOf("turns toward you and runs out her guns", StringComparison.Ordinal) >= 0
                    || text.IndexOf("engages you", StringComparison.Ordinal) >= 0 || text.StartsWith("The battle moves to", StringComparison.Ordinal)
                    || text.IndexOf("rams your ship", StringComparison.Ordinal) >= 0 || text.IndexOf("board your ship", StringComparison.Ordinal) >= 0)
                    Alert(Shorten(shown));
                else if (text.StartsWith("Salvaged from the", StringComparison.Ordinal)) UI.GameUi.Instance?.Panel<UI.InformationPopup>().Push(shown);
                else if (text.IndexOf(" has sunk the ", StringComparison.Ordinal) >= 0 && text.EndsWith("!", StringComparison.Ordinal))
                    UI.GameUi.Instance?.Panel<UI.SystemBroadcast>().Push(Core.Loc.Tr("[System] ") + shown);
                return;
            }
            if (text.StartsWith("Pirates!", StringComparison.Ordinal) || text.StartsWith("A navy patrol has found you", StringComparison.Ordinal)
                || text.IndexOf("turns toward you and runs out her guns", StringComparison.Ordinal) >= 0
                || text.IndexOf("engages you", StringComparison.Ordinal) >= 0 || text.StartsWith("The battle moves to", StringComparison.Ordinal))
            {
                Alert(Shorten(shown));
                if (!text.Contains("demands")) Audio.VcoAudio.Ensure().NoteCombat();
            }
            if (text.IndexOf("rams your ship", StringComparison.Ordinal) >= 0) { Alert(Shorten(shown)); Ram(c, text); }
            else if (text.IndexOf("board your ship", StringComparison.Ordinal) >= 0) { Alert(Shorten(shown)); Board(c, text); }
            else if (text.StartsWith("Salvaged from the", StringComparison.Ordinal)) UI.GameUi.Instance?.Panel<UI.InformationPopup>().Push(shown);
            else if (text.IndexOf(" has sunk the ", StringComparison.Ordinal) >= 0 && text.EndsWith("!", StringComparison.Ordinal))
                UI.GameUi.Instance?.Panel<UI.SystemBroadcast>().Push(Core.Loc.Tr("[System] ") + shown);
        }

        static string Shorten(string text)
        {
            // the first sentence (a boarding line goes on with the casualties, too long for one line)
            int dot = text.IndexOf(". ", StringComparison.Ordinal), bang = text.IndexOf("! ", 20 < text.Length ? 20 : 0, StringComparison.Ordinal);
            int cut = dot > 20 && (bang < 0 || dot < bang) ? dot : bang;
            return cut > 20 ? text.Substring(0, cut + 1) : text;
        }

        void Alert(string text)
        {
            Alerts++;
            LastAlert = text;
            (UI.GameUi.Instance?.Screen as UI.HudScreen)?.ShowAlert(text);
        }

        /// <summary>The NPC ship a line names ("The Crete Peg Leg Raiding Ship rams ..."), else the nearest one.</summary>
        static EntityView Named(GameClient c, string text)
        {
            var wc = Game.WorldController.Instance;
            if (wc == null) return null;
            EntityView best = null; int bestLength = 0; float bestDistance = float.MaxValue;
            var self = wc.ViewOf(c.World.Self.Id);
            foreach (var v in wc.Views.Values)
            {
                if (v == null || !v.IsShip || v.IsSelf) continue;
                var k = v.Entity.Kind;
                if (k != ObjectKind.SeaNpc && k != ObjectKind.OceanNpc) continue;
                string name = v.Entity.Name ?? "";
                int length = name.Length > 3 && text.IndexOf(name, StringComparison.Ordinal) >= 0 ? name.Length : 0;
                float d = self != null ? (v.transform.position - self.transform.position).sqrMagnitude : 0f;
                if (length > bestLength || (length == bestLength && d < bestDistance)) { best = v; bestLength = length; bestDistance = d; }
            }
            return best;
        }

        static EntityView Self(GameClient c) => Game.WorldController.Instance?.ViewOf(c.World.Self.Id);

        /// <summary>Contact point on a hull towards another ship (side of the beam, clamped along the length).</summary>
        static Vector3 HullPoint(EntityView ship, Vector3 towards)
        {
            var info = ship.Ship != null ? ship.Ship.Model : null;
            float half = info != null ? info.Length * 0.45f : 5f, beam = info != null ? info.Beam * 0.5f : 2f;
            var t = ship.transform;
            var local = t.InverseTransformPoint(towards);
            local.y = 0;
            var p = new Vector3(Mathf.Clamp(local.x, -beam, beam), 1.2f, Mathf.Clamp(local.z, -half, half));
            return t.TransformPoint(p);
        }

        void Ram(GameClient c, string text) => Ram(c, Named(c, text));

        void Ram(GameClient c, EntityView rammer)
        {
            var me = Self(c);
            if (me == null) return;
            Rams++;
            var from = rammer != null ? rammer.transform.position : me.transform.position + me.transform.forward * 10f;
            var hit = HullPoint(me, from);
            string fx = CombatFx.HitParticles(1) ?? "wy expYello";
            int sound = CombatFx.HitSound(1);
            var fxHost = CombatFx.Ensure();
            for (int i = 0; i < 4; i++)
            {
                var at = hit + UnityEngine.Random.insideUnitSphere * 1.2f;
                fxHost.StartCoroutine(fxHost.After(i * 0.09f, () => { ParticleFx.Spawn(fx, at, Quaternion.identity, 0.35f); Audio.VcoAudio.Effect(sound, at); }));
            }
            var water = hit; water.y = OceanWaves.Height(hit.x, hit.z);
            ParticleFx.Spawn("watersplash", water, Quaternion.identity, 2f);
            Flotsam.Scatter(water, 3f, 8);
            if (rammer != null)
            {
                var theirs = HullPoint(rammer, me.transform.position);
                ParticleFx.Spawn(fx, theirs, Quaternion.identity, 0.25f);
            }
            CameraRig.OrbitCamera.Shake(0.9f, 0.6f);
        }

        void Board(GameClient c, string text) => Board(c, Named(c, text));

        void Board(GameClient c, EntityView boarder)
        {
            var me = Self(c);
            if (boarder == null) boarder = Named(c, "");
            if (me == null || boarder == null) return;
            Boardings++;
            Lines(me, boarder, boarder.Entity != null ? boarder.Entity.Id : 0, 7f);
        }

        /// <summary>Grappling lines per other ship and when they come down: a boarding after the hooks of the same pair keeps
        /// the lines already strung (no second throw) and only holds them longer.</summary>
        readonly Dictionary<int, float> _linesUntil = new Dictionary<int, float>();
        public int Grapples { get; private set; }

        void Lines(EntityView a, EntityView b, int key, float seconds)
        {
            if (_linesUntil.TryGetValue(key, out float until) && until > Time.time)
            {
                _linesUntil[key] = Mathf.Max(until, Time.time + seconds);
                return;
            }
            Grapples++;
            _linesUntil[key] = Time.time + seconds;
            StartCoroutine(Grapple(a, b, key));
        }

        /// <summary>Ropes thrown from b's rail to a's (the hooks fly over in 0.6 s), held until the pair's time runs out.</summary>
        System.Collections.IEnumerator Grapple(EntityView a, EntityView b, int key)
        {
            if (_ropeMaterial == null)
            {
                _ropeMaterial = new Material(Shader.Find("OpenVCO/Line")) { name = "grapple rope" };
                _ropeMaterial.SetColor("_Color", new Color(0.22f, 0.16f, 0.1f));
            }
            const int Ropes = 4, Points = 10;
            var lines = new List<LineRenderer>();
            var offsets = new float[Ropes];
            for (int i = 0; i < Ropes; i++)
            {
                var go = new GameObject("grapple");
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = _ropeMaterial;
                lr.positionCount = Points;
                lr.widthMultiplier = 0.09f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lines.Add(lr);
                offsets[i] = (i - (Ropes - 1) / 2f) / Ropes;
            }
            float start = Time.time, nextSmoke = 0f;
            while (_linesUntil.TryGetValue(key, out float until) && Time.time < until && a != null && b != null
                   && (a.transform.position - b.transform.position).sqrMagnitude < 35f * 35f)
            {
                float k = Mathf.Clamp01((Time.time - start) / 0.6f); // hooks fly over first
                for (int i = 0; i < Ropes; i++)
                {
                    var la = a.Ship != null && a.Ship.Model != null ? a.Ship.Model.Length : 10f;
                    var lb = b.Ship != null && b.Ship.Model != null ? b.Ship.Model.Length : 10f;
                    var pa = HullPoint(a, b.transform.position) + a.transform.forward * (offsets[i] * la * 0.6f) + Vector3.up * 0.6f;
                    var pb = HullPoint(b, a.transform.position) + b.transform.forward * (offsets[i] * lb * 0.6f) + Vector3.up * 0.6f;
                    var end = Vector3.Lerp(pb, pa, k);
                    float sag = Mathf.Min(1.5f, Vector3.Distance(pb, end) * 0.12f);
                    for (int p = 0; p < Points; p++)
                    {
                        float t = p / (Points - 1f);
                        lines[i].SetPosition(p, Vector3.Lerp(pb, end, t) + Vector3.up * (k < 1f ? 2.5f * 4 * t * (1 - t) : -sag * 4 * t * (1 - t)));
                    }
                }
                if (k >= 1f && Time.time >= nextSmoke)
                {
                    // musket and pistol smoke over the rails while the crews fight
                    nextSmoke = Time.time + UnityEngine.Random.Range(0.25f, 0.6f);
                    var deck = UnityEngine.Random.value < 0.5f ? a : b;
                    var other = deck == a ? b : a;
                    var p = HullPoint(deck, other.transform.position) + Vector3.up * 1.2f + UnityEngine.Random.insideUnitSphere;
                    ParticleFx.Spawn("can_fire1,cancloud1", p, Quaternion.FromToRotation(Vector3.up, other.transform.position - deck.transform.position), 0.25f);
                }
                yield return null;
            }
            foreach (var lr in lines) if (lr) Destroy(lr.gameObject);
            _linesUntil.Remove(key);
        }

        // ---- Sea Battle experience --------------------------------------------------------------------------------------

        void OnTable(GameClient c, ClientTable t)
        {
            if (t == null || t.Name != "Skill") return;
            foreach (var row in t.Rows)
            {
                int ni = Mathf.Max(0, t.ColumnIndex("Name")), li = t.ColumnIndex("Level");
                if (li < 0) li = 1;
                if (row == null || row.Length < 3 || !string.Equals(Convert.ToString(row[ni]), "SKILL_SEABATTLE", StringComparison.Ordinal)) continue;
                int level = ToInt(row[li]);
                long exp = ToInt(row[2]);
                if (_seaExp >= 0 && (exp > _seaExp || level > _seaLevel))
                {
                    long gain = level > _seaLevel ? 0 : exp - _seaExp;
                    // No floater here: the server already sends "+N EXP" for the same gain (ClientSession.FlushExperienceFloater),
                    // so a second "+N Sea Battle EXP" doubled it.
                    if (gain > 0) LastExpGain = gain;
                }
                _seaExp = exp; _seaLevel = level;
                return;
            }
        }

        public long LastExpGain { get; private set; }

        static int ToInt(object o)
        {
            try { return Convert.ToInt32(o, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
        }
    }
}
