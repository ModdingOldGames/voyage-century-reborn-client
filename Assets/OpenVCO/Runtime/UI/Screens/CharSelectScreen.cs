using OpenVCO.Protocol;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Character select as Login.dll lays it out. 1.21: the bottom bar with CREATE / DELETE / ENTER for the left and right
    /// slot, both characters standing in the 3D preview with their names, turn arrows, and a way back to the server list.
    /// 0.70 (captures 90-v070/01-front 01, 03, 04): one character in the middle of the Athens quay with its name ribbon,
    /// Create / Enter / Delete along the bottom and Previous (back to the servers) bottom right; the account's other
    /// characters are reached with the ribbon's arrow ends or the Left / Right keys [assumed: the captures show a one-character
    /// account]. An empty account shows "Please select a character" with Previous / Next (Next starts the creation).
    /// </summary>
    public sealed class CharSelectScreen : UiScreen
    {
        VcoWindow _w;
        Text[] _names = new Text[2];
        int _selected;
        string _shownKey, _pairNames;
        bool _v070;
        Text _ribbon;
        RectTransform _prompt;
        RectTransform _ribbonNode, _next;

        CharacterSlotInfo Slot(int i)
        {
            var slots = Flow.Characters?.Slots;
            return slots != null && i < slots.Count ? slots[i] : null;
        }

        public override void Enter()
        {
            _w = VcoUi.Open("charselect");
            if (_w == null) return;
            // the characters stand on the deck of the Login.ini main ship at sunset
            LoginStage.Show(LoginStage.Shot.Deck);
            // the stage is still being revealed (a quick login): the characters come in with it, not after it
            int shownFrom = Time.frameCount;
            SceneReveal.Extend("select characters", () => Time.frameCount > shownFrom + 1 && CharacterPreview.Settled, () => "character models");
            _w.Draggable = false;
            var bar = _w.Find("wndSelect");
            _w.On("btnRole0", () => Create(0));
            _w.On("btnRole1", () => Delete(_v070 ? _selected : 0));
            _w.On("btnLeft", () => EnterWorld(_v070 ? _selected : 0));
            _w.On("btnRole2", () => Create(1));
            _w.On("btnRole3", () => Delete(1));
            _w.On("btnRight", () => EnterWorld(1));
            _w.On("btnTurnLeft", () => CharacterPreview.Turn(_selected, -30));
            _w.On("btnTurnRight", () => CharacterPreview.Turn(_selected, 30));
            if (bar != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    int slot = i;
                    float x = i == 0 ? 64 : 535;
                    var nameButton = UiKit.Node(bar, "slotName" + i, x, -150, 211, 40);
                    var img = UiKit.Paint(nameButton.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), true);
                    var b = nameButton.gameObject.AddComponent<Button>();
                    b.targetGraphic = img;
                    b.onClick.AddListener(() => Select(slot));
                    _names[i] = UiKit.Text(UiKit.Stretch(nameButton, "text").gameObject, "", 16, UiStyle.Gold, TextAnchor.MiddleCenter);
                    _names[i].fontStyle = FontStyle.Bold;
                }
            }
            _v070 = LoginStage.DockMode;
            if (_v070) Layout070();
            else UiKit.Button(_w.transform, 16, 16, 90, 24, "Back", () => Flow.BackToLogin(), "btnBack");
            _shownKey = null;
            _pairNames = null;
            _selected = Slot(0) != null ? 0 : Slot(1) != null ? 1 : 0;
            // the preview outlives the creation screen (Flow.Create goes straight back here with the same CharacterPreview),
            // so a turn dragged there would leave the new character standing sideways: everyone faces the camera again
            CharacterPreview.ResetTurn();
        }

        int Count
        {
            get
            {
                int n = 0;
                for (int i = 0; i < 2; i++) if (Slot(i) != null) n++;
                return n;
            }
        }

        /// <summary>Moves a control to the screen with its centre at (cx, cy) of the 1024x768 layout.</summary>
        void PlaceAt(string control, float cx, float cy)
        {
            var rt = _w.Find(control);
            if (rt == null) return;
            rt.SetParent(_w.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
        }

        static Text GoldText(Transform parent, string name, float cx, float cy, float w, float h, string caption, System.Action click, out RectTransform node)
        {
            node = UiKit.Node(parent, name, cx - w / 2, cy - h / 2, w, h);
            var img = UiKit.Paint(node.gameObject, UiStyle.White, new Color(0, 0, 0, 0.001f), click != null);
            if (click != null)
            {
                var b = node.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                b.onClick.AddListener(() => { Audio.VcoAudio.Click("SE3018"); click(); });
            }
            var t = UiKit.Text(UiKit.Stretch(node, "text").gameObject, caption, 17, UiStyle.Gold, TextAnchor.MiddleCenter);
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            var shadow = t.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(1, -1);
            return t;
        }

        /// <summary>0.70: one centred character, bar buttons spread along the bottom as in the captures.</summary>
        void Layout070()
        {
            PlaceAt("btnRole0", 215, 716);   // Create
            PlaceAt("btnLeft", 428, 701);    // Enter
            PlaceAt("btnRole1", 752, 716);   // Delete
            foreach (string n in new[] { "btnRole2", "btnRole3", "btnRight", "btnTurnLeft", "btnTurnRight" }) _w.SetVisible(n, false);
            for (int i = 0; i < 2; i++) if (_names[i] != null) _names[i].transform.parent.gameObject.SetActive(false);
            // the gold ornament strip along the bottom edge: the select bar Other_00000289 (DLJM03 246,986-1022,1024, 776x38)
            // at 124,730 (matched on the live 0.70 captures 02-charselect / 04-after-create, audit 102)
            PlaceAt("wndBar", 124 + 388, 730 + 19);
            var bar = _w.Find("wndBar");
            if (bar != null) bar.SetAsFirstSibling();
            // name ribbon under the character: Login-Avatar-List-Btn's Other_00000932 (DLJM03 753,525-948,580, 195x55) at
            // 320,646 (same captures); its arrow ends page through the account's characters
            _ribbonNode = UiKit.Node(_w.transform, "ribbon", 320, 646, 195, 55);
            var ribbonArt = VcoUi.Sprites.Draw("Other_00000932");
            UiKit.Paint(_ribbonNode.gameObject, ribbonArt ?? UiStyle.White, ribbonArt != null ? Color.white : new Color(0.16f, 0.18f, 0.42f, 0.85f), false);
            _ribbon = UiKit.Text(UiKit.Stretch(_ribbonNode, "text", 0, 14, 0, 19).gameObject, "", 12, new Color32(240, 228, 150, 255), TextAnchor.MiddleCenter);
            _ribbon.raycastTarget = false;
            GoldText(_ribbonNode, "btnRibbonPrev", 22, 27, 20, 30, "<", () => Cycle(-1), out _);
            GoldText(_ribbonNode, "btnRibbonNext", 173, 27, 20, 30, ">", () => Cycle(1), out _);
            // the words are DLJM02 art, not text: Previous = control.ini Other_00000254_Other_00000634 (635 / 636 / 637),
            // Next = ..._00000625 (626 / 627 / 628 / 629); placed where they match the 0.70 captures pixel for pixel
            // (103-final-checks/ref-charselect-070: Previous at 886,672; 91-v070-visual/01-front/06-create-panel: Previous
            // 748,679, Next 862,679, the prompt art at 34,92)
            UiKit.ArtButton(_w.transform, PreviousQuay.x, PreviousQuay.y, "Other_00000254_Other_00000635", "Other_00000254_Other_00000636",
                "Other_00000254_Other_00000637", null, "Previous", () => Flow.BackToLogin(), "btnPrevious");
            // empty account (ship deck): prompt top-left, Previous / Next bottom right
            _prompt = PleaseSelect(_w.transform);
            _next = (RectTransform)UiKit.ArtButton(_w.transform, 862, 679, "Other_00000254_Other_00000626", "Other_00000254_Other_00000627",
                "Other_00000254_Other_00000628", "Other_00000254_Other_00000629", "Next", () => Flow.BeginCreate(), "btnNextCreate").transform;
        }

        static readonly Vector2 PreviousQuay = new Vector2(886, 672), PreviousDeck = new Vector2(748, 679);

        /// <summary>"Please select a character": the DLJM02 art (640,125-896,156; no draw.ini entry, Login.dll draws it)
        /// at 34,92 on the ship deck.</summary>
        internal static RectTransform PleaseSelect(Transform parent)
        {
            var art = VcoUi.Sprites.Sub("DLJM02", 640, 125, 896, 156);
            if (art != null) return UiKit.Image(parent, "lblPleaseSelect", 34, 92, 256, 31, art).rectTransform;
            var node = UiKit.Node(parent, "lblPleaseSelect", 34, 92, 256, 31);
            UiKit.Text(node.gameObject, "Please select a character", 16, UiStyle.Gold, TextAnchor.MiddleCenter);
            return node;
        }

        void Cycle(int step)
        {
            int n = Count;
            if (n < 2) return;
            for (int k = 1; k <= 2; k++)
            {
                int i = ((_selected + step * k) % 2 + 2) % 2;
                if (Slot(i) != null) { _selected = i; _shownKey = null; return; }
            }
        }

        void Select(int slot)
        {
            _selected = slot;
            _shownKey = null;
        }

        void Create(int slot)
        {
            if (_v070)
            {
                if (Count >= 2) { Ui.Panel<MessageBoxPanel>().Info("This account has no free character place. Delete a character first."); return; }
                Flow.BeginCreate();
                return;
            }
            if (Slot(slot) != null) { Ui.Panel<MessageBoxPanel>().Info("This slot is taken. Delete the character first."); return; }
            Flow.BeginCreate();
        }

        void Delete(int slot)
        {
            var s = Slot(slot);
            if (s == null) return;
            Ui.Panel<MessageBoxPanel>().Ask($"Delete {s.Name}? This cannot be undone.", () => Flow.Delete(s.Name));
        }

        void EnterWorld(int slot)
        {
            if (Slot(slot) == null) { Ui.Panel<MessageBoxPanel>().Info("Create a character in this slot first."); return; }
            Flow.Enter(slot);
        }

        public override void Tick()
        {
            if (_w == null) return;
            if (_v070) { Tick070(); return; }
            var left = Slot(0);
            var right = Slot(1);
            string key = (left?.Name ?? "-") + "|" + (right?.Name ?? "-") + "|" + _selected;
            if (key != _shownKey)
            {
                _shownKey = key;
                // other characters in the slots (created, deleted): both face the camera again; a change of selection
                // keeps the turns made with the arrows
                string names = (left?.Name ?? "-") + "|" + (right?.Name ?? "-");
                if (names != _pairNames) { _pairNames = names; CharacterPreview.ResetTurn(); }
                CharacterPreview.ShowPair(left, right);
                for (int i = 0; i < 2; i++)
                {
                    var s = i == 0 ? left : right;
                    if (_names[i] == null) continue;
                    _names[i].text = s == null ? "<color=#8a8070>- empty -</color>" : (i == _selected ? "> " + s.Name + " <" : s.Name);
                }
                _w.SetInteractable("btnRole1", left != null);
                _w.SetInteractable("btnLeft", left != null);
                _w.SetInteractable("btnRole3", right != null);
                _w.SetInteractable("btnRight", right != null);
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.enterKey.wasPressedThisFrame && !Ui.Panel<MessageBoxPanel>().IsOpen && Slot(_selected) != null) EnterWorld(_selected);
        }

        bool _creating;

        void Tick070()
        {
            if (Slot(_selected) == null) _selected = Slot(0) != null ? 0 : 1;
            var sel = Slot(_selected);
            bool empty = Count == 0;
            // 0.70: an empty account's deck is the creation step "Please select a character" with the four archetypes
            // standing at their places (capture 102-v070-live/03-create): go straight to it
            // (not while -autologin / Quick Start drive the screens: they create the character themselves)
            if (empty && !_creating && !GameUi.Automating && LoginStage.Instance != null && LoginStage.Instance.HasFrames)
            {
                _creating = true;
                Flow.BeginCreate();
                return;
            }
            string key = (Slot(0)?.Name ?? "-") + "|" + (Slot(1)?.Name ?? "-") + "|" + _selected;
            if (key != _shownKey)
            {
                _shownKey = key;
                // one character at a time on the same stand: each one shown (after creation, Previous / Next) faces the camera
                CharacterPreview.ResetTurn();
                CharacterPreview.ShowSelected(sel);
                if (_ribbon != null) _ribbon.text = sel?.Name ?? "";
                if (_ribbonNode != null) _ribbonNode.gameObject.SetActive(!empty);
                if (_prompt != null) _prompt.gameObject.SetActive(empty);
                if (_next != null) _next.gameObject.SetActive(empty);
                foreach (string n in new[] { "btnRole0", "btnLeft", "btnRole1" }) _w.SetVisible(n, !empty);
                // Previous sits beside Next on the empty deck, bottom right on the quay
                var prev = _w.transform.Find("btnPrevious") as RectTransform;
                if (prev != null) { var p = empty ? PreviousDeck : PreviousQuay; prev.anchoredPosition = new Vector2(p.x, -p.y); }
                foreach (string n in new[] { "btnRibbonPrev", "btnRibbonNext" })
                {
                    var b = _ribbonNode != null ? _ribbonNode.Find(n) : null;
                    if (b != null) b.gameObject.SetActive(Count > 1);
                }
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || Ui.Panel<MessageBoxPanel>().IsOpen) return;
            if (kb.leftArrowKey.wasPressedThisFrame) Cycle(-1);
            if (kb.rightArrowKey.wasPressedThisFrame) Cycle(1);
            if (kb.enterKey.wasPressedThisFrame && sel != null) EnterWorld(_selected);
        }

        public override void Exit()
        {
            VcoUi.Close("charselect");
        }
    }
}
