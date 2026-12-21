using System;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 boarding deck's sailor orders (research BBO-REA-Stats/boarding EVIDENCE.md, wn_3dwnd RE): on map type 6
    /// (scene 1016014) the client draws a panel of three controls in the order 0 / 1 / 2 and a click sends "SailorAi n":
    /// Attack the sailors (0), Attack the mast (1; Reborn: the steering wheel, as BBO), Attack the grappling hooks (2). Art: interface/part13.tga, panel
    /// 1,90,299,137 (draw.ini 6562); buttons at 48,26 / 131,26 / 213,26 in it with normal / pressed rects 328,138,410,156 /
    /// 410,138,492,156, 164,138,246,156 / 246,138,327,156, 1,138,82,156 / 82,138,164,156. Shown only while the server's
    /// BoardingState says a deck fight runs (vco-server-emulator BoardingDirectory), hidden on BoardingEnd and on leaving the
    /// scene. The line beside the portrait (own / enemy wheel, hooks, sailors) is a Reborn read-out: the original shows none.
    /// The order buttons keep the art's frame and background, but the captions are drawn as text: the art bakes them in, the
    /// third on two lines ("Attack the / Grappling Hooks") that overflowed its button, with the active one in a heavier face
    /// at another baseline. Now each button is the same 82 x 18 with one centred line, "Attack the Hooks" for the third.
    /// </summary>
    public sealed class BoardingPanel : UiPanel, IUiInit
    {
        public const string WindowName = "wndBoardingOrders";
        const int DeckMapType = 6;

        static readonly (int X, int Y, string Caption)[] Orders =
        {
            (48, 26, "Attack the Sailors"),
            // BBO's order 1 goes for the enemy's steering wheel, whose points are her hull (server BoardingRules.Layouts)
            (131, 26, "Attack the Wheel"),
            (214, 26, "Attack the Hooks"),
        };
        const float ButtonWidth = 82, ButtonHeight = 18;
        /// <summary>The caption colours of the art: the plain cream of the buttons, the bright gold of the active one.</summary>
        static readonly Color CaptionColor = new Color32(240, 228, 168, 255), ActiveCaptionColor = new Color32(255, 214, 80, 255);

        readonly Button[] _buttons = new Button[3];
        readonly Text[] _captions = new Text[3];
        Text _status;
        Image _statusBack;
        const float StatusX = 52, StatusWidth = 242;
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
            // the plain button of the art (part13 "Attack the Mast" 164,138-246,156) without its baked caption: its three left
            // and three right columns as the ends, and the plain column 168 stretched between them
            var leftEnd = VcoUi.Sprites.Sub("part13", 164, 138, 167, 156);
            var middle = VcoUi.Sprites.Sub("part13", 168, 138, 169, 156);
            var rightEnd = VcoUi.Sprites.Sub("part13", 243, 138, 246, 156);
            for (int i = 0; i < Orders.Length; i++)
            {
                var o = Orders[i];
                int order = i;
                var b = UiKit.IconButton(w0.transform, o.X, o.Y, ButtonWidth, ButtonHeight, null, () => Send(order), "btnSailorAi" + order);
                var face = (Image)b.targetGraphic;
                if (middle != null)
                {
                    face.color = new Color(1, 1, 1, 0); // the parts below draw the button; this one only takes the click
                    UiKit.Image(b.transform, "left", 0, 0, 3, ButtonHeight, leftEnd);
                    UiKit.Image(b.transform, "middle", 3, 0, ButtonWidth - 6, ButtonHeight, middle);
                    UiKit.Image(b.transform, "right", ButtonWidth - 3, 0, 3, ButtonHeight, rightEnd);
                }
                else face.color = new Color(0.12f, 0.08f, 0.05f, 0.95f);
                _captions[i] = UiKit.Label(b.transform, 0, 0, ButtonWidth, ButtonHeight, o.Caption, 12, CaptionColor, TextAnchor.MiddleCenter, "caption");
                _captions[i].alignByGeometry = true;
                _buttons[i] = b;
                w0.Add("btnSailorAi" + order, (RectTransform)b.transform);
            }
            // the read-out to the right of the portrait, over the buttons, left-aligned with the first one, on the half-black
            // box of the name plates so it reads over the deck
            _statusBack = UiKit.Image(w0.transform, "statusBack", StatusX - 4, 4, StatusWidth + 6, 18, null, new Color(0, 0, 0, 0.55f));
            _status = UiKit.Label(w0.transform, StatusX, 4, StatusWidth, 18, "", 12, UiStyle.Gold, TextAnchor.MiddleLeft, "lblBoardingState");
            _statusBack.enabled = false;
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
                // the active order in the bright gold of the art's pressed face
                if (_captions[i] != null) _captions[i].color = i == _order ? ActiveCaptionColor : CaptionColor;
            }
        }

        /// <summary>SeaEvent BoardingState id side order myWheel myWheelMax theirWheel theirWheelMax hooks hooksMax mySailors
        /// theirSailors ended (words 1..12 of the script).</summary>
        public void OnState(Func<int, int> word)
        {
            if (CommandFunctions.State != DeckMapType) return;
            if (word(12) != 0) return;
            if (!IsOpen) Show();
            _order = word(3);
            Mark();
            if (_status != null)
            {
                _status.text = "Wheel " + word(4) + "/" + word(5) + "  Enemy wheel " + word(6) + "/" + word(7)
                    + "  Hooks " + word(8) + "/" + word(9) + "  Sailors " + word(10) + ":" + word(11);
                // shorter forms when the long one does not fit beside the portrait (the wheel's points are the hull's: four
                // digits on a bigger ship)
                if (_status.preferredWidth > StatusWidth)
                    _status.text = "Wheel " + word(4) + "/" + word(5) + "  Enemy " + word(6) + "/" + word(7)
                        + "  Hooks " + word(8) + "/" + word(9) + "  Crew " + word(10) + ":" + word(11);
                if (_status.preferredWidth > StatusWidth)
                    _status.text = "Wheel " + word(4) + "/" + word(5) + "  Enemy " + word(6) + "/" + word(7)
                        + "  Hooks " + word(8) + "  Crew " + word(10) + ":" + word(11);
                if (_status.preferredWidth > StatusWidth)
                    _status.text = "Wheel " + word(4) + "  Enemy " + word(6) + "  Hooks " + word(8) + "  Crew " + word(10) + ":" + word(11);
                _statusBack.enabled = true;
                _statusBack.rectTransform.sizeDelta = new Vector2(Mathf.Min(StatusWidth, Mathf.Ceil(_status.preferredWidth)) + 8, 18);
            }
        }

        public void OnEnd() => Hide();
    }
}
