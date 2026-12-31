using System;
using System.Collections.Generic;
using System.Text;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// What the Workshop window works with (server ClientSession.Workshop.cs): every recipe of the game, the answer about one of
    /// them, what the bag allows, and the series that is being made. A series is the client asking for the next piece when the
    /// last one is done; the server's rules decide about each piece alone, as always. It goes on while the window is closed.
    /// </summary>
    public static class Workshop
    {
        public const string Function = "OpenVcoWorkshop";
        public static readonly string[] Skills = { "SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_SHIPBUILDING", "SKILL_ALCHEMY", "SKILL_MINING", "SKILL_LUMBER" };

        [Serializable] public sealed class Row { public string K, S; public int L, P; public string G; public string[] M; public int[] N; }
        [Serializable] public sealed class Higher { public string K; public string[] H; }
        [Serializable] public sealed class Listing { public Row[] Recipes; public Higher[] Higher; }
        [Serializable] public sealed class Go { public string Name; public int Id, Scene; public float X, Z; public NpcFinderController.SpawnPoint[] Spots; }
        [Serializable] public sealed class Source { public string Kind, Name, Title, Place; public int Level; public Go Go; }
        [Serializable] public sealed class Material { public string K; public int N, P, Store; public string Skill; public int Level; public Source[] From; }
        [Serializable] public sealed class Recipe
        {
            public string K, S; public int L, P, Have, Chance; public long Exp, FailExp; public int Ms, Sp, Loss; public bool Known;
            public string Drawing; public Source[] From; public string Tool, ToolName, Refusal; public bool Busy, Soon; public Material[] Materials;
            /// <summary>Weapons, outfits and hats: chance in percent of more than +1, and the most possible (0 = no such points, or an older server).</summary>
            public int Fine, FineMost;
        }

        /// <summary>Several pieces of one article. Done and Failed are the server's results, Exp what it credited.</summary>
        public sealed class Series
        {
            public string Key, Skill, Reason = "";
            public int Total, Done, Failed, Ms;
            public long Exp;
            public bool Better, Ending;
            public float Since;
            internal long Credit = -1;
            internal float Asked;
            public int Tried => Done + Failed;
        }

        public static readonly List<Row> Recipes = new List<Row>();
        public static readonly Dictionary<string, Row> ByKey = new Dictionary<string, Row>();
        static readonly Dictionary<string, string[]> Better = new Dictionary<string, string[]>();
        static readonly Dictionary<string, StringBuilder> Incoming = new Dictionary<string, StringBuilder>();
        public static Recipe Told { get; private set; }
        /// <summary>The series at work, and the last one that ended (for its result).</summary>
        public static Series Now { get; private set; }
        public static Series Last { get; set; }
        /// <summary>The window has something new to show: "list", "recipe", "work" or "piece".</summary>
        public static event Action<string> Changed;
        static float _quiet;
        /// <summary>The window is open on a running (or just ended) series and tells its end itself: no prompt over it.</summary>
        public static bool Speaks => Now != null && GameUi.Instance != null && GameUi.Instance.Panel<WorkshopPanel>().IsOpen || Quiet;
        /// <summary>A piece has just been finished and the open window says so itself: no box over it.</summary>
        public static bool Quiet => Time.unscaledTime < _quiet && GameUi.Instance != null && GameUi.Instance.Panel<WorkshopPanel>().IsOpen;

        static object _session;

        /// <summary>Another login: nothing of the last one is left.</summary>
        static bool Same()
        {
            var c = UiData.Client;
            if (ReferenceEquals(_session, c)) return true;
            _session = c;
            Recipes.Clear(); ByKey.Clear(); Better.Clear(); Incoming.Clear();
            Told = null; Now = null; Last = null;
            return false;
        }

        public static void Ask() { Same(); if (Recipes.Count == 0) UiData.Client?.Command("Workshop"); }
        public static void Ask(string key) { Same(); UiData.Client?.Command("Workshop " + key); }

        public static void Hear(ScriptCommand cmd)
        {
            switch (cmd.Verb)
            {
                case "Workshop": Take(cmd.Words); break;
                case "MakingItemTimer" when Now != null && cmd.Int(0) > 0:
                    Now.Ms = cmd.Int(0);
                    Now.Since = Now.Asked = Time.unscaledTime;
                    Audio.VcoAudio.Ensure().BeginCraft(Now.Skill, Now.Ms);
                    Changed?.Invoke("work");
                    break;
                case "scCraftExp" when Now != null: long.TryParse(cmd.Words.Length > 0 ? cmd.Words[0] : "", out Now.Credit); break;
                case "scCraftEnd" when Now != null: End(cmd.Words.Length > 0 ? cmd.Words[0] : ""); break;
                case "MakingItemOK" when Now != null && Now.Credit >= 0: Piece(true); break;
                case "MakingItemFailed" when Now != null && Now.Credit >= 0: Piece(false); break;
            }
        }

        static void Take(string[] w)
        {
            if (w.Length != 4 || !int.TryParse(w[1], out int offset) || !int.TryParse(w[2], out int length)) return;
            if (!Incoming.TryGetValue(w[0], out var sb)) Incoming[w[0]] = sb = new StringBuilder();
            if (offset == 0) sb.Clear();
            if (offset != sb.Length || offset + w[3].Length > length) return;
            sb.Append(w[3]);
            if (sb.Length != length) return;
            string json = Encoding.UTF8.GetString(Convert.FromBase64String(sb.ToString()));
            sb.Clear();
            if (w[0] == "List")
            {
                var list = JsonUtility.FromJson<Listing>(json);
                Recipes.Clear(); ByKey.Clear(); Better.Clear();
                foreach (var r in list.Recipes) { Recipes.Add(r); ByKey[r.K] = r; }
                foreach (var h in list.Higher) Better[h.K] = h.H;
                Changed?.Invoke("list");
            }
            else if (w[0] == "Recipe")
            {
                Told = JsonUtility.FromJson<Recipe>(json);
                Changed?.Invoke("recipe");
            }
        }

        // ---- the bag -----------------------------------------------------------------------------------------------------

        /// <summary>What the bag holds of each article: the two pages a craft takes from (server PersonalTabs).</summary>
        public static Dictionary<string, int> Bag()
        {
            var have = new Dictionary<string, int>();
            foreach (int view in new[] { ViewId.BagArticle, ViewId.BagItems })
            {
                var v = UiData.View(view);
                if (v == null) continue;
                foreach (var item in v.Items.Values)
                {
                    string name = UiText.Str(item, "Name");
                    have.TryGetValue(name, out int n);
                    have[name] = n + UiText.Int(item, "Amount", 1);
                }
            }
            return have;
        }

        /// <summary>For how many pieces the bag is enough, up to a limit; as the server takes them, piece by piece: the material
        /// itself first, then, if wanted, the better ones of its kind.</summary>
        public static int Enough(Row r, Dictionary<string, int> bag, bool better, int limit)
        {
            if (r.M.Length == 0) return 0;
            if (!better)
            {
                int most = limit;
                for (int i = 0; i < r.M.Length; i++) most = Mathf.Min(most, (bag.TryGetValue(r.M[i], out int n) ? n : 0) / Mathf.Max(1, r.N[i]));
                return most;
            }
            var left = new Dictionary<string, int>(bag);
            for (int made = 0; made < limit; made++)
                for (int i = 0; i < r.M.Length; i++)
                {
                    int need = r.N[i];
                    Use(r.M[i]);
                    if (need > 0 && Better.TryGetValue(r.M[i], out var higher)) foreach (string h in higher) Use(h);
                    if (need > 0) return made;
                    void Use(string key)
                    {
                        if (need <= 0 || !left.TryGetValue(key, out int n)) return;
                        int take = Mathf.Min(n, need);
                        left[key] = n - take;
                        need -= take;
                    }
                }
            return limit;
        }

        /// <summary>How much of a material the bag holds, the better ones of its kind counted in when they may stand in.</summary>
        public static int Held(string key, Dictionary<string, int> bag, bool better)
        {
            bag.TryGetValue(key, out int n);
            if (better && Better.TryGetValue(key, out var higher)) foreach (string h in higher) if (bag.TryGetValue(h, out int more)) n += more;
            return n;
        }

        // ---- the series --------------------------------------------------------------------------------------------------

        public static void Start(Row r, int pieces, bool better)
        {
            if (Now != null || pieces <= 0) return;
            Last = null;
            Now = new Series { Key = r.K, Skill = r.S, Total = pieces, Better = better };
            Next();
        }

        static void Next()
        {
            Now.Credit = -1;
            Now.Ms = 0;
            Now.Asked = Time.unscaledTime;
            UiData.Client?.Command("MakingItem " + Now.Key + (Now.Better ? " 1" : ""));
            Changed?.Invoke("work");
        }

        /// <summary>The piece in hand is finished, then no other is begun.</summary>
        public static void Stop()
        {
            if (Now == null) return;
            Now.Ending = true;
            Changed?.Invoke("work");
        }

        static void Piece(bool made)
        {
            _quiet = Time.unscaledTime + 1;
            if (made) Now.Done++; else Now.Failed++;
            Now.Exp += Now.Credit;
            Audio.VcoAudio.Ensure().EndCraft();
            if (Now.Tried >= Now.Total) End("");
            else if (Now.Ending) End("stopped");
            else if (Dead) End("dead");
            else Next();
            Changed?.Invoke("piece");
        }

        static bool Dead => UiData.Self != null && UiData.Self.Int("Dead") != 0;

        static void End(string reason)
        {
            var s = Now;
            Now = null;
            s.Reason = reason;
            Last = s;
            Audio.VcoAudio.Ensure().EndCraft();
            if (s.Total > 1 || !GameUi.Instance.Panel<WorkshopPanel>().IsOpen) Say(Name(s.Key) + ": " + Result(s) + (Why(reason) is string why && why.Length > 0 ? " " + why : ""));
            Changed?.Invoke("work");
        }

        public static string Name(string key) => Loc.Tr(UiText.Get(key)).Trim();

        static void Say(string words) => (GameUi.Instance?.Screen as HudScreen)?.AddLine("<color=#ffff00>[" + Loc.Tr("Workshop") + "] " + words + "</color>");

        public static string Result(Series s) => string.Format(Loc.Tr("{0} made, {1} failed, +{2} EXP"), s.Done, s.Failed, UiText.Money(s.Exp));

        /// <summary>Why a series ended before its time, in the player's words; empty when it was simply done.</summary>
        public static string Why(string reason)
        {
            switch (reason)
            {
                case "": return "";
                case "stopped": return Loc.Tr("Stopped.");
                case "dead": return Loc.Tr("Ended: you died.");
                case "lost": return Loc.Tr("Ended: the work was interrupted.");
                case "skill": return Loc.Tr("Ended: your skill is too low.");
                case "drawing": return Loc.Tr("Ended: you have not learned the drawing.");
                case "tool": return Loc.Tr("Ended: the tool is missing.");
                case "weak": return Loc.Tr("Ended: a better tool is needed.");
                case "sp": return Loc.Tr("Ended: not enough SP.");
                case "material": return Loc.Tr("Ended: the materials ran out.");
                case "fight": return Loc.Tr("Ended: you are in a fight. No material is lost.");
                case "busy": return Loc.Tr("Ended: you are busy with something else. No material is lost.");
                case "bag": return Loc.Tr("Ended: no room in your bag.");
                default: return Loc.Tr("Ended.");
            }
        }

        /// <summary>Every frame, whether the window is open or not. Death ends the series; so does a piece the server never
        /// finished (the player left the place while it was being made).</summary>
        public static void Tick()
        {
            bool same = Same();
            Learned(!same);
            if (!same || Now == null) return;
            if (Dead) { End("dead"); return; }
            if (Time.unscaledTime - Now.Asked > Now.Ms / 1000f + 8f) End("lost");
        }

        static readonly HashSet<string> Had = new HashSet<string>();
        static float _look;
        static bool _known;

        /// <summary>A craft learned while playing: one line says where its recipes are.</summary>
        static void Learned(bool fresh)
        {
            if (fresh) { Had.Clear(); _known = false; }
            if (Time.unscaledTime < _look) return;
            _look = Time.unscaledTime + 1;
            var c = UiData.Client;
            var t = UiData.Table("Skill");
            if (c == null || !c.World.InScene || t == null || t.Rows.Count == 0) return;
            foreach (string s in Skills)
                if (Level(s) > 0 && Had.Add(s) && _known)
                    Say(string.Format(Loc.Tr("You have learned {0}. The Workshop (Ctrl+A, On Land) shows what you can make."), Loc.Tr(UiText.Skill(s))));
            _known = true;
        }

        // ---- the icon ----------------------------------------------------------------------------------------------------

        static Sprite _icon;
        public static Sprite Icon()
        {
            if (_icon != null) return _icon;
            var t = Resources.Load<Texture2D>("OpenVCO/Workshop/workshop");
            return t == null ? null : _icon = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
        }

        public static string Tooltip() => "<color=" + UiTooltip.Yellow + ">" + Loc.Tr("Workshop") + "</color>\n" + Loc.Tr("Everything you can make, for all six crafts.");

        public static int Level(string skill)
        {
            var t = UiData.Table("Skill");
            if (t != null)
                foreach (var row in t.Rows)
                    if (UiData.Cell(row, t, "Name") == skill) return UiData.CellInt(row, t, "Level");
            return 0;
        }

        /// <summary>The recipes this character knows (the server's MakingItem table holds no others).</summary>
        public static HashSet<string> Known()
        {
            var known = new HashSet<string>();
            var t = UiData.Table("MakingItem");
            if (t != null) foreach (var row in t.Rows) known.Add(UiData.Cell(row, t, "Name"));
            return known;
        }
    }
}
