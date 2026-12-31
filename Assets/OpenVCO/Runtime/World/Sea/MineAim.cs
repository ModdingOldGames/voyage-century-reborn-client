using System;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Aimed mine placement, after the BBO 203 static RE (server docs/research/bbo-sea-combat-rea.md; the 0.70 client has the
    /// SetupTorpedo command and the ship window's S/Torpedo cell but no aiming of its own). The server answers SetupTorpedo
    /// (a right-click on the mine cell, a mine used from the bag) with "scShowBombArea &lt;reach&gt;" (wn_3dwnd 0x217B00 -&gt;
    /// DPutSeaBomb +0x30 (4, reach, 0)); then:
    /// &lt;list type="bullet"&gt;
    /// &lt;item&gt;the cursor is the mine's icon (a click-switch) and a green disc of 72 triangles (DSelectBombArea, 5° steps, colour
    /// 0xFF00FF00) follows the sea point under it, at the point's X/Z and the ship's height, radius 8 x shipinfo.ini ShipSize of
    /// the own ship (the fallback of DPutSeaBomb when no marker override is given);&lt;/item&gt;
    /// &lt;item&gt;the disc shows only while (shipX - x)² + (shipZ - z)² &lt; reach² (GameProj 0xED8E6): on the boundary and beyond
    /// it is hidden;&lt;/item&gt;
    /// &lt;item&gt;a select click (left) on a point within reach sends "csPutDownBomb x z" and ends the aiming; out of reach it says
    /// so and keeps aiming; a right-button press cancels (the click-switch rule, WorldController).&lt;/item&gt;
    /// &lt;/list&gt;
    /// </summary>
    public sealed class MineAim : MonoBehaviour
    {
        public static MineAim Instance { get; private set; }

        /// <summary>Where a server that names no kinds of auxiliary articles keeps the mines (ship window view 10).</summary>
        public const int MineCell = 9;
        /// <summary>The sea bar action "Lay mine" (server ClientSession.LayMineFunction; a BBO-derived addition after BBO's Torpedo
        /// shortcut, 0.70 has none): SetupTorpedo as the mine cell's right-click, again while aiming cancels.</summary>
        public const string Function = "LayMine";
        /// <summary>The picture when the cell is empty: Mechanical Mine (IDName00004817) of the 0.70 item pictures (server
        /// SeaWeapons.MineIcon, 190524 + 10).</summary>
        internal const int EmptyPhoto = 190534;
        /// <summary>DPutSeaBomb: the marker radius is 8 x ShipSize when no override above 0.01 is given.</summary>
        public const float MarkerPerShipSize = 8f;
        const int Segments = 72;
        const float Lift = 0.25f;
        static readonly Color Green = new Color(0f, 1f, 0f, 0.42f);

        GameClient _hooked;
        Action<ScriptMessage> _onScript;
        Action<int> _onLeft;
        Func<Entity, bool> _handler;
        GameObject _disc;
        Material _mat;
        Vector2? _qaScreen;

        public bool Active { get; private set; }
        public float Reach { get; private set; }
        public float MarkerRadius { get; private set; }
        /// <summary>The disc is drawn (a sea point under the cursor, strictly within reach).</summary>
        public bool MarkerShown { get; private set; }
        /// <summary>The sea point under the cursor (valid when &lt;see cref="HasPoint"/&gt;).</summary>
        public Vector3 Point { get; private set; }
        public bool HasPoint { get; private set; }
        /// <summary>Mines asked for with csPutDownBomb (QA).</summary>
        public int Placed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("[OpenVCO MineAim]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MineAim>();
        }

        void OnDestroy()
        {
            Unhook();
            if (Instance == this) Instance = null;
        }

        void Hook(GameClient c)
        {
            if (c == _hooked) return;
            Unhook();
            _hooked = c;
            if (c == null) return;
            _onScript = m =>
            {
                if (m == null || m.Command != "scShowBombArea") return;
                try
                {
                    var words = (m.Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    float reach = words.Length > 1 && float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ? r : 0f;
                    float marker = words.Length > 2 && float.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float k) ? k : 0f;
                    Begin(reach, marker);
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] mine aim: " + e.Message); }
            };
            _onLeft = _ => End();
            c.ScriptReceived += _onScript;
            c.SceneLeft += _onLeft;
        }

        void Unhook()
        {
            if (_hooked == null) return;
            if (_onScript != null) _hooked.ScriptReceived -= _onScript;
            if (_onLeft != null) _hooked.SceneLeft -= _onLeft;
            _hooked = null;
            _onScript = null;
            _onLeft = null;
        }

        /// <summary>Enters the aiming mode (scShowBombArea reach [marker]): the marker override is used above 0.01, else 8 x ShipSize.</summary>
        public void Begin(float reach, float markerOverride = 0f)
        {
            if (reach <= 0f) return;
            Reach = reach;
            MarkerRadius = markerOverride > 0.01f ? markerOverride : MarkerPerShipSize * OwnShipSize();
            Active = true;
            _qaScreen = null;
            _handler = _ => Confirm();
            Game.WorldController.BeginClickSwitch(MineIcon(), _handler);
        }

        /// <summary>Leaves the aiming mode (placed, cancelled, scene left).</summary>
        public void End()
        {
            if (Game.WorldController.ClickSwitch == _handler && _handler != null) Game.WorldController.EndClickSwitch();
            Active = false;
            _handler = null;
            _qaScreen = null;
            MarkerShown = false;
            HasPoint = false;
            if (_disc != null) _disc.SetActive(false);
        }

        /// <summary>The select click: within reach the mine goes down there; beyond, the aiming goes on.</summary>
        public bool Confirm()
        {
            if (!Active) return true;
            Refresh();
            if (!HasPoint) return false;
            if (!MarkerShown)
            {
                (UI.GameUi.Instance?.Screen as UI.HudScreen)?.ShowPrompt("Too far: a mine can be laid within " + Reach.ToString("0", CultureInfo.InvariantCulture) + " of your ship.");
                return false;
            }
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            if (c == null) return true;
            c.Command("csPutDownBomb " + Point.x.ToString("0.###", CultureInfo.InvariantCulture) + " " + Point.z.ToString("0.###", CultureInfo.InvariantCulture));
            Placed++;
            Active = false;
            _handler = null;
            _qaScreen = null;
            MarkerShown = false;
            if (_disc != null) _disc.SetActive(false);
            return true;
        }

        /// <summary>QA (AgentBridge "mineaim x y"): aim at a client pixel (top-left origin) instead of the mouse.</summary>
        public void AimAtScreen(float x, float y)
        {
            if (!Active) return;
            _qaScreen = new Vector2(x, UnityEngine.Screen.height - y);
            Refresh();
        }

        public string Describe() =>
            "mineaim active " + Active + " reach " + Reach.ToString("0.#", CultureInfo.InvariantCulture) + " marker " + MarkerRadius.ToString("0.#", CultureInfo.InvariantCulture)
            + " shown " + MarkerShown + (HasPoint ? " point " + Point.x.ToString("0.0", CultureInfo.InvariantCulture) + " " + Point.z.ToString("0.0", CultureInfo.InvariantCulture) : " point -")
            + " placed " + Placed;

        static float OwnShipSize()
        {
            var wc = Game.WorldController.Instance;
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            var me = wc != null && c != null ? wc.ViewOf(c.World.Self.Id) : null;
            float size = me != null && me.Ship != null && me.Ship.Model != null ? me.Ship.Model.ShipSize : 1f;
            return size > 0.01f ? size : 1f;
        }

        static Sprite MineIcon() => Icon();

        /// <summary>The mines fitted to the ship, in whichever auxiliary cell they lie; null without any.</summary>
        public static System.Collections.Generic.Dictionary<string, object> CellItem => UI.ShipCells.Find(UI.ShipCells.Mine, MineCell);

        /// <summary>Mines left in the cell.</summary>
        public static int MineCount
        {
            get
            {
                var item = CellItem;
                return item != null ? Math.Max(0, UI.UiText.Int(item, "Amount", 1)) : 0;
            }
        }

        /// <summary>The loaded mine's picture, else the Mechanical Mine's.</summary>
        public static Sprite Icon()
        {
            var item = CellItem;
            int photo = item != null ? UI.UiText.Int(item, "Photo", 0) : 0;
            if (photo == 0) photo = EmptyPhoto;
            return UI.VcoUi.Sprites != null ? UI.VcoUi.Sprites.Icon(photo) : null;
        }

        /// <summary>Why Lay mine cannot be used now (ashore or in port, an empty cell), null when it can.</summary>
        public static string Unusable()
        {
            if (!UI.UiData.AtSea) return "Mines are laid at sea.";
            if (MineCount <= 0) return "Your ship carries no mines: put some into an auxiliary slot of the ship window in port.";
            return null;
        }

        /// <summary>Hover text: name, the loaded mine and its count.</summary>
        public static string Tooltip()
        {
            var item = CellItem;
            string mine = item != null ? UI.UiText.Get(UI.UiText.Str(item, "Name")) + " x" + MineCount.ToString(CultureInfo.InvariantCulture) : "no mines loaded";
            string why = Unusable();
            return "<color=" + UI.UiTooltip.Yellow + ">Lay mine</color>\n" + mine
                + "\nAim at the sea and left-click to lay it; right-click on the sea or this key again cancels."
                + (why != null ? "\n<color=#ff8060>" + why + "</color>" : "");
        }

        /// <summary>The Lay mine action (bar key, click, Command window): aiming starts (SetupTorpedo), or ends when on.</summary>
        public static void Toggle()
        {
            var hud = UI.GameUi.Instance?.Screen as UI.HudScreen;
            if (Instance != null && Instance.Active)
            {
                Instance.End();
                hud?.ShowPrompt("Mine laying cancelled.");
                return;
            }
            string why = Unusable();
            if (why != null) { hud?.ShowPrompt(why); return; }
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            c?.Command("SetupTorpedo");
        }

        void LateUpdate()
        {
            Hook(OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null);
            if (!Active) return;
            // a right-button press (WorldController) or another click-switch ended the aiming
            if (Game.WorldController.ClickSwitch != _handler || !Game.WorldController.SelfAtSea) { End(); return; }
            Refresh();
        }

        void Refresh()
        {
            if (!Active)
            {
                HasPoint = MarkerShown = false;
                if (_disc != null) _disc.SetActive(false);
                return;
            }
            var cam = Camera.main;
            var wc = Game.WorldController.Instance;
            var c = OpenVCO.Net.NetSession.Instance != null ? OpenVCO.Net.NetSession.Instance.Client : null;
            var me = wc != null && c != null ? wc.ViewOf(c.World.Self.Id) : null;
            HasPoint = false;
            MarkerShown = false;
            if (cam != null && me != null)
            {
                Vector2 screen;
                if (_qaScreen.HasValue) screen = _qaScreen.Value;
                else
                {
                    var mouse = VcoInput.MouseDevice;
                    screen = mouse != null ? mouse.position.ReadValue() : new Vector2(-1f, -1f);
                }
                var plane = new Plane(Vector3.up, new Vector3(0f, OceanWaves.SeaLevel, 0f));
                var ray = cam.ScreenPointToRay(screen);
                if (screen.x >= 0f && plane.Raycast(ray, out float d))
                {
                    var p = ray.GetPoint(d);
                    Point = p;
                    HasPoint = true;
                    var ship = me.transform.position;
                    float dx = ship.x - p.x, dz = ship.z - p.z;
                    // DPutSeaBomb: the marker only for (shipX - X)² + (shipZ - Z)² < reach²
                    MarkerShown = dx * dx + dz * dz < Reach * Reach;
                    if (MarkerShown) Show(new Vector3(p.x, Mathf.Max(ship.y, OceanWaves.SeaLevel) + Lift, p.z));
                }
            }
            if (!MarkerShown && _disc != null) _disc.SetActive(false);
        }

        void Show(Vector3 at)
        {
            if (_disc == null) Build();
            if (_disc == null) return;
            _disc.transform.position = at;
            _disc.transform.localScale = new Vector3(MarkerRadius, 1f, MarkerRadius);
            if (!_disc.activeSelf) _disc.SetActive(true);
        }

        /// <summary>A unit disc of 72 triangles (5° each) round the centre, green, the rim brighter.</summary>
        void Build()
        {
            var shader = Shader.Find("OpenVCO/Particle");
            if (shader == null) { Debug.LogWarning("[OpenVCO] mine aim: shader OpenVCO/Particle missing"); return; }
            _disc = new GameObject("mine placement disc");
            _disc.transform.SetParent(transform, false);
            var mesh = new Mesh { name = "mine placement disc" };
            var v = new Vector3[Segments + 1];
            var col = new Color[Segments + 1];
            var uv = new Vector2[Segments + 1];
            var tris = new int[Segments * 3];
            v[0] = Vector3.zero;
            col[0] = new Color(1f, 1f, 1f, 0.45f);
            uv[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                v[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                col[i + 1] = Color.white;
                uv[i + 1] = new Vector2(0.5f, 0.5f);
                tris[i * 3] = 0;
                tris[i * 3 + 1] = i + 1;
                tris[i * 3 + 2] = i + 1 == Segments ? 1 : i + 2;
            }
            mesh.vertices = v;
            mesh.colors = col;
            mesh.uv = uv;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            _disc.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = _disc.AddComponent<MeshRenderer>();
            _mat = new Material(shader) { name = "mine placement disc", renderQueue = 3012 };
            _mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _mat.SetColor("_BaseColor", Green);
            r.sharedMaterial = _mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _disc.SetActive(false);
        }
    }
}
