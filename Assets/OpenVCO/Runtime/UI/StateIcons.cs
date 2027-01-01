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
    /// The own state icons of the 0.70 main interface (wn_3dwnd, the role logic class that opens
    /// ini/window/objstate.ini as m_ini; FUN_100f71c0 / FUN_100f7a80 / FUN_100f81f0 in the 0.70 decompile):
    /// <list type="bullet">
    /// <item>fixed slots by property: 0 HealCondition (Other_00000997HP, "Recovering HP..."), 1 FreshCondition
    /// (Other_00000997SP), 2 ToxicCondition (Other_00000925), 3 SupplyDay below 3, here from ten minutes before the end (Other_00001000, <see cref="Provisions"/>),
    /// 6 ExciteCondition (Other_00000998); PKEnable is read by the same class and shows [PK];</item>
    /// <item>objstate.ini [define] statelist: a property per name ("S/" = the ship's) that shows its section's image while
    /// it is not 0 - the stunt states (OnUSSword1 Stab, IsUSSword3 Launch Stab, IsUSAxe3 Defensive Stance, IsUSShot4 Kiss of
    /// Holy Gun ...), sea states (S/BurnLevel, S/SmokeLevel, S/LightLevel, Bumping, telescope), LandProtect / SeaProtect,
    /// SkillExpAdj, HPReduce, Palsy, HaveConsTask ...</item>
    /// </list>
    /// Layout (FUN_100f81f0): icon i at x = width x (i mod linenum) - left from the interface's right edge, y = 3 + lineheight
    /// x row; objstate.ini width -35, left 104, linenum 8, lineheight 48: 32 x 32 icons from x 920 (1024 wide) leftwards. Each icon fades in by alpha_step every alpha_delay ms. The hover text is the
    /// Suspend.ini section of the same name (with its $n{Prop} values: PrtCardTime, PalsyT ...). No timer under these icons
    /// (the timed buffs are the table-10 rows of <see cref="BuffBar"/>).
    /// <para>OpenVCO addition (not in 0.70): the sea stance of the own ship (MarineStrategy 1 Alert, 2 Pursuit, 3 Full speed)
    /// gets an icon here as well. 0.70 has no state icon for it (objstate.ini statelist, Buffs.ini and the wn_3dwnd / UILogic
    /// code never read MarineStrategy; only the effect model on the hull shows it, see ShipStrategyFx). The icon is the
    /// stunt's own 0.70 picture (skilllphoto.ini USKILL_ATTACK / CHASE / SPEEDUP), the hover text its Suspend.ini section,
    /// and the seconds left count down under it from the stunt's 0.70 duration (Suspend.ini: Alert 30 s + 5 s a level,
    /// Pursuit and Full speed 10 s + 2 s a level) and the stunt level of the UniqueSkill table.</para>
    /// </summary>
    public sealed class StateIconBar
    {
        /// <summary>MarineStrategy value -> the stunt whose picture and text the addition icon uses, and its 0.70 duration
        /// (Suspend.ini [US_ATTACK] "lasts for 30 seconds (... add 5 seconds)", [US_CHASE] / [US_SPEEDUP] "lasts for 10 seconds
        /// (1 level improvement will make it last 2 seconds longer)").</summary>
        static readonly Dictionary<int, (string Stunt, int Base, int PerLevel)> Stances = new Dictionary<int, (string, int, int)>
        {
            [1] = ("US_ATTACK", 30, 5),
            [2] = ("US_CHASE", 10, 2),
            [3] = ("US_SPEEDUP", 10, 2),
        };

        static readonly (string Prop, string Section)[] Fixed =
        {
            ("HealCondition", "Other_00000997HP"),
            ("FreshCondition", "Other_00000997SP"),
            ("ToxicCondition", "Other_00000925"),
            (Provisions.Property, Provisions.Icon),
            ("ExciteCondition", "Other_00000998"),
            ("PKEnable", "PK"),
        };

        readonly RectTransform _root;
        readonly int _width, _left, _perLine, _lineHeight;
        readonly float _fadeSeconds;
        readonly List<(string Prop, string Section)> _watch = new List<(string, string)>();
        readonly List<(Image Icon, float Born)> _slots = new List<(Image, float)>();
        readonly List<Text> _times = new List<Text>();
        readonly List<string> _shown = new List<string>();
        readonly Dictionary<string, float> _since = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        string _sig = "";

        static IniFile Ini => UiText.IniOf("OBJSTATE.INI") ?? UiText.IniOf("objstate.ini");

        /// <summary>parent: the HUD root; rightEdge: x of the interface's right edge (1024 in the 1024 x 768 layout).</summary>
        public StateIconBar(Transform parent, float rightEdge)
        {
            var d = Ini?.GetSection("define");
            _width = Int(d, "width", 40);
            _left = Int(d, "left", 10);
            _perLine = Math.Max(1, Int(d, "linenum", 8));
            _lineHeight = Int(d, "lineheight", 48);
            _root = UiKit.Node(parent, "stateIcons", rightEdge, 0, 1, 1);
            foreach (var f in Fixed) _watch.Add(f);
            string list = d?.Get("statelist");
            if (!string.IsNullOrEmpty(list))
                foreach (string raw in list.Split(','))
                {
                    string name = raw.Trim();
                    if (name.Length == 0) continue;
                    _watch.Add((name, name));
                }
            // first icon's alpha_step / alpha_delay (every section uses 5 / 15): 255 / step steps of delay ms
            var first = Ini?.GetSection("Other_00000997HP");
            int step = Math.Max(1, Int(first, "alpha_step", 5)), delay = Math.Max(1, Int(first, "alpha_delay", 15));
            _fadeSeconds = 255f / step * delay / 1000f;
        }

        public RectTransform Root => _root;

        static int Int(IniSection s, string key, int fallback)
        {
            string v = s?.Get(key);
            if (v == null) return fallback;
            int c = v.IndexOf(';');
            if (c >= 0) v = v.Substring(0, c);
            return int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) ? r : fallback;
        }

        /// <summary>The section of a statelist name: [S/BurnLevel] as written, else without the "S/" ([Slowdown], [SmokeLevel]).</summary>
        static IniSection SectionOf(string name)
        {
            var ini = Ini;
            if (ini == null) return null;
            var s = ini.GetSection(name);
            if (s == null && name.StartsWith("S/", StringComparison.OrdinalIgnoreCase)) s = ini.GetSection(name.Substring(2));
            return s;
        }

        static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        static bool IsStance(string name) => name != null && name.StartsWith("US_", StringComparison.Ordinal);

        /// <summary>OpenVCO addition: the pistol in the off hand, its own picture, grey with the seconds left while it is loaded.</summary>
        const string Pistol = "OffHandPistol";

        internal static Sprite Icon(string name)
        {
            if (name == Pistol) return UiData.ItemIcon(OffHand.Weapon);
            if (Icons.TryGetValue(name, out var s)) return s;
            string image = SectionOf(name)?.Get("image")?.Trim();
            s = string.IsNullOrEmpty(image) ? null : VcoUi.Sprites.File("TEXTURES/" + image.Replace('\\', '/'));
            if (s == null && IsStance(name)) s = UiData.SkillIcon(name);
            Icons[name] = s;
            return s;
        }

        /// <summary>The stance stunt's whole time: its 0.70 base plus the per-level step at the learnt level.</summary>
        static int StanceSeconds(string stunt)
        {
            foreach (var kv in Stances)
            {
                if (kv.Value.Stunt != stunt) continue;
                int level = 0;
                var t = UiData.Table("UniqueSkill");
                if (t != null)
                    foreach (var row in t.Rows)
                        if (UiData.Cell(row, t, "Name") == stunt) { level = UiData.CellInt(row, t, "Level"); break; }
                return kv.Value.Base + kv.Value.PerLevel * Math.Max(0, level);
            }
            return 0;
        }

        double StanceLeft(string stunt) => _since.TryGetValue(stunt, out float b) ? Math.Max(0, StanceSeconds(stunt) - (Time.unscaledTime - b)) : 0;

        string StanceTip(string name)
        {
            string t = SuspendTips.Render(name, SuspendTips.SelfProp) ?? "<color=" + UiTooltip.Yellow + ">" + UiText.Skill(name) + "</color>";
            return t + "\n" + BuffInfo.Clock(StanceLeft(name), true);
        }

        static string ProvisionsTip()
        {
            int minutes = UiData.Self?.Int(Provisions.Minutes, 0) ?? 0;
            return Tip(Provisions.Icon) + (minutes > 0 ? "\n" + string.Format(OpenVCO.Core.Loc.Tr("Provisions for about {0} min at this speed."), minutes) : "");
        }

        static string Tip(string name)
        {
            string t = SuspendTips.Render(name, SuspendTips.SelfProp);
            if (t == null && name.StartsWith("S/", StringComparison.OrdinalIgnoreCase)) t = SuspendTips.Render(name.Substring(2), SuspendTips.SelfProp);
            return t ?? "<color=" + UiTooltip.Yellow + ">" + UiText.Readable(name.StartsWith("S/") ? name.Substring(2) : name) + "</color>";
        }

        /// <summary>The names whose icons show now (QA).</summary>
        public IReadOnlyList<string> Shown => _shown;

        static bool On(Entity self, string prop)
            => prop == Provisions.Property ? Provisions.Low(UiData.AtSea, self.Int(prop, -1), self.Int(Provisions.Minutes, 0)) : UiText.Int(self.Properties, prop) != 0;

        public void Tick(Entity self)
        {
            var on = new List<string>();
            if (self != null)
                foreach (var (prop, section) in _watch)
                    if (!on.Contains(section) && On(self, prop) && Icon(section) != null) on.Add(section);
            // OpenVCO addition: the own ship's sea stance (see the class summary)
            if (self != null && Stances.TryGetValue(OpenVCO.World.ShipStrategyFx.Strategy(self.Properties), out var stance) && Icon(stance.Stunt) != null)
                on.Add(stance.Stunt);
            OffHand.Follow(self);
            var pistol = self != null && !UiData.AtSea ? OffHand.Weapon : null;
            if (pistol != null && Icon(Pistol) != null) on.Add(Pistol);
            float now = Time.unscaledTime;
            foreach (string s in on) if (!_since.ContainsKey(s)) _since[s] = now;
            foreach (string s in new List<string>(_since.Keys)) if (!on.Contains(s)) _since.Remove(s);
            string sig = string.Join(";", on) + "|" + (pistol != null ? UiText.Str(pistol, "Name") : "");
            if (sig != _sig)
            {
                _sig = sig;
                _shown.Clear();
                _shown.AddRange(on);
                while (_slots.Count < _shown.Count) _slots.Add((NewSlot(_slots.Count), 0f));
                for (int i = 0; i < _slots.Count; i++)
                {
                    var img = _slots[i].Icon;
                    bool show = i < _shown.Count;
                    img.gameObject.SetActive(show);
                    if (!show) continue;
                    img.rectTransform.anchoredPosition = new Vector2(_width * (i % _perLine) - _left, -(3 + _lineHeight * (i / _perLine)));
                    img.sprite = Icon(_shown[i]);
                    img.name = "state-" + _shown[i];
                }
            }
            for (int i = 0; i < _times.Count; i++)
                _times[i].text = i >= _shown.Count ? "" : IsStance(_shown[i]) ? BuffInfo.Clock(StanceLeft(_shown[i]))
                    : _shown[i] == Pistol && OffHand.Loading > 0f ? BuffInfo.Clock(OffHand.Loading) : "";
            for (int i = 0; i < _shown.Count && i < _slots.Count; i++)
            {
                float age = _since.TryGetValue(_shown[i], out float b) ? now - b : _fadeSeconds;
                var c = _shown[i] == Pistol && OffHand.Loading > 0f ? new Color(0.4f, 0.4f, 0.4f) : Color.white;
                c.a = _fadeSeconds > 0 ? Mathf.Clamp01(age / _fadeSeconds) : 1f;
                _slots[i].Icon.color = c;
            }
        }

        Image NewSlot(int index)
        {
            var img = UiKit.Image(_root, "state" + index, 0, 0, 32, 32, null, Color.white, true);
            img.type = Image.Type.Simple;
            int slot = index;
            UiTooltip.Attach(img, () => slot < _shown.Count ? (IsStance(_shown[slot]) ? StanceTip(_shown[slot]) : _shown[slot] == Pistol ? OffHand.StateTip() : _shown[slot] == Provisions.Icon ? ProvisionsTip() : Tip(_shown[slot])) : null);
            // seconds left under the addition icons (sea stances); empty for the 0.70 property icons
            _times.Add(UiKit.Label(img.transform, -8, 32, 48, 14, "", 12, new Color32(255, 255, 255, 255), TextAnchor.UpperCenter, "time"));
            return img;
        }
    }

    /// <summary>
    /// On-entity condition effects (SpecialEffect.ini, whose comment block lists HealCondition / ToxicCondition /
    /// ExciteCondition / DetoxCondition beside the [heal] [toxic] [excite] [detox] sections, all "loop = 1"): while an
    /// object's property is set its section plays on it - [heal] sound 132 and buxue3 rising at Point02 (a lasting healing
    /// potion), [toxic] sound 139 and zhongdu, [excite] like heal. The sound comes once as the state begins or another
    /// potion is drunk, the particles go on calmly (<see cref="ConditionCues"/>). No 0.70 program file starts these sections
    /// from the properties (wn_3dwnd.dll reads them for the icons only); that they do here is ours.
    /// </summary>
    public static class ConditionFx
    {
        static readonly (string Prop, string Section)[] Conditions =
        {
            ("HealCondition", "heal"), ("FreshCondition", "heal"), ("ToxicCondition", "toxic"), ("ExciteCondition", "excite"), ("DetoxCondition", "detox"),
        };

        static readonly OpenVCO.Client.World.ConditionCues Cues = new OpenVCO.Client.World.ConditionCues();

        public static void Tick(GameClient c)
        {
            var wc = Game.WorldController.Instance;
            if (c == null || wc == null) return;
            double now = Time.unscaledTimeAsDouble;
            foreach (var kv in wc.Views)
            {
                var view = kv.Value;
                if (view == null || view.Entity == null || view.Entity.Properties == null) continue;
                foreach (var (prop, section) in Conditions)
                {
                    // the view's own number: a new view after a scene change is a new sight, also of the same object
                    var (particles, sound) = Cues.Step(view.GetInstanceID(), view.Entity == c.World.Self, prop, section, UiText.Int(view.Entity.Properties, prop), now);
                    if (particles) OpenVCO.World.SpecialEffects.Play(section, view.transform, Mathf.Max(1f, view.LabelHeight), sound, OpenVCO.World.DisplayOptions.StatusEffects);
                }
            }
            Cues.EndFrame();
        }
    }
}
