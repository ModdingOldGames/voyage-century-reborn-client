using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// What a sunk or taken ship left (OpenVCO; 0.70 has chat lines only): a small list at the left edge under the sail bar with
    /// the silver and the picture, name and number of every find, those without room in red. It only shows what the server has
    /// already put aboard (script "SeaSpoils": ClientSession.SeaFinds), so there is nothing to click and nothing to lose. It is a
    /// part of the HUD, not a window: no keys, no focus, and clicks go through it to the sea, except on its title, by which
    /// it is moved (UiDragHandle). It goes by itself; ships sunk meanwhile are added to the same list. Control Panel, GAME
    /// FUNCTIONS "Spoils of the sea". The boxes of each gain (GainNotices) and the spoils window of a kill on land (LootPanel)
    /// are as they were.
    /// </summary>
    public sealed class SeaFinds
    {
        public const string PlaceKey = "seaFinds";
        const float Width = 206f, Left = 4f, Top = 246f, TitleHeight = 20f, Row = 19f;
        const float Stay = 10f, Fade = 0.5f;
        const int MostRows = 6;

        sealed class Find
        {
            public string Item;
            public int Photo;
            public long Amount;
            public bool Lost;
        }

        // kept when the HUD is built anew: a boarding is won on the deck and shown at sea too
        static readonly List<Find> Finds = new List<Find>();
        static long _silver;
        static int _ships;
        static float _left;

        readonly RectTransform _root, _rows;
        readonly CanvasGroup _group;
        readonly Text _title;
        bool _redraw = true;

        public SeaFinds(Transform hud)
        {
            _root = UiKit.Node(hud, "seaFinds", Left, Top, Width, TitleHeight);
            var back = UiKit.Paint(_root.gameObject, UiStyle.Frame, new Color(1f, 1f, 1f, 0.88f));
            back.raycastTarget = false;
            var bar = UiKit.Image(_root, "title", 4, 4, Width - 8, TitleHeight - 2, UiStyle.TitleBar, null, true);
            _title = UiKit.Label(bar.transform, 0, 0, Width - 8, TitleHeight - 2, "", 12, UiStyle.Gold, TextAnchor.MiddleCenter, "lblTitle");
            _title.raycastTarget = false;
            _rows = UiKit.Node(_root, "rows", 0, TitleHeight + 4, Width, 1);
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            UiDragHandle.Attach(bar.gameObject, _root, PlaceKey);
            _root.gameObject.SetActive(false);
        }

        /// <summary>"SeaSpoils ships silver [item photo amount lost]..."; true when the line was one.</summary>
        public bool Read(ScriptCommand cmd)
        {
            if (cmd.Verb != "SeaSpoils") return false;
            if (!ClientConfig.Current.SeaSpoilsWindow) return true;
            if (_left <= 0f) Forget();
            _ships += cmd.Int(0);
            _silver += cmd.Int(1);
            for (int i = 2; i + 3 < cmd.Words.Length; i += 4)
            {
                string item = cmd.Word(i);
                bool lost = cmd.Int(i + 3) != 0;
                var old = Finds.Find(f => f.Item == item && f.Lost == lost);
                if (old == null) Finds.Add(old = new Find { Item = item, Photo = cmd.Int(i + 1), Lost = lost });
                old.Amount += cmd.Int(i + 2);
            }
            _left = Stay + Fade;
            _redraw = true;
            return true;
        }

        static void Forget()
        {
            Finds.Clear();
            _silver = 0;
            _ships = 0;
            _left = 0f;
        }

        public void Tick(bool talking)
        {
            if (!ClientConfig.Current.SeaSpoilsWindow && _left > 0f) Forget();
            // under the loading picture and behind a conversation the time stands still
            bool shown = _left > 0f && !talking && SceneGate.Shown();
            if (_root.gameObject.activeSelf != shown) _root.gameObject.SetActive(shown);
            if (!shown) return;
            if (_redraw) { _redraw = false; Draw(); }
            _left -= Time.unscaledDeltaTime;
            _group.alpha = Mathf.Clamp01(_left / Fade);
        }

        void Draw()
        {
            _title.text = _ships > 1 ? string.Format(Loc.Tr("Spoils of {0} ships"), _ships) : Loc.Tr("Spoils");
            UiKit.Clear(_rows);
            int n = 0;
            if (_silver > 0) Line(n++, VcoUi.Sprites.Sub("part003", 119, 80, 142, 105), Loc.Tr("Silver"), Number(_silver), UiStyle.Text);
            // what found no room comes first: it must not fall under "more"
            var list = Finds.FindAll(f => f.Lost);
            list.AddRange(Finds.FindAll(f => !f.Lost));
            int room = MostRows - n;
            for (int i = 0; i < list.Count; i++)
            {
                if (i == room - 1 && list.Count > room)
                {
                    Line(n++, null, string.Format(Loc.Tr("and {0} more"), list.Count - i), "", UiStyle.Text);
                    break;
                }
                var f = list[i];
                var item = new Dictionary<string, object> { ["Name"] = f.Item, ["Photo"] = f.Photo };
                Line(n++, UiData.ItemIcon(item), UiText.ItemName(item), f.Lost ? string.Format(Loc.Tr("{0} lost"), Number(f.Amount)) : Number(f.Amount),
                    f.Lost ? new Color32(255, 96, 80, 255) : UiStyle.Text);
            }
            _root.sizeDelta = new Vector2(Width, TitleHeight + 4 + n * Row + 8);
        }

        static string Number(long n) => n.ToString("#,0", CultureInfo.InvariantCulture);

        void Line(int n, Sprite picture, string name, string count, Color32 colour)
        {
            float y = n * Row;
            if (picture != null)
            {
                var image = UiKit.Image(_rows, "photo" + n, 8, y + 1, 17, 17, picture);
                image.type = Image.Type.Simple;
                image.preserveAspect = true;
            }
            var right = UiKit.Label(_rows, 118, y, Width - 118 - 9, Row, count, 12, colour, TextAnchor.MiddleRight, "count" + n);
            right.raycastTarget = false;
            var label = UiKit.Label(_rows, 29, y, Width - 29 - 13 - right.preferredWidth, Row, name, 12, colour, TextAnchor.MiddleLeft, "name" + n, true);
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.supportRichText = false;
            label.raycastTarget = false;
            // one line: a long name gets smaller letters, never a second line
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = 12;
        }
    }
}
