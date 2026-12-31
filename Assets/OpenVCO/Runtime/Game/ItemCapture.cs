using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenVCO.Core;
using OpenVCO.Rendering;
using OpenVCO.UI;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OpenVCO.Game
{
    /// <summary>
    /// Handbook item pictures (the release checkout's Wiki/capture-items.ps1). For each row of a manifest written by the
    /// handbook export (Wiki/Export) it makes, with the game's own code and the user's 0.70 install:
    /// <list type="bullet">
    /// <item>"bag": the item in a cell of the real bag window (<see cref="InventoryPanel"/>, 0.70 layout, the cell filled by
    /// <see cref="ItemSlot.Set"/> from the property bag the server sends for that item), read back from the screen at the
    /// original 1024 x 768 UI scale and cropped around the cell;</item>
    /// <item>"wear": the player model wearing it (<see cref="ActorFactory.GetAsync"/> with the appearance properties the
    /// server sends for it, the idle clip of its weapon stance as the character sheet's <see cref="PaperDoll"/> plays it),
    /// rendered off screen with a fixed camera angle, framing rule and backdrop: the whole figure for clothes and held
    /// items, head and shoulders for hats.</item>
    /// </list>
    /// Rows with a fourth column picture a ship ("ship" / "seaship": <see cref="ShipFactory.Instantiate"/>) or a creature
    /// ("actor": <see cref="ActorFactory.GetAsync"/>, idle clip; "prop": the same for a scenery model of our own) from a
    /// fixed three-quarter view instead (model/*.png). Our own models (docs/item-models.md) work in every kind by their id;
    /// a worn one that had to fall back to its 0.70 model is noted "ok-item-mesh-not-found".
    /// Rows whose fourth column starts with "icon:" picture a skill or stunt icon as the Skill Tutor or a development-route
    /// window draws it (icon/*.png), or with "window:" the whole Skill Tutor Stunt page or route-window page (window/*.png),
    /// see Icons.
    /// Pictures with the same look (same icon and durability bar, same appearance) are made once. Started by
    /// "-itemCapture &lt;manifest.tsv&gt; &lt;out dir&gt;" on the command line (optionally "-itemCaptureClient &lt;voyage dir&gt;"),
    /// or in the Editor by Temp/openvco-agent/itemcapture.txt (lines "manifest=", "out=", "only=key,key", "limit=N",
    /// "client=") before entering play mode. Writes &lt;out&gt;/bag/*.png, &lt;out&gt;/wear/*.png and &lt;out&gt;/capture.tsv
    /// (key, picture, status, file), then done.txt; a player quits when done. Existing pictures are kept, so a
    /// stopped run continues where it ended. Original textures only (HD overrides are off for the run; openvco.json is
    /// not changed). No server, scene or game state. A pose instead of the standing clip: "-itemCaptureClip &lt;name&gt;",
    /// "-itemCaptureTime &lt;seconds&gt;" and "-itemCaptureYaw &lt;degrees&gt;" (0 = face to the camera, 180 = back) for all worn looks,
    /// or Clip=, Time=, Yaw= among a look's properties, which win (<see cref="ActorAnimator.ShowAt"/>). Add -itemCaptureTrace to resolve existing pictures again
    /// and write the worn item meshes and their actual Unity material textures to wear-models.tsv. The optional
    /// -itemCaptureFront view is for comparing clothing to the front-facing inventory icons.
    /// </summary>
    public sealed class ItemCapture : MonoBehaviour
    {
        const int Layer = 29;
        static readonly Vector3 Origin = new Vector3(0, -3000, 0);
        static readonly string[] Args = Environment.GetCommandLineArgs();
        static string RequestFile => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "itemcapture.txt");

        public static bool Requested =>
            Array.Exists(Args, a => string.Equals(a, "-itemCapture", StringComparison.OrdinalIgnoreCase))
            || (Application.isEditor && File.Exists(RequestFile));

        /// <summary>Picture size of a worn item (portrait, 3:4).</summary>
        public const int WearWidth = 480, WearHeight = 640;
        /// <summary>Backdrop of the worn pictures: the character sheet's dark model box (PaperDoll), a little lighter.</summary>
        static readonly Color Backdrop = new Color32(38, 40, 50, 255);
        /// <summary>The bag cell the item is put in (second row, second column of the 0.70 9 x 4 grid), so the crop shows
        /// neighbouring cells on every side.</summary>
        const int BagCell = 10;
        /// <summary>Crop margin around the cell, in cell sizes (0.70: 34 px cells, about 36 x 37.5 px apart).</summary>
        const float BagMargin = 0.42f;

        sealed class Row
        {
            public string Key;
            public Dictionary<string, object> Bag = new Dictionary<string, object>();
            public List<Look> Looks = new List<Look>();
            /// <summary>A ship or creature instead of an item: "ship" (a player's ship), "seaship" (an NPC ship) or "actor"
            /// (a creature), its model and the properties the server sends for it.</summary>
            public string ModelKind;
            public int Model;
            public Dictionary<string, int> ModelProps = new Dictionary<string, int>();
            /// <summary>A skill or stunt icon instead: "skill" (Skill Tutor skill page), "stunt" (its stunt page) or "route"
            /// (a development-route window, <see cref="IconWindow"/>), with the skill key.</summary>
            public string IconKind, IconKey, IconWindow;
            public string ModelSignature => ModelKind + "|" + Model + "|" + string.Join(",", ModelProps.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
        }

        sealed class Look
        {
            public string Sex;          // "m" / "f"
            public int Role;            // 3001001 / 3001002
            public string Slot;         // WearProp: BodyType, Hat, LeftHand, RightHand
            public Dictionary<string, int> Props = new Dictionary<string, int>();
            /// <summary>The pose, from the row or else the command line: clip and seconds into it (null: the standing clip, as it
            /// runs) and the turn of the figure (null: the usual three-quarter view).</summary>
            public string Clip;
            public float? Time, Yaw;
            /// <summary>The look and its pose: two poses of one look are two pictures. Without a pose the plain signature, so
            /// the pictures made before keep their names.</summary>
            public string PictureKey => Signature + (Clip != null ? "|clip=" + Clip : "") + (Time.HasValue ? "|time=" + Time.Value.ToString("R", CultureInfo.InvariantCulture) : "")
                + (Yaw.HasValue ? "|yaw=" + Yaw.Value.ToString("R", CultureInfo.InvariantCulture) : "");
            public string Signature => Role + "|" + Slot + "|" + string.Join(",", Props.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
        }

        string _manifest, _out;
        HashSet<string> _only;
        int _limit;
        Camera _cam;
        RenderTexture _rt;
        Texture2D _read;
        Transform _stage;
        InventoryPanel _bag;
        ItemSlot _cell;
        readonly StringBuilder _report = new StringBuilder("key\tpicture\tstatus\tfile\n");
        readonly Dictionary<string, string> _doneBag = new Dictionary<string, string>();
        readonly Dictionary<string, string> _doneWear = new Dictionary<string, string>();
        readonly bool _trace = Array.Exists(Args, a => string.Equals(a, "-itemCaptureTrace", StringComparison.OrdinalIgnoreCase));
        readonly bool _front = Array.Exists(Args, a => string.Equals(a, "-itemCaptureFront", StringComparison.OrdinalIgnoreCase));
        readonly Dictionary<string, List<string>> _wearParts = new Dictionary<string, List<string>>();
        readonly StringBuilder _wearLog = new StringBuilder("key\tsex\tslot\tmodel\tini\tsection\tmesh\tmaterial\ttexture\n");
        int _ok, _failed;
        bool _debug = Array.Exists(Args, a => string.Equals(a, "-itemCaptureDebug", StringComparison.OrdinalIgnoreCase));

        string _clip;
        float? _time, _yaw;
        /// <summary>What is wrong with a pose. A bad number ends the run at once; an unknown clip fails its rows, and the run ends
        /// as an error (done.txt, exit code 1).</summary>
        string _badPose;
        sealed class PoseException : Exception { public PoseException(string message) : base(message) { } }

        /// <summary>Takes Clip, Time or Yaw (any case); false for another name.</summary>
        bool Pose(string name, string value, string where, ref string clip, ref float? time, ref float? yaw)
        {
            bool isTime = name.Equals("Time", StringComparison.OrdinalIgnoreCase), isYaw = name.Equals("Yaw", StringComparison.OrdinalIgnoreCase);
            value = value?.Trim() ?? "";
            if (name.Equals("Clip", StringComparison.OrdinalIgnoreCase))
            {
                if (value.Length > 0) clip = value; else _badPose = where + ": Clip without a name";
                return true;
            }
            if (!isTime && !isYaw) return false;
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) || float.IsNaN(f) || float.IsInfinity(f) || (isTime && f < 0f))
                _badPose = where + ": " + name + "=" + value + " is not " + (isTime ? "a time in seconds" : "an angle in degrees") + " (write 0.25)";
            else if (isTime) time = f;
            else yaw = f;
            return true;
        }

        static string Arg(string key, int offset = 1)
        {
            int i = Array.FindIndex(Args, a => string.Equals(a, key, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + offset < Args.Length && !Args[i + offset].StartsWith("-") ? Args[i + offset] : null;
        }

        void Start()
        {
            string req = null;
            if (Application.isEditor && File.Exists(RequestFile))
            {
                try { req = File.ReadAllText(RequestFile); File.Delete(RequestFile); } catch (IOException) { }
            }
            _manifest = Arg("-itemCapture");
            _out = Arg("-itemCapture", 2);
            string client = Arg("-itemCaptureClient");
            // the woman's hand as 0.70's clips have it, to compare (World/ShaftHand)
            if (Array.Exists(Args, a => string.Equals(a, "-itemCaptureClipHands", StringComparison.OrdinalIgnoreCase))) ActorAnimator.ShaftHolds = false;
            string models = Arg("-itemCaptureModels");
            int.TryParse(Arg("-itemCaptureCrowd") ?? "0", out _crowd);
            foreach (string name in new[] { "Clip", "Time", "Yaw" })
            {
                // not Arg(): a turn may be negative
                int at = Array.FindIndex(Args, a => string.Equals(a, "-itemCapture" + name, StringComparison.OrdinalIgnoreCase));
                if (at >= 0) Pose(name, at + 1 < Args.Length ? Args[at + 1] : "", "-itemCapture" + name, ref _clip, ref _time, ref _yaw);
            }
            foreach (string line in (req ?? "").Split('\n'))
            {
                string l = line.Trim();
                if (l.StartsWith("manifest=")) _manifest = l.Substring(9).Trim();
                else if (l.StartsWith("out=")) _out = l.Substring(4).Trim();
                else if (l.StartsWith("client=")) client = l.Substring(7).Trim();
                else if (l.StartsWith("models=")) models = l.Substring(7).Trim();
                else if (l.StartsWith("crowd=")) int.TryParse(l.Substring(6).Trim(), out _crowd);
                else if (l.StartsWith("only=")) _only = new HashSet<string>(l.Substring(5).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
                else if (l.StartsWith("limit=")) int.TryParse(l.Substring(6).Trim(), out _limit);
                else if (l == "debug") _debug = true;
                else if (l.IndexOf('=') is int eq && eq > 0) Pose(l.Substring(0, eq), l.Substring(eq + 1), "itemcapture.txt", ref _clip, ref _time, ref _yaw);
            }
            if (string.IsNullOrEmpty(_out)) _out = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "item-capture");
            Directory.CreateDirectory(Path.Combine(_out, "bag"));
            Directory.CreateDirectory(Path.Combine(_out, "wear"));
            Directory.CreateDirectory(Path.Combine(_out, "model"));
            Directory.CreateDirectory(Path.Combine(_out, "icon"));
            Directory.CreateDirectory(Path.Combine(_out, "window"));
            File.Delete(Path.Combine(_out, "done.txt"));
            // this run only: the original textures (the handbook shows the game as installed) and, when given, the install
            var config = ClientConfig.Current;
            if (!string.IsNullOrEmpty(client)) config.ForRun(nameof(config.ClientPath), client);
            config.ForRun(nameof(config.HdTextures), false);
            // our own models at full size all the same; "-itemCaptureLow" shows them as "HD textures: No" does
            ItemModels.ItemModelLibrary.AlwaysFull = !Array.Exists(Args, a => string.Equals(a, "-itemCaptureLow", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(models)) { config.ForRun(nameof(config.ItemModelsPath), models); ItemModels.ItemModelLibrary.Rescan(); }
            StartCoroutine(Run());
        }

        List<Row> ReadManifest()
        {
            var rows = new List<Row>();
            foreach (string raw in File.ReadAllLines(_manifest, Encoding.UTF8))
            {
                if (raw.Length == 0 || raw.StartsWith("#") || raw.StartsWith("key\t")) continue;
                var f = raw.Split('\t');
                if (f.Length < 3) continue;
                if (f.Length > 3 && f[3].StartsWith("window:", StringComparison.Ordinal))
                {
                    // a whole window: "window:tutor:SKILL:US_a,US_b" (Stunt page) or "window:route:Window:Page"
                    var p = f[3].Split(':');
                    if (p.Length >= 4)
                    {
                        var wr = new Row { Key = f[0], IconKind = p[1] == "tutor" ? "window-tutor" : "window-route", IconKey = p[1] == "tutor" ? p[2] : p[3], IconWindow = p[1] == "tutor" ? p[3] : p[2] };
                        if (_only == null || _only.Contains(wr.Key)) rows.Add(wr);
                    }
                    continue;
                }
                if (f.Length > 3 && f[3].StartsWith("icon:", StringComparison.Ordinal))
                {
                    // icon: "icon:skill|stunt|route:KEY[:route window]"
                    var p = f[3].Split(':');
                    if (p.Length >= 3)
                    {
                        var ir = new Row { Key = f[0], IconKind = p[1], IconKey = p[2], IconWindow = p.Length > 3 ? p[3] : "" };
                        if (_only == null || _only.Contains(ir.Key)) rows.Add(ir);
                    }
                    continue;
                }
                if (f.Length > 3 && f[3].Length > 0)
                {
                    // model: "kind:id:Prop=v,Prop=v"
                    var p = f[3].Split(new[] { ':' }, 3);
                    if (p.Length >= 2 && int.TryParse(p[1], out int model))
                    {
                        var mr = new Row { Key = f[0], ModelKind = p[0], Model = model };
                        if (p.Length == 3)
                            foreach (string kv in p[2].Split(','))
                            {
                                int eq = kv.LastIndexOf('=');
                                if (eq > 0 && int.TryParse(kv.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) mr.ModelProps[kv.Substring(0, eq)] = v;
                            }
                        if (_only == null || _only.Contains(mr.Key)) rows.Add(mr);
                    }
                    continue;
                }
                var row = new Row { Key = f[0] };
                // bag: Name=..;Photo=..;Amount=..;DFG=..;DFGMax=.. (numbers as integers, text as is)
                foreach (string kv in f[1].Split(';'))
                {
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = kv.Substring(0, eq), v = kv.Substring(eq + 1);
                    row.Bag[k] = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : (object)v;
                }
                // wear: looks separated by '|', each "sex:role:slot:Prop=v,Prop=v"
                foreach (string look in f[2].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = look.Split(':');
                    if (p.Length < 4 || !int.TryParse(p[1], out int role)) continue;
                    var l = new Look { Sex = p[0], Role = role, Slot = p[2] };
                    foreach (string kv in p[3].Split(','))
                    {
                        int eq = kv.IndexOf('=');
                        if (eq > 0 && Pose(kv.Substring(0, eq), kv.Substring(eq + 1), "row " + f[0], ref l.Clip, ref l.Time, ref l.Yaw)) continue;
                        if (eq > 0 && int.TryParse(kv.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) l.Props[kv.Substring(0, eq)] = v;
                    }
                    l.Clip ??= _clip; l.Time ??= _time; l.Yaw ??= _yaw;
                    row.Looks.Add(l);
                }
                if (_only == null || _only.Contains(row.Key)) rows.Add(row);
            }
            if (_limit > 0 && rows.Count > _limit) rows = rows.Take(_limit).ToList();
            return rows;
        }

        void SetupStage()
        {
            var sg = new GameObject("item capture stage");
            sg.transform.SetParent(transform, false);
            sg.transform.position = Origin;
            _stage = sg.transform;
            var cg = new GameObject("item capture camera");
            cg.transform.SetParent(transform, false);
            _cam = cg.AddComponent<Camera>();
            _cam.cullingMask = 1 << Layer;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Backdrop;
            _cam.fieldOfView = 24f;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 40f;
            _cam.enabled = false;
            _rt = new RenderTexture(WearWidth, WearHeight, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8, name = "item capture" };
            _cam.targetTexture = _rt;
            // RGB only: the actor shader writes a gloss mask into alpha (PaperDoll)
            _read = new Texture2D(WearWidth, WearHeight, TextureFormat.RGB24, false);
            var main = Camera.main;
            if (main != null) main.cullingMask &= ~(1 << Layer);
            RenderSettings.fog = false;
        }

        IEnumerator Run()
        {
            yield return null;
            List<Row> rows;
            try
            {
                if (string.IsNullOrEmpty(_manifest) || !File.Exists(_manifest)) throw new FileNotFoundException("item capture: no manifest " + _manifest);
                if (!ClientConfig.Current.ClientLooksValid(out string reason)) throw new IOException(reason);
                rows = ReadManifest();
                if (_badPose != null) throw new FormatException(_badPose);
                SetupStage();
            }
            catch (Exception e)
            {
                Debug.LogError("[OpenVCO] item capture: " + e);
                Finish("error " + e.Message);
                yield break;
            }
            Debug.Log($"[OpenVCO] item capture: {rows.Count} items -> {_out}");
            // no start-up cover or loading picture over the screen (there is no stage to wait for)
            SceneReveal.Clear();
            // the bag window as the game builds it, alone on the screen; no pointer, so no hover frame or tooltip
            if (EventSystem.current != null) EventSystem.current.enabled = false;
            _bag = new InventoryPanel();
            _bag.Show();
            if (EventSystem.current != null) EventSystem.current.enabled = false;
            yield return null;
            _cell = _bag.Window != null ? _bag.Window.transform.Find("cells/cell" + BagCell)?.GetComponent<ItemSlot>() : null;
            if (_cell == null) Debug.LogWarning("[OpenVCO] item capture: no bag window, bag pictures skipped");
            // a handbook picture shows the item, not whether this capture character could use it: no red "cannot use" mask
            else _cell.ShowUnusable = false;
            int n = 0;
            var icons = new List<Row>();
            foreach (var row in rows)
            {
                if (row.IconKind != null) { icons.Add(row); continue; }
                if (row.ModelKind != null) { yield return Model(row); if (++n % 50 == 0) Flush(false); continue; }
                if (_cell != null) yield return Bag(row);
                foreach (var look in row.Looks) yield return Wear(row, look);
                if (++n % 50 == 0)
                {
                    Flush(false);
                    Debug.Log($"[OpenVCO] item capture: {n}/{rows.Count}");
                }
            }
            if (icons.Count > 0) yield return Icons(icons);
            if (_crowd > 0) yield return Crowd(rows.SelectMany(r => r.Looks).ToList());
            Finish((_badPose != null ? "error " + _badPose + " | " : "") + $"{rows.Count} items, {_ok} pictures, {_failed} failed");
        }

        /// <summary>
        /// Skill and stunt icons as the game's windows draw them: a skill's box on the Skill Tutor's Skill page, a special
        /// skill's box on its Stunt page, a route stunt's coloured button in its development-route window (as for a learned
        /// one, no level label). One window on the screen at a time, the bag hidden; the crop is the box itself.
        /// </summary>
        IEnumerator Icons(List<Row> rows)
        {
            // straight off the screen: Hide() would run the panels' close logic, which needs the game UI this run has not
            if (_bag?.Window != null) _bag.Window.gameObject.SetActive(false);
            SkillTutorPanel tutor = null;
            var routes = new Dictionary<string, RouteWindowPanel>();
            UiPanel shown = null;
            foreach (var row in rows)
            {
                bool whole = row.IconKind.StartsWith("window-", StringComparison.Ordinal);
                string picture = whole ? "window" : "icon";
                string file = whole ? "window/" + row.Key.Replace(':', '_') + ".png" : "icon/" + row.IconKey + ".png";
                string path = Path.Combine(_out, file);
                if (File.Exists(path)) { Note(row.Key, picture, "ok", file); continue; }
                UiPanel panel;
                if (row.IconKind == "route" || row.IconKind == "window-route")
                {
                    if (!routes.TryGetValue(row.IconWindow, out var rw)) routes[row.IconWindow] = rw = RouteWindowPanel.ForWindow(row.IconWindow);
                    panel = rw;
                }
                else panel = tutor ??= new SkillTutorPanel();
                if (panel == null) { Note(row.Key, picture, "no-window " + row.IconWindow, null); continue; }
                if (shown != panel) { if (shown?.Window != null) shown.Window.gameObject.SetActive(false); panel.Show(); shown = panel; }
                if (EventSystem.current != null) EventSystem.current.enabled = false;
                RectTransform box = null;
                try
                {
                    if (row.IconKind == "window-tutor") box = tutor.CaptureStuntPage(row.IconKey, row.IconWindow.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    else if (row.IconKind == "window-route") box = ((RouteWindowPanel)panel).CapturePage(row.IconKey);
                    else box = panel is RouteWindowPanel r ? r.CaptureCell(row.IconKey) : tutor.CaptureBox(row.IconKey, row.IconKind == "stunt");
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] item capture: icon " + row.IconKey + ": " + e.Message); }
                if (box == null) { Note(row.Key, picture, whole ? "no-window" : "no-icon", null); continue; }
                yield return null;
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    var corners = new Vector3[4];
                    box.GetWorldCorners(corners); // overlay canvas: world = screen pixels, origin bottom-left
                    int x0 = Mathf.Clamp(Mathf.RoundToInt(corners[0].x), 0, shot.width - 1);
                    int y0 = Mathf.Clamp(Mathf.RoundToInt(corners[0].y), 0, shot.height - 1);
                    int x1 = Mathf.Clamp(Mathf.RoundToInt(corners[2].x), x0 + 1, shot.width);
                    int y1 = Mathf.Clamp(Mathf.RoundToInt(corners[2].y), y0 + 1, shot.height);
                    if (_debug)
                    {
                        File.WriteAllBytes(Path.Combine(_out, "debug-icon-screen.png"), shot.EncodeToPNG());
                        Debug.Log($"[OpenVCO] item capture: icon {row.IconKey} box {corners[0]}..{corners[2]} on {shot.width}x{shot.height}");
                    }
                    var crop = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false);
                    crop.SetPixels(shot.GetPixels(x0, y0, x1 - x0, y1 - y0));
                    crop.Apply(false);
                    File.WriteAllBytes(path, crop.EncodeToPNG());
                    Destroy(crop);
                    Note(row.Key, picture, "ok", file);
                }
                catch (Exception e) { Note(row.Key, picture, "error " + e.Message, null); }
                finally { Destroy(shot); }
            }
            if (shown?.Window != null) shown.Window.gameObject.SetActive(false);
        }

        void Note(string key, string picture, string status, string file)
        {
            _report.Append(key).Append('\t').Append(picture).Append('\t').Append(status).Append('\t').Append(file ?? "").Append('\n');
            if (status == "ok") _ok++; else _failed++;
        }

        void Flush(bool done)
        {
            File.WriteAllText(Path.Combine(_out, "capture.tsv"), _report.ToString(), new UTF8Encoding(false));
            if (_trace) File.WriteAllText(Path.Combine(_out, "wear-models.tsv"), _wearLog.ToString(), new UTF8Encoding(false));
        }

        void Finish(string summary)
        {
            Flush(true);
            File.WriteAllText(Path.Combine(_out, "done.txt"), summary + "\n");
            Debug.Log("[OpenVCO] item capture done: " + summary);
            if (!Application.isEditor) { QuitReason.Mark("item capture finished"); Application.Quit(summary.StartsWith("error") ? 1 : 0); }
        }

        static string Hash(string s)
        {
            // FNV-1a 64: a stable short file name for a look
            ulong h = 14695981039346656037UL;
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return h.ToString("x16");
        }

        IEnumerator Bag(Row row)
        {
            int photo = UiText.Int(row.Bag, "Photo", UiText.Int(row.Bag, "S/Photo"));
            string sig = photo + "|" + UiText.Int(row.Bag, "Amount", 1) + "|" + UiText.Int(row.Bag, "DFG") + "/" + UiText.Int(row.Bag, "DFGMax");
            int cut = ApparelIcons.Cut(row.Bag, photo);
            if (cut != 0) sig += "|cut" + cut;
            if (_doneBag.TryGetValue(sig, out string known)) { Note(row.Key, "bag", known == null ? "no-icon" : "ok", known); yield break; }
            var icon = photo != 0 ? UiData.ItemIcon(row.Bag) : null;
            if (icon == null) { _doneBag[sig] = null; Note(row.Key, "bag", "no-icon", null); yield break; }
            if (_trace && cut != 0 && icon == ApparelIcons.Get(cut))
            {
                string output = Path.Combine(_out, "icon", Hash(sig));
                if (cut >= 1000000) File.WriteAllBytes(output + ".png", icon.texture.EncodeToPNG());
                File.WriteAllText(output + ".txt", cut.ToString(CultureInfo.InvariantCulture));
            }
            string file = "bag/" + Hash(sig) + ".png";
            string path = Path.Combine(_out, file);
            if (!File.Exists(path))
            {
                _cell.Set(icon, UiText.Int(row.Bag, "Amount", 1), row.Bag, "");
                yield return null;
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    var rt = (RectTransform)_cell.transform;
                    var corners = new Vector3[4];
                    rt.GetWorldCorners(corners); // overlay canvas: world = screen pixels, origin bottom-left
                    float w = corners[2].x - corners[0].x, h = corners[2].y - corners[0].y;
                    int x0 = Mathf.Clamp(Mathf.RoundToInt(corners[0].x - w * BagMargin), 0, shot.width - 1);
                    int y0 = Mathf.Clamp(Mathf.RoundToInt(corners[0].y - h * BagMargin), 0, shot.height - 1);
                    int x1 = Mathf.Clamp(Mathf.RoundToInt(corners[2].x + w * BagMargin), x0 + 1, shot.width);
                    int y1 = Mathf.Clamp(Mathf.RoundToInt(corners[2].y + h * BagMargin), y0 + 1, shot.height);
                    if (_debug)
                    {
                        File.WriteAllBytes(Path.Combine(_out, "debug-screen.png"), shot.EncodeToPNG());
                        Debug.Log($"[OpenVCO] item capture: screen {Screen.width}x{Screen.height}, shot {shot.width}x{shot.height}, cell {corners[0]}..{corners[2]}, window {(_bag.Window != null ? _bag.Window.transform.position.ToString() : "none")}, scale {_cell.GetComponentInParent<Canvas>()?.scaleFactor}");
                        _debug = false;
                    }
                    var crop = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false);
                    crop.SetPixels(shot.GetPixels(x0, y0, x1 - x0, y1 - y0));
                    crop.Apply(false);
                    File.WriteAllBytes(path, crop.EncodeToPNG());
                    Destroy(crop);
                }
                finally { Destroy(shot); }
                _cell.Clear();
            }
            _doneBag[sig] = file;
            Note(row.Key, "bag", "ok", file);
        }

        void TraceWear(Row row, Look look, ActorFactory.ActorData data = null)
        {
            if (!_trace) return;
            string sig = look.Signature;
            if (data != null)
            {
                var parts = _wearParts[sig] = new List<string>();
                string model = look.Props[look.Slot].ToString(CultureInfo.InvariantCulture);
                foreach (var part in data.Parts)
                {
                    string source = (part.Part.Source ?? "").Replace('\\', '/');
                    if (Path.GetFileNameWithoutExtension(source) != model) continue;
                    for (int i = 0; i < part.Materials.Length; i++)
                    {
                        var texture = part.Materials[i].GetTexture("_BaseMap");
                        parts.Add(string.Join("\t", look.Slot, model, source, part.Part.Section,
                            Path.GetFileName(part.Part.ModelPath), i.ToString(CultureInfo.InvariantCulture),
                            texture != null ? texture.name : ""));
                    }
                }
            }
            if (_wearParts.TryGetValue(sig, out var matches))
                foreach (string part in matches) _wearLog.Append(row.Key).Append('\t').Append(look.Sex).Append('\t').Append(part).Append('\n');
        }

        IEnumerator Wear(Row row, Look look)
        {
            string picture = "wear-" + look.Sex;
            string sig = look.PictureKey;
            if (_doneWear.TryGetValue(sig, out string known))
            {
                TraceWear(row, look);
                Note(row.Key, picture, known == null ? "no-model" : "ok", known);
                yield break;
            }
            string file = "wear/" + Hash(_front ? sig + "|front" : sig) + ".png";
            string path = Path.Combine(_out, file);
            if (!_trace && File.Exists(path)) { _doneWear[sig] = file; Note(row.Key, picture, "ok", file); yield break; }
            var task = ActorFactory.Instance.GetAsync(look.Role, look.Props);
            while (!task.IsCompleted) yield return null;
            ActorFactory.ActorData data = task.Exception == null ? task.Result : null;
            if (data == null || !data.Drawable)
            {
                _doneWear[sig] = null;
                Note(row.Key, picture, "no-model " + (task.Exception?.GetBaseException().Message ?? ""), null);
                yield break;
            }
            // the worn item itself must be among the parts (a missing mesh would show the bare figure)
            int model = look.Props.TryGetValue(look.Slot, out int m) ? m : 0;
            bool found = model == 0 || data.Parts.Any(p => Path.GetFileNameWithoutExtension((p.Part.Source ?? "").Replace('\\', '/')) == model.ToString(CultureInfo.InvariantCulture));
            if (_trace && model != 0) TraceWear(row, look, data);
            GameObject go = null;
            try
            {
                go = ActorFactory.Instance.Instantiate(data, _stage);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.Euler(0, look.Yaw ?? (_front ? 0f : Yaw), 0);
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                if (go.TryGetComponent(out ActorAnimator anim))
                {
                    EntityView.PlayStanding(anim, look.Props.TryGetValue("ActionSet", out int set) ? set : 0);
                    if ((look.Clip != null || look.Time.HasValue) && !anim.ShowAt(look.Clip ?? anim.CurrentClip, look.Time ?? 0f))
                        throw new PoseException($"unknown clip \"{look.Clip}\"; this figure has: " + string.Join(", ", anim.ClipNames.OrderBy(c => c, StringComparer.Ordinal)));
                }
                else if (look.Clip != null || look.Time.HasValue) throw new PoseException("this figure has no clips");
            }
            catch (Exception e)
            {
                if (go != null) Destroy(go);
                _doneWear[sig] = null;
                if (e is PoseException)
                {
                    Debug.LogError($"[OpenVCO] item capture: {row.Key} {picture}: {e.Message}");
                    _badPose ??= row.Key + ": " + e.Message;
                }
                Note(row.Key, picture, (e is PoseException ? "error " : "no-model ") + e.Message, null);
                yield break;
            }
            // let the idle clip pose it and late attachments (weapon sockets) come on, as the character sheet does
            for (int i = 0; i < 4; i++) yield return null;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            bool shot = false;
            Exception error = null;
            // a figure can come out blank while its textures are still uploading (seen on the first one): wait and retry
            for (int attempt = 0; attempt < 3 && !shot && error == null; attempt++)
            {
                if (attempt > 0) for (int i = 0; i < 10; i++) yield return null;
                try { shot = Shoot(go, look.Slot == "Hat"); }
                catch (Exception e) { error = e; }
            }
            if (shot)
            {
                File.WriteAllBytes(path, _read.EncodeToPNG());
                _doneWear[sig] = file;
                Note(row.Key, picture, found ? "ok" : "ok-item-mesh-not-found", file);
            }
            else { _doneWear[sig] = null; Note(row.Key, picture, error != null ? "error " + error.Message : "blank", null); }
            Destroy(go);
        }

        int _crowd;

        /// <summary>
        /// Frame times with a crowd in the manifest's looks ("crowd=N", -itemCaptureCrowd N), written to crowd.tsv: as many
        /// figures in their 0.70 fallbacks, then in the looks as they are. For each: the longest and the total main-thread
        /// time of loading and building them, and the average and worst frame while they all stand in view.
        /// </summary>
        IEnumerator Crowd(List<Look> looks)
        {
            if (looks.Count == 0) yield break;
            var text = new StringBuilder("look\tfigures\tload s\tworst frame while loading ms\taverage frame ms\tworst frame ms\tmeshes in view\tmodels held\ttextures held\n");
            _cam.targetTexture = null;
            _cam.enabled = true;
            _cam.transform.SetPositionAndRotation(Origin + new Vector3(0, 9f, 22f), Quaternion.Euler(20f, 180f, 0));
            _cam.fieldOfView = 40f;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 80f;
            foreach (bool stock in new[] { true, false })
            {
                var crowd = new GameObject("crowd").transform;
                crowd.SetParent(_stage, false);
                ItemModels.ItemModelLibrary.SceneEntered();
                ItemModels.ItemModelLibrary.SceneReady(); // nothing of ours left from the pictures: a cold load
                for (int i = 0; i < 30; i++) yield return null;
                float began = Time.realtimeSinceStartup, worstLoad = 0f;
                var tasks = new List<System.Threading.Tasks.Task<ActorFactory.ActorData>>();
                var actionSets = new List<int>();
                for (int i = 0; i < _crowd; i++)
                {
                    var look = looks[i % looks.Count];
                    var props = new Dictionary<string, int>(look.Props);
                    if (stock)
                        foreach (string k in new[] { "BodyType", "Hat", "RightHand", "LeftHand" })
                            if (props.TryGetValue(k, out int id) && ItemModels.ItemModelIds.IsOurs(id)) { props[k] = ItemModels.ItemModelLibrary.Fallback(id); if (k == "BodyType") props["TexColor"] = 0; if (k == "Hat") props["CapColor"] = 0; }
                    tasks.Add(ActorFactory.Instance.GetAsync(look.Role, props));
                    actionSets.Add(look.Props.TryGetValue("ActionSet", out int set) ? set : 0);
                }
                var made = new bool[_crowd];
                for (int left = _crowd; left > 0;)
                {
                    for (int i = 0; i < _crowd; i++)
                    {
                        if (made[i] || !tasks[i].IsCompleted) continue;
                        made[i] = true; left--;
                        if (tasks[i].Exception != null || tasks[i].Result == null || !tasks[i].Result.Drawable) continue;
                        var go = ActorFactory.Instance.Instantiate(tasks[i].Result, crowd);
                        go.transform.localPosition = new Vector3((i % 10 - 4.5f) * 1.2f, 0, -(i / 10) * 1.5f);
                        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                        if (go.TryGetComponent(out ActorAnimator anim)) EntityView.PlayStanding(anim, actionSets[i]);
                    }
                    yield return null;
                    worstLoad = Mathf.Max(worstLoad, Time.unscaledDeltaTime);
                }
                float load = Time.realtimeSinceStartup - began, sum = 0f, worst = 0f;
                for (int i = 0; i < 60; i++) yield return null;
                const int frames = 300;
                for (int i = 0; i < frames; i++) { yield return null; sum += Time.unscaledDeltaTime; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
                text.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.00}\t{3:0.0}\t{4:0.00}\t{5:0.0}\t{6} of {7}\t{8}\t{9}\n", stock ? "0.70 fallbacks" : "as listed", _crowd, load, worstLoad * 1000f, sum / frames * 1000f, worst * 1000f,
                    crowd.GetComponentsInChildren<Renderer>().Count(r => r.isVisible), crowd.GetComponentsInChildren<Renderer>().Length,
                    ItemModels.ItemModelLibrary.Held, ItemModels.ItemModelLibrary.HeldTextures));
                ScreenCapture.CaptureScreenshot(Path.Combine(_out, stock ? "crowd-070.png" : "crowd.png"));
                for (int i = 0; i < 3; i++) yield return null;
                Destroy(crowd.gameObject);
            }
            ItemModels.ItemModelLibrary.SceneEntered();
            ItemModels.ItemModelLibrary.SceneReady();
            text.Append(string.Format(CultureInfo.InvariantCulture, "released\t\t\t\t\t\t\t{0}\t{1}\n", ItemModels.ItemModelLibrary.Held, ItemModels.ItemModelLibrary.HeldTextures));
            File.WriteAllText(Path.Combine(_out, "crowd.tsv"), text.ToString());
        }

        /// <summary>Picture size of a ship or creature (landscape, 4:3).</summary>
        public const int ModelWidth = 640, ModelHeight = 480;
        /// <summary>Three-quarter view of ships and creatures: turned this far from side-on, seen this far from above.</summary>
        const float ModelYaw = -35f, ModelPitch = 12f;
        RenderTexture _mrt;
        Texture2D _mread;

        /// <summary>
        /// A ship as the game builds it (<see cref="ShipFactory.Instantiate"/>, as the fleet window's ship picture: no seafoam,
        /// wake or particles) or a creature (<see cref="ActorFactory.GetAsync"/> with its idle clip, as the world shows it),
        /// from a fixed three-quarter view.
        /// </summary>
        IEnumerator Model(Row row)
        {
            string sig = row.ModelSignature;
            if (_doneWear.TryGetValue(sig, out string known)) { Note(row.Key, "model", known == null ? "no-model" : "ok", known); yield break; }
            string file = "model/" + Hash(sig) + ".png";
            string path = Path.Combine(_out, file);
            if (File.Exists(path)) { _doneWear[sig] = file; Note(row.Key, "model", "ok", file); yield break; }
            GameObject go = null;
            string why = "";
            if (row.ModelKind == "actor" || row.ModelKind == "prop")
            {
                var task = ActorFactory.Instance.GetAsync(row.Model, row.ModelProps);
                while (!task.IsCompleted) yield return null;
                var data = task.Exception == null ? task.Result : null;
                if (data != null && data.Drawable)
                {
                    try
                    {
                        go = ActorFactory.Instance.Instantiate(data, _stage);
                        if (go.TryGetComponent(out ActorAnimator anim)) anim.Play(true, "standing0", "wait0", "stand0");
                    }
                    catch (Exception e) { why = e.Message; if (go != null) Destroy(go); go = null; }
                }
                else why = task.Exception?.GetBaseException().Message ?? "not drawable";
            }
            else
            {
                Func<string, int?> prop = n => row.ModelProps.TryGetValue(n, out int v) ? v : (int?)null;
                while (!ShipFactory.Ready(row.Model, prop)) yield return null;
                try { go = ShipFactory.Instantiate(row.Model, prop, _stage, row.ModelKind == "seaship"); }
                catch (Exception e) { why = e.Message; }
                if (go != null)
                {
                    var info = go.GetComponent<ShipModel>();
                    if (info != null && info.Seafoam != null) info.Seafoam.enabled = false;
                    foreach (var trail in go.GetComponentsInChildren<TrailRenderer>(true)) trail.enabled = false;
                    foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
                }
                else if (why.Length == 0) why = "not built";
            }
            if (go == null) { _doneWear[sig] = null; Note(row.Key, "model", "no-model " + why, null); yield break; }
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0, ModelYaw, 0); // actors face +Z, towards the camera
            for (int i = 0; i < 4; i++) yield return null;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            if (_mrt == null)
            {
                _mrt = new RenderTexture(ModelWidth, ModelHeight, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8, name = "model capture" };
                _mread = new Texture2D(ModelWidth, ModelHeight, TextureFormat.RGB24, false);
            }
            bool shot = false;
            Exception error = null;
            for (int attempt = 0; attempt < 3 && !shot && error == null; attempt++)
            {
                if (attempt > 0) for (int i = 0; i < 10; i++) yield return null;
                try { shot = ShootModel(go); }
                catch (Exception e) { error = e; }
            }
            if (shot)
            {
                File.WriteAllBytes(path, _mread.EncodeToPNG());
                _doneWear[sig] = file;
                Note(row.Key, "model", "ok", file);
            }
            else { _doneWear[sig] = null; Note(row.Key, "model", error != null ? "error " + error.Message : "blank", null); }
            Destroy(go);
        }

        bool ShootModel(GameObject go)
        {
            // the drawn vertices (skinned meshes in their idle pose), measured along the camera's axes, as Frame does for figures
            var rot = _stage.rotation * Quaternion.Euler(ModelPitch, 180f, 0);
            Vector3 right = rot * Vector3.right, up = rot * Vector3.up, fwd = rot * Vector3.forward;
            bool any = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            void Add(Vector3 w)
            {
                var p = new Vector3(Vector3.Dot(w, right), Vector3.Dot(w, up), Vector3.Dot(w, fwd));
                if (!any) { min = max = p; any = true; } else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            }
            // Only vertices of triangles that draw something: the 0.70 flying creatures carry one zero-area triangle about 2 m
            // under the body (Killer Bee 3323501: 3205139.GM, bat 3323601: 332360101.GM, three vertices at one point), and
            // framing on it left the creature a speck that the drawn-pixel check reported as "blank".
            void AddDrawn(Vector3[] verts, int[] tris, Matrix4x4 mtx)
            {
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                    if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f) continue;
                    Add(mtx.MultiplyPoint3x4(a)); Add(mtx.MultiplyPoint3x4(b)); Add(mtx.MultiplyPoint3x4(c));
                }
            }
            var baked = new Mesh();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    smr.BakeMesh(baked, true);
                    AddDrawn(baked.vertices, smr.sharedMesh.triangles, smr.transform.localToWorldMatrix);
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    AddDrawn(mf.sharedMesh.vertices, mf.sharedMesh.triangles, r.transform.localToWorldMatrix);
                }
            }
            Destroy(baked);
            if (!any) return false;
            float vHalf = _cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * ModelWidth / ModelHeight);
            float halfW = (max.x - min.x) * 0.5f, halfH = (max.y - min.y) * 0.5f, halfD = (max.z - min.z) * 0.5f;
            float dist = Mathf.Max(halfH / Mathf.Tan(vHalf), halfW / Mathf.Tan(hHalf)) / (1f - 2f * Margin) + halfD;
            float radius = Mathf.Max(halfW, halfH, halfD);
            var mid = (min + max) * 0.5f;
            var centre = right * mid.x + up * mid.y + fwd * mid.z;
            _cam.transform.rotation = rot;
            _cam.transform.position = centre - fwd * dist;
            _cam.farClipPlane = dist + radius * 2f + 10f;
            _cam.targetTexture = _mrt;
            try
            {
                _cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = _mrt;
                _mread.ReadPixels(new Rect(0, 0, ModelWidth, ModelHeight), 0, 0);
                _mread.Apply(false);
                RenderTexture.active = prev;
            }
            finally { _cam.targetTexture = _rt; }
            var px = _mread.GetPixels32();
            Color32 bg = Backdrop;
            int drawn = 0;
            for (int i = 0; i < px.Length; i += 7)
                if (Mathf.Abs(px[i].r - bg.r) + Mathf.Abs(px[i].g - bg.g) + Mathf.Abs(px[i].b - bg.b) > 12 && ++drawn > 200) return true;
            return false;
        }

        /// <summary>Renders the framed figure into _read; false when nothing but the backdrop came out.</summary>
        bool Shoot(GameObject go, bool hat)
        {
            Frame(go, hat);
            _cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _read.Apply(false);
            RenderTexture.active = prev;
            var px = _read.GetPixels32();
            Color32 bg = Backdrop;
            int drawn = 0;
            for (int i = 0; i < px.Length; i += 7)
                if (Mathf.Abs(px[i].r - bg.r) + Mathf.Abs(px[i].g - bg.g) + Mathf.Abs(px[i].b - bg.b) > 12 && ++drawn > 200) return true;
            return false;
        }

        /// <summary>Turn of the figure: a three-quarter view from its right, so a weapon in the right hand faces the camera.</summary>
        const float Yaw = -28f;
        /// <summary>Free space around the figure, of the picture's height.</summary>
        const float Margin = 0.05f;
        /// <summary>Head-and-shoulders framing of hats: this part of the figure's height, from the top.</summary>
        const float HatPart = 0.30f;

        /// <summary>
        /// Fixed view (camera level with the figure, in front of it) at the distance that fits the
        /// drawn extent of the posed figure, worn and held items included, into the picture; hats frame the top
        /// <see cref="HatPart"/> of the figure only.
        /// </summary>
        void Frame(GameObject go, bool hat)
        {
            bool any = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            var toStage = _stage.worldToLocalMatrix;
            void Add(Vector3 world)
            {
                var p = toStage.MultiplyPoint3x4(world);
                if (!any) { min = max = p; any = true; }
                else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            }
            var baked = new Mesh();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    smr.BakeMesh(baked, true);
                    var mtx = smr.transform.localToWorldMatrix;
                    foreach (var v in baked.vertices) Add(mtx.MultiplyPoint3x4(v));
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    var mtx = r.transform.localToWorldMatrix;
                    foreach (var v in mf.sharedMesh.vertices) Add(mtx.MultiplyPoint3x4(v));
                }
            }
            Destroy(baked);
            if (!any) { min = new Vector3(-0.5f, 0, -0.5f); max = new Vector3(0.5f, 1.8f, 0.5f); }
            if (hat) min.y = Mathf.Max(min.y, max.y - (max.y - min.y) * HatPart);
            float tanV = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * ((float)WearWidth / WearHeight);
            float halfH = (max.y - min.y) * 0.5f / (1f - 2f * Margin);
            float halfW = (max.x - min.x) * 0.5f / (1f - 2f * Margin);
            float dist = Mathf.Max(halfH / tanV, halfW / tanH);
            var centre = new Vector3((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, 0f);
            // actors face +Z: the camera stands in front of the figure looking back along -Z, its distance measured from
            // the nearest drawn point (max.z)
            _cam.transform.position = _stage.TransformPoint(new Vector3(centre.x, centre.y, max.z + dist));
            _cam.transform.rotation = _stage.rotation * Quaternion.Euler(0, 180, 0);
            _cam.farClipPlane = dist + (max.z - min.z) + 10f;
        }
    }
}
