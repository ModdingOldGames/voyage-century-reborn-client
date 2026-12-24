using System;
using System.Collections.Generic;
using OpenVCO.Bots.Navigation;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// "Find NPC" picker (OpenVCO feature): the original sheet frame (part7/part8 Other_00000251_Other_00000269, as the Auto
    /// Navigate picker), a search box (name, service, scene), the recent picks, then every NPC of the city group by service
    /// (Shops, Bank / Warehouse, Shipyard / Docker, Skill Tutors, Guild / Officials / Nobility, Quest Givers, Tavern,
    /// Others) with his scene and walk distance; journal NPCs green with the quest, a green "?" where an accepted task is
    /// ready to hand in, a yellow "!" where the dialogue offers a task now. Both marks are the server's (Quest_Offers,
    /// QuestMarks): the server decides with the rule its dialogue uses (level, skills, chain step, repeat timer ...). "Scene Map" picks an NPC mark on the map instead; "Open dialogue" switches the talk on arrival. A row
    /// click selects, "Go" (or a second click) walks there. Laid out on the <see cref="ScriptUi"/> grid: title in the sheet's
    /// title band, a list well with the part8 scroll bar, the "open the dialogue" check box, the buttons in the bottom band.
    /// </summary>
    public sealed class FindNpcPanel : UiPanel
    {
        const float W = 349, H = 511;
        static readonly Color JournalColor = new Color32(120, 230, 120, 255);
        static readonly Color QuestColor = new Color32(255, 220, 90, 255);
        RectTransform _list;
        ScrollRect _scroll;
        InputField _search;
        Text _detail;
        Action _talkShow;
        NpcListing _selected;
        string _filter = "";
        float _nextRefresh;
        int _scene = -1;
        int _marks;
        List<NpcListing> _all = new List<NpcListing>();
        readonly List<(NpcListing Npc, Text Info, Text Name, Color Color)> _rows = new List<(NpcListing, Text, Text, Color)>();

        protected override VcoWindow Build()
        {
            const float M = ScriptUi.Margin, IW = W - 2 * M;
            var w = ScriptUi.Sheet("findNpc", "Find NPC", W, H, 337, 120);
            ScriptUi.RowLabel(w.transform, M, ScriptUi.BodyTop, 48, "Search", "Part of a name, a service (smithy, bank ...), a place (port, church), \"journal\" or \"quest\".");
            _search = ScriptUi.Input(w.transform, M + 52, ScriptUi.BodyTop, IW - 52, "", 24, "inSearch");
            w.Add("inSearch", (RectTransform)_search.transform);
            _search.onValueChanged.AddListener(v => { _filter = (v ?? "").Trim(); Rebuild(); });
            _list = ScriptUi.List(w.transform, M, ScriptUi.BodyTop + 26, IW, 276, out _scroll, "npcs");
            _detail = ScriptUi.Paragraph(w.transform, M + 2, ScriptUi.BodyTop + 308, IW - 4, 44, "", UiStyle.Text, "lblDetail");
            _talkShow = ScriptUi.Check(w.transform, M, ScriptUi.BodyTop + 356, IW, "Open the dialogue when I arrive", () => ClientConfig.Current.FindNpcTalk,
                v => { ClientConfig.Current.FindNpcTalk = v; ClientConfig.Current.Save(); },
                "<color=" + UiTooltip.Yellow + ">Open dialogue</color>\nOn: the NPC's dialogue opens when you arrive.\nOff: only walk there.", "btnTalk");
            w.Add("btnTalk", (RectTransform)w.transform.Find("btnTalk"));
            ScriptUi.Label(w.transform, M, ScriptUi.BodyTop + 378, IW, "Stops at once when you are attacked or move.  Ctrl+J", UiStyle.TextDim, TextAnchor.MiddleLeft, "lblHint");
            // the 0.70 auto-track window's X / Z boxes and Move button (dlgAutoPath inputboxX / inputboxZ / btnMove)
            ScriptUi.RowLabel(w.transform, M, ScriptUi.BodyTop + 402, 50, "Go to X", "Walk to a spot of this scene by its coordinates (the 0.70 auto-track window).");
            _x = ScriptUi.Input(w.transform, M + 52, ScriptUi.BodyTop + 402, 60, "", 6, "inputboxX");
            ScriptUi.RowLabel(w.transform, M + 122, ScriptUi.BodyTop + 402, 14, "Z");
            _z = ScriptUi.Input(w.transform, M + 138, ScriptUi.BodyTop + 402, 60, "", 6, "inputboxZ");
            var move = ScriptUi.Button(w.transform, M + 208, ScriptUi.BodyTop + 402, 65, "Move", GoToSpot, "btnMove", "Walk to X, Z in this scene.");
            w.Add("inputboxX", (RectTransform)_x.transform);
            w.Add("inputboxZ", (RectTransform)_z.transform);
            w.Add("btnMove", (RectTransform)move.transform);
            float by = ScriptUi.BandY(H);
            foreach (var b in new[]
            {
                ScriptUi.Button(w.transform, M, by, 80, "Scene Map", PickOnMap, "btnSceneMap", "Pick an NPC mark on the scene map instead."),
                ScriptUi.Button(w.transform, (W - 65) / 2f, by, 65, "Go", () => Go(_selected), "btnGo", "Walk to the chosen NPC (or click a row twice)."),
                ScriptUi.Button(w.transform, W - M - 65, by, 65, "Close", () => w.RequestClose(), "btnCancel"),
            })
                w.Add(b.name, (RectTransform)b.transform);
            return w;
        }

        InputField _x, _z;

        /// <summary>"Move": the typed spot of this scene, walked to along the walk grid (the 0.70 auto path's btnMove).</summary>
        void GoToSpot()
        {
            if (!float.TryParse(_x.text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(_z.text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
            {
                Ui.Panel<MessageBoxPanel>().Info("Type the X and Z coordinates first.");
                return;
            }
            NpcFinderController.Instance.Cancel();
            if (AutoPilot.Instance.SeekTo(x, z)) Hide();
        }

        protected override void OnShow()
        {
            if (_search != null) _search.text = "";
            _filter = "";
            _scene = -1;
            _selected = null;
            _talkShow?.Invoke();
            Rebuild();
        }

        public override void Tick()
        {
            // only on land with the option on: the picker closes at sea / when switched off
            if (!NpcFinderController.OnLand(Client) || !NpcFinderController.OptionOn) { Hide(); return; }
            if (Client.World.SceneId != _scene || NpcFinderController.QuestMarksVersion(Client) != _marks) { Rebuild(); return; }
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 1f;
            foreach (var r in _rows) if (r.Info != null) r.Info.text = Info(r.Npc);
            ShowDetail();
        }

        string Info(NpcListing n)
        {
            float d = NpcFinderController.Instance.DistanceTo(n);
            bool here = Client != null && Client.World.SceneId == n.Scene;
            return Loc.Tr(here ? "here" : Short(n.SceneName)) + "  " + NpcDirectory.Metres(d);
        }

        static string Short(string scene)
        {
            // "Athens City" -> "City", "Athens Port" -> "Port"; interiors keep their noun ("Church")
            int space = scene.IndexOf(' ');
            return space > 0 && space < scene.Length - 1 ? scene.Substring(space + 1) : scene;
        }

        bool Match(NpcListing n) => _filter.Length == 0
            || n.Name.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0
            || n.Label.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0
            || n.Service.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0
            || NpcDirectory.Title(n.Group).IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0
            || n.SceneName.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0
            || (n.InJournal && n.JournalQuest.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0)
            || (n.InJournal && "journal".StartsWith(_filter, StringComparison.OrdinalIgnoreCase))
            || ((n.QuestAvailable || n.QuestReady) && "quest".StartsWith(_filter, StringComparison.OrdinalIgnoreCase));

        void Rebuild()
        {
            if (_list == null) return;
            var c = Client;
            _scene = c != null ? c.World.SceneId : -1;
            _marks = NpcFinderController.QuestMarksVersion(c);
            int keep = _selected != null ? _selected.Id : 0;
            _all = NpcFinderController.Instance.Listings();
            _selected = keep != 0 ? NpcFinderController.Instance.ById(keep, _all) : null;
            UiKit.Clear(_list);
            _rows.Clear();
            var recent = NpcFinderController.Instance.Recent(_all).FindAll(Match);
            if (recent.Count > NpcFinderController.RecentMax) recent.RemoveRange(NpcFinderController.RecentMax, recent.Count - NpcFinderController.RecentMax);
            if (recent.Count > 0)
            {
                Header("Recent picks");
                foreach (var n in recent) NpcRow(n);
            }
            var journal = _all.FindAll(n => n.InJournal && Match(n));
            if (journal.Count > 0)
            {
                Header("From your journal");
                foreach (var n in journal) NpcRow(n);
            }
            NpcGroup? group = null;
            foreach (var n in _all)
            {
                if (!Match(n)) continue;
                if (group != n.Group) { group = n.Group; Header(NpcDirectory.Title(n.Group)); }
                NpcRow(n);
            }
            if (_rows.Count == 0)
                UiKit.Row(_list, _all.Count == 0 ? "No NPC data for this place." : "No NPC matches \"" + _filter + "\".", null, UiStyle.TextDim, 12, 18);
            if (_selected != null && !Match(_selected)) _selected = null;
            Highlight();
            ShowDetail();
        }

        void Header(string text)
        {
            var t = UiKit.Row(_list, text, null, UiStyle.Gold, 12, 18);
            t.fontStyle = FontStyle.Bold;
        }

        Color ColorOf(NpcListing n) => !n.Reachable ? (Color)UiStyle.TextDim : n.InJournal || n.QuestReady ? JournalColor : n.QuestAvailable ? QuestColor : (Color)UiStyle.Text;

        /// <summary>"? " ready to hand in (green), "! " a task offered (yellow); both when both.</summary>
        static string Marks(NpcListing n)
            => (n.QuestReady ? "<color=#78e678>?</color> " : "") + (n.QuestAvailable ? "<color=#ffdc5a>!</color> " : "");

        void NpcRow(NpcListing n)
        {
            var npc = n;
            // "Nico, Skill Tutor" (docs/npc-names.md); the service in brackets only when the title does not already say it
            string shown = Shown(n);
            int comma = shown.IndexOf(", ", StringComparison.Ordinal);
            string called = comma > 0 ? shown.Substring(0, comma + 2) + Loc.Tr(shown.Substring(comma + 2)) : Loc.Tr(shown);
            string label = "   " + Marks(n) + called
                + (n.Service.Length > 0 && n.Group != NpcGroup.QuestGivers && shown.IndexOf(n.Service, StringComparison.OrdinalIgnoreCase) < 0 ? "  <color=#b2ad8a>(" + Loc.Tr(n.Service) + ")</color>" : "");
            var color = ColorOf(n);
            var name = UiKit.Row(_list, label, () => Click(npc), color, 12, 18);
            name.supportRichText = true;
            name.gameObject.name = "npc " + n.Name;
            var row = name.transform.parent;
            var nle = name.gameObject.AddComponent<LayoutElement>();
            nle.flexibleWidth = 1;
            var infoGo = new GameObject("info", typeof(RectTransform));
            infoGo.transform.SetParent(row, false);
            var t = UiKit.Text(infoGo, Info(n), 11, n.Reachable ? new Color32(200, 220, 170, 255) : UiStyle.TextDim, TextAnchor.MiddleRight);
            t.raycastTarget = false;
            var le = infoGo.AddComponent<LayoutElement>();
            le.preferredWidth = 100;
            le.flexibleWidth = 0;
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var tip = new List<string>();
            if (n.QuestReady) tip.Add("<color=" + UiTooltip.Green + ">Ready to hand in</color>: " + n.ReadyQuest);
            else if (n.InJournal) tip.Add("<color=" + UiTooltip.Green + ">Journal</color>: " + n.JournalQuest);
            if (n.QuestAvailable) tip.Add("<color=" + UiTooltip.Yellow + ">Quest available</color>: " + n.AvailableQuest);
            if (tip.Count > 0) UiTooltip.Attach(name.rectTransform, string.Join("\n", tip));
            _rows.Add((n, t, name, color));
        }

        float _lastClick;
        NpcListing _lastClicked;

        void Click(NpcListing n)
        {
            // a second click on the same row walks there (the original lists act on a double click)
            if (_lastClicked == n && Time.unscaledTime - _lastClick < 0.4f) { Go(n); return; }
            _lastClicked = n;
            _lastClick = Time.unscaledTime;
            _selected = n;
            Highlight();
            ShowDetail();
        }

        void Highlight()
        {
            foreach (var r in _rows) if (r.Name != null) r.Name.color = _selected != null && r.Npc.Id == _selected.Id ? UiStyle.Gold : r.Color;
        }

        void ShowDetail()
        {
            if (_detail == null) return;
            if (_selected == null) { _detail.text = string.Format(Core.Loc.Tr("{0} characters in {1}. Choose one, or click a mark on the Scene Map."), _all.Count, Core.Loc.Tr(Place())); return; }
            var n = _selected;
            float d = NpcFinderController.Instance.DistanceTo(n);
            string extra = (n.QuestReady ? "\n<color=#78e678>Ready to hand in: " + n.ReadyQuest + "</color>"
                    : n.InJournal ? "\n<color=#78e678>Journal: " + n.JournalQuest + "</color>" : "")
                + (n.QuestAvailable ? "\n<color=#ffdc5a>Quest available: " + n.AvailableQuest + "</color>" : "");
            _detail.text = "<color=#f0d060>" + Shown(n) + "</color>" + (n.Service.Length > 0 && Shown(n).IndexOf(n.Service, StringComparison.OrdinalIgnoreCase) < 0 ? "  (" + n.Service + ")" : "") + "\n"
                + n.SceneName + "  (" + Mathf.RoundToInt(n.X) + ", " + Mathf.RoundToInt(n.Z) + ")  " + (d >= 0 ? NpcDirectory.Metres(d) : "no way from here") + extra;
        }

        string Place()
        {
            var c = Client;
            if (c == null) return "this place";
            var atlas = AutoPilot.Instance.Atlas;
            return atlas.Scenes.TryGetValue(c.World.SceneId, out var s) && s.Place.Length > 0 ? s.Place : UiData.SceneName(c.World.SceneId);
        }

        void PickOnMap()
        {
            Hide();
            SceneMapPanel.PickNpc = true;
            Ui.Panel<WorldMapPanel>().Hide();
            Ui.Panel<SceneMapPanel>().Show();
            (Ui.Screen as HudScreen)?.ShowPrompt("Click an NPC mark on the map: Find NPC walks there.", 5f);
        }

        void Go(NpcListing n)
        {
            if (n == null) { Ui.Panel<MessageBoxPanel>().Info("Choose an NPC first."); return; }
            if (NpcFinderController.Instance.Walk(n)) Hide();
        }

        /// <summary>The row's name: "Nico, Skill Tutor" when the server names him (docs/npc-names.md), else the 0.70 name.</summary>
        static string Shown(NpcListing n) => !string.IsNullOrEmpty(n.Npc.PersonalName) ? n.Label : UiText.Readable(n.Name);

        /// <summary>QA: selects an NPC row by name (as a click).</summary>
        public bool Select(string name)
        {
            var n = NpcFinderController.Instance.ByName(name, _all.Count > 0 ? _all : null);
            if (n == null) return false;
            if (_search != null) _search.text = name;
            Click(n);
            return true;
        }

        /// <summary>QA: the "Go" button.</summary>
        public void GoSelected() => Go(_selected);
    }
}
