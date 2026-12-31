using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenVCO.Game;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The voyage log's Achievements page (OpenVCO, not in 0.70; server ClientSession.AchievementsPage): the categories with their
    /// counts on the left, on the right each line's steps done and the next one; first the five steps closest to done. And the
    /// notice of a step just done: one box over the gain notices, with a sound, several steps together in one.
    /// </summary>
    public sealed partial class QuestLogPanel
    {
#pragma warning disable 0649 // Filled by JsonUtility from the VoyageLog reply
        [Serializable] sealed class DeedGroup { public string Key, Title; public int Photo, Done, Total; }
        [Serializable] sealed class Deed
        {
            public string Id, Name, Text, Day, Best;
            public int Step, Photo, Holders, Captains;
            public long Have, Goal, Exp, Silver;
            public bool Done, Old, Big;
        }
        [Serializable] sealed class DeedBook { public int Done, Total; public long Exp, Silver; public DeedGroup[] Categories; public Deed[] Rows; }
        [Serializable] sealed class DeedShelf { public string Key, Title; public int Done, Total; public Deed[] Rows; }
        [Serializable] sealed class DeedNews { public bool Old; public int Count; public long Exp, Silver; public Deed[] Rows; }
#pragma warning restore 0649

        /// <summary>The left list's first entry, no category of the server.</summary>
        const string Closest = "";
        const int ClosestPhoto = 140834;
        /// <summary>Seconds the notice of an achievement stays, longer than a gain's three; soundlist.ini has the sound.</summary>
        const float DeedNoticeSeconds = 5f;
        const string DeedSound = "SE3020";

        DeedBook _deeds;
        readonly Dictionary<string, DeedShelf> _shelves = new Dictionary<string, DeedShelf>();
        readonly Queue<DeedNews> _news = new Queue<DeedNews>();
        /// <summary>Steps done in this session whose seal has not been seen yet, with the time its pressing began (-1: not yet).</summary>
        readonly Dictionary<string, float> _toPress = new Dictionary<string, float>();
        string _shelf = Closest;
        bool _achieving, _hideDone, _deedNotices = true;

        /// <summary>A new captain: nothing of the last one's stays on the page.</summary>
        void ForgetDeeds()
        {
            _deeds = null;
            _shelves.Clear();
            _toPress.Clear();
            _shelf = Closest;
            _achieving = false;
            _hideDone = PlayerPrefs.GetInt(Key("hideDone"), 0) == 1;
            _deedNotices = PlayerPrefs.GetInt(Key("deedNotices"), 1) == 1;
        }

        void AskDeeds()
        {
            Client?.Command("VoyageLog achievements");
            if (_shelf != Closest) Client?.Command("VoyageLog deeds " + _shelf);
        }

        /// <summary>The page's replies; false for another page's.</summary>
        bool DeedsArrived(string kind, string json)
        {
            if (kind == "Achievements") _deeds = JsonUtility.FromJson<DeedBook>(json);
            else if (kind == "Deeds")
            {
                var shelf = JsonUtility.FromJson<DeedShelf>(json);
                _shelves[shelf.Key] = shelf;
            }
            else if (kind == "Achieved")
            {
                var news = JsonUtility.FromJson<DeedNews>(json);
                _news.Enqueue(news);
                foreach (var d in news.Rows ?? Array.Empty<Deed>()) _toPress[d.Id + d.Step] = -1;
                if (IsOpen && _achieving) AskDeeds();
                return true;
            }
            else return false;
            if (IsOpen && _achieving) Refresh();
            return true;
        }

        /// <summary>Shows the news that came, once there is a HUD to show them in (the login's come while it is still built).</summary>
        void TellNews(GainNotices notices)
        {
            while (notices != null && _news.Count > 0)
            {
                var news = _news.Dequeue();
                var rows = news.Rows ?? Array.Empty<Deed>();
                if (!_deedNotices || rows.Length == 0 && !news.Old) continue;
                string line = news.Old ? Core.Loc.Tr(news.Count + " achievements from your earlier voyages")
                    : rows.Length == 1 ? Core.Loc.Tr("Achievement") + ": " + Named(rows[0])
                    : Core.Loc.Tr(news.Count + " achievements") + ": " + string.Join(", ", rows.Select(Named));
                notices.Show(VcoUi.Sprites.Icon(rows.Length > 0 ? rows[0].Photo : ClosestPhoto), line + "\n" + Pay(news.Exp, news.Silver), Gold, DeedNoticeSeconds);
                Audio.VcoAudio.Ui(DeedSound);
            }
        }

        static string Named(Deed deed) => Core.Loc.Tr(deed.Name) + (deed.Step > 0 ? " " + Roman(deed.Step) : "");

        static string Roman(int step) => step > 0 && step <= Numerals.Length ? Numerals[step - 1] : step.ToString(CultureInfo.InvariantCulture);
        static readonly string[] Numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };

        static string Thousands(long number) => number.ToString("N0", CultureInfo.InvariantCulture);

        static string Pay(long experience, long silver)
        {
            string purse = Core.Loc.Tr(Thousands(silver) + " silver");
            return experience > 0 ? Core.Loc.Tr(Thousands(experience) + " experience") + ", " + purse : purse;
        }

        void Achievements()
        {
            if (_deeds == null)
            {
                Label(_body, 20, 200, 720, 30, "Reading your voyage log...", 14, Bone, TextAnchor.MiddleCenter);
                return;
            }
            ScriptUi.Check(_body, 20, 79, 150, "Hide what is done", () => _hideDone, value =>
            {
                _hideDone = value; PlayerPrefs.SetInt(Key("hideDone"), value ? 1 : 0); Refresh();
            }, name: "HideDone");
            ScriptUi.Check(_body, 180, 79, 150, "Show notices", () => _deedNotices, value =>
            {
                _deedNotices = value; PlayerPrefs.SetInt(Key("deedNotices"), value ? 1 : 0);
            }, "A box and a sound when you complete an achievement.\nThe line in the chat always comes.", "DeedNotices");
            ScriptUi.Label(_body, 340, 79, 412, Core.Loc.Tr(_deeds.Done + " of " + _deeds.Total + " done") + "     " + Pay(_deeds.Exp, _deeds.Silver), Gold, TextAnchor.MiddleRight);

            PageList("DeedGroups", 20, 107, 226, 387, content =>
            {
                float y = 0;
                void Group(string key, string title, int photo, string count, bool full)
                {
                    bool selected = key == _shelf;
                    var row = Fill(content, "Deeds " + key, 0, y, 200, 30, selected ? new Color32(52, 74, 91, 220) : Color.clear);
                    if (selected) Fill(row.transform, "selection", 0, 0, 2, 30, Gold);
                    Photo(row.transform, photo, 6, 3, 24);
                    var name = Label(row.transform, 36, 5, count.Length > 0 ? 112 : 160, 20, Core.Loc.Tr(title), 13, selected ? Gold : Bone);
                    string whole = name.text;
                    Fit(name, count.Length > 0 ? 112 : 160);
                    if (name.text != whole) UiTooltip.Attach(row.rectTransform, title);
                    Label(row.transform, 148, 5, 48, 20, count, 12, full ? Jade : Muted, TextAnchor.MiddleRight);
                    Click(row, () => { _shelf = key; AskDeeds(); Refresh(); });
                    y += 31;
                }
                Group(Closest, "Close to done", ClosestPhoto, "", false);
                foreach (var g in _deeds.Categories ?? Array.Empty<DeedGroup>()) Group(g.Key, g.Title, g.Photo, g.Done + " / " + g.Total, g.Done == g.Total);
                return y;
            });

            _shelves.TryGetValue(_shelf, out var shelf);
            var rows = (_shelf == Closest ? _deeds.Rows : shelf?.Rows)?.Where(d => !d.Done || !_hideDone).ToArray();
            PageList("DeedRows" + _shelf, 254, 107, 498, 387, content =>
            {
                float y = 0;
                foreach (var d in rows ?? Array.Empty<Deed>()) { DeedRow(content, d, y); y += 64; }
                if (rows == null || rows.Length == 0)
                    Label(content, 10, 10, 450, 40, rows == null ? "Reading your voyage log..."
                        : _shelf == Closest ? "Nothing begun yet. Choose a category to see what there is to do." : "Everything here is done.", 13, Muted);
                return y;
            });
        }

        void DeedRow(RectTransform content, Deed d, float y)
        {
            // a step done lies on warm dark paper, so that the seal carries the row
            var row = Fill(content, "Deed " + d.Id + " " + d.Step, 0, y, 472, 62, d.Done ? new Color32(74, 50, 26, 150) : new Color32(20, 40, 58, 150));
            Photo(row.transform, d.Photo, 8, 11, 40);
            float right = d.Done ? 410 : 466;
            // the name and the pay share a line; where they do not fit, the pay gets smaller letters first
            var name = Label(row.transform, 58, 3, right - 58, 20, Named(d), 14, d.Done || d.Big ? Gold : Bone);
            var pay = Label(row.transform, 58, 3, right - 58, 20, d.Old ? "From your earlier voyages" : Pay(d.Exp, d.Silver), 12, d.Done ? Muted : Gold, TextAnchor.MiddleRight);
            while (pay.fontSize > 10 && name.preferredWidth + 8 + pay.preferredWidth > right - 58) pay.fontSize--;
            Whole(row, name, right - 58 - 8 - Mathf.Ceil(pay.preferredWidth));
            Whole(row, Label(row.transform, 58, 22, right - 58, 18, d.Text, 13, Bone), right - 58);
            if (d.Done)
            {
                Label(row.transform, 58, 41, 160, 17, Core.Loc.Tr("Done") + (string.IsNullOrEmpty(d.Day) ? "" : " " + d.Day), 12, Gold);
                Seal(row.transform, d, 417, 7);
            }
            else if (d.Goal > 0)
            {
                Fill(row.transform, "track", 58, 46, 150, 8, Deep);
                Fill(row.transform, "bar", 59, 47, Mathf.Clamp01((float)d.Have / d.Goal) * 148, 6, Gold);
                Whole(row, Label(row.transform, 214, 41, 150, 17, Progress(d), 12, Muted), 150);
            }
            if (d.Captains > 1)
                Label(row.transform, d.Done ? 210 : 366, 41, d.Done ? 196 : 100, 17, d.Holders + " of " + d.Captains + " captains", 12, Muted, d.Done ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
        }

        /// <summary>Cuts a text to its place; the row then tells the whole of it.</summary>
        static void Whole(Image row, Text label, float width)
        {
            string whole = label.text;
            Fit(label, width);
            if (label.text != whole) UiTooltip.Attach(row.rectTransform, whole);
        }

        /// <summary>"60 / 250" for a count, "Best rank 1 of 3" for a best (the highest rank beaten), where "1 / 3" would read like three ships.</summary>
        static string Progress(Deed d)
            => string.IsNullOrEmpty(d.Best) ? Thousands(d.Have) + " / " + Thousands(d.Goal)
                : Core.Loc.Tr("Best " + (d.Best == "maneuverability" ? "Maneuverability" : d.Best) + " " + d.Have.ToString(CultureInfo.InvariantCulture)
                    + " of " + d.Goal.ToString(CultureInfo.InvariantCulture));

        static void Photo(Transform p, int photo, float x, float y, float size)
        {
            var sprite = VcoUi.Sprites.Icon(photo);
            if (sprite == null) return;
            var image = UiKit.Image(p, "photo", x, y, size, size, sprite);
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
        }

        /// <summary>
        /// The wax seal of a step done: dark red, dark blue when it was paid from earlier voyages. Our own drawing
        /// (tools/WaxSeal). Each step's is turned a little, always the same way, so the column looks stamped by hand.
        /// </summary>
        void Seal(Transform p, Deed d, float x, float y)
        {
            var sprite = d.Old ? _oldSeal != null ? _oldSeal : _oldSeal = LoadSeal("seal-blue.png") : _seal != null ? _seal : _seal = LoadSeal("seal-red.png");
            if (sprite == null) return;
            var seal = UiKit.Image(p, "seal", x, y, 48, 48, sprite);
            seal.type = Image.Type.Simple;
            var rt = seal.rectTransform;
            rt.anchoredPosition += new Vector2((0.5f - rt.pivot.x) * 48, (0.5f - rt.pivot.y) * 48);
            rt.pivot = new Vector2(0.5f, 0.5f);
            uint number = (uint)d.Step;
            foreach (char c in d.Id) number = number * 31 + c;
            rt.localRotation = Quaternion.Euler(0, 0, number % (2 * MostTurn + 1) - (float)MostTurn);
            if (d.Old)
            {
                seal.raycastTarget = true;
                UiTooltip.Attach(seal, "From your earlier voyages");
            }
            if (!_toPress.ContainsKey(d.Id + d.Step)) return;
            var press = seal.gameObject.AddComponent<SealPress>();
            press.Seal = seal;
            press.Step = d.Id + d.Step;
            press.Began = _toPress;
            seal.color = Color.clear;
        }

        /// <summary>
        /// Presses the seal of a step just done onto the page, once, when its row is first in sight: it comes down from larger and
        /// clear in a sixth of a second, and lands with a knock on wood. The page may be drawn anew meanwhile; the time goes on.
        /// </summary>
        sealed class SealPress : MonoBehaviour
        {
            const float Seconds = 0.17f, Height = 0.9f;
            /// <summary>0.70 soundlist.ini: a fist on a table.</summary>
            const string Knock = "SE5122";
            public Image Seal;
            public string Step;
            public Dictionary<string, float> Began;

            void OnEnable() { transform.localScale = Vector3.one; }

            void Update()
            {
                if (!Began.TryGetValue(Step, out float began)) { Land(); return; }
                var view = GetComponentInParent<RectMask2D>();
                if (began < 0)
                {
                    if (view != null && !view.rectTransform.rect.Contains(view.rectTransform.InverseTransformPoint(transform.position))) return;
                    Began[Step] = began = Time.unscaledTime;
                }
                float t = Mathf.Clamp01((Time.unscaledTime - began) / Seconds);
                transform.localScale = Vector3.one * (1 + Height * (1 - t * t));
                Seal.color = new Color(1, 1, 1, t);
                if (t < 1) return;
                Began.Remove(Step);
                Audio.VcoAudio.Ui(Knock);
                Land();
            }

            void Land()
            {
                transform.localScale = Vector3.one;
                Seal.color = Color.white;
                Destroy(this);
            }
        }

        const int MostTurn = 9;
        static Sprite _seal, _oldSeal;

        static Sprite LoadSeal(string file)
        {
            // smaller copies are kept with it: 192 pixels stand in a place of 48
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = file, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            try
            {
                if (tex.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "OpenVCO", file)), true))
                    return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] " + file + ": " + e.Message); }
            UnityEngine.Object.Destroy(tex);
            return null;
        }
    }
}
