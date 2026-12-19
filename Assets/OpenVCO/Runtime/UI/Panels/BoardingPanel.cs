using System;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 boarding deck's sailor orders (research BBO-REA-Stats/boarding EVIDENCE.md, wn_3dwnd RE): on map type 6
    /// (scene 1016014) the client draws a panel of three controls in the order 0 / 1 / 2 and a click sends "SailorAi n":
    /// Attack the sailors (0), Attack the mast (1), Attack the grappling hooks (2). Art: interface/part13.tga, panel
    /// 1,90,299,137 (draw.ini 6562); buttons at 48,26 / 131,26 / 213,26 in it with normal / pressed rects 328,138,410,156 /
    /// 410,138,492,156, 164,138,246,156 / 246,138,327,156, 1,138,82,156 / 82,138,164,156. Shown only while the server's
    /// BoardingState says a deck fight runs (vco-server-emulator BoardingDirectory), hidden on BoardingEnd and on leaving the
    /// scene. The line under it (own / enemy mast, hooks, sailors) is a Reborn read-out: the original shows none.
    /// </summary>
    public sealed class BoardingPanel : UiPanel, IUiInit
    {
        public const string WindowName = "wndBoardingOrders";
        const int DeckMapType = 6;

        static readonly (int X, int Y, int[] Normal, int[] Pressed, string Caption)[] Orders =
        {
            (48, 26, new[] { 328, 138, 410, 156 }, new[] { 410, 138, 492, 156 }, "Attack the sailors"),
            (131, 26, new[] { 164, 138, 246, 156 }, new[] { 246, 138, 327, 156 }, "Attack the mast"),
            (213, 26, new[] { 1, 138, 82, 156 }, new[] { 82, 138, 164, 156 }, "Attack the grappling hooks"),
        };

        readonly Button[] _buttons = new Button[3];
        Text _status;
        int _order = -1;

        /// <summary>The last order sent (or reported by the server), -1 before any.</summary>
        public int Order => _order;

        public void Init()
        {
            Ui.SceneEntered += _ => Hide();
        }

        protected override VcoWindow Build()
        {
            const float w = 298, h = 47;
            var w0 = UiKit.Panel(WindowName, null, w, h + 20, (VcoUiBuilder.ReferenceWidth - w) / 2f, 64, closable: false,
                background: null);
            var bg = VcoUi.Sprites.Sub("part13", 1, 90, 299, 137);
            if (bg != null) UiKit.Paint(w0.gameObject, bg, Color.white, true);
            for (int i = 0; i < Orders.Length; i++)
            {
                var o = Orders[i];
                int order = i;
                var normal = VcoUi.Sprites.Sub("part13", o.Normal[0], o.Normal[1], o.Normal[2], o.Normal[3]);
                var pressed = VcoUi.Sprites.Sub("part13", o.Pressed[0], o.Pressed[1], o.Pressed[2], o.Pressed[3]);
                float bw = o.Normal[2] - o.Normal[0], bh = o.Normal[3] - o.Normal[1];
                Button b;
                if (normal != null)
                {
                    b = UiKit.IconButton(w0.transform, o.X, o.Y, bw, bh, normal, () => Send(order), "btnSailorAi" + order);
                    b.transition = Selectable.Transition.SpriteSwap;
                    b.spriteState = new SpriteState { highlightedSprite = normal, pressedSprite = pressed ?? normal, selectedSprite = normal };
                }
                else b = UiKit.Button(w0.transform, o.X, o.Y, bw, bh, o.Caption, () => Send(order), "btnSailorAi" + order);
                _buttons[i] = b;
                w0.Add("btnSailorAi" + order, (RectTransform)b.transform);
            }
            _status = UiKit.Label(w0.transform, 4, h + 1, w - 8, 18, "", 12, UiStyle.Gold, TextAnchor.MiddleCenter, "lblBoardingState");
            w0.Draggable = false;
            return w0;
        }

        void Send(int order)
        {
            Client?.Command("SailorAi " + order);
            _order = order;
            Mark();
        }

        void Mark()
        {
            for (int i = 0; i < _buttons.Length; i++)
            {
                if (_buttons[i] == null) continue;
                // the active order keeps its pressed face
                var img = _buttons[i].targetGraphic as Image;
                var o = Orders[i];
                var face = VcoUi.Sprites.Sub("part13", (i == _order ? o.Pressed : o.Normal)[0], (i == _order ? o.Pressed : o.Normal)[1],
                    (i == _order ? o.Pressed : o.Normal)[2], (i == _order ? o.Pressed : o.Normal)[3]);
                if (img != null && face != null) img.sprite = face;
            }
        }

        /// <summary>SeaEvent BoardingState id side order myMast myMastMax theirMast theirMastMax hooks hooksMax mySailors
        /// theirSailors ended (words 1..12 of the script).</summary>
        public void OnState(Func<int, int> word)
        {
            if (CommandFunctions.State != DeckMapType) return;
            if (word(12) != 0) return;
            if (!IsOpen) Show();
            _order = word(3);
            Mark();
            if (_status != null)
                _status.text = "Mast " + word(4) + "/" + word(5) + "   Enemy mast " + word(6) + "/" + word(7)
                    + "   Hooks " + word(8) + "/" + word(9) + "   Sailors " + word(10) + " : " + word(11);
        }

        public void OnEnd() => Hide();
    }
}
