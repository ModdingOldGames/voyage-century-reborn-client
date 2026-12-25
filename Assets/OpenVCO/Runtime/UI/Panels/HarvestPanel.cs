using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// "Harvest" picker (OpenVCO feature, logic in OpenVCO.Bots.Autopilot.HarvestBehaviour): every mining / timber /
    /// agriculture district and fishing ground the world has, this place's first, with the skill it needs and whether a
    /// tool is at hand. "Start" walks there (sails out to a fishing ground, at sea too) and works it; a full bag goes to the warehouse (or the account's shared
    /// storage), a worn-out tool is replaced from the storage or a shop, and the loop goes on until "Stop". Laid out on the
    /// <see cref="ScriptUi"/> grid like Find NPC: search, list well, details, the options as combo boxes and a check box, the
    /// buttons in the sheet's bottom band.
    /// </summary>
    public sealed class HarvestPanel : UiPanel
    {
        const float W = 349, H = 511;
        RectTransform _list;
        ScrollRect _scroll;
        InputField _search;
        Text _detail, _shared, _storeAt, _seed;
        Action _buyShow;
        Button _seedButton;
        RectTransform _seedRow;
        static readonly int[] StoreSteps = { 50, 100, 200, 500, 0 };

        static string StoreName(int at) => at > 0 ? "after " + at + " articles or a full bag" : "when the bag is full";
        AtlasNode _selected;
        string _filter = "";
        readonly List<(AtlasNode Node, Text Name, Color Color)> _rows = new List<(AtlasNode, Text, Color)>();

        static WorldAtlas Atlas => AutoPilot.Instance.Atlas;

        protected override VcoWindow Build()
        {
            const float M = ScriptUi.Margin, IW = W - 2 * M, CW = IW - 64;
            var w = ScriptUi.Sheet("harvest", "Harvest", W, H, 337, 120);
            ScriptUi.RowLabel(w.transform, M, ScriptUi.BodyTop, 48, "Search", "Part of a place, a district or a skill (mining, felling, planting, fishing).");
            _search = ScriptUi.Input(w.transform, M + 52, ScriptUi.BodyTop, IW - 52, "", 24, "inSearch");
            w.Add("inSearch", (RectTransform)_search.transform);
            _search.onValueChanged.AddListener(v => { _filter = (v ?? "").Trim(); Rebuild(); });
            _list = ScriptUi.List(w.transform, M, ScriptUi.BodyTop + 26, IW, 230, out _scroll, "nodes");
            _detail = ScriptUi.Paragraph(w.transform, M + 2, ScriptUi.BodyTop + 260, IW - 4, 58, "", UiStyle.Text, "lblDetail");
            // options: caption left, combo box right (the ScriptUi grid); the seed row only for a field
            float oy = ScriptUi.BodyTop + 320;
            // Planting: the seed the script sows (the list: wild seeds, then what this skill and hoe can grow)
            _seedRow = UiKit.Node(w.transform, "seedRow", M, oy, IW, ScriptUi.RowH);
            ScriptUi.RowLabel(_seedRow, 0, 0, 60, "Seed");
            _seed = ScriptUi.ComboFace(_seedRow, 64, 0, CW, () => { var c = SeedChoices(); return (c.Select(SeedName).ToArray(), c.IndexOf(Profile?.Seed ?? "")); },
                i => PickSeed(SeedChoices()[i]), "btnSeed", out _seedButton);
            _seed.supportRichText = true;
            UiTooltip.Attach(_seedButton, SeedTip);
            _seedRow.gameObject.SetActive(false);
            ScriptUi.RowLabel(w.transform, M, oy + 22, 60, "Store at", "When to go and store: after this many gathered articles (they stack in one bag slot), or only when the bag is full.");
            _storeAt = ScriptUi.ComboFace(w.transform, M + 64, oy + 22, CW, () => (StoreSteps.Select(StoreName).ToArray(), Array.IndexOf(StoreSteps, Profile?.StoreAt ?? 100)),
                i => { var p = Profile; if (p != null) { p.StoreAt = StoreSteps[i]; Captain.Instance.Touch(); ShowOptions(); } }, "btnStoreAt", out _);
            ScriptUi.RowLabel(w.transform, M, oy + 44, 60, "Store in", "Where a full bag is emptied: your own warehouse, or the account storage every character of your account opens at a banker.");
            _shared = ScriptUi.ComboFace(w.transform, M + 64, oy + 44, CW, () => (new[] { "own warehouse", "account storage" }, Profile != null && Profile.SharedStorage ? 1 : 0),
                i => { var p = Profile; if (p != null) { p.SharedStorage = i == 1; Captain.Instance.Touch(); ShowOptions(); } }, "btnShared", out _);
            _buyShow = ScriptUi.Check(w.transform, M, oy + 66, IW, "Buy a new tool when none is left", () => Profile == null || Profile.BuyTools,
                v => { var p = Profile; if (p != null) { p.BuyTools = v; Captain.Instance.Touch(); } },
                "When neither the bag nor the storage has a tool left, buy one at the nearest shop that sells it.", "btnBuy");
            float by = ScriptUi.BandY(H);
            foreach (var b in new[]
            {
                ScriptUi.Button(w.transform, M, by, 65, "Start", () => Go(_selected), "btnStart", "Go to the chosen place and work it until you stop."),
                ScriptUi.Button(w.transform, (W - 65) / 2f, by, 65, "Stop", () => Captain.Instance.Stop("Harvest stopped"), "btnStop", "Stop harvesting."),
                ScriptUi.Button(w.transform, W - M - 65, by, 65, "Close", () => w.RequestClose(), "btnCancel"),
            })
                w.Add(b.name, (RectTransform)b.transform);
            ShowOptions();
            return w;
        }

        protected override void OnHide() => ScriptUi.CloseDropDown();

        // ---- Planting: the seed choice (OpenVCO.Bots.Autopilot.PlantingBehaviour) ----------------------------------------

        static bool IsField(AtlasNode n) => n != null && n.Skill == Crops070.Skill;

        /// <summary>The seeds the Botany Study level (the Planting stunt that opens the seed levels) and the best hoe grow, by
        /// level; "" first (wild seeds).</summary>
        static List<string> SeedChoices()
        {
            var pilot = Captain.Instance.Pilot;
            var list = new List<string> { "" };
            if (pilot == null) return list;
            if (pilot.Context.See.SkillLevel(Crops070.Skill) <= 0) return list;
            int botany = PlantingBehaviour.BotanyLevel(pilot.Context);
            int cap = PlantingBehaviour.BestHoeCap(pilot.Context);
            list.AddRange(Crops070.Sowable(botany, cap < 0 ? 0 : cap).OrderBy(k => k.Level).ThenBy(k => UiText.Get(k.Seed)).Select(k => k.Seed));
            return list;
        }

        /// <summary>(bag, storage, cabin) counts; the storage is -1 until a warehouse was opened this session.</summary>
        static (int Bag, int Box, int Hold) SeedCounts(string seed)
        {
            var pilot = Captain.Instance.Pilot;
            if (pilot == null || seed.Length == 0) return (0, -1, 0);
            var see = pilot.Context.See;
            return (see.Bag.Where(s => s.Name == seed).Sum(s => s.Amount), pilot.Storage.CountOf(seed), see.Cargo.Where(s => s.Name == seed).Sum(s => s.Amount));
        }

        static string SeedLine(string seed)
        {
            if (seed.Length == 0) return "Seed: wild seeds (pick and sow what the field gives)";
            var (bag, box, hold) = SeedCounts(seed);
            var kind = Crops070.BySeed(seed);
            return "Seed: " + UiText.Get(seed) + (kind != null ? " L" + kind.Level : "") + "  (bag " + bag + ", bank " + (box < 0 ? "?" : box.ToString()) + ", hold " + hold + ")";
        }

        /// <summary>A seed as the combo box lists it (the line without "Seed: ").</summary>
        static string SeedName(string seed) => SeedLine(seed).Substring(6);

        void PickSeed(string seed)
        {
            var p = Profile;
            if (p == null) return;
            p.Seed = seed;
            Captain.Instance.Touch();
            ShowSeed();
            ShowDetail();
        }

        string SeedTip()
        {
            var choices = SeedChoices();
            var sb = new System.Text.StringBuilder("<color=" + UiTooltip.Yellow + ">Seed to sow</color> (click for the list)\n");
            if (choices.Count == 1) sb.Append("No seed your Planting level and hoe can grow.\n");
            foreach (var s in choices.Skip(1)) sb.Append(SeedLine(s).Substring(6)).Append('\n');
            sb.Append("Missing seeds are fetched from the warehouse (bank: as last seen there; ? = not opened yet)\nor from the ship's cabin beside the Docker.");
            return sb.ToString();
        }

        void ShowSeed()
        {
            if (_seedRow == null) return;
            bool field = IsField(_selected);
            if (_seedRow.gameObject.activeSelf != field) _seedRow.gameObject.SetActive(field);
            if (!field || _seed == null) return;
            var p = Profile;
            string seed = p?.Seed ?? "";
            if (seed.Length > 0 && !SeedChoices().Contains(seed) && p != null) { p.Seed = ""; seed = ""; }
            string line = SeedName(seed);
            if (_seed.text != line) _seed.text = line;
        }

        static HarvestSettings Profile => Captain.Instance.Profile?.Harvest;

        void ShowOptions()
        {
            var p = Profile;
            if (_shared != null) _shared.text = p != null && p.SharedStorage ? "account storage" : "own warehouse";
            _buyShow?.Invoke();
            if (_storeAt != null) _storeAt.text = StoreName(p == null ? 100 : p.StoreAt);
        }

        protected override void OnShow()
        {
            if (_search != null) _search.text = "";
            _filter = "";
            var last = Profile?.Node ?? "";
            _selected = Atlas?.Nodes.FirstOrDefault(n => n.Id == last);
            ShowOptions();
            Rebuild();
        }

        float _next;

        public override void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;
            ShowSeed();
            ShowDetail();
        }

        static int SkillLevel(string skill) => Captain.Instance.Pilot?.Context.See.SkillLevel(skill) ?? 0;

        static bool HasTool(AtlasNode n)
        {
            var see = Captain.Instance.Pilot?.Context.See;
            if (see == null || n.Tools.Count == 0) return true;
            return n.Tools.Any(t => see.CountOf(t) > 0 || see.Worn.Concat(see.GearBag).Any(s => s.Name == t));
        }

        static string Place(int scene) => Atlas != null && Atlas.Scenes.TryGetValue(scene, out var s) ? s.Place : "";

        bool Match(AtlasNode n) => _filter.Length == 0
            || Core.Loc.Holds(n.Name, _filter)
            || Core.Loc.Holds(Atlas.NameOf(n.Scene), _filter)
            || Core.Loc.Holds(Place(n.Scene), _filter)
            || Core.Loc.Holds(HarvestBehaviour.SkillLabel(n.Skill), _filter);

        void Rebuild()
        {
            if (_list == null || Atlas == null) return;
            UiKit.Clear(_list);
            _rows.Clear();
            int here = Client != null ? Client.World.SceneId : 0;
            string place = Place(here);
            var nodes = Atlas.Nodes.Where(Match).ToList();
            var local = nodes.Where(n => Place(n.Scene) == place && place.Length > 0).ToList();
            if (local.Count > 0)
            {
                Header(Core.Loc.Tr("Here") + ": " + Core.Loc.Tr(place));
                foreach (var n in local.OrderBy(n => n.Skill).ThenBy(n => n.Name)) NodeRow(n);
            }
            foreach (var group in nodes.Except(local).GroupBy(n => Place(n.Scene)).OrderBy(g => g.Key))
            {
                Header(group.Key.Length > 0 ? group.Key : "Elsewhere");
                foreach (var n in group.OrderBy(n => n.Skill).ThenBy(n => n.Name)) NodeRow(n);
            }
            if (_rows.Count == 0) UiKit.Row(_list, Atlas.Nodes.Count == 0 ? "No resource data." : "Nothing matches \"" + _filter + "\".", null, UiStyle.TextDim, 12, 18);
            Highlight();
            ShowDetail();
        }

        void Header(string text)
        {
            var t = UiKit.Row(_list, text, null, UiStyle.Gold, 12, 18);
            t.fontStyle = FontStyle.Bold;
        }

        void NodeRow(AtlasNode n)
        {
            var node = n;
            bool can = SkillLevel(n.Skill) > 0;
            Color color = can ? (Color)UiStyle.Text : UiStyle.TextDim;
            string label = "   " + Core.Loc.Tr(n.Name) + "  (" + Core.Loc.Tr(Short(Atlas.NameOf(n.Scene), Place(n.Scene))) + ", " + Core.Loc.Tr(HarvestBehaviour.SkillLabel(n.Skill)) + ")";
            var name = UiKit.Row(_list, label, () => Click(node), color, 12, 18);
            name.supportRichText = true;
            _rows.Add((n, name, color));
        }

        /// <summary>The district without its place: "Offshore" of "Las Palmas Offshore".</summary>
        static string Short(string scene, string place)
        {
            if (place.Length > 0 && scene.StartsWith(place + " ", StringComparison.OrdinalIgnoreCase)) return scene.Substring(place.Length + 1);
            foreach (string two in new[] { "Las Palmas ", "Sri Lanka ", "Colony 1 ", "Colony 2 ", "Colony 3 ", "Colony 4 " })
                if (scene.StartsWith(two, StringComparison.Ordinal)) return scene.Substring(two.Length);
            int space = scene.IndexOf(' ');
            return space > 0 && space < scene.Length - 1 ? scene.Substring(space + 1) : scene;
        }

        float _lastClick;
        AtlasNode _lastClicked;

        void Click(AtlasNode n)
        {
            if (_lastClicked == n && Time.unscaledTime - _lastClick < 0.4f) { Go(n); return; }
            _lastClicked = n;
            _lastClick = Time.unscaledTime;
            _selected = n;
            Highlight();
            ShowSeed();
            ShowDetail();
        }

        void Highlight()
        {
            foreach (var r in _rows) if (r.Name != null) r.Name.color = _selected != null && r.Node.Id == _selected.Id ? UiStyle.Gold : r.Color;
        }

        void ShowDetail()
        {
            if (_detail == null) return;
            var cap = Captain.Instance;
            string running = cap.Mode == AutopilotMode.Harvest ? "\n<color=#a0e6ff>" + cap.Status + "</color>" : "";
            if (_selected == null) { _detail.text = (Atlas?.Nodes.Count ?? 0) + " places to mine, fell, farm and fish. Choose one." + running; return; }
            var n = _selected;
            int level = SkillLevel(n.Skill);
            string skill = HarvestBehaviour.SkillLabel(n.Skill) + (level > 0 ? " " + level : " <color=#e07060>not learnt (a Skill Tutor teaches it)</color>");
            string tools = n.Tools.Count == 0 ? "no tool needed" : HasTool(n) ? "tool: in your bag" : "<color=#e0c060>tool: none in the bag (from storage / a shop)</color>";
            int best = n.Yields.Where(y => level >= 1 + (y.Level - 1) * 10).Select(y => y.Level).DefaultIfEmpty(0).Max();
            _detail.text = "<color=#f0d060>" + n.Name + "</color>  " + Atlas.NameOf(n.Scene) + "\n" + skill + ";  " + tools
                + "\n" + (best > 0 ? "Materials up to level " + best : "Your skill is too low for anything here yet")
                // Planting (Crops070): the script picks wild plants for seeds, sows them and harvests the ripe plants
                + (n.Skill == "SKILL_PLANTING" ? (string.IsNullOrEmpty(Profile?.Seed)
                    ? "\nPicks wild plants for seeds, sows them with the hoe and harvests the plants when ripe (about 20 minutes)"
                    : "\nSows " + UiText.Get(Profile.Seed) + " (up to " + Crops070.MostPlants + " plants), harvests when ripe, sows again") : "")
                + running;
        }

        void Go(AtlasNode n)
        {
            if (n == null) { Ui.Panel<MessageBoxPanel>().Info("Choose a place first."); return; }
            string seed = IsField(n) ? Profile?.Seed ?? "" : "";
            if (seed.Length > 0 ? Captain.Instance.StartPlanting(seed, n.Id) : Captain.Instance.StartHarvest(n.Id)) Hide();
        }

        /// <summary>QA: selects a node by id or name.</summary>
        public bool Select(string key)
        {
            var n = Atlas?.Nodes.FirstOrDefault(x => x.Id == key) ?? Atlas?.Nodes.FirstOrDefault(x => x.Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
            if (n == null) return false;
            _selected = n;
            Highlight();
            ShowSeed();
            ShowDetail();
            return true;
        }

        /// <summary>QA: chooses the seed to sow (namelist key or name; "" = wild seeds).</summary>
        public bool ChooseSeed(string key)
        {
            var p = Profile;
            if (p == null) return false;
            string seed = key.Length == 0 ? "" : SeedChoices().FirstOrDefault(s => s == key || s.Length > 0 && UiText.Get(s).IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
            if (seed == null) return false;
            p.Seed = seed;
            ShowSeed();
            ShowDetail();
            return true;
        }

        public void StartSelected() => Go(_selected);
    }
}
