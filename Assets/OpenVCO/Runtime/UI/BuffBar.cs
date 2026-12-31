using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Buffs.ini (0.70: 856 sections, 1.21: 103): IsDebuff, IsShowTime and the icon (Image = interface\state\&lt;key&gt;.tga;
    /// a missing Image line falls back to that path, as wn_3dwnd does). Hover texts are Buffs_suspend.ini sections of the same key.
    /// </summary>
    public static class BuffInfo
    {
        static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        public static IniSection Section(string key) => string.IsNullOrEmpty(key) ? null : UiText.IniOf("Buffs.ini")?.GetSection(key);

        public static bool IsDebuff(string key) => RoadEffects.Of(key) is { } road ? road.Debuff : (Section(key)?.Get("IsDebuff") ?? "0").Trim() == "1";

        public static bool ShowsTime(string key) => (Section(key)?.Get("IsShowTime") ?? "1").Trim() != "0";

        // Some English 0.70 Buffs.ini names have no texture. Reuse matching
        // objstate.ini artwork only when the configured image is missing.
        static readonly Dictionary<string, string> StateIcons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HuanMan1"] = "Slowdown",
            ["ZhongDu1"] = "Other_00000925",  // ToxicCondition
            ["HuiChunShu1"] = "Other_00000997HP",  // HP recovery
            ["Dodge1"] = "TmDodge",
            ["AT1"] = "Other_00000998",  // ExciteCondition
            ["DF1"] = "TmCharge",  // the picture of the 0.70 defence potions (BF0834-836)
            ["MaxHP1"] = "Other_00000997HP",
            ["BF0513"] = "Other_00000998",  // Poisoning potion: attack
            ["BF0514"] = "TmCharge",  // Incitants Potion: attack and defence, as BF0511
            ["BF0515"] = "TmDodge",  // Windspeed Medicine: accuracy and dodge, as BF0512
            ["BF3051"] = "Other_00000998",  // Union Spirit: Tornado Slash one level higher
        };

        public static Sprite Icon(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (Icons.TryGetValue(key, out var s)) return s;
            if (RoadEffects.Of(key) is { } road) return Icons[key] = Icon(road.Icon);
            string image = Section(key)?.Get("Image")?.Trim();
            if (string.IsNullOrEmpty(image)) image = "interface\\state\\" + key + ".tga";
            s = VcoUi.Sprites.File("TEXTURES/" + image.Replace('\\', '/'));
            if (s == null && StateIcons.TryGetValue(key, out string state)) s = StateIconBar.Icon(state);
            Icons[key] = s;
            return s;
        }

        /// <summary>Hover text: Buffs_suspend.ini, else the key.</summary>
        public static string Tip(string key, TextRow row, double now)
        {
            if (RoadEffects.Of(key) is { } road) return RoadEffects.Tip(road, row != null && row.IntCell(2) > 0 ? Clock(row.SecondsLeft(now), true) : "");
            string text = SuspendTips.Render(key, SuspendTips.SelfProp) ?? "<color=" + UiTooltip.Yellow + ">" + key + "</color>";
            if (row != null && ShowsTime(key)) text += "\n" + Clock(row.SecondsLeft(now), true);
            if (row != null && row.Count > 1) text += "\nx" + row.Count;
            return text;
        }

        /// <summary>Initials of the buff's Buffs_suspend.ini title (first line), for buffs without a picture.</summary>
        public static string Initials(string key)
        {
            // The first words of the English stat titles are "Attack is...",
            // "Defense is..." and "Maximum ...". Use the game's stat labels.
            switch (key)
            {
                case "AT1": return "AT";
                case "DF1": return "DF";
                case "MaxHP1": return "HP";
                case "MaxSP1": return "SP";
            }
            string tip = RoadEffects.Of(key)?.Title ?? SuspendTips.Render(key) ?? key;
            string first = System.Text.RegularExpressions.Regex.Replace(tip.Split('\n')[0], "<[^>]+>", "").Trim().TrimStart(UiTooltip.Center[0], UiTooltip.Left[0]);
            var sb = new System.Text.StringBuilder();
            foreach (string w in first.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries))
                if (char.IsLetterOrDigit(w[0]) && sb.Length < 2) sb.Append(char.ToUpperInvariant(w[0]));
            if (sb.Length == 1 && first.Length > 1) sb.Append(char.ToLowerInvariant(first[1]));
            if (sb.Length > 0) return sb.ToString();
            return IsDebuff(key) ? "-" : "+";
        }

        /// <summary>The countdown under an icon: seconds below a minute, minutes below an hour, else hours (s / m / h).</summary>
        public static string Clock(double seconds, bool longForm = false)
        {
            int s = (int)Math.Ceiling(Math.Max(0, seconds));
            if (longForm)
            {
                if (s >= 3600) return string.Format(Core.Loc.Tr("{0} h {1} m left"), s / 3600, s / 60 % 60);
                if (s >= 60) return string.Format(Core.Loc.Tr("{0} m {1} s left"), s / 60, s % 60);
                return string.Format(Core.Loc.Tr("{0} s left"), s);
            }
            if (s >= 3600) return (s / 3600).ToString(CultureInfo.InvariantCulture) + "h";
            if (s >= 60) return (s / 60).ToString(CultureInfo.InvariantCulture) + "m";
            return s.ToString(CultureInfo.InvariantCulture) + "s";
        }
    }

    /// <summary>
    /// A state view's buff icons (wn_3dwnd StateMan, docs/buffs.md in the server repo): the rows of text table 10 owned by one
    /// object, laid out per ini/window/objstate/&lt;RoleState|SelectObjState|TeamObjState&gt;.ini [define]: position, newlinetype
    /// (0 left to right, 1 right to left), lineitem per row, itemwidth / itemheight steps, imageDestRect size, flash (seconds
    /// left at which the icon starts blinking), fontsize; buffs first, debuffs from the next row (bufferheight). Each icon
    /// counts its own seconds down and disappears at 0, as the original does between server updates.
    /// </summary>
    public sealed class BuffBar
    {
        readonly RectTransform _root;
        readonly float _stepX, _stepY, _size, _font;
        readonly int _perRow, _flash;
        readonly bool _rightToLeft;
        readonly List<(Image Icon, Text Time, Text Stack, Text Abbr)> _slots = new List<(Image, Text, Text, Text)>();
        readonly List<TextRow> _shown = new List<TextRow>();
        string _signature = "";

        public int Owner { get; set; }

        /// <summary>The player's own bar: Swift Stride's icon comes first while it is on (a null row in _shown).</summary>
        public bool OwnStride { get; set; }

        public BuffBar(Transform parent, string layout, float originX, float originY, string name)
        {
            IniSection d = UiText.IniOf("objstate/" + layout + ".ini")?.GetSection("define");
            float[] pos = Floats(d?.Get("position"), 0, 0);
            _rightToLeft = Int(d, "newlinetype", 0) == 1;
            _perRow = Math.Max(1, Int(d, "lineitem", 8));
            _stepX = Math.Abs(Int(d, "itemwidth", 40));
            _stepY = Int(d, "itemheight", 52);
            float[] dest = Floats(d?.Get("imageDestRect"), 0, 0, 32, 32);
            _size = dest.Length >= 4 ? Mathf.Max(8, dest[2] - dest[0]) : 32;
            _flash = Int(d, "flash", 20);
            float fs = 0.7f;
            float.TryParse((d?.Get("fontsize") ?? "0.7").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs);
            _font = Mathf.Clamp(Mathf.RoundToInt(fs * 15f), 7, 13);
            _root = UiKit.Node(parent, name, originX + pos[0], originY + pos[1], 1, 1);
        }

        public RectTransform Root => _root;

        static int Int(IniSection s, string key, int fallback)
            => s != null && int.TryParse((s.Get(key) ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        static float[] Floats(string text, params float[] fallback)
        {
            if (string.IsNullOrEmpty(text)) return fallback;
            var parts = text.Split(',');
            var r = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r[i])) return fallback;
            return r;
        }

        public void Tick(GameClient c)
        {
            if (c == null || Owner == 0) { Show(Array.Empty<TextRow>(), 0); return; }
            double now = GameClient.Now;
            var rows = new List<TextRow>();
            foreach (var row in c.World.TextTables.Rows(TextTables.Buffs, Owner))
                if (!BuffInfo.ShowsTime(row.Key) || row.IntCell(2) <= 0 || row.SecondsLeft(now) > 0) rows.Add(row);
            Show(rows, now, OwnStride && OpenVCO.Game.SwiftStride.Shown);
        }

        void Show(IReadOnlyList<TextRow> rows, double now, bool stride = false)
        {
            var buffs = new List<TextRow>();
            var debuffs = new List<TextRow>();
            if (stride) buffs.Add(null);
            foreach (var r in rows) (BuffInfo.IsDebuff(r.Key) ? debuffs : buffs).Add(r);
            string sig = "";
            foreach (var r in buffs) sig += (r == null ? "*SwiftStride" : r.Key) + ";";
            sig += "|";
            foreach (var r in debuffs) sig += r.Key + ";";
            if (sig != _signature)
            {
                _signature = sig;
                _shown.Clear();
                _shown.AddRange(buffs);
                int debuffStart = _shown.Count;
                _shown.AddRange(debuffs);
                while (_slots.Count < _shown.Count) _slots.Add(NewSlot(_slots.Count));
                int buffRows = buffs.Count == 0 ? 0 : (buffs.Count - 1) / _perRow + 1;
                for (int i = 0; i < _slots.Count; i++)
                {
                    bool on = i < _shown.Count;
                    _slots[i].Icon.gameObject.SetActive(on);
                    if (!on) continue;
                    int k = i < debuffStart ? i : i - debuffStart;
                    int line = (i < debuffStart ? 0 : buffRows) + k / _perRow;
                    int col = k % _perRow;
                    var rt = _slots[i].Icon.rectTransform;
                    rt.anchoredPosition = new Vector2(_rightToLeft ? -col * _stepX : col * _stepX, -line * _stepY);
                    string key = _shown[i] == null ? OpenVCO.Game.SwiftStride.Function : _shown[i].Key;
                    Sprite art = _shown[i] == null ? OpenVCO.Game.SwiftStride.Icon() : BuffInfo.Icon(key);
                    var slot = _slots[i];
                    slot.Icon.sprite = art != null ? art : UiStyle.Slot;
                    slot.Icon.name = "buff-" + key;
                    slot.Abbr.text = art != null ? "" : BuffInfo.Initials(key);
                    slot.Abbr.color = i < debuffStart ? new Color32(255, 224, 139, 255) : new Color32(255, 134, 111, 255);
                }
            }
            for (int i = 0; i < _shown.Count && i < _slots.Count; i++)
            {
                var row = _shown[i];
                if (row == null)
                {
                    _slots[i].Time.text = _slots[i].Stack.text = "";
                    _slots[i].Icon.color = Color.white;
                    continue;
                }
                bool timed = BuffInfo.ShowsTime(row.Key) && row.IntCell(2) > 0;
                double left = timed ? row.SecondsLeft(now) : 0;
                _slots[i].Time.text = timed ? BuffInfo.Clock(left) : "";
                _slots[i].Stack.text = row.Count > 1 ? row.Count.ToString(CultureInfo.InvariantCulture) : "";
                float alpha = timed && left <= _flash ? 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) : 1f;
                _slots[i].Icon.color = new Color(1f, 1f, 1f, alpha);
            }
        }

        (Image, Text, Text, Text) NewSlot(int index)
        {
            var img = UiKit.Image(_root, "buff" + index, 0, 0, _size, _size, null, Color.white, true);
            img.type = Image.Type.Simple;
            var time = UiKit.Label(img.transform, -8, _size, _size + 16, 14, "", (int)_font, new Color32(255, 255, 255, 255), TextAnchor.UpperCenter, "time");
            var stack = UiKit.Label(img.transform, 0, _size - 13, _size - 1, 13, "", (int)_font, new Color32(255, 240, 120, 255), TextAnchor.UpperRight, "stack");
            foreach (var t in new[] { time, stack })
            {
                var o = t.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0, 0, 0, 0.9f);
                o.effectDistance = new Vector2(1, -1);
                t.raycastTarget = false;
            }
            var abbr = UiKit.Label(img.transform, 0, 0, _size, _size, "", Mathf.Max(8, (int)(_size * 0.38f)), Color.white, TextAnchor.MiddleCenter, "abbr");
            abbr.raycastTarget = false;
            abbr.fontStyle = FontStyle.Bold;
            int slot = index;
            UiTooltip.Attach(img, () => slot >= _shown.Count ? null : _shown[slot] == null ? OpenVCO.Game.SwiftStride.Tooltip(true)
                : BuffInfo.Tip(_shown[slot].Key, _shown[slot], GameClient.Now));
            img.gameObject.AddComponent<OpenVCO.Game.SwiftStrideIconClick>().Active = () => slot < _shown.Count && _shown[slot] == null;
            return (img, time, stack, abbr);
        }
    }

    /// <summary>
    /// On-entity effects for buff rows. Buffs.ini names no effect, so rows are mapped by meaning onto the looping state effects
    /// of ini/SpecialEffect.ini [toxic] (poison: zhongdu particles at the chest, sound 139, repeated while the debuff lasts),
    /// [heal] (recovery / rejuvenation buffs: buxue3 + sound 132 when applied) and [excite] (attack / speed buffs: buxue3 +
    /// sound 132 when applied). Owners are any object with table-10 rows (the player, team mates, the selected player).
    /// </summary>
    public static class BuffFx
    {
        static readonly HashSet<string> Seen = new HashSet<string>();
        static readonly ConditionCues Cues = new ConditionCues();
        static float _nextLoop;

        /// <summary>The seasonal weather buffs (server EventBuffs) and the value of the 0.70 player state SnowflakeID they
        /// stand for: ini/objects/zt.ini [SnowflakeID] includes ini/objects/effect/&lt;value&gt;/5000032.ini, whose MODEL
        /// object\patel (1), object\rain (2), object\wySnow (3), object\Yinhua (4) carries "particles" labels naming the
        /// particles.ini systems (nonstopemit, 20 m round the s_body point). Soldier96 EVENT-01: no snow with the buff.
        /// The Christmas Snowflake (VIP003) draws no snow of its own: the snow falls only where the server's scene state says
        /// SceneSnow 1 (Athens Port during Christmas, emulator ClientSession.HolidaySnow), so a player who leaves the port with
        /// the state keeps the icon and sees no snow elsewhere.</summary>
        static readonly Dictionary<string, string> Weather = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["VIP001"] = "patel", ["VIP004"] = "Yinhua",
        };
        const string SceneSnowId = "scene/snow";
        static readonly Dictionary<string, List<GameObject>> WeatherLive = new Dictionary<string, List<GameObject>>();
        static readonly Dictionary<string, OpenVCO.Formats.Models.GmLabel[]> WeatherLabels = new Dictionary<string, OpenVCO.Formats.Models.GmLabel[]>();

        static OpenVCO.Formats.Models.GmLabel[] WeatherModel(string model)
        {
            if (WeatherLabels.TryGetValue(model, out var labels)) return labels;
            labels = new OpenVCO.Formats.Models.GmLabel[0];
            try
            {
                string file = Rendering.VcoAssets.Instance?.Locator?.FindModel("object/" + model + ".gm");
                if (file != null) labels = OpenVCO.Formats.Models.GmModel.Load(file).Labels ?? labels;
            }
            catch (Exception e) { Debug.LogWarning("weather fx " + model + ": " + e.Message); }
            return WeatherLabels[model] = labels;
        }

        /// <summary>Starts the weather systems of a seasonal buff on its owner; they run until the buff row goes.</summary>
        static void StartWeather(string id, string model, OpenVCO.World.EntityView view)
        {
            var live = new List<GameObject>();
            foreach (var label in WeatherModel(model))
            {
                if (label.Group != "particles" || !OpenVCO.World.ParticleFx.Exists(label.Name)) continue;
                var p = label.Position;
                var go = OpenVCO.World.ParticleFx.Spawn(label.Name, view.transform.TransformPoint(p.X, p.Y, p.Z) + Vector3.up * BodyHeight(view),
                    Quaternion.identity, 1f, view.transform, 1e6f);
                if (go != null) live.Add(go);
            }
            // a model without labels: the system named after it (particles.ini [wySnow] ...)
            if (live.Count == 0 && OpenVCO.World.ParticleFx.Spawn(model, view.transform.position + Vector3.up * BodyHeight(view),
                    Quaternion.identity, 1f, view.transform, 1e6f) is GameObject one) live.Add(one);
            WeatherLive[id] = live;
        }

        static float BodyHeight(OpenVCO.World.EntityView view) => Mathf.Max(0.8f, view.LabelHeight * 0.55f);

        static void StopWeather(string id)
        {
            if (!WeatherLive.TryGetValue(id, out var live)) return;
            foreach (var go in live) if (go != null) UnityEngine.Object.Destroy(go);
            WeatherLive.Remove(id);
        }

        enum Kind { None, Toxic, Heal, Excite }

        static Kind Of(string key)
        {
            if (string.IsNullOrEmpty(key)) return Kind.None;
            if (key.StartsWith("ZhongDu", StringComparison.OrdinalIgnoreCase)) return Kind.Toxic;
            string tip = SuspendTips.Render(key, null, english: true) ?? "";
            if (BuffInfo.IsDebuff(key)) return tip.IndexOf("oison", StringComparison.OrdinalIgnoreCase) >= 0 ? Kind.Toxic : Kind.None;
            if (key.StartsWith("HuiChunShu", StringComparison.OrdinalIgnoreCase) || tip.IndexOf("recover", StringComparison.OrdinalIgnoreCase) >= 0) return Kind.Heal;
            if (key.StartsWith("AT", StringComparison.Ordinal) || tip.IndexOf("ttack", StringComparison.Ordinal) >= 0 || tip.IndexOf("peed", StringComparison.Ordinal) >= 0) return Kind.Excite;
            return Kind.None;
        }

        public static void Tick(GameClient c)
        {
            var wc = Game.WorldController.Instance;
            if (c == null || wc == null) return;
            bool loop = Time.unscaledTime >= _nextLoop;
            if (loop) _nextLoop = Time.unscaledTime + 1.5f;
            var alive = new HashSet<string>();
            double now = Time.unscaledTimeAsDouble;
            foreach (var kv in wc.Views) if (kv.Value != null) Cues.See(kv.Value.GetInstanceID(), now);
            // no snow, petals or blossom under a roof (taverns, churches, the prison, caves, dungeons): the systems stop on
            // entering and start again outside while the buff lasts
            bool indoors = OpenVCO.World.SceneEnvironment.Instance != null && OpenVCO.World.SceneEnvironment.Instance.Indoors;
            foreach (int owner in new List<int>(c.World.TextTables.Owners(TextTables.Buffs)))
            {
                if (!wc.Views.TryGetValue(owner, out var view) || view == null) continue;
                Vector3 chest = view.transform.position + Vector3.up * Mathf.Max(0.8f, view.LabelHeight * 0.55f);
                foreach (var row in c.World.TextTables.Rows(TextTables.Buffs, owner))
                {
                    string id = owner + "/" + row.Key;
                    alive.Add(id);
                    Kind kind = Of(row.Key);
                    bool fresh = Seen.Add(id);
                    if (indoors && Weather.ContainsKey(row.Key)) StopWeather(id);
                    else if (Weather.TryGetValue(row.Key, out string model)
                        && (fresh || !WeatherLive.TryGetValue(id, out var running) || running.TrueForAll(go => go == null)))
                    {
                        StopWeather(id);
                        StartWeather(id, model, view);
                    }
                    // heard once, as the player's own buff begins; not at a login or a scene change (the rows are sent again), and
                    // not for others, whose rows come only when they are selected
                    bool heard = kind != Kind.None && view.Entity == c.World.Self
                        && Cues.Step(view.GetInstanceID(), true, row.Key, kind.ToString(), 1, now).Sound;
                    if (heard) Audio.VcoAudio.Effect(kind == Kind.Toxic ? 139 : 132, chest);
                    if (OpenVCO.World.DisplayOptions.StatusEffects) switch (kind)
                    {
                        case Kind.Toxic:
                            if (fresh || loop) OpenVCO.World.ParticleFx.Spawn("zhongdu", chest, Quaternion.identity, 0.5f, view.transform);
                            break;
                        case Kind.Heal:
                        case Kind.Excite:
                            if (fresh) OpenVCO.World.ParticleFx.Spawn("buxue3", view.transform.position + Vector3.up * 0.2f, Quaternion.identity, 0.5f, view.transform);
                            break;
                    }
                }
            }
            // the holiday snow: the 0.70 wySnow systems round the player while the server says it snows in this scene
            // (never indoors; the server sends it for Athens Port only)
            if (!indoors && OpenVCO.World.SceneEnvironment.SceneInt(c.World.SceneProperties, "SceneSnow", 0) == 1
                && wc.Views.TryGetValue(c.World.Self.Id, out var me) && me != null)
            {
                alive.Add(SceneSnowId);
                if (!WeatherLive.TryGetValue(SceneSnowId, out var snow) || snow.TrueForAll(go => go == null))
                {
                    StopWeather(SceneSnowId);
                    StartWeather(SceneSnowId, "wySnow", me);
                }
            }
            Cues.EndFrame();
            Seen.IntersectWith(alive);
            foreach (string gone in new List<string>(WeatherLive.Keys)) if (!alive.Contains(gone)) StopWeather(gone);
        }
    }
}
