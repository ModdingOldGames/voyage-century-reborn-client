using System;
using System.Collections.Generic;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Textures;
using OpenVCO.Game;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original mouse cursors: resource/ini/window/MOUSE.INI (32 states, each with normal / ldown / rdown frame lists
    /// from TEXTURES/mouse, animated at [mouse] speed ms per frame) chosen like the 0.70 client (wn_3dwnd RE + live capture,
    /// audit 101): a hovered object's SelectState 1..32 picks a MouseShape.ini section, the player's ActionSet a key in it
    /// (then SelectDefault, then the SelectState itself as the MOUSE.INI state); SelectState outside 1..32 leaves the cursor
    /// as it was; ground the character cannot walk to shows state 31 (quill with a red no-sign), never at sea; windows show
    /// the quill. Window modes (buy 15 / sell 16 / repair 17) show only over the cells they act on, an item being dragged
    /// and a Command Window click-switch show their 32x32 icon (state 32). The hotspot is always the top-left pixel (the
    /// original passes 0,0 to SetCursorProperties; offset_x/offset_y do not move it). Camera drag: 0.70 hides the cursor
    /// (WorldController pins it); the beta 1.21 shows the ring 02.tga.
    /// </summary>
    public sealed class VcoCursor : MonoBehaviour
    {
        sealed class State { public List<Texture2D> Normal = new List<Texture2D>(), LDown = new List<Texture2D>(), RDown = new List<Texture2D>(); public Vector2 Hotspot; }

        /// <summary>MOUSE.INI state 14, the hand that reaches out ("shiyong", use): in the 0.70 data, but no object of the game asks for it.
        /// Seats show it.</summary>
        public const int Use = 14;

        static VcoCursor _instance;
        readonly Dictionary<int, State> _states = new Dictionary<int, State>();
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        IniFile _shape;
        float _speed = 0.4f;
        Texture2D _shown, _ring;
        bool _loaded;

        /// <summary>A window mode that owns the cursor (15 buy, 16 sell, 17 repair, ...); null = automatic.</summary>
        public static int? Mode;
        /// <summary>Cells the mode acts on (buy: the shop shelf, sell / repair: your own items); null = everywhere.</summary>
        public static Func<ItemSlot, bool> ModeApplies;
        /// <summary>Command Window click-switch (Force Attack, search): the cursor is the function's icon until it is used or
        /// cancelled with a right click.</summary>
        public static Sprite ClickSwitchIcon;
        /// <summary>The 0.70 client hides the cursor while the camera turns; the beta shows a ring.</summary>
        public static bool HideWhileOrbiting = true;
        readonly Dictionary<Sprite, Texture2D> _iconCursors = new Dictionary<Sprite, Texture2D>();
        int _lastWorldState;
        bool _hidden;
        /// <summary>Current state id (for tests).</summary>
        public static int Current { get; private set; }

        public static VcoCursor Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("[OpenVCO Cursor]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VcoCursor>();
            return _instance;
        }

        void Load()
        {
            _loaded = true;
            var ini = VcoIni.Load("ini/window/MOUSE.INI");
            _shape = VcoIni.Load("ini/window/MouseShape.ini");
            HideWhileOrbiting = ClientConfig.Current.Is070;
            if (ini == null) return;
            var s = ini.GetSection("mouse");
            _speed = Mathf.Max(0.05f, VcoIni.F(s, "speed", 400) / 1000f);
            int count = VcoIni.I(s, "count", 32);
            for (int i = 0; i < count; i++)
            {
                // offset_x / offset_y (21-24) exist in the ini, but the 0.70 cursor's hotspot stays at 0,0 (live: lt1 captured unshifted)
                var st = new State { Hotspot = Vector2.zero };
                Frames(s, i + ".normal", st.Normal);
                Frames(s, i + ".ldown", st.LDown);
                Frames(s, i + ".rdown", st.RDown);
                if (st.Normal.Count > 0) _states[i] = st;
            }
            _ring = Tex("02");
        }

        void Frames(IniSection s, string prefix, List<Texture2D> into)
        {
            int n = VcoIni.I(s, prefix + ".num", 0);
            // several files repeat key ".0" for frame 1 (MOUSE.INI 19.normal); GetAll keeps every value in order
            var values = new List<string>();
            for (int k = 0; k < Math.Max(n, 1); k++)
            {
                foreach (var v in s.GetAll(prefix + "." + k)) if (!values.Contains(v)) values.Add(v);
            }
            foreach (var v in values)
            {
                if (into.Count >= Math.Max(1, n)) break;
                string name = v.Trim().Replace('\\', '/');
                int slash = name.LastIndexOf('/');
                if (slash >= 0) name = name.Substring(slash + 1);
                if (name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                var t = Tex(name);
                if (t != null) into.Add(t);
            }
        }

        Texture2D Tex(string name)
        {
            if (_textures.TryGetValue(name, out var t)) return t;
            t = null;
            string path = VcoAssets.Instance.Locator.Find("TEXTURES/mouse/" + name + ".tga.tx");
            if (path != null)
            {
                try
                {
                    var tx = TxTexture.Load(path);
                    byte[] rgba = tx.DecodeRgba32();
                    int stride = tx.Width * 4;
                    var flipped = new byte[rgba.Length];
                    for (int y = 0; y < tx.Height; y++) Buffer.BlockCopy(rgba, y * stride, flipped, (tx.Height - 1 - y) * stride, stride);
                    t = new Texture2D(tx.Width, tx.Height, TextureFormat.RGBA32, false) { name = "cursor " + name, filterMode = FilterMode.Point };
                    t.SetPixelData(flipped, 0);
                    t.Apply(false, false);
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] cursor " + name + ": " + e.Message); }
            }
            _textures[name] = t;
            return t;
        }

        /// <summary>MOUSE.INI state for a hovered object, or -1 when its SelectState is outside 1..32 (the original then
        /// leaves the cursor unchanged).</summary>
        int ShapeFor(EntityView v)
        {
            var e = v.Entity;
            int select = e.Int("SelectState", e.Int("SelectType", -1));
            if (select < 0)
            {
                // objects without the property (older servers): the state the server would send for the kind
                switch (e.Category)
                {
                    case EntityCategory.Monster: select = 1; break;
                    case EntityCategory.Ship: select = WorldController.SelfAtSea ? SeaHostile : 1; break;
                    case EntityCategory.Npc: select = 23; break;
                    case EntityCategory.Door: select = 5; break;
                    case EntityCategory.Goods: select = 12; break;
                    default: select = 0; break;
                }
            }
            // an older server's hostile 1 at sea: the sea attack cursor, not the captain's land weapon
            if (select == 1 && WorldController.SelfAtSea) select = SeaHostile;
            return Shape(select, GameUi.Instance?.Client?.World.Self?.Int("ActionSet") ?? 0, _shape);
        }

        /// <summary>SelectState of an attackable ship at sea (vco-server-emulator ClientSession.SeaHostileSelectState): MouseShape.ini
        /// [3] (";炮台", gun / battery) gives MOUSE.INI state 2, the pa1 cannon crosshair, for every ActionSet - the cursor the 0.70
        /// client uses for its own sea force attack. Under 1 the cursor followed the land weapon (fist, sword ...) at sea
        /// (Soldier96 rc10). Player ships (SelectState 0) keep the cursor; left Ctrl with Force Attack shows the crosshair.</summary>
        public const int SeaHostile = 3;

        /// <summary>
        /// The Ctrl force-attack cursor (wn_3dwnd 0x409 RE, live 0.70 2026-12-06): left Ctrl held, the pointer over the
        /// selected object and Force Attack enabled for it by the server's 3DCO list -> at sea MOUSE.INI state 2 (the pa1
        /// crosshair), on land the weapon cursor of a hostile (MouseShape [1] by ActionSet). -1 otherwise.
        /// </summary>
        int ForceAttackShape(EntityView v)
        {
            var k = VcoInput.Keys;
            if (k == null || !k.leftCtrlKey.isPressed || v == null || v.Entity == null) return -1;
            int selected = GameUi.Instance != null ? GameUi.Instance.TargetId : 0;
            if (v.Entity.Id != selected || !WorldController.HasFunction(selected, WorldController.FunctionForceAttack)) return -1;
            return WorldController.SelfAtSea ? 2 : Shape(1, GameUi.Instance?.Client?.World.Self?.Int("ActionSet") ?? 0, _shape);
        }

        /// <summary>wn_3dwnd's lookup (RE, live 0.70): SelectState 1..32 -> MouseShape.ini [SelectState] key ActionSet, else its
        /// SelectDefault, else the SelectState itself as the MOUSE.INI state; -1 outside 1..32.</summary>
        /// <summary>The MOUSE.INI state a hovered object of this SelectState shows the player now (MouseShape.ini by his
        /// ActionSet), as for a world entity: for cursor modes that stand for one (townsfolk: an NPC's 23, the talk bubble).</summary>
        public static int StateForSelect(int select)
            => Shape(select, GameUi.Instance?.Client?.World.Self?.Int("ActionSet") ?? 0, _instance != null ? _instance._shape : null);

        public static int Shape(int select, int actionSet, IniFile shape)
        {
            if (select < 1 || select > 32) return -1;
            var sec = shape?.GetSection(select.ToString());
            if (sec == null) return select;
            int mapped = Value(sec, actionSet.ToString());
            if (mapped < 0) mapped = Value(sec, "SelectDefault");
            return mapped < 0 ? select : mapped;
        }

        /// <summary>A MouseShape.ini number; most lines carry a trailing ";comment" ("0 = 18 ;bare hands"), which the
        /// original's reader drops (live: SelectState 1 with bare hands shows the fist, state 18).</summary>
        static int Value(IniSection sec, string key)
        {
            string v = sec.Get(key);
            if (string.IsNullOrWhiteSpace(v)) return -1;
            int semi = v.IndexOf(';');
            if (semi >= 0) v = v.Substring(0, semi);
            return IniFile.TryParseInt(v.Trim(), out int i) ? i : -1;
        }

        /// <summary>A 32x32 readable cursor texture of a UI sprite (item / function icon), cached.</summary>
        Texture2D IconCursor(Sprite sprite)
        {
            if (sprite == null) return null;
            if (_iconCursors.TryGetValue(sprite, out var t)) return t;
            t = null;
            try
            {
                var tex = sprite.texture;
                var r = sprite.textureRect;
                var rt = RenderTexture.GetTemporary(32, 32, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(tex, rt, new Vector2(r.width / tex.width, r.height / tex.height), new Vector2(r.x / tex.width, r.y / tex.height));
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                t = new Texture2D(32, 32, TextureFormat.RGBA32, false) { name = "cursor icon " + sprite.name, filterMode = FilterMode.Point };
                t.ReadPixels(new Rect(0, 0, 32, 32), 0, 0, false);
                t.Apply(false, false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] icon cursor: " + e.Message); t = null; }
            _iconCursors[sprite] = t;
            return t;
        }

        /// <summary>True when the item cursor stands in for the drag ghost (the original carries the icon as the cursor).</summary>
        public static bool CarriesIcon(Sprite icon) => _instance != null && _instance._loaded && _instance.IconCursor(icon) != null;

        /// <summary>QA (AgentBridge "cursorat"): the MOUSE.INI state the cursor shows over this object, -1 when it leaves the
        /// cursor as it was.</summary>
        public static int StateOver(EntityView v) => _instance != null && _instance._loaded && v != null ? _instance.ShapeFor(v) : -1;

        /// <summary>QA: the first normal frame of a MOUSE.INI state (null before the cursors load).</summary>
        public static Texture2D FrameOf(int state)
            => _instance != null && _instance._states.TryGetValue(state, out var st) && st.Normal.Count > 0 ? st.Normal[0] : null;

        void LateUpdate()
        {
            ItemSlot.TickHeld();
            FitLight.Tick();
            if (!_loaded)
            {
                try { if (VcoUi.Available) Load(); else return; }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] cursors: " + e.Message); _loaded = true; return; }
            }
            if (_states.Count == 0) return;
            int state = 0;
            bool inWorld = GameUi.Instance != null && GameUi.Instance.Screen is HudScreen;
            bool overUi = VcoUi.PointerOverUi;
            Texture2D frame = null;
            var hoveredSlot = ItemSlot.Hovered;
            bool hide = false;
            if (ItemSlot.Dragging != null && ItemSlot.Dragging.Icon != null) frame = IconCursor(ItemSlot.Dragging.Icon.sprite);
            if (frame == null && ClickSwitchIcon != null) frame = IconCursor(ClickSwitchIcon);
            if (frame != null) { }
            else if (inWorld && WorldController.CameraDragging)
            {
                if (HideWhileOrbiting) hide = true;
                else frame = _ring;
            }
            if (frame == null && !hide)
            {
                if (Mode != null && (ModeApplies == null || (hoveredSlot != null && ModeApplies(hoveredSlot)))) state = Mode.Value;
                else if (inWorld && !overUi && WorldController.RoomUse != null) state = Mathf.Max(0, StateForSelect(Rooms.RoomClick.Select(WorldController.RoomUse)));
                else if (inWorld && !overUi && WorldController.Hovered != null)
                {
                    int shape = ShapeFor(WorldController.Hovered);
                    state = shape >= 0 ? shape : _lastWorldState;
                    int forced = ForceAttackShape(WorldController.Hovered);
                    if (forced >= 0) state = forced;
                }
                else if (inWorld && !overUi && WorldController.OverBlocked) state = 31;
                if (inWorld && !overUi) _lastWorldState = state;
            }
            if (hide != _hidden) { _hidden = hide; Cursor.visible = !hide; }
            if (hide) { Current = -2; return; }
            Current = frame != null ? -1 : state;
            Vector2 hotspot = Vector2.zero;
            if (frame == null)
            {
                if (!_states.TryGetValue(state, out var st)) st = _states[0];
                var m = VcoInput.MouseDevice;
                var list = m != null && m.leftButton.isPressed && st.LDown.Count > 0 ? st.LDown
                    : m != null && m.rightButton.isPressed && st.RDown.Count > 0 ? st.RDown : st.Normal;
                frame = list[(int)(Time.unscaledTime / _speed) % list.Count];
                hotspot = st.Hotspot;
            }
            else if (frame == _ring) hotspot = new Vector2(frame.width / 2f, frame.height / 2f);
            if (frame == _shown) return;
            _shown = frame;
            Cursor.SetCursor(frame, hotspot, CursorMode.Auto);
        }
    }
}
