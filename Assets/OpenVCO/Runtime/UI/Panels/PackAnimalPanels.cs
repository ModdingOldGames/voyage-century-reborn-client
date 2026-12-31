using System;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>The player's pack animal: how it looks, what it wears and carries, its name, and what it does (docs/design/packanimal.md).</summary>
    public sealed class PackAnimalPanel : UiPanel, IUiInit
    {
        const float W = 520, H = 386, X = 262, Right = 238;
        static readonly Color Pale = new Color32(248, 231, 184, 255);
        static readonly string[] Places = { "Saddle", "Side packs", "Top roll" };
        readonly ItemSlot[] _worn = new ItemSlot[3];
        RawImage _picture;
        CodexPreview _preview;
        Text _name, _room, _load;
        Image _bar;
        Button _call, _rename;
        Action _finds;
        string _shown = "";

        public void Init() => Ui.Items += v => { if (IsOpen && v.Id == ViewId.PackWorn) Refresh(); };

        protected override VcoWindow Build()
        {
            var w = ScriptUi.Sheet("packAnimal", "Pack animal", W, H);
            var p = w.transform;
            float y = ScriptUi.BodyTop;
            _picture = PackPicture.Make(p, 18, y, 228, 226, () => _preview);
            for (int i = 0; i < 3; i++)
            {
                int place = i + 1;
                var slot = _worn[i] = UiKit.Slot(p, 30 + i * 76, y + 234, 42, true, "pack" + place);
                slot.View = ViewId.PackWorn;
                slot.Index = place;
                slot.RightClick = s => { if (s.HasItem) Feeds.Send("PackTrain unwear " + place); };
                slot.Accepts = (_, src) => src.View == ViewId.BagEquip || src.View == ViewId.BagArticle || src.View == ViewId.BagItems;
                slot.Dropped = (_, src) => Feeds.Send("PackTrain wear " + src.View + " " + src.Index);
                ScriptUi.Label(p, 18 + i * 76, y + 278, 76, Places[i], Pale, TextAnchor.MiddleCenter, "lblPack" + place);
            }
            _name = ScriptUi.Header(p, X, y, Right, "", "lblAnimal");
            _room = ScriptUi.Label(p, X, y + 30, Right, "", name: "lblRoom");
            _load = ScriptUi.Label(p, X, y + 52, Right, "", name: "lblLoad");
            var track = UiKit.Image(p, "loadTrack", X, y + 76, Right, 10, UiStyle.White, ScriptUi.BoxFill);
            _bar = UiKit.Image(track.transform, "loadFill", 1, 1, Right - 2, 8, UiStyle.White, new Color(0.72f, 0.5f, 0.2f));
            _finds = ScriptUi.Check(p, X, y + 98, Right, "Put finds on it when my bag is full", () => PackTrain.LoadsFinds, v => Feeds.Send("PackTrain finds " + (v ? 1 : 0)),
                "What you find or gather goes on the animal when your bag has no room for it.", "chkFinds");
            _call = ScriptUi.Button(p, X, y + 132, 114, "Send away", () => Feeds.Send("PackTrain call"), "btnCall", "It walks behind you, or it waits out of sight. You reach its goods either way.");
            _rename = ScriptUi.Button(p, X + 124, y + 132, 114, "Name it", () => Ui.Panel<PetNamePanel>().Ask("Please name your animal.", n => Feeds.Send("PackTrain name " + n)), "btnName");
            ScriptUi.Button(p, X, y + 162, 114, "Its goods", () => Ui.Panel<InventoryPanel>().ShowAnimal(), "btnGoods");
            ScriptUi.Paragraph(p, X, y + 196, Right, 104, Loc.Page("Packs give more room and let it carry more. Tailors sew them, and some are found.\n\nDrag a pack from your bag to its place, or right-click it. Right-click a pack here to take it off.\n\nGoods bought from a Trader belong in a ship's hold."), Pale);
            return w;
        }

        internal void AnimalChanged()
        {
            if (!IsOpen) return;
            if (!PackTrain.Has) Hide(); else Refresh();
        }

        protected override void OnShow() => Refresh();

        protected override void OnHide() { PackPicture.Drop(ref _preview, _picture); _shown = ""; }

        public override void Refresh()
        {
            if (Window == null || !PackTrain.Has) return;
            string kind = PackTrain.KindName(PackTrain.Kind);
            _name.text = PackTrain.Name.Length > 0 ? PackTrain.Name + " (" + kind + ")" : PackTrain.Lent ? string.Format(Loc.Tr("{0}, lent to you"), kind) : kind;
            int used = UiData.View(ViewId.PackGoods)?.Items.Count ?? 0;
            _room.text = string.Format(Loc.Tr("Places: {0} of {1} used"), used, PackTrain.Slots);
            _load.text = string.Format(Loc.Tr("Load: {0}"), PackTrain.LoadText);
            _bar.rectTransform.sizeDelta = new Vector2((Right - 2) * (PackTrain.LoadMax > 0 ? Mathf.Clamp01(PackTrain.Load / PackTrain.LoadMax) : 0f), 8);
            _finds();
            if (_call.GetComponentInChildren<Text>() is Text call) call.text = Loc.Tr(PackTrain.Out ? "Send away" : "Call it");
            var worn = UiData.View(ViewId.PackWorn);
            foreach (var slot in _worn)
                if (worn != null && worn.Items.TryGetValue(slot.Index, out var item)) slot.Set(UiData.ItemIcon(item), 1, item, UiText.ItemTooltip(item) + TipText.Hint("Right-click to take it off"));
                else { slot.Clear(); slot.Tooltip = Loc.Tr("No pack here yet"); }
            var grades = PackTrain.Grades();
            string look = PackTrain.Kind + string.Join(",", grades);
            if (look == _shown) return;
            _shown = look;
            PackPicture.Show(ref _preview, _picture, PackTrain.Kind, grades);
        }
    }

    /// <summary>The Stable Keeper's window (scPackStable): the three animals with what they carry, ask and cost.</summary>
    public sealed class StablePanel : UiPanel
    {
        const float W = 560, H = 350, X = 262, Right = 278, Row = 68;
        static readonly Color Pale = new Color32(248, 231, 184, 255), Good = new Color32(150, 230, 140, 255), Bad = new Color32(255, 130, 110, 255);

        sealed class Offer
        {
            public string Key;
            public int Price, Sale, Skill, Slots, Load, Grade;
            public bool Owned, Active;
        }

        Offer[] _offers = Array.Empty<Offer>();
        int _best;
        string _chosen = "";
        RectTransform _list;
        RawImage _picture;
        CodexPreview _preview;
        string _shown = "";

        public void Open(string text)
        {
            var f = text.Split('\b');
            if (f.Length < 2) return;
            int.TryParse(f[1], out _best);
            var offers = new System.Collections.Generic.List<Offer>();
            for (int i = 2; i < f.Length; i++)
            {
                var v = f[i].Trim('\0').Split(',');
                if (v.Length < 8) continue;
                int N(int k) => int.TryParse(v[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
                offers.Add(new Offer { Key = v[0].Trim(), Price = N(1), Skill = N(2), Slots = N(3), Load = N(4), Grade = N(5), Owned = N(6) == 1, Active = N(7) == 1, Sale = v.Length > 8 ? N(8) : 0 });
            }
            _offers = offers.ToArray();
            if (_chosen.Length == 0 || !Array.Exists(_offers, o => o.Key == _chosen))
                _chosen = Array.Find(_offers, o => o.Active)?.Key ?? (_offers.Length > 0 ? _offers[0].Key : "");
            if (IsOpen) Refresh(); else Show();
            Ui.Panel<NpcDialogPanel>().Hide();
        }

        protected override VcoWindow Build()
        {
            var w = ScriptUi.Sheet("stable", "Pack animals", W, H);
            _picture = PackPicture.Make(w.transform, 18, ScriptUi.BodyTop, 228, 226, () => _preview);
            _list = UiKit.Node(w.transform, "offers", X, ScriptUi.BodyTop, Right, 3 * Row);
            ScriptUi.Paragraph(w.transform, 18, ScriptUi.BodyTop + 234, W - 36, 44,
                Loc.Page("One animal walks with you; the others wait in the stable, free of charge. An animal needs no food, never tires and is never lost."), Pale);
            return w;
        }

        protected override void OnShow() => Refresh();
        protected override void OnHide() { PackPicture.Drop(ref _preview, _picture); _shown = _chosen = ""; }

        public override void Refresh()
        {
            if (Window == null) return;
            foreach (Transform old in _list) UnityEngine.Object.Destroy(old.gameObject);
            for (int i = 0; i < _offers.Length; i++)
            {
                var o = _offers[i];
                float y = i * Row;
                var card = UiKit.Image(_list, "animal" + o.Key, 0, y, Right, Row - 6, UiStyle.White, o.Key == _chosen ? new Color(0.35f, 0.26f, 0.12f, 0.75f) : new Color(0f, 0f, 0f, 0.3f), true);
                var pick = card.gameObject.AddComponent<Button>();
                pick.transition = Selectable.Transition.None;
                pick.onClick.AddListener(() => { _chosen = o.Key; Refresh(); });
                ScriptUi.Label(card.transform, 8, 2, 120, PackTrain.KindName(o.Key), ScriptUi.TitleColour, name: "lblName");
                ScriptUi.Label(card.transform, 8, 21, 180, string.Format(Loc.Tr("{0} places, load {1}"), o.Slots, o.Load), Pale, name: "lblCarries");
                bool may = _best >= o.Skill;
                ScriptUi.Label(card.transform, 8, 40, 180, o.Active ? Loc.Tr("With you now") : o.Owned ? Loc.Tr("In the stable") : string.Format(Loc.Tr("Any skill at level {0}"), o.Skill),
                    o.Owned || may ? Good : Bad, name: "lblAsks");
                if (!o.Owned)
                {
                    ScriptUi.Label(card.transform, 128, 2, Right - 136, UiText.Money(o.Price), Pale, TextAnchor.MiddleRight, "lblPrice");
                    ScriptUi.Button(card.transform, Right - 82, 34, 74, "Buy", () => Ui.Panel<MessageBoxPanel>().Ask(string.Format(Loc.Tr("Buy a {0} for {1} silver?"), PackTrain.KindName(o.Key), UiText.Money(o.Price)),
                        () => Feeds.Send("PackTrain buy " + o.Key), owner: this), "btnBuy" + o.Key).interactable = may;
                }
                else
                {
                    if (!o.Active) ScriptUi.Button(card.transform, Right - 142, 6, 134, "Take along", () => Feeds.Send("PackTrain choose " + o.Key), "btnChoose" + o.Key);
                    ScriptUi.Button(card.transform, Right - 142, 34, 134, string.Format(Loc.Tr("Sell for {0}"), UiText.Money(o.Sale)), () => Feeds.Send("PackTrain sell " + o.Key), "btnSell" + o.Key);
                }
            }
            if (_chosen.Length == 0) return;
            var grades = _chosen == PackTrain.Kind ? PackTrain.Grades() : new int[3];
            string look = _chosen + string.Join(",", grades);
            if (_shown == look) return;
            _shown = look;
            PackPicture.Show(ref _preview, _picture, _chosen, grades);
        }
    }

    /// <summary>The turning picture of an animal in both windows.</summary>
    static class PackPicture
    {
        public static RawImage Make(Transform parent, float x, float y, float w, float h, Func<CodexPreview> preview)
        {
            var box = UiKit.Node(parent, "animalBox", x, y, w, h);
            ScriptUi.Box(box);
            var go = UiKit.Node(box, "animalPicture", 2, 2, w - 4, h - 4).gameObject;
            var image = go.AddComponent<RawImage>();
            image.color = new Color(1, 1, 1, 0);
            image.raycastTarget = true;
            PreviewDrag.Attach(go, turn => { var shown = preview(); if (shown != null) shown.Turn(turn); });
            return image;
        }

        public static void Show(ref CodexPreview preview, RawImage image, string kind, int[] grades)
        {
            var size = image.rectTransform.sizeDelta;
            if (preview == null) preview = CodexPreview.Create(size.x, size.y);
            preview.ShowPack(kind, grades);
            image.texture = preview.Texture;
            image.color = Color.white;
        }

        public static void Drop(ref CodexPreview preview, RawImage image)
        {
            if (preview != null) UnityEngine.Object.Destroy(preview.gameObject);
            preview = null;
            if (image != null) { image.texture = null; image.color = new Color(1, 1, 1, 0); }
        }
    }
}
