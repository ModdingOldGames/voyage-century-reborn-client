using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Mail: letters (ShortMessage table, fetched with RecvSM) and parcels (RecvItem). Reading uses the original letter
    /// paper (dlgLeaveWordRecv: sender, time, text, page arrows, reply / keep / delete); writing uses dlgLeaveWordSend.
    /// While the mail window is open, left-clicking a bag item posts it as a parcel.
    /// </summary>
    public sealed class MailPanel : UiPanel, IUiInit
    {
        RectTransform _list;
        int _reading = -1;

        bool _readWhenFetched;

        public void Init() => Ui.Table += t =>
        {
            if (t.Name == "ShortMessage" && _readWhenFetched && t.Rows.Count > 0) { _readWhenFetched = false; Read(0); }
            if (IsOpen && (t.Name == "ShortMessage" || t.Name == "RecvItem")) Refresh();
        };

        /// <summary>The HUD envelope was clicked after receiving: the letter paper opens on the first letter.</summary>
        public void ReadFirst()
        {
            var t = UiData.Table("ShortMessage");
            if (t != null && t.Rows.Count > 0) Read(0);
            else { _readWhenFetched = true; Client?.FetchLetters(); }
        }

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("mailPanel", "Mail", 300, 360, 8, 160);
            _list = UiKit.ScrollList(w.transform, 10, 34, 280, 280, out _, "letters");
            UiKit.Button(w.transform, 14, 326, 65, 22, "Write", () => Compose(""), "btnWrite");
            UiKit.Button(w.transform, 86, 326, 65, 22, "Refresh", () => Client?.FetchLetters(), "btnFetch");
            UiKit.Label(w.transform, 158, 322, 136, 30, "Click a bag item to post it.", 10, UiStyle.TextDim, TextAnchor.UpperLeft, "hint", true);
            return w;
        }

        protected override void OnShow() => Client?.FetchLetters();

        protected override void OnHide()
        {
            VcoUi.Close("dlgLeaveWordRecv");
            VcoUi.Close("dlgLeaveWordSend");
        }

        public override void Refresh()
        {
            if (Window == null) return;
            UiKit.Clear(_list);
            var letters = UiData.Table("ShortMessage");
            UiKit.Row(_list, "<b><color=#ffd66e>" + Core.Loc.Tr("Letters") + "</color></b>", null, null, 13, 20);
            if (letters == null || letters.Rows.Count == 0) UiKit.Row(_list, "<color=#8a8070>  " + Core.Loc.Tr("No letters.") + "</color>");
            else
                for (int i = 0; i < letters.Rows.Count; i++)
                {
                    var row = letters.Rows[i];
                    int index = i;
                    bool saved = UiData.CellInt(row, letters, "Saved") != 0;
                    UiKit.Row(_list, "  " + (saved ? "<color=#b2ad8a>" + Core.Loc.Tr("[kept]") + "</color> " : "") + "<color=#ffe6a0>" + UiData.Cell(row, letters, "Sender") + "</color>  <color=#b2ad8a>" + UiData.Cell(row, letters, "Date") + "</color>",
                        () => Read(index), null, 12, 18);
                }
            var parcels = UiData.Table("RecvItem");
            UiKit.Row(_list, "<b><color=#ffd66e>" + Core.Loc.Tr("Parcels") + "</color></b>", null, null, 13, 20);
            if (parcels == null || parcels.Rows.Count == 0) UiKit.Row(_list, "<color=#8a8070>  " + Core.Loc.Tr("No parcels.") + "</color>");
            else
                foreach (var row in parcels.Rows)
                {
                    int slot = UiData.CellInt(row, parcels, "Index");
                    UiKit.Row(_list, "  <color=#ffe6a0>" + HouseWords(UiData.Cell(row, parcels, "Mailer")) + "</color>: " + HouseWords(UiData.Cell(row, parcels, "LeaveWord")) + "  <color=#ffd66e>" + Core.Loc.Tr("[take]") + "</color>",
                        () => Client?.TakeParcel(slot, 3), null, 12, 18);
                }
        }

        /// <summary>The auction house's own words on a parcel are translated, a player's name and words never.</summary>
        static string HouseWords(string text) => text == "Auction House" || text == "Your lot was not sold." ? Core.Loc.Tr(text) : text;

        void Read(int index)
        {
            var t = UiData.Table("ShortMessage");
            if (t == null || index < 0 || index >= t.Rows.Count) return;
            _reading = index;
            var row = t.Rows[index];
            var w = VcoUi.Open("dlgLeaveWordRecv");
            if (w == null) return;
            int id = UiData.CellInt(row, t, "Id");
            string sender = UiData.Cell(row, t, "Sender");
            w.SetText("lblSendName", sender);
            w.SetText("lblSendTime", UiData.Cell(row, t, "Date"));
            w.SetText("LeaveWordEdit", UiData.Cell(row, t, "Content"));
            var edit = w.Get<InputField>("LeaveWordEdit");
            if (edit != null) edit.readOnly = true;
            w.SetText("lblPage", (index + 1) + "/" + t.Rows.Count);
            w.On("btnReply", () => Compose(sender));
            w.On("btnSave", () => Client?.KeepLetter(id));
            w.On("btnDel", () => { Client?.DeleteLetter(id); w.Close(); });
            w.On("btnLeft", () => Read(Mathf.Max(0, _reading - 1)));
            w.On("btnRight", () => Read(_reading + 1));
        }

        public void Compose(string to)
        {
            var w = VcoUi.Open("dlgLeaveWordSend");
            if (w == null) return;
            var name = w.Find("cboxSelectName")?.GetComponentInChildren<InputField>(true);
            var list = w.Find("cboxSelectName")?.Find("listbox");
            if (list != null) list.gameObject.SetActive(false);
            if (name != null) name.text = to ?? "";
            var edit = w.Get<InputField>("LeaveWordEdit");
            if (edit != null) { edit.text = ""; edit.characterLimit = 140; edit.readOnly = false; }
            // the decoded input boxes had no raycast target: clicks fell through to the parchment and nothing could be typed
            foreach (var field in w.GetComponentsInChildren<InputField>(true))
            {
                if (field.targetGraphic == null)
                {
                    var img = field.GetComponent<Image>() ?? field.gameObject.AddComponent<Image>();
                    img.color = new Color(1, 1, 1, 0);
                    field.targetGraphic = img;
                }
                field.targetGraphic.raycastTarget = true;
                field.interactable = true;
            }
            w.On("btnSend", () =>
            {
                string recipient = name != null ? name.text.Trim() : "";
                string text = edit != null ? edit.text.Trim().Replace('\n', ' ') : "";
                if (recipient.Length == 0 || text.Length == 0) { Ui.Panel<MessageBoxPanel>().Info("Enter the recipient and your message."); return; }
                var (pv, pi) = Paper();
                Client?.SendLetter(pv, pi, recipient, text);
                w.Close();
                (Ui.Screen as HudScreen)?.ShowPrompt("Letter sent to " + recipient + ".");
            });
        }

        /// <summary>Ordinary letter paper (right-click it to write).</summary>
        public static bool IsPaper(IDictionary<string, object> item)
        {
            string type = UiText.Str(item, "GoodsType"), name = UiText.ItemName(item);
            return type.IndexOf("Paper", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("letter paper", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>A letter paper item from the bags (the server writes letters on paper), or (0, 0).</summary>
        static (int View, int Index) Paper()
        {
            for (int view = 1; view <= 3; view++)
                foreach (var pair in UiData.Items(view))
                {
                    string type = UiText.Str(pair.Value, "GoodsType"), name = UiText.ItemName(pair.Value);
                    if (type.IndexOf("Paper", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("paper", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("letter", System.StringComparison.OrdinalIgnoreCase) >= 0) return (view, pair.Key);
                }
            return (0, 0);
        }

        /// <summary>Bag click while the mail window is open: post the item as a parcel.</summary>
        public void Attach(ItemSlot cell)
        {
            if (!cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            int view = cell.View, index = cell.Index, amount = UiText.Int(item, "Amount", 1);
            var box = Ui.Panel<MessageBoxPanel>();
            box.Prompt(string.Format(Core.Loc.Tr("Post {0} to:"), Core.Loc.Tr(UiText.ItemName(item)) + (amount > 1 ? " x" + amount : "")), "", to =>
            {
                if (to.Trim().Length == 0) return;
                Client?.SendParcel(view, index, amount, to.Trim(), "-");
            });
        }
    }
}
