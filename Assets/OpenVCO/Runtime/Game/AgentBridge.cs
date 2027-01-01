using System;
using System.Globalization;
using System.IO;
using System.Text;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Net;
using OpenVCO.UI;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// QA automation for the player build, only with "-agentbridge" on the command line: a file drop in
    /// persistentDataPath/agent. A test driver writes one command line to cmd.txt; the bridge runs it on the main thread,
    /// deletes cmd.txt and writes reply.txt. It mostly observes (state, entities with their screen points, UI element
    /// rectangles), so the driver can play with real mouse and keyboard input on the window; a few commands act directly
    /// (say, interact, move) for set-up. Screen points are client-area pixels from the top-left.
    /// </summary>
    public sealed class AgentBridge : MonoBehaviour
    {
        // player: "-agentbridge"; Editor play mode: the file Temp/openvco-agent/bridge.on (OpenVCO.Editor.AgentPlayMode),
        // which Temp's cleanup on editor exit switches off again
        static readonly bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-agentbridge") >= 0
            || (Application.isEditor && File.Exists(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "bridge.on")));
        string _dir;
        float _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (!Enabled) return;
            var go = new GameObject("[OpenVCO AgentBridge]");
            DontDestroyOnLoad(go);
            go.AddComponent<AgentBridge>();
        }

        void Awake()
        {
            // "-agentdir <folder>": a drop folder of this player's own, so several test players (agents in parallel) do not
            // read each other's cmd.txt in the shared persistentDataPath
            var args = OpenVCO.Core.ClientArgs.All;
            int at = Array.IndexOf(args, "-agentdir");
            _dir = at >= 0 && at + 1 < args.Length ? args[at + 1] : Path.Combine(Application.persistentDataPath, "agent");
            Directory.CreateDirectory(_dir);
            Debug.Log("[OpenVCO] agent bridge at " + _dir);
        }

        readonly System.Collections.Generic.List<string> _log = new System.Collections.Generic.List<string>();
        GameClient _hooked;

        void Log(string s)
        {
            _log.Add(Time.unscaledTime.ToString("0", CultureInfo.InvariantCulture) + " " + s);
            if (_log.Count > 400) _log.RemoveAt(0);
        }

        // frame times for "fps" (unscaled, ms)
        readonly float[] _frames = new float[600];
        int _frameCount, _frameHead;

        void Update()
        {
            _frames[_frameHead] = Time.unscaledDeltaTime * 1000f;
            _frameHead = (_frameHead + 1) % _frames.Length;
            if (_frameCount < _frames.Length) _frameCount++;
            var cl = Client;
            if (cl != null && cl != _hooked)
            {
                _hooked = cl;
                cl.ChatReceived += l => Log("[chat " + l.Kind + "] " + l.Speaker + ": " + l.Text);
                cl.SystemMessageReceived += m => Log("[sys " + m.Kind + "] " + m.Text);
                cl.ScriptReceived += m => { if (m.Command == "MBox" || m.Command == "QBox" || m.Command == "ShowQBox" || m.Command == "SeaEvent" || m.Command == "3DCO" || m.Command == "3DCT" || m.Command == "MIRes" || m.Command.StartsWith("MakingItem", StringComparison.Ordinal)) Log("[script] " + m.Text.Replace('\n', ' ') + " (" + m.SecondObjectId + ")"); };
            }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.1f;
            string cmdPath = Path.Combine(_dir, "cmd.txt");
            if (!File.Exists(cmdPath)) return;
            string line;
            try { line = File.ReadAllText(cmdPath).Trim(); File.Delete(cmdPath); }
            catch (IOException) { return; }
            string reply;
            try { reply = Run(line); }
            catch (Exception e) { reply = "error " + e.Message; }
            File.WriteAllText(Path.Combine(_dir, "reply.tmp"), reply);
            File.Copy(Path.Combine(_dir, "reply.tmp"), Path.Combine(_dir, "reply.txt"), true);
        }

        static GameClient Client => NetSession.Instance != null ? NetSession.Instance.Client : null;

        static string F(float f) => f.ToString("0.0", CultureInfo.InvariantCulture);

        string Run(string line)
        {
            int sp = line.IndexOf(' ');
            string verb = sp < 0 ? line : line.Substring(0, sp);
            string rest = sp < 0 ? "" : line.Substring(sp + 1);
            var c = Client;
            switch (verb)
            {
                case "status": return Status(c);
                case "entities": return Entities(c, rest.Length > 0 ? float.Parse(rest, CultureInfo.InvariantCulture) : 60f);
                case "items": return Items(c, rest);
                case "ui": return UiFind(rest);
                case "covered": return Covered();
                case "audio":
                {
                    // audio: mixer state, listener, music and the level of the last second; audio rec <file.wav> / audio stop:
                    // the game's own mix to a WAV (AudioCapture), independent of Windows devices and the volume mixer;
                    // audio play <SExxxx>: one sound at the listener (checks)
                    var au = OpenVCO.Audio.VcoAudio.Ensure();
                    var cap = OpenVCO.Audio.AudioCapture.Instance;
                    string[] ap = rest.Split(new[] { ' ' }, 2);
                    switch (ap[0])
                    {
                        case "rec": return cap == null ? "no capture" : cap.Begin(ap.Length > 1 ? ap[1].Trim().Trim('"') : Path.Combine(_dir, "audio.wav"));
                        case "stop": return cap == null ? "no capture" : cap.End();
                        case "play": return au.Play(ap.Length > 1 ? ap[1].Trim() : "SE3018", OpenVCO.Audio.VcoAudio.ListenerPosition) != null ? "playing" : "not played";
                        case "film": // audio film 0|1: films with sound.wav beside the pictures
                            if (ap.Length > 1) _filmSound = ap[1].Trim() != "0";
                            return "films " + (_filmSound ? "with" : "without") + " sound";
                        case "dip": // audio dip 0|1: music steps back for a talk or not (checks)
                            if (ap.Length > 1) OpenVCO.Audio.VcoAudio.Dips = ap[1].Trim() != "0";
                            return "dip " + (OpenVCO.Audio.VcoAudio.Dips ? "on" : "off");
                        case "craft":
                        {
                            // audio craft <SKILL_x> <recipe>: the Compose window opened on that skill, then MakingItem as its OK
                            // button sends it, so the server's MakingItemTimer drives the work sound
                            string[] cp = ap.Length > 1 ? ap[1].Trim().Split(' ') : new string[0];
                            if (cp.Length < 2 || GameUi.Instance == null) return "usage: audio craft <SKILL_x> <recipe>";
                            GameUi.Instance.Panel<ComposePanel>().Open(cp[0]);
                            c?.Command("MakingItem " + cp[1]);
                            return "composing " + cp[1] + " with " + cp[0];
                        }
                        default: return au.Status();
                    }
                }
                case "log":
                {
                    int count = rest.Length > 0 ? int.Parse(rest, CultureInfo.InvariantCulture) : 30;
                    return string.Join("\n", _log.GetRange(Math.Max(0, _log.Count - count), Math.Min(count, _log.Count)));
                }
                case "ground":
                {
                    var p = rest.Split(' ');
                    float x = float.Parse(p[0], CultureInfo.InvariantCulture), z = float.Parse(p[1], CultureInfo.InvariantCulture);
                    var hit = Physics.Raycast(new Vector3(x, 500, z), Vector3.down, out var h, 1000f) ? h.point : new Vector3(x, 0, z);
                    return Screen(hit);
                }
                case "say": c?.Say(rest); return "ok";
                // chat <text>: through the HUD chat input as typed (the 0.70 shortcuts /g /m /d /c /h, the chosen channel)
                case "chat": return GameUi.Instance != null && GameUi.Instance.QaChat(rest) ? "sent" : "no hud";
                case "cmd": c?.Command(rest); return "ok";
                case "interact": c?.Interact(int.Parse(rest, CultureInfo.InvariantCulture)); return "ok";
                case "option": { var p = rest.Split(' '); c?.ChooseOption(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture)); return "ok"; }
                case "autofire":
                {
                    // autofire <id>|0: the Command Window "Turn on fire automatically" on that ship (0 = off)
                    int id = int.Parse(rest, CultureInfo.InvariantCulture);
                    WorldController.Instance?.SetAutoFire(id != 0, id);
                    return "autofire " + WorldController.AutoFire + " target " + WorldController.FireTarget;
                }
                case "autopath":
                {
                    // autopath <x> <z> | scene <id> [x z] | stop | (no args: status); NPCs: findnpc go <name>
                    var p = rest.Split(new[] { ' ' }, 2);
                    var ap = AutoPilot.Instance;
                    if (rest.Length == 0) return "seeking " + ap.Seeking + " " + ap.PathStatus;
                    if (p[0] == "stop") { ap.StopSeek(); return "stopped"; }
                    if (p[0] == "npc") return "the auto-track window is gone: findnpc go <name>";
                    if (p[0] == "scene")
                    {
                        var q = p[1].Split(' ');
                        int scene = int.Parse(q[0], CultureInfo.InvariantCulture);
                        bool ok = q.Length >= 3 ? ap.TravelTo(scene, float.Parse(q[1], CultureInfo.InvariantCulture), float.Parse(q[2], CultureInfo.InvariantCulture)) : ap.TravelTo(scene, null, null);
                        return ok ? "travelling " + ap.PathStatus : "refused " + ap.PathStatus;
                    }
                    var xz = rest.Split(' ');
                    return ap.SeekTo(float.Parse(xz[0], CultureInfo.InvariantCulture), float.Parse(xz[1], CultureInfo.InvariantCulture)) ? "seeking" : "refused";
                }
                // helm -1|0|1: the arrow keys at sea, held until the next word; sail 1|-1: one step of the sails
                case "helm": ShipKeys.Held = int.Parse(rest, CultureInfo.InvariantCulture); return "helm " + ShipKeys.Held + " aboard " + ShipKeys.Aboard;
                case "sailstep": (GameUi.Instance != null ? GameUi.Instance.Screen as HudScreen : null)?.SailStep(int.Parse(rest, CultureInfo.InvariantCulture)); return "ok";
                case "autonav":
                {
                    // autonav: state | ports [filter] | picker | select <name> | go <name> | map | mappick <name> | resume | cancel | primary | option 0|1
                    var an = AutoNavigator.Instance;
                    var p = rest.Split(new[] { ' ' }, 2);
                    string arg = p.Length > 1 ? p[1].Trim() : "";
                    var ui = GameUi.Instance;
                    switch (p[0])
                    {
                        case "":
                        case "state": return an.Describe();
                        case "ports":
                        {
                            var sb = new StringBuilder();
                            foreach (var port in an.Ports)
                            {
                                if (arg.Length > 0 && port.Name.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0) continue;
                                float d = an.Estimate(port, out float eta);
                                sb.Append(port.Name).Append('\t').Append(port.Region).Append('\t').Append(port.OceanScene).Append('\t').Append(port.DockScene)
                                  .Append('\t').Append(F(d)).Append('\t').Append(OpenVCO.Bots.Navigation.VoyagePilot.Eta(eta)).Append('\n');
                            }
                            return sb.ToString();
                        }
                        case "picker": an.Primary(); return "picker " + (ui != null && ui.Panel<AutoNavigatePanel>().IsOpen);
                        case "select": return ui != null && ui.Panel<AutoNavigatePanel>().Select(arg) ? "selected " + arg : "no port " + arg;
                        case "go":
                        {
                            var port = an.PortByName(arg);
                            if (port == null) return "no port " + arg;
                            return (an.SetCourse(port) ? "sailing " : "refused ") + an.Describe();
                        }
                        case "point":
                        {
                            // point <chart> <x> <z>: as a click on the sea chart
                            var q = arg.Split(' ');
                            return (an.SetPoint(int.Parse(q[0]), float.Parse(q[1], CultureInfo.InvariantCulture), float.Parse(q[2], CultureInfo.InvariantCulture)) ? "sailing " : "refused ") + an.Describe();
                        }
                        case "map":
                        {
                            // the picker's World Map button
                            if (ui == null) return "no ui";
                            ui.Panel<AutoNavigatePanel>().Show();
                            foreach (var w in UnityEngine.Object.FindObjectsByType<OpenVCO.UI.VcoWindow>())
                            {
                                if (w.WindowName != "autoNavigate" || !w.gameObject.activeInHierarchy) continue;
                                var b = w.Find("btnWorldMap")?.GetComponentInChildren<UnityEngine.UI.Button>();
                                if (b != null) { b.onClick.Invoke(); return "map picking " + ui.Panel<WorldMapPanel>().Picking; }
                            }
                            return "no picker";
                        }
                        case "mappick":
                        {
                            // a click on the world map's port mark (its pick button)
                            foreach (var b in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>())
                                if (b.isActiveAndEnabled && b.name == "hit" && b.transform.parent != null && b.transform.parent.GetComponentInChildren<UnityEngine.UI.Text>() is UnityEngine.UI.Text t
                                    && string.Equals(t.text, arg, StringComparison.OrdinalIgnoreCase))
                                { b.onClick.Invoke(); return "picked " + arg + "\n" + an.Describe(); }
                            return "no mark " + arg;
                        }
                        case "resume": an.Resume(); return an.Describe();
                        case "cancel": an.Cancel(); return an.Describe();
                        case "primary": an.Primary(); return an.Describe();
                        case "option":
                            Core.ClientConfig.Current.AutoNavigate = arg != "0";
                            Core.ClientConfig.Current.Save();
                            return "option " + Core.ClientConfig.Current.AutoNavigate;
                        default: return "unknown autonav " + p[0];
                    }
                }
                case "findnpc":
                {
                    // findnpc: state | list [filter] | picker | select <name> | gobutton | go <name> [walk] | mapnpc <name> | resume | cancel | primary | option 0|1
                    var fn = NpcFinderController.Instance;
                    var p = rest.Split(new[] { ' ' }, 2);
                    string arg = p.Length > 1 ? p[1].Trim() : "";
                    var ui = GameUi.Instance;
                    switch (p[0])
                    {
                        case "":
                        case "state": return fn.Describe();
                        case "list":
                        {
                            var sb = new StringBuilder();
                            foreach (var n in fn.Listings())
                            {
                                if (arg.Length > 0 && n.Name.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0 && n.Service.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0) continue;
                                sb.Append(OpenVCO.Bots.Navigation.NpcDirectory.Title(n.Group)).Append('\t').Append(n.Name).Append('\t').Append(n.Service).Append('\t').Append(n.Id)
                                  .Append('\t').Append(n.SceneName).Append('\t').Append(F(fn.DistanceTo(n))).Append(n.InJournal ? "\tjournal" : "").Append(n.QuestAvailable ? "\tquest:" + n.AvailableQuest : "").Append(n.QuestReady ? "\tready:" + n.ReadyQuest : "").Append('\n');
                            }
                            return sb.ToString();
                        }
                        case "picker": fn.Primary(); return "picker " + (ui != null && ui.Panel<FindNpcPanel>().IsOpen);
                        case "select": return ui != null && ui.Panel<FindNpcPanel>().Select(arg) ? "selected " + arg : "no npc " + arg;
                        case "gobutton": ui?.Panel<FindNpcPanel>().GoSelected(); return fn.Describe();
                        case "go":
                        {
                            bool walk = arg.EndsWith(" walk", StringComparison.Ordinal);
                            if (walk) arg = arg.Substring(0, arg.Length - 5);
                            var n = fn.ByName(arg);
                            if (n == null) return "no npc " + arg;
                            return (fn.Walk(n, walk ? false : (bool?)null) ? "walking " : "refused ") + fn.Describe();
                        }
                        case "mapnpc":
                        {
                            // a click on the scene map's NPC mark (its button)
                            foreach (var b in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>())
                            {
                                if (!b.isActiveAndEnabled || !b.name.StartsWith("npc", StringComparison.Ordinal)) continue;
                                int.TryParse(b.name.Substring(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out int npcId);
                                var who = c?.World.Find(npcId);
                                if (who == null || !string.Equals(who.Name, arg, StringComparison.OrdinalIgnoreCase)) continue;
                                b.onClick.Invoke();
                                return "clicked " + arg + "\n" + fn.Describe();
                            }
                            return "no mark " + arg;
                        }
                        case "resume": fn.Resume(); return fn.Describe();
                        case "cancel": fn.Cancel(); return fn.Describe();
                        case "primary": fn.Primary(); return fn.Describe();
                        case "option":
                            Core.ClientConfig.Current.FindNpc = arg != "0";
                            Core.ClientConfig.Current.Save();
                            return "option " + Core.ClientConfig.Current.FindNpc;
                        default: return "unknown findnpc " + p[0];
                    }
                }
                case "pilot":
                {
                    // pilot [state] | farm | sea | stop | pause | resume | toggle | routes | window | route new <name> | route stop <port> |
                    // route order <stop> <kind> <goods|questId> [amount] | route start | route select <i> | route journal
                    var cap = Captain.Instance;
                    var parts = rest.Split(new[] { ' ' }, 2);
                    string sub = parts[0], arg = parts.Length > 1 ? parts[1] : "";
                    var ui = GameUi.Instance;
                    switch (sub)
                    {
                        case "":
                        case "state": return cap.Describe();
                        case "farm": cap.StartFarm(); return cap.Describe();
                        case "sea": cap.StartSeaBattle(); return cap.Describe();
                        case "stop": cap.Stop(); return cap.Describe();
                        case "pause": cap.Pause(); return cap.Describe();
                        case "resume": cap.Resume(); return cap.Describe();
                        case "toggle": cap.TogglePause(); return cap.Describe();
                        case "window": ui?.Panel<AutopilotPanel>().Show(); if (arg.Length > 0) ui?.Panel<AutopilotPanel>().Tab(int.Parse(arg, CultureInfo.InvariantCulture)); return "shown";
                        case "routes": ui?.Panel<TradeRoutesPanel>().Show(); return "shown";
                        case "set":
                        {
                            // pilot set farm.Radius 50 | sea.Strategy Kite | pickup.SkipWhite true | profile.AutoRecover true
                            // | rule.Hp.Selected <item key> (a profile property by path)
                            var kv = arg.Split(' ');
                            if (kv.Length < 2 || cap.Profile == null) return "usage: pilot set farm.Radius 50";
                            string head = kv[0].Substring(0, Math.Max(0, kv[0].IndexOf('.'))).ToLowerInvariant();
                            object target = head switch
                            {
                                "farm" => cap.Profile.Farm,
                                "pickup" => cap.Profile.PickUp,
                                "profile" => cap.Profile,
                                "rule" => cap.Profile.Rule((OpenVCO.Bots.Autopilot.SupplyKind)Enum.Parse(typeof(OpenVCO.Bots.Autopilot.SupplyKind), kv[0].Split('.')[1], true)),
                                _ => cap.Profile.Sea,
                            };
                            if (head == "rule") kv[0] = kv[0].Substring(kv[0].IndexOf('.') + 1);
                            string prop = kv[0].Substring(kv[0].IndexOf('.') + 1);
                            var pi = target.GetType().GetProperty(prop);
                            if (pi == null) return "no property " + prop;
                            object v = pi.PropertyType.IsEnum ? Enum.Parse(pi.PropertyType, kv[1], true) : Convert.ChangeType(kv[1], pi.PropertyType, CultureInfo.InvariantCulture);
                            pi.SetValue(target, v);
                            cap.Touch();
                            return prop + " = " + pi.GetValue(target);
                        }
                        case "route":
                        {
                            var rp = ui?.Panel<TradeRoutesPanel>();
                            if (rp == null || cap.Profile == null) return "no ui";
                            var ra = arg.Split(new[] { ' ' }, 2);
                            string rv = ra[0], rr = ra.Length > 1 ? ra[1] : "";
                            rp.Show();
                            switch (rv)
                            {
                                case "new":
                                    cap.Profile.Routes.Add(new OpenVCO.Bots.Autopilot.TradeRoute { Name = rr.Length > 0 ? rr : "QA route" });
                                    rp.Select(cap.Profile.Routes.Count - 1);
                                    cap.Touch();
                                    return "route " + cap.Profile.Routes.Count;
                                case "select": rp.Select(int.Parse(rr, CultureInfo.InvariantCulture)); return "selected";
                                case "stop": return rp.QaAddStop(rr);
                                case "order":
                                {
                                    var o = rr.Split(' ');
                                    int amount = o.Length > 3 ? int.Parse(o[3], CultureInfo.InvariantCulture) : 0;
                                    return rp.QaOrder(int.Parse(o[0], CultureInfo.InvariantCulture), o[1], o[2].Replace('_', ' '), amount);
                                }
                                case "start": rp.QaStart(); return cap.Describe();
                                case "journal": return string.Join(" | ", cap.Pilot?.Route.Journal ?? new System.Collections.Generic.List<string>());
                                default: return "unknown route " + rv;
                            }
                        }
                        default: return "unknown pilot " + sub;
                    }
                }
                case "dialog":
                {
                    // dialog: the NPC menu's lines (options with their numbers); dialog <text>: choose that option
                    var panel = GameUi.Instance != null ? GameUi.Instance.Panel<NpcDialogPanel>() : null;
                    if (panel == null) return "no ui";
                    if (rest.Length > 0) return panel.ChooseByText(rest);
                    var d = panel.Current;
                    if (d == null) return "no dialogue";
                    var sb = new StringBuilder("npc " + d.ObjectId + "\n");
                    foreach (var e in d.Entries) sb.Append(e.Type == OpenVCO.Protocol.DialogueEntry.Text ? "  " : "[" + e.Number + "] ").Append(e.Text).Append('\n');
                    return sb.ToString();
                }
                case "setting":
                {
                    // setting <field> <value>: a client setting for this run only (never saved), then the open conversation again
                    var words = rest.Split(' ');
                    var field = typeof(OpenVCO.Core.ClientConfig).GetField(words[0]);
                    if (field == null || words.Length < 2) return "no setting " + words[0];
                    OpenVCO.Core.ClientConfig.Current.ForRun(words[0], Convert.ChangeType(words[1], field.FieldType, CultureInfo.InvariantCulture));
                    var install = OpenVCO.Rendering.VcoAssets.Instance.Locator;
                    if (words[0] == nameof(OpenVCO.Core.ClientConfig.OldAction) && install.HasNewActionSet) install.NewActions = OpenVCO.Core.ClientConfig.Current.OldAction == 0; // as the Control Panel does
                    GameUi.Instance?.Panel<NpcDialogPanel>().Switch();
                    return words[0] + " " + field.GetValue(OpenVCO.Core.ClientConfig.Current);
                }
                case "talkkey": return GameUi.Instance != null ? GameUi.Instance.Panel<NpcDialogPanel>().Press(rest) : "no ui"; // talkkey <1..9|up|down|enter|back|pageup|pagedown|rows>
                case "uikey":
                {
                    // uikey <up|down|left|right|enter|pageup|pagedown>: a key for the open window of ship's timber
                    if (GameUi.Instance != null)
                        foreach (var p in GameUi.Instance.Panels) if (p.IsOpen && p.HasArrows && p.KeyIn(rest)) return p.GetType().Name;
                    return "not used";
                }
                case "anim":
                {
                    var v = WorldController.Instance != null ? WorldController.Instance.ViewOf(int.Parse(rest, CultureInfo.InvariantCulture)) : null;
                    return v == null ? "no view" : v.Animator == null ? "no animator" : v.Animator.Describe();
                }
                case "review":
                    // review <id>: rebuild an entity's view as if it had just come into view (corpses: lying at once)
                    return WorldController.Instance != null && WorldController.Instance.RecreateView(int.Parse(rest, CultureInfo.InvariantCulture)) ? "ok" : "no entity";
                case "worldclick":
                {
                    // worldclick <x> <y>: a select click at that client pixel through the world picking (as the mouse)
                    var p = rest.Split(' ');
                    return WorldController.Instance != null ? WorldController.Instance.ClickAtScreen(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture)) : "no world";
                }
                case "cursorat":
                {
                    // cursorat <x> <y> [png]: the cursor state over the object at that client pixel, without moving the real
                    // mouse; with a png path, the frame with that cursor drawn at the pixel (hotspot top-left, as the 0.70 client)
                    var p = rest.Split(new[] { ' ' }, 3);
                    float x = float.Parse(p[0], CultureInfo.InvariantCulture), y = float.Parse(p[1], CultureInfo.InvariantCulture);
                    var cam = Camera.main;
                    if (cam == null) return "no camera";
                    OpenVCO.World.EntityView hit = null;
                    float best = float.MaxValue;
                    foreach (var h in Physics.RaycastAll(cam.ScreenPointToRay(new Vector2(x, UnityEngine.Screen.height - y)), 4000f))
                    {
                        var v = h.collider.GetComponentInParent<OpenVCO.World.EntityView>();
                        if (v != null && v.Entity != null && h.distance < best) { best = h.distance; hit = v; }
                    }
                    if (hit == null) return "nothing";
                    int state = OpenVCO.UI.VcoCursor.StateOver(hit);
                    if (p.Length > 2) StartCoroutine(ShotWithCursor(p[2].Trim().Trim('"'), state, Mathf.RoundToInt(x), Mathf.RoundToInt(y)));
                    return "entity " + hit.Entity.Id + " " + hit.Entity.Name + " select " + hit.Entity.Int("SelectState", -1) + " cursor " + state;
                }
                case "pickat":
                {
                    // pickat <x> <y>: what the world pick hovers at that client pixel (entity, SelectState, door pick route)
                    var p = rest.Split(' ');
                    return WorldController.Instance != null ? WorldController.Instance.PickAtScreen(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture)) : "no world";
                }
                case "mineaim":
                {
                    // mineaim: the aimed mine placement's state; mineaim <x> <y>: aim at that client pixel (top-left origin) as
                    // the mouse would (World/Sea/MineAim)
                    var aim = OpenVCO.World.MineAim.Instance;
                    if (aim == null) return "no mine aim";
                    if (rest.Length > 0)
                    {
                        var p = rest.Split(' ');
                        aim.AimAtScreen(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture));
                    }
                    return aim.Describe();
                }
                case "mousebtn":
                {
                    // mousebtn <x> <y> <left|right> <down|up>: a real pointer state through the Input System (client pixels,
                    // top-left origin), as the hardware mouse sends it - the world's press/release handling sees it
                    var p = rest.Split(' ');
                    var m = UnityEngine.InputSystem.Mouse.current;
                    if (m == null || p.Length < 4) return "usage: mousebtn x y left|right down|up";
                    var state = new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), UnityEngine.Screen.height - float.Parse(p[1], CultureInfo.InvariantCulture)) };
                    if (p[3] == "down") state = state.WithButton(p[2] == "right" ? UnityEngine.InputSystem.LowLevel.MouseButton.Right : UnityEngine.InputSystem.LowLevel.MouseButton.Left, true);
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(m, state);
                    return "mouse " + p[2] + " " + p[3] + " at " + state.position;
                }
                case "mousedrag":
                {
                    // mousedrag x0 y0 x1 y1 left|right [frames]: a real drag through the Input System, with the movement of every
                    // frame (the camera turns by the mouse's delta, which mousebtn does not carry)
                    var p = rest.Split(' ');
                    if (UnityEngine.InputSystem.Mouse.current == null || p.Length < 5) return "usage: mousedrag x0 y0 x1 y1 left|right [frames]";
                    float V(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                    StartCoroutine(MouseDrag(new Vector2(V(0), UnityEngine.Screen.height - V(1)), new Vector2(V(2), UnityEngine.Screen.height - V(3)), p[4] == "right", p.Length > 5 ? int.Parse(p[5], CultureInfo.InvariantCulture) : 20));
                    return "dragging";
                }
                case "wheel":
                {
                    // wheel x y <notches>: real wheel notches through the Input System with the pointer there, one a frame (with
                    // "inputkey LeftShift down" before it: the tilt)
                    var p = rest.Split(' ');
                    if (UnityEngine.InputSystem.Mouse.current == null || p.Length < 3) return "usage: wheel x y notches";
                    StartCoroutine(MouseWheel(new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), UnityEngine.Screen.height - float.Parse(p[1], CultureInfo.InvariantCulture)), int.Parse(p[2], CultureInfo.InvariantCulture)));
                    return "turning";
                }
                case "inputkey":
                {
                    // inputkey <Key> down|up: a real keyboard state through the Input System (e.g. inputkey F10 down)
                    var p = rest.Split(' ');
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb == null || p.Length < 2 || !Enum.TryParse(p[0], true, out UnityEngine.InputSystem.Key key)) return "usage: inputkey <Key> down|up";
                    var state = p[1] == "down" ? new UnityEngine.InputSystem.LowLevel.KeyboardState(key) : new UnityEngine.InputSystem.LowLevel.KeyboardState();
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb, state);
                    return "key " + key + " " + p[1];
                }
                case "mineclick":
                {
                    // mineclick: the select click of the aiming mode (lays the mine at the aimed point when within reach)
                    var aim = OpenVCO.World.MineAim.Instance;
                    if (aim == null) return "no mine aim";
                    if (aim.Active && aim.Confirm() && OpenVCO.Game.WorldController.ClickSwitch != null) OpenVCO.Game.WorldController.EndClickSwitch();
                    return aim.Describe();
                }
                case "sailclick":
                {
                    // sailclick <x> <y>: a move click at sea at that client pixel (the anchor marker included); "sailclick" alone: marker state
                    var w = WorldController.Instance;
                    if (w == null) return "no world";
                    if (rest.Length == 0) return "marker " + w.MoveMarkerShown;
                    var p = rest.Split(' ');
                    return w.SailClickAtScreen(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture));
                }
                case "move": { var p = rest.Split(' '); c?.MoveTo(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture)); return "ok"; }
                case "harvest":
                {
                    // harvest [list | start <node id|name> | stop | state]: the Harvest picker / loop (QA)
                    var hp = rest.Split(new[] { ' ' }, 2);
                    var ui2 = GameUi.Instance;
                    switch (hp[0])
                    {
                        case "list": return string.Join("\n", System.Linq.Enumerable.Select(AutoPilot.Instance.Atlas.Nodes, n => n.Id + "  " + n.Name + "  " + n.Scene + "  " + n.Skill));
                        case "start":
                            ui2?.Panel<HarvestPanel>().Show();
                            if (hp.Length < 2 || ui2 == null || !ui2.Panel<HarvestPanel>().Select(hp[1])) return "no node " + (hp.Length > 1 ? hp[1] : "");
                            ui2.Panel<HarvestPanel>().StartSelected();
                            return Captain.Instance.Describe();
                        case "stop": Captain.Instance.Stop("Harvest stopped"); return Captain.Instance.Describe();
                        default: return Captain.Instance.Describe();
                    }
                }
                case "drag":
                {
                    // drag x0 y0 x1 y1 [left|right]: a synthetic UI drag (screen pixels, top-left origin) through the event
                    // system, so window moving is checked without taking the user's real mouse
                    var p = rest.Split(' ');
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    if (es == null || p.Length < 4) return "drag x0 y0 x1 y1 [left|right]";
                    float H = UnityEngine.Screen.height;
                    var from = new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), H - float.Parse(p[1], CultureInfo.InvariantCulture));
                    var to = new Vector2(float.Parse(p[2], CultureInfo.InvariantCulture), H - float.Parse(p[3], CultureInfo.InvariantCulture));
                    var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = from, pressPosition = from,
                        button = p.Length > 4 && p[4] == "right" ? UnityEngine.EventSystems.PointerEventData.InputButton.Right : UnityEngine.EventSystems.PointerEventData.InputButton.Left };
                    var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                    es.RaycastAll(ped, hits);
                    if (hits.Count == 0) return "nothing under " + p[0] + " " + p[1];
                    ped.pointerCurrentRaycast = ped.pointerPressRaycast = hits[0];
                    var target = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IBeginDragHandler>(hits[0].gameObject);
                    if (target == null) return "no drag handler under " + NodePath(hits[0].gameObject.transform);
                    var rt = target.transform as RectTransform;
                    string before = rt != null ? F(rt.position.x) + " " + F(rt.position.y) : "-";
                    UnityEngine.EventSystems.ExecuteEvents.Execute(target, ped, UnityEngine.EventSystems.ExecuteEvents.beginDragHandler);
                    for (int i = 1; i <= 10; i++)
                    {
                        var at = Vector2.Lerp(from, to, i / 10f);
                        ped.delta = at - ped.position;
                        ped.position = at;
                        UnityEngine.EventSystems.ExecuteEvents.Execute(target, ped, UnityEngine.EventSystems.ExecuteEvents.dragHandler);
                    }
                    // the release as the event system delivers it: the drop on what is under the end point (nothing over the
                    // 3D world), and the end of the drag with that raycast (an icon dragged onto another cell or off the bar)
                    var endHits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                    es.RaycastAll(ped, endHits);
                    ped.pointerCurrentRaycast = endHits.Count > 0 ? endHits[0] : default;
                    if (endHits.Count > 0) UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(endHits[0].gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.dropHandler);
                    UnityEngine.EventSystems.ExecuteEvents.Execute(target, ped, UnityEngine.EventSystems.ExecuteEvents.endDragHandler);
                    return "dragged " + NodePath(target.transform) + " from " + before + " to " + (rt != null ? F(rt.position.x) + " " + F(rt.position.y) : "-");
                }
                case "leftclick":
                case "rightclick":
                case "scroll":
                {
                    // leftclick/rightclick x y: dispatch to the top UI hit, including buttons inside the map.
                    // scroll x y [up|down]: one synthetic mouse-wheel step at that client pixel (top-left origin) through the
                    // event system, e.g. the big map's wheel zoom
                    var p = rest.Split(' ');
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    if (es == null || p.Length < 2) return verb == "scroll" ? "scroll x y [up|down]" : verb + " x y";
                    var at = new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), UnityEngine.Screen.height - float.Parse(p[1], CultureInfo.InvariantCulture));
                    var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = at, scrollDelta = new Vector2(0, p.Length > 2 && p[2] == "down" ? -1f : 1f) };
                    var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                    es.RaycastAll(ped, hits);
                    if (hits.Count == 0) return "nothing under " + p[0] + " " + p[1];
                    ped.pointerCurrentRaycast = hits[0];
                    if (verb != "scroll")
                    {
                        ped.button = verb == "rightclick" ? UnityEngine.EventSystems.PointerEventData.InputButton.Right
                            : UnityEngine.EventSystems.PointerEventData.InputButton.Left;
                        ped.eligibleForClick = true;
                        ped.pressPosition = at;
                        ItemSlot.PressedNow();
                        var clicked = UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                        return clicked != null ? verb + " " + NodePath(clicked.transform) : "no click handler under " + NodePath(hits[0].gameObject.transform);
                    }
                    var target = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IScrollHandler>(hits[0].gameObject);
                    if (target == null) return "no scroll handler under " + NodePath(hits[0].gameObject.transform);
                    UnityEngine.EventSystems.ExecuteEvents.Execute(target, ped, UnityEngine.EventSystems.ExecuteEvents.scrollHandler);
                    return "scrolled " + NodePath(target.transform);
                }
                case "mouse":
                {
                    var m = UnityEngine.InputSystem.Mouse.current;
                    var pos = m != null ? m.position.ReadValue() : Vector2.zero;
                    var sb = new StringBuilder("mouse " + F(pos.x) + " " + F(UnityEngine.Screen.height - pos.y) + " overUi " + VcoUi.PointerOverUi + " focus " + Application.isFocused + "\n");
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    if (es != null)
                    {
                        var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = pos };
                        var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                        es.RaycastAll(ped, hits);
                        foreach (var hit in hits) sb.Append("ui ").Append(NodePath(hit.gameObject.transform)).Append('\n');
                        sb.Append("selected ").Append(es.currentSelectedGameObject != null ? NodePath(es.currentSelectedGameObject.transform) : "-").Append('\n');
                    }
                    var cam = Camera.main;
                    if (cam != null)
                        foreach (var h in Physics.RaycastAll(cam.ScreenPointToRay(pos), 4000f))
                            sb.Append(h.collider.name).Append(" @").Append(F(h.distance)).Append(' ').Append(h.collider.GetComponentInParent<OpenVCO.World.EntityView>() != null ? "entity" : "").Append('\n');
                    return sb.ToString();
                }
                case "colliders":
                {
                    var v = WorldController.Instance != null ? WorldController.Instance.ViewOf(int.Parse(rest, CultureInfo.InvariantCulture)) : null;
                    if (v == null) return "no view";
                    var sb = new StringBuilder("view " + v.name + " layer " + v.gameObject.layer + " active " + v.gameObject.activeInHierarchy + "\n");
                    foreach (var col in v.GetComponentsInChildren<Collider>(true))
                        sb.Append(col.GetType().Name).Append(" on ").Append(col.name).Append(" enabled ").Append(col.enabled).Append(" active ").Append(col.gameObject.activeInHierarchy)
                          .Append(" trigger ").Append(col.isTrigger).Append(" layer ").Append(col.gameObject.layer).Append(" bounds ").Append(col.bounds.center).Append(' ').Append(col.bounds.size).Append('\n');
                    foreach (var r in v.GetComponentsInChildren<Renderer>(true))
                        sb.Append("renderer ").Append(r.name).Append(" enabled ").Append(r.enabled).Append(" active ").Append(r.gameObject.activeInHierarchy).Append(" bounds ").Append(r.bounds.center).Append(' ').Append(r.bounds.size).Append('\n');
                    return sb.ToString();
                }
                case "detail":
                {
                    // detail 0|1: the scene materials' GM layer-2 detail (diagnosis of the terrain detail path)
                    float on = rest.Trim() == "0" ? 0f : 1f;
                    int n = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                        foreach (var m in r.sharedMaterials)
                            if (m != null && m.HasProperty("_UseDetail") && m.GetTexture("_DetailMap") != null) { m.SetFloat("_UseDetail", on); n++; }
                    return "detail " + on + " on " + n + " materials";
                }
                case "splash":
                {
                    // splash <bandAlpha> <sprayRate>: the bow / side splash fit
                    var p = rest.Split(' ');
                    if (p.Length > 0 && p[0].Length > 0) OpenVCO.World.ShipView.FoamMax = float.Parse(p[0], CultureInfo.InvariantCulture);
                    if (p.Length > 1) OpenVCO.World.ShipView.SprayRate = float.Parse(p[1], CultureInfo.InvariantCulture);
                    return "splash band " + F(OpenVCO.World.ShipView.FoamMax) + " spray rate " + F(OpenVCO.World.ShipView.SprayRate);
                }
                case "portfit":
                {
                    // portfit <gain> <reflection>: the harbour water fit (WeatherProfile, ports only)
                    var p = rest.Split(' ');
                    OpenVCO.World.WeatherProfile.PortGain = float.Parse(p[0], CultureInfo.InvariantCulture);
                    if (p.Length > 1) OpenVCO.World.WeatherProfile.PortReflection = float.Parse(p[1], CultureInfo.InvariantCulture);
                    if (p.Length > 2) OpenVCO.World.WeatherProfile.PortGreen = float.Parse(p[2], CultureInfo.InvariantCulture);
                    if (p.Length > 3) OpenVCO.World.Ocean.PortSky = float.Parse(p[3], CultureInfo.InvariantCulture);
                    if (p.Length > 4) OpenVCO.World.WeatherProfile.PortNight = float.Parse(p[4], CultureInfo.InvariantCulture);
                    OpenVCO.World.SceneEnvironment.Instance?.Refresh();
                    return "port gain " + F(OpenVCO.World.WeatherProfile.PortGain) + " reflection " + F(OpenVCO.World.WeatherProfile.PortReflection);
                }
                case "interiorcam":
                {
                    // interiorcam <distance>: the interior follow distance (live fit)
                    if (rest.Length > 0) WorldController.InteriorDistance = float.Parse(rest, CultureInfo.InvariantCulture);
                    var oc2 = UnityEngine.Object.FindAnyObjectByType<OpenVCO.CameraRig.OrbitCamera>();
                    if (oc2 != null && oc2.InteriorView) { oc2.MaxDistance = oc2.Distance = WorldController.InteriorDistance; }
                    return "interior distance " + F(WorldController.InteriorDistance);
                }
                case "campatch":
                {
                    // campatch <radius>: the camera collision sphere (live fit in interiors)
                    if (rest.Length > 0) OpenVCO.CameraRig.CameraPatches.Radius = float.Parse(rest, CultureInfo.InvariantCulture);
                    return "camera patch radius " + F(OpenVCO.CameraRig.CameraPatches.Radius) + " patches " + OpenVCO.CameraRig.CameraPatches.Count;
                }
                case "doorfx":
                {
                    // doorfx <gain> <lumAlpha>: the door effect bands' additive gain (live fit against the church capture)
                    var p = rest.Split(' ');
                    int n = OpenVCO.World.ObjectEffects.Retune(float.Parse(p[0], CultureInfo.InvariantCulture), p.Length > 1 ? float.Parse(p[1], CultureInfo.InvariantCulture) : 0f);
                    return "door bands " + n;
                }
                case "feetorbit":
                    OpenVCO.CameraRig.OrbitCamera.FeetOrbit = rest.Trim() != "0";
                    return "feet orbit " + OpenVCO.CameraRig.OrbitCamera.FeetOrbit;
                case "sealevel":
                {
                    // sealevel <m>: the port sea level (live fit against the original captures)
                    if (rest.Length > 0)
                    {
                        OpenVCO.World.SceneEnvironment.PortSeaLevel = float.Parse(rest, CultureInfo.InvariantCulture);
                        OpenVCO.World.SceneEnvironment.Instance?.ReapplySeaLevel();
                    }
                    return "sea level " + F(OpenVCO.World.OceanWaves.SeaLevel) + " port " + F(OpenVCO.World.SceneEnvironment.PortSeaLevel);
                }
                case "envscale":
                {
                    // envscale fog|seafog <scale>: the weather files' exponential fog densities
                    var p = rest.Split(' ');
                    float v = float.Parse(p[1], CultureInfo.InvariantCulture);
                    if (p[0] == "fog") OpenVCO.World.SceneEnvironment.FogScale = v; else OpenVCO.World.SceneEnvironment.SeaFogScale = v;
                    OpenVCO.World.SceneEnvironment.Instance?.Refresh();
                    return p[0] + " " + F(v);
                }
                case "ray":
                {
                    // ray <x> <y>: everything under that client pixel (colliders), nearest first
                    var p = rest.Split(' ');
                    var cam = Camera.main;
                    if (cam == null) return "no camera";
                    var r = cam.ScreenPointToRay(new Vector3(float.Parse(p[0], CultureInfo.InvariantCulture), UnityEngine.Screen.height - float.Parse(p[1], CultureInfo.InvariantCulture), 0));
                    var hits = Physics.RaycastAll(r, 5000f);
                    Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                    var sb = new StringBuilder("ray " + r.origin + " " + r.direction + "\n");
                    float t = Mathf.Abs(r.direction.y) > 1e-4f ? (OpenVCO.World.OceanWaves.SeaLevel - r.origin.y) / r.direction.y : -1f;
                    if (t > 0) sb.Append("sea plane at ").Append(r.GetPoint(t)).Append(" distance ").Append(F(t)).Append('\n');
                    foreach (var h in hits) sb.Append(h.collider.name).Append(' ').Append(h.point).Append(" d ").Append(F(h.distance)).Append('\n');
                    return sb.ToString();
                }
                case "height":
                {
                    var p = rest.Split(' ');
                    float x = float.Parse(p[0], CultureInfo.InvariantCulture), z = float.Parse(p[1], CultureInfo.InvariantCulture);
                    var sb = new StringBuilder("sea " + F(OpenVCO.World.OceanWaves.SeaLevel) + "\n");
                    foreach (var h in Physics.RaycastAll(new Vector3(x, 1000, z), Vector3.down, 3000f))
                        sb.Append(h.collider.name).Append(' ').Append(F(h.point.y)).Append('\n');
                    return sb.ToString();
                }
                case "models":
                {
                    var sb = new StringBuilder();
                    foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                        if (r.name.IndexOf(rest, StringComparison.OrdinalIgnoreCase) >= 0)
                            sb.Append(r.name).Append(" enabled ").Append(r.enabled).Append(" bounds ").Append(r.bounds.min).Append(' ').Append(r.bounds.max)
                              .Append(" mat ").Append(r.sharedMaterial != null ? r.sharedMaterial.shader.name + " q" + r.sharedMaterial.renderQueue : "-").Append('\n');
                    return sb.ToString();
                }
                case "toggle":
                {
                    int n = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                        if (r.name.IndexOf(rest, StringComparison.OrdinalIgnoreCase) >= 0) { r.enabled = !r.enabled; n++; }
                    return "toggled " + n;
                }
                case "water":
                {
                    // water <0|1|2>: Water quality Original / Enhanced / Enhanced High (saved like the Control Panel's Yes)
                    if (rest.Trim().Length > 0)
                    {
                        OpenVCO.World.WaterQuality.Set(int.Parse(rest.Trim(), CultureInfo.InvariantCulture));
                        Core.ClientConfig.Current.Save();
                        OpenVCO.World.DisplayOptions.Apply();
                    }
                    return "water " + OpenVCO.World.WaterQuality.Name + " enhancedWaves " + OpenVCO.World.OceanWaves.Enhanced + " count " + OpenVCO.World.OceanWaves.EnhancedCount
                        + " reflectionRenders " + OpenVCO.World.PlanarReflection.Renders + " shore " + OpenVCO.World.ShoreField.Info;
                }
                case "refl":
                {
                    // refl 0|1 [flip 0|1]: planar reflection on/off, projection flip (QA)
                    var p = rest.Split(' ');
                    if (p.Length > 0 && p[0].Length > 0) OpenVCO.World.PlanarReflection.Allowed = p[0] != "0";
                    if (p.Length > 1) OpenVCO.World.PlanarReflection.FlipProjection = p[1] != "0";
                    return "reflection " + OpenVCO.World.PlanarReflection.Allowed + " flip " + OpenVCO.World.PlanarReflection.FlipProjection;
                }
                case "crowd":
                {
                    // crowd <n> [body,body...] [colours]: n dressed figures in rows before the player, on the ground, with real
                    // shadows and the scene's light, to measure with "fps"; crowd 0 removes them; crowd alone: how it went
                    var p = rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 0) return _crowdNote + " | ours: " + ItemModels.ItemModelLibrary.Held + " models, " + ItemModels.ItemModelLibrary.HeldTextures + " textures, " + F(ItemModels.ItemModelLibrary.TextureBytes / 1e6f) + " MB";
                    if (_crowd != null) Destroy(_crowd);
                    _crowd = null;
                    int n = int.Parse(p[0], CultureInfo.InvariantCulture);
                    if (n == 0) return _crowdNote = "no crowd";
                    if (Camera.main == null) return "no camera";
                    StartCoroutine(Crowd(n, p.Length > 1 ? Array.ConvertAll(p[1].Split(','), x => int.Parse(x, CultureInfo.InvariantCulture)) : new[] { 3401001, 3401002 }, p.Length > 2 ? int.Parse(p[2], CultureInfo.InvariantCulture) : 1, Camera.main.transform));
                    return _crowdNote = "loading";
                }
                case "creatures":
                {
                    // creatures [curve|head 0|1]: the curves between the keys and the turns of the head of animals and monsters
                    // on or off, to compare looks and cost ("fps"); alone: how many are drawn and what the nearest one plays
                    var p = rest.Split(' ');
                    if (p.Length > 1 && p[0] == "curve") OpenVCO.World.ActorAnimator.Curves = p[1] != "0";
                    if (p.Length > 1 && p[0] == "head") OpenVCO.World.CreatureIdle.HeadTurns = p[1] != "0";
                    var drawn = Array.FindAll(UnityEngine.Object.FindObjectsByType<OpenVCO.World.ActorAnimator>(FindObjectsSortMode.None), a => a.Curve);
                    OpenVCO.World.ActorAnimator near = null;
                    foreach (var a in drawn)
                        if (Camera.main != null && (near == null || (a.transform.position - Camera.main.transform.position).sqrMagnitude < (near.transform.position - Camera.main.transform.position).sqrMagnitude)) near = a;
                    return drawn.Length + " creatures, curve " + OpenVCO.World.ActorAnimator.Curves + ", head " + OpenVCO.World.CreatureIdle.HeadTurns + (near != null ? " | nearest: " + near.Describe() : "");
                }
                case "packanimal":
                {
                    // packanimal: whose pack animals are here and how they walk; "packanimal clip <name>": the player's own plays
                    // that clip of its rig ("clip" alone: back to its walk)
                    var pack = OpenVCO.World.PackAnimals.Instance;
                    if (!pack) return "none";
                    if (rest.StartsWith("clip")) return pack.All.TryGetValue(OpenVCO.Protocol.ProtocolConstants.SelfObjectId, out var mine) && mine.View ? mine.View.Force(rest.Substring(4).Trim()) : "no animal of one's own drawn";
                    if (rest.StartsWith("look") || rest.StartsWith("crowd")) return pack.Pretend(rest.Trim());
                    return pack.Describe() + "\nways last frame " + OpenVCO.World.PackAnimalView.Cost.ToString("0.000", CultureInfo.InvariantCulture) + " ms";
                }
                case "fps":
                {
                    // fps [n]: frame-time statistics over the last n frames (default 300)
                    int n = Math.Min(_frameCount, rest.Trim().Length > 0 ? int.Parse(rest.Trim(), CultureInfo.InvariantCulture) : 300);
                    if (n <= 0) return "no frames";
                    var a = new float[n];
                    for (int k = 0; k < n; k++) a[k] = _frames[(_frameHead - 1 - k + _frames.Length * 2) % _frames.Length];
                    Array.Sort(a);
                    float sum = 0; foreach (float f in a) sum += f;
                    return "frames " + n + " mean " + F(sum / n) + " ms (" + F(1000f * n / sum) + " fps) median " + F(a[n / 2]) + " p95 " + F(a[(int)(n * 0.95f)]) + " max " + F(a[n - 1])
                        + " screen " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height + " vsync " + QualitySettings.vSyncCount + " target " + Application.targetFrameRate;
                }
                case "res":
                {
                    // res <w> <h>: windowed resolution
                    var p = rest.Split(' ');
                    UnityEngine.Screen.SetResolution(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture), FullScreenMode.Windowed);
                    return "res " + p[0] + "x" + p[1];
                }
                case "flow":
                {
                    // flow [create | pick <archetype>]: the login flow's state; "create" opens character creation, "pick" chooses an archetype there
                    var gf = GameFlow.Instance;
                    if (gf == null) return "none";
                    var fp = rest.Trim().Split(' ');
                    if (fp[0] == "create") gf.BeginCreate();
                    else if (fp[0] == "pick" && fp.Length > 1)
                    {
                        if (!(GameUi.Instance?.Screen is CharCreateScreen ccs)) return "not on the creation screen";
                        ccs.QaPick(int.Parse(fp[1], CultureInfo.InvariantCulture));
                    }
                    return gf.State.ToString();
                }
                case "film":
                {
                    // film <absolute folder> <frames> <fps> [<frame> <command>]: every frame as a picture, the game's time in even steps
                    // whatever the machine does beside it; the command runs at that frame (QA)
                    var p = rest.Split(new[] { ' ' }, 5);
                    if (p.Length < 3) return "usage: film folder frames fps [frame command]";
                    StartCoroutine(Film(p[0], int.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture), p.Length > 4 ? int.Parse(p[3], CultureInfo.InvariantCulture) : -1, p.Length > 4 ? p[4] : null));
                    return "filming";
                }
                case "shot":
                {
                    // shot <absolute png path>: the frame as the player sees it (UI included), written at the end of the frame
                    string path = rest.Trim().Trim('"');
                    StartCoroutine(Shot(path));
                    return "shot queued " + path;
                }
                case "global":
                {
                    // global <name> <value>: a shader global float (live tuning of the colour rules)
                    var p = rest.Split(' ');
                    if (p.Length > 1) Shader.SetGlobalFloat(p[0], float.Parse(p[1], CultureInfo.InvariantCulture));
                    return p[0] + " " + F(Shader.GetGlobalFloat(p[0]));
                }
                case "post":
                {
                    // post 0|1: the scene's post-processing volumes (QA comparisons)
                    bool on = rest.Trim() != "0";
                    int n = 0;
                    foreach (var v in UnityEngine.Object.FindObjectsByType<Behaviour>()) if (v.GetType().Name == "Volume") { v.enabled = on; n++; }
                    return "volumes " + n + " " + (on ? "on" : "off");
                }
                case "hour":
                {
                    // hour <h|off>: local time-of-day preview (the server's hour keeps running)
                    var env = OpenVCO.World.SceneEnvironment.Ensure();
                    env.HourOverride = rest == "off" || rest.Length == 0 ? (int?)null : int.Parse(rest, CultureInfo.InvariantCulture);
                    return "hour " + (env.HourOverride.HasValue ? env.HourOverride.Value.ToString(CultureInfo.InvariantCulture) : "server");
                }
                case "lantern":
                {
                    // lantern [on|off]: the own light in dark dungeons, and the measured light where the player stands
                    if (rest.Trim() == "on" || rest.Trim() == "off") OpenVCO.World.Lantern.Enabled = rest.Trim() == "on";
                    return OpenVCO.World.Lantern.Describe();
                }
                case "lighttrace":
                {
                    // lighttrace <csv path|off>: per-frame key light direction and shadow strength (SceneEnvironment.TracePath)
                    string path = rest.Trim().Trim('"');
                    OpenVCO.World.SceneEnvironment.TracePath = path.Length == 0 || path == "off" ? null : path;
                    return "light trace " + (OpenVCO.World.SceneEnvironment.TracePath ?? "off");
                }
                case "open":
                case "close":
                {
                    // open|close <panel type name> (OpenVCO.UI, e.g. MailPanel); "close all" hides every world window
                    var ui = GameUi.Instance;
                    if (ui == null) return "no ui";
                    if (verb == "close" && rest == "all") { ui.HideWorldPanels(); return "closed"; }
                    var type = typeof(GameUi).Assembly.GetType("OpenVCO.UI." + rest);
                    if (type == null) return "no panel type " + rest;
                    var panel = (UiPanel)typeof(GameUi).GetMethod("Panel").MakeGenericMethod(type).Invoke(ui, null);
                    if (verb == "open") panel.Show(); else panel.Hide();
                    return rest + " open " + panel.IsOpen;
                }
                case "xml":
                {
                    // xml <window name>: opens any original window (the 0.70 dialogs for QA); "xml close <name>" closes it
                    if (rest.StartsWith("close ", StringComparison.Ordinal)) return VcoUi.Close(rest.Substring(6).Trim()) ? "closed" : "not open";
                    var w = Client070Dialogs.Open(rest.Trim());
                    return w != null ? "open " + w.WindowName + " controls " + w.Controls.Count : "unknown window " + rest;
                }
                case "xmllist":
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < Client070Dialogs.Catalogue.GetLength(0); i++) sb.Append(Client070Dialogs.Catalogue[i, 0]).Append(" - ").Append(Client070Dialogs.Catalogue[i, 1]).Append('\n');
                    return sb.ToString();
                }
                case "version":
                {
                    var cfg = OpenVCO.Core.ClientConfig.Current;
                    return "install " + (cfg.InstallVersion ?? "?") + " protocol " + cfg.ProtocolVersion + " newActions " + OpenVCO.Rendering.VcoAssets.Instance.Locator.NewActions + " path " + cfg.ClientPath;
                }
                case "hover":
                {
                    // hover <UI node name>: a pointer-enter on the first active node of that name, so its tooltip shows (QA
                    // screenshots of hover texts without moving the real mouse); "hover imgFoundry/icon" matches the end of
                    // the node path, for the many nodes that share a name
                    foreach (var rt in UnityEngine.Object.FindObjectsByType<RectTransform>())
                    {
                        if (!rt.gameObject.activeInHierarchy) continue;
                        if (rest.Contains('/') ? !(NodePath(rt) == rest || NodePath(rt).EndsWith("/" + rest, StringComparison.Ordinal)) : rt.name != rest) continue;
                        UnityEngine.EventSystems.ExecuteEvents.Execute(rt.gameObject, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current), UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
                        return "hovered " + NodePath(rt);
                    }
                    return "no node " + rest;
                }
                case "click":
                {
                    // click <control name>: invokes the first open window control of that name (its button / handler)
                    foreach (var w in UnityEngine.Object.FindObjectsByType<OpenVCO.UI.VcoWindow>())
                    {
                        if (!w.gameObject.activeInHierarchy) continue;
                        var rt = w.Find(rest);
                        if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                        var b = rt.GetComponentInChildren<UnityEngine.UI.Button>();
                        if (b != null) { b.onClick.Invoke(); return "clicked " + w.WindowName + "/" + rest; }
                        var t = rt.GetComponentInChildren<UnityEngine.UI.Toggle>();
                        if (t != null) { t.isOn = !t.isOn; return "toggled " + w.WindowName + "/" + rest; }
                        UnityEngine.EventSystems.ExecuteEvents.Execute(rt.gameObject, new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left }, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                        return "pointer-clicked " + w.WindowName + "/" + rest;
                    }
                    foreach (var b in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>())
                        if (b.isActiveAndEnabled && (b.name == rest || (b.transform.parent != null && b.transform.parent.name == rest))) { b.onClick.Invoke(); return "clicked button " + rest; }
                    return "no control " + rest;
                }
                case "slot":
                {
                    // slot <window> <cell> [left|right|double]: a pointer click on an item cell (bag "dlgRoleGoods cell0", shortcut
                    // bar "hud hot0", equipment "dlgRole RoleEquip3", warehouse "dlgDepot cell0" ...) through ItemSlot's own handler,
                    // so the sticky item move (pick up / drop / put back) runs as with the mouse
                    var p = rest.Split(' ');
                    if (p.Length < 2) return "usage: slot <window> <cell> [left|right|double]";
                    var slot = FindSlot(p[0], p[1]);
                    if (slot == null) return "no cell " + p[0] + "/" + p[1];
                    string how = p.Length > 2 ? p[2].ToLowerInvariant() : "left";
                    var ev = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                    {
                        button = how == "right" ? UnityEngine.EventSystems.PointerEventData.InputButton.Right : UnityEngine.EventSystems.PointerEventData.InputButton.Left,
                        clickCount = how == "double" ? 2 : 1,
                    };
                    slot.OnPointerClick(ev);
                    return "clicked " + p[0] + "/" + p[1] + " " + how + "; " + HeldText();
                }
                case "held":
                {
                    // held [cancel | outside]: the picked-up item; cancel puts it back, outside = a left click on the world
                    if (rest == "cancel") OpenVCO.UI.ItemSlot.CancelHeld();
                    else if (rest == "outside") OpenVCO.UI.ItemSlot.DropHeldOutside();
                    return HeldText() + "; mode " + (OpenVCO.UI.ItemSlot.Sticky ? "sticky" : "drag-and-drop");
                }
                case "type":
                {
                    // type <control> <text>: sets an input box's text
                    int gap = rest.IndexOf(' ');
                    string name = gap > 0 ? rest.Substring(0, gap) : rest, text = gap > 0 ? rest.Substring(gap + 1) : "";
                    foreach (var w in UnityEngine.Object.FindObjectsByType<OpenVCO.UI.VcoWindow>())
                    {
                        var rt = w.gameObject.activeInHierarchy ? w.Find(name) : null;
                        var f = rt != null ? rt.GetComponentInChildren<UnityEngine.UI.InputField>(true) : null;
                        if (f != null) { f.text = text; return "typed " + w.WindowName + "/" + name; }
                    }
                    return "no input " + name;
                }
                case "names":
                {
                    // names all|off: every name tab at once, as holding Alt shows them (WorldLabels); names list: the plates drawn
                    if (rest.Trim() == "list") return string.Join("\n", WorldLabels.Shown);
                    WorldLabels.ForceAll = rest.Trim() == "all";
                    return "names " + (WorldLabels.ForceAll ? "all" : "off");
                }
                case "key":
                {
                    // key <ctrl+c|alt+x|...>: the hotkey's action without keyboard focus
                    var ui = GameUi.Instance;
                    return ui != null && ui.Hotkey(rest) ? "ok" : "unknown key " + rest;
                }
                case "selectcam":
                {
                    // selectcam [dolly [fov]]: the character-select camera's rest point (share of the way to its look-at
                    // point) and field of view, for fitting it to an original capture
                    var p = rest.Length > 0 ? rest.Split(' ') : new string[0];
                    if (p.Length > 0) OpenVCO.World.LoginStage.SelectDolly = float.Parse(p[0], CultureInfo.InvariantCulture);
                    if (p.Length > 1) OpenVCO.World.LoginStage.SelectFov = p[1] == "-" ? float.NaN : float.Parse(p[1], CultureInfo.InvariantCulture);
                    var cm = Camera.main;
                    return "dolly " + OpenVCO.World.LoginStage.SelectDolly.ToString("0.000", CultureInfo.InvariantCulture) + " fov " + (cm != null ? F(cm.fieldOfView) : "-")
                        + " camPos " + (cm != null ? cm.transform.position.ToString("F2") : "-");
                }
                case "lighting":
                {
                    // lighting [on|off] [key <0..1>] [lamps <gain>]: the dynamic lighting switch and strengths (QA comparisons)
                    var p = rest.Trim().Split(' ');
                    for (int k = 0; k < p.Length; k++)
                    {
                        if (p[k] == "on" || p[k] == "off") { OpenVCO.Core.ClientConfig.Current.DynamicLight = p[k] == "on"; OpenVCO.World.DisplayOptions.Apply(); }
                        else if (p[k] == "key" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.KeyStrength = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "lamps" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.LampGain = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "bump" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.Relief = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "spec" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.Spec = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "shadow" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.ShadowDark = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "baked" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.BakedShadow = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "ao" && k + 1 < p.Length) OpenVCO.World.DisplayOptions.Ao = float.Parse(p[++k], CultureInfo.InvariantCulture);
                        else if (p[k] == "debug" && k + 1 < p.Length) Shader.SetGlobalFloat("_VcoLightDebug", float.Parse(p[++k], CultureInfo.InvariantCulture));
                    }
                    Shader.SetGlobalFloat("_VcoLighting", OpenVCO.World.DisplayOptions.Lighting ? 1f : 0f);
                    Shader.SetGlobalFloat("_VcoKeyStrength", OpenVCO.World.DisplayOptions.KeyStrength);
                    Shader.SetGlobalFloat("_VcoLampGain", OpenVCO.World.DisplayOptions.LampGain);
                    Shader.SetGlobalFloat("_VcoBump", OpenVCO.World.DisplayOptions.Relief);
                    Shader.SetGlobalFloat("_VcoSpec", OpenVCO.World.DisplayOptions.Spec);
                    Shader.SetGlobalFloat("_VcoShadow", OpenVCO.World.DisplayOptions.ShadowDark);
                    Shader.SetGlobalFloat("_VcoBakedShadow", OpenVCO.World.DisplayOptions.BakedShadow);
                    Shader.SetGlobalFloat("_VcoAo", OpenVCO.World.DisplayOptions.Ao);
                    return "lighting " + OpenVCO.World.DisplayOptions.Lighting + " key " + F(OpenVCO.World.DisplayOptions.KeyStrength) + " lamps " + F(OpenVCO.World.DisplayOptions.LampGain)
                        + " keyDir " + Shader.GetGlobalVector("_VcoKeyDir") + " keyColor " + Shader.GetGlobalColor("_VcoKeyColor")
                        + " point lights " + UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Length
                        + " | directional: " + string.Join("; ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude), l => l.type == LightType.Directional),
                            l => l.name + " " + l.shadows + " i" + F(l.intensity) + " dir " + l.transform.forward.ToString("F2") + (l.enabled ? "" : " off")))
                        + " sun " + (RenderSettings.sun != null ? RenderSettings.sun.name : "-") + " rp " + (QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline.name : "-")
                        + " casters " + System.Linq.Enumerable.Count(UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude), r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off);
                }
                case "twoswords":
                {
                    if (rest.Trim() is "trace" or "quiet")
                    {
                        _weaponTrace = rest.Trim() == "trace";
                        return _weaponTrace ? "trace on" : "trace off";
                    }
                    var self = NetSession.Instance?.Client?.World.Self;
                    var figure = WorldController.Instance != null && self != null ? WorldController.Instance.ViewOf(self.Id) : null;
                    if (figure == null) return "no captain";
                    // Exercise the same handlers as the action packets, without a target.
                    // ActGroup.ini [prior] 6 = 103, the server's ordinary swing.
                    if (rest.Trim() == "normal")
                    {
                        if (OpenVCO.World.ActGroup.Code(6) != "103") return "ordinary action unavailable";
                        figure.PlayAction(6, true);
                        return figure.LastAction + (figure.Animator.Together ? " together " + figure.GetComponent<OpenVCO.World.OffhandArm>().JointForm : " single");
                    }
                    if (rest.Trim() == "wound") { figure.PlayWound(); return figure.LastAction; }
                    // QA only. Use the equipped schools and the installed ActGroup
                    // mapping, without changing inventory or the offhand counter.
                    if (rest.StartsWith("skill ", StringComparison.Ordinal))
                    {
                        var args = rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (args.Length != 3 || args[1] is not ("left" or "right") ||
                            !int.TryParse(args[2], out int action)) return "skill left|right action";
                        if (!figure.TryGetComponent<OpenVCO.World.OffhandArm>(out var second) || !second.Ready ||
                            !figure.Animator) return "equip a second weapon";
                        bool left = args[1] == "left";
                        int school = left ? second.Stance : figure.PreviewSet;
                        string name = OpenVCO.World.ActGroup.Clip(action, school);
                        if (name == null || !name.StartsWith($"skill{school}_", StringComparison.OrdinalIgnoreCase) ||
                            !figure.Animator.HasClip(name) || left && second.Known(name) != name)
                            return "unavailable " + name;
                        float[] hits;
                        if (left) hits = second.Strike(name);
                        else
                        {
                            figure.PlayAction(action, true);
                            if (figure.LastAction != name) return "played " + figure.LastAction;
                            hits = figure.Animator.StrikeTimes(name);
                        }
                        return name + " " + string.Join(" ", Array.ConvertAll(hits,
                            t => t.ToString("F5", CultureInfo.InvariantCulture)));
                    }
                    int asked = rest.StartsWith("both ", StringComparison.Ordinal) && int.TryParse(rest.Substring(5), out int n) ? n : -1; // both 0|1|2: that joint strike
                    if (asked >= OpenVCO.World.OtherSide.JointForms || asked < 0 && rest.Trim() is not ("series" or "both")) return figure.PreviewSwords(rest.Trim());
                    if (figure.BodyData?.Second == null || !figure.TryGetComponent<OpenVCO.World.OffhandArm>(out var arm) || !arm.Ready)
                        return "equip a second weapon";
                    if (rest.Trim() != "series")
                    {
                        int main = figure.PreviewSet;
                        var played = figure.Animator.PlayOnce($"attack{main}_1");
                        if (played.Name == null || !arm.JoinHands(main, asked)) return "no joint attack";
                        StartCoroutine(BackToGuard(figure, played.Length));
                        return "both hands " + played.Name + " form " + arm.JointForm;
                    }
                    StartCoroutine(SwordSeries(figure, arm));
                    return "sword series";
                }
                case "offhand":
                {
                    // offhand: what the arm of the second weapon does now (World/OffhandArm); offhand show <pistol_low|shot|recock|left attack4_6 ...>; offhand body 0: only the arm strikes
                    var words = rest.Trim().Split(new[] { ' ' }, 2);
                    if (words[0] == "body") { OpenVCO.World.OffhandArm.ArmOnly = words.Length > 1 && words[1] == "0"; return OpenVCO.World.OffhandArm.ArmOnly ? "arm only" : "whole body"; }
                    var wc = WorldController.Instance;
                    var self = NetSession.Instance?.Client?.World.Self;
                    var me = wc != null && self != null ? wc.ViewOf(self.Id) : null;
                    if (me == null || !me.TryGetComponent<OpenVCO.World.OffhandArm>(out var arm) || !arm.enabled) return "no second weapon";
                    if (words[0] == "fight") { me.Alert(); return "stands as in a fight"; } // for films
                    if (words[0] == "show" && !arm.Show(words.Length > 1 ? words[1] : null)) return "no such movement";
                    return arm.Describe();
                }
                case "packhold": // packhold: both hands of the player's character pack at one pistol (World/PistolCup)
                {
                    var self = NetSession.Instance?.Client?.World.Self;
                    var me = self != null ? WorldController.Instance?.ViewOf(self.Id) : null;
                    return me ? me.GetComponentInChildren<OpenVCO.World.PackAvatar>()?.DescribeHold() ?? "no pack" : "no figure";
                }
                case "shafthand": // shafthand 0|1: the woman's right hand on the shaft (World/ShaftHand)
                    if (rest.Trim().Length > 0) OpenVCO.World.ActorAnimator.ShaftHolds = rest.Trim() != "0";
                    return OpenVCO.World.ActorAnimator.ShaftHolds ? "hand on the shaft" : "clips as they are";
                case "sheath":
                {
                    // sheath [toggle]: the main weapon put away (World/WeaponsAway), as the Z key
                    if (rest.Trim() == "toggle") OpenVCO.World.WeaponsAway.Toggle();
                    var own = NetSession.Instance?.Client?.World.Self;
                    var figure = WorldController.Instance != null && own != null ? WorldController.Instance.ViewOf(own.Id) : null;
                    return figure != null && figure.TryGetComponent<OpenVCO.World.SheathedWeapon>(out var worn) ? worn.Describe() : "no weapon";
                }
                case "weaponturn":
                {
                    // weaponturn <0..3>: extra turn of carrier-mounted weapons (QA of the hand mount)
                    if (rest.Trim().Length > 0) OpenVCO.Rendering.ActorFactory.WeaponTurn = int.Parse(rest.Trim(), CultureInfo.InvariantCulture);
                    return "weapon turn " + OpenVCO.Rendering.ActorFactory.WeaponTurn;
                }
                case "createcam":
                {
                    // createcam [forward [near [zoom [face [fov [down]]]]]]: the character-creation camera's place past the end of
                    // path 3, face distance, zoom, face height, field of view and drop
                    var p = rest.Length > 0 ? rest.Split(' ') : new string[0];
                    if (p.Length > 0) OpenVCO.World.LoginStage.CreateCamForward = float.Parse(p[0], CultureInfo.InvariantCulture);
                    if (p.Length > 1) OpenVCO.World.LoginStage.CreateNear = float.Parse(p[1], CultureInfo.InvariantCulture);
                    if (p.Length > 2) OpenVCO.World.LoginStage.CreateZoom = float.Parse(p[2], CultureInfo.InvariantCulture);
                    if (p.Length > 3) OpenVCO.World.LoginStage.CreateFace = float.Parse(p[3], CultureInfo.InvariantCulture);
                    if (p.Length > 4) OpenVCO.World.LoginStage.CreateFov = float.Parse(p[4], CultureInfo.InvariantCulture);
                    if (p.Length > 5) OpenVCO.World.LoginStage.CreateCamDown = float.Parse(p[5], CultureInfo.InvariantCulture);
                    var cm = Camera.main;
                    return "forward " + F(OpenVCO.World.LoginStage.CreateCamForward) + " fov " + F(OpenVCO.World.LoginStage.CreateFov) + " down " + F(OpenVCO.World.LoginStage.CreateCamDown) + " near " + F(OpenVCO.World.LoginStage.CreateNear) + " zoom " + F(OpenVCO.World.LoginStage.CreateZoom)
                        + " camPos " + (cm != null ? cm.transform.position.ToString("F2") : "-");
                }
                case "camcol":
                {
                    // camcol [reset]: camera collision state, the scene's collider build statistics and the per-frame cost
                    var cfg = OpenVCO.Core.ClientConfig.Current;
                    var oc = UnityEngine.Object.FindAnyObjectByType<OpenVCO.CameraRig.OrbitCamera>();
                    return "collision " + cfg.CameraCollision + " fade " + cfg.CameraFade + " free " + cfg.FreeCamera + " follow " + cfg.CameraFollowBehind
                        + " land " + OpenVCO.CameraRig.CameraPatches.LandScene + " solid " + OpenVCO.CameraRig.CameraPatches.UsingSolid + " colliders " + OpenVCO.CameraRig.CameraPatches.Count
                        + " radius " + F(OpenVCO.CameraRig.CameraPatches.CurrentRadius)
                        + (oc != null ? " pitch " + F(oc.MinPitch) + ".." + F(oc.MaxPitch) + " distance " + F(oc.MinDistance) + ".." + F(oc.MaxDistance) + " wanted " + F(oc.Distance) + " eased " + F(oc.CurrentDistance) : "")
                        + " last wanted " + F(OpenVCO.CameraRig.CameraPatches.LastLength) + " clear " + F(OpenVCO.CameraRig.CameraPatches.LastClear) + " lift " + F(OpenVCO.CameraRig.CameraPatches.LastFloorLift)
                        + "\nbuild " + OpenVCO.CameraRig.CameraPatches.BuildInfo + "\n" + OpenVCO.CameraRig.CameraPatches.Stats(rest.Trim() == "reset");
                }
                case "camtrace":
                {
                    // camtrace [n] [lines]: the last n frames of the camera collision (wanted, clear, eased, actual) + smoothness
                    var p = rest.Split(' ');
                    int n = p.Length > 0 && p[0].Length > 0 ? int.Parse(p[0], CultureInfo.InvariantCulture) : 300;
                    return OpenVCO.CameraRig.CameraPatches.TraceReport(n, p.Length > 1);
                }
                case "camopt":
                {
                    // camopt <collision 0|1> [fade 0|1] [free 0|1] [follow 0|1]: the OPERATION camera options (applied at once)
                    var p = rest.Split(' ');
                    var cfg = OpenVCO.Core.ClientConfig.Current;
                    if (p.Length > 0 && p[0].Length > 0) cfg.CameraCollision = p[0] != "0";
                    if (p.Length > 1) cfg.CameraFade = p[1] != "0";
                    if (p.Length > 2) cfg.FreeCamera = p[2] != "0";
                    if (p.Length > 3) cfg.CameraFollowBehind = p[3] != "0";
                    WorldController.Instance?.ApplyCameraOptions();
                    return "collision " + cfg.CameraCollision + " fade " + cfg.CameraFade + " free " + cfg.FreeCamera + " follow " + cfg.CameraFollowBehind;
                }
                case "wallrise":
                {
                    // wallrise [0|1]: the rise at walls in mazes (QA comparisons)
                    var p = rest.Split(' ');
                    if (p[0].Length > 0) OpenVCO.CameraRig.OrbitCamera.RiseAtWalls = p[0] != "0";
                    var rc = UnityEngine.Object.FindAnyObjectByType<OpenVCO.CameraRig.OrbitCamera>();
                    return "rise " + OpenVCO.CameraRig.OrbitCamera.RiseAtWalls + " passages " + OpenVCO.CameraRig.CameraPatches.Passages + " now " + (rc != null ? F(rc.WallRise) : "-")
                        + " clear " + F(OpenVCO.CameraRig.CameraPatches.LastClear);
                }
                case "camtilt":
                {
                    // camtilt <degrees> [yaw] | reset: the player's own tilt (as Shift + wheel) and a turn; reports the view
                    var tc = UnityEngine.Object.FindAnyObjectByType<OpenVCO.CameraRig.OrbitCamera>();
                    if (tc == null) return "no camera";
                    var p = rest.Split(' ');
                    if (p[0] == "reset") tc.ResetView();
                    else if (p[0].Length > 0) tc.Tilt(float.Parse(p[0], CultureInfo.InvariantCulture));
                    if (p.Length > 1) tc.Yaw = float.Parse(p[1], CultureInfo.InvariantCulture);
                    var tm = Camera.main;
                    return "own " + tc.OwnAngle + " yaw " + F(tc.Yaw) + " pitch " + F(tc.Pitch) + " (" + F(tc.MinPitch) + ".." + F(tc.MaxPitch) + ") distance " + F(tc.Distance) + " lift " + F(tc.LandLift) + " camera " + (tm != null ? tm.transform.position + " fov " + F(tm.fieldOfView) + " far " + F(tm.farClipPlane) : "-")
                        + " fog " + F(RenderSettings.fogStartDistance) + ".." + F(RenderSettings.fogEndDistance);
                }
                case "cammotion":
                {
                    // cammotion <seconds>: measures every frame how the follow camera moves against its target; cammotion alone:
                    // the result (largest step in one frame, fastest and most sudden tilt, turns up/down)
                    if (rest.Length == 0) return _camMotion;
                    StartCoroutine(CamMotion(float.Parse(rest, CultureInfo.InvariantCulture)));
                    return "measuring";
                }
                case "cine": return OpenVCO.CameraRig.CinematicCamera.Command(rest);
                case "cam":
                {
                    // cam [yaw [pitch [distance]]]: reads or sets the follow camera (QA comparisons at a fixed view)
                    var oc = Camera.main != null ? Camera.main.GetComponentInParent<OpenVCO.CameraRig.OrbitCamera>() : null;
                    if (oc == null) oc = UnityEngine.Object.FindAnyObjectByType<OpenVCO.CameraRig.OrbitCamera>();
                    if (oc == null) return "no camera";
                    var p = rest.Length > 0 ? rest.Split(' ') : new string[0];
                    if (p.Length > 0) oc.Yaw = float.Parse(p[0], CultureInfo.InvariantCulture);
                    if (p.Length > 1 && p[1] == "auto") { }
                    else if (p.Length > 1) { oc.PitchNear = oc.PitchFar = float.NaN; oc.Pitch = float.Parse(p[1], CultureInfo.InvariantCulture); oc.MinPitch = Mathf.Min(oc.MinPitch, oc.Pitch); oc.MaxPitch = Mathf.Max(oc.MaxPitch, oc.Pitch); }
                    if (p.Length > 2) { oc.Distance = float.Parse(p[2], CultureInfo.InvariantCulture); oc.MinDistance = Mathf.Min(oc.MinDistance, oc.Distance); oc.MaxDistance = Mathf.Max(oc.MaxDistance, oc.Distance); oc.Snap(); }
                    var cm = Camera.main;
                    return "yaw " + F(oc.Yaw) + " pitch " + F(oc.Pitch) + " distance " + F(oc.Distance) + " (" + F(oc.MinDistance) + ".." + F(oc.MaxDistance) + ") fov " + (cm != null ? F(cm.fieldOfView) : "-")
                        + " camPos " + (cm != null ? cm.transform.position.ToString() : "-");
                }
                case "fx":
                {
                    // fx <particles.ini names>|[scale]|[distance]: spawns the system(s) in front of the camera on the ground or
                    // water (particle QA)
                    var p = rest.Split('|');
                    float scale = p.Length > 1 ? float.Parse(p[1], CultureInfo.InvariantCulture) : 1f;
                    float dist = p.Length > 2 ? float.Parse(p[2], CultureInfo.InvariantCulture) : 12f;
                    var cm = Camera.main;
                    if (cm == null) return "no camera";
                    var fwd = cm.transform.forward; fwd.y = 0; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
                    var at = cm.transform.position + fwd * dist;
                    at.y = Physics.Raycast(at + Vector3.up * 200f, Vector3.down, out var hit, 400f) ? hit.point.y : OpenVCO.World.OceanWaves.Height(at.x, at.z);
                    var go = OpenVCO.World.ParticleFx.Spawn(p[0], at, Quaternion.identity, scale);
                    return go == null ? "no system " + p[0] : "spawned " + go.name + " at " + at;
                }
                case "hd":
                {
                    // hd [0|1]: the HD textures option, applied live like the Control Panel row
                    var cfg = OpenVCO.Core.ClientConfig.Current;
                    if (rest.Length > 0) { bool on = rest.Trim() != "0"; if (cfg.HdTextures != on) { cfg.HdTextures = on; cfg.Save(); int n = OpenVCO.Rendering.VcoAssets.Instance.ReloadTextures(); return "hd " + on + " swapped " + n + " overrides " + OpenVCO.Rendering.HdTextures.Loaded; } }
                    return "hd " + cfg.HdTextures + " enabled " + OpenVCO.Rendering.HdTextures.Enabled + " overrides " + OpenVCO.Rendering.HdTextures.Loaded;
                }
                case "sun":
                    return OpenVCO.World.SceneEnvironment.Instance != null ? OpenVCO.World.SceneEnvironment.Instance.SunInfo : "no environment";
                case "ballsplash":
                {
                    // ballsplash [distance]: a BallSplash.dll splash on the water in front of the camera
                    var cm2 = Camera.main;
                    if (cm2 == null) return "no camera";
                    float dd = rest.Length > 0 ? float.Parse(rest, CultureInfo.InvariantCulture) : 25f;
                    var f2 = cm2.transform.forward; f2.y = 0; f2 = f2.sqrMagnitude > 1e-4f ? f2.normalized : Vector3.forward;
                    var at2 = cm2.transform.position + f2 * dd; at2.y = OpenVCO.World.OceanWaves.Height(at2.x, at2.z);
                    OpenVCO.World.BallSplash.Add(at2);
                    return "ballsplash at " + at2;
                }
                case "sha":
                    if (rest.Length > 0) OpenVCO.Rendering.ShaMaterials.Enabled = rest.Trim() != "0";
                    return "sha materials " + OpenVCO.Rendering.ShaMaterials.Enabled + " (next scene load)";
                case "weather":
                {
                    // weather: the city weather as the client shows and plays it; weather strike <metres> [bearing]: one stroke of
                    // lightning with its thunder; weather effects <0-2> / weather flashes <0|1>: the SET DISPLAY options
                    var fx = UnityEngine.Object.FindAnyObjectByType<OpenVCO.World.CityWeatherFx>();
                    string[] p = rest.Split(' ');
                    if (p[0] == "strike")
                    {
                        if (fx == null) return "no weather";
                        fx.Strike(new OpenVCO.Protocol.LightningStroke(0, p.Length > 1 ? float.Parse(p[1], CultureInfo.InvariantCulture) : 900f, p.Length > 2 ? float.Parse(p[2], CultureInfo.InvariantCulture) : 0f, UnityEngine.Random.Range(0, 1 << 24)));
                    }
                    else if (p[0] == "effects" && p.Length > 1) OpenVCO.Core.ClientConfig.Current.WeatherEffects = int.Parse(p[1], CultureInfo.InvariantCulture);
                    else if (p[0] == "flashes" && p.Length > 1) OpenVCO.Core.ClientConfig.Current.LightningFlashes = p[1] != "0";
                    else if (p[0] == "deck" && p.Length > 1) // weather deck <0|1> [strength] [number]: the storm rain before the ship
                    {
                        OpenVCO.World.WeatherFx.DeckRainOn = p[1] != "0";
                        OpenVCO.World.WeatherFx.DeckStrength = p.Length > 2 ? float.Parse(p[2], CultureInfo.InvariantCulture) : 1f;
                        OpenVCO.World.WeatherFx.DeckNumber = p.Length > 3 ? float.Parse(p[3], CultureInfo.InvariantCulture) : OpenVCO.World.WeatherFx.DeckNumber;
                    }
                    var storm = UnityEngine.Object.FindAnyObjectByType<OpenVCO.World.WeatherFx>();
                    if (p[0] == "rain" && p.Length > 2 && storm != null) // weather rain <number> <strength>: the storm rain over the sea
                        storm.SetRain(float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
                    return (storm != null ? storm.DescribeRain() + "\n" : "") + OpenVCO.World.CityWeather.Describe() + "\n" + (fx != null ? fx.Describe() : "no effects") + "\n" + OpenVCO.Audio.CityWeatherSound.Ensure().Describe();
                }
                case "bolt":
                {
                    var wfx = UnityEngine.Object.FindAnyObjectByType<OpenVCO.World.WeatherFx>();
                    if (wfx == null) return "no weather";
                    wfx.Bolt();
                    return "bolt " + wfx.Bolts;
                }
                case "lamps":
                {
                    int n = 0; var sb2 = new StringBuilder();
                    foreach (var sl in UnityEngine.Object.FindObjectsByType<OpenVCO.World.SceneLights>()) { n++; if (n <= 5) sb2.Append(sl.name).Append(": ").Append(sl.Describe()).Append('\n'); }
                    var street = OpenVCO.World.Town.TownLampLights.Instance;
                    if (street != null && rest.Length > 0) OpenVCO.World.Town.TownLampLights.Force = rest == "on" ? 1 : rest == "off" ? 0 : -1; // lamps on|off|auto
                    return (street != null ? "street lamps: " + street.Describe() + "\n" : "") + n + " lamp sets\n" + sb2;
                }
                case "town":
                    // Keep passing pedestrians out of a local movement recording.
                    if (rest.Trim() is "on" or "off")
                    {
                        OpenVCO.World.Town.TownLife.Enabled = rest.Trim() == "on";
                        return "town " + rest.Trim();
                    }
                    if (rest.Trim() == "seats" || rest.StartsWith("sit ", StringComparison.Ordinal))
                        return OpenVCO.World.Town.TownLife.Instance?.Qa(rest.Trim()) ?? "no town";
                    return OpenVCO.World.Town.TownLife.DescribeSmall(); // strays and children with their places
                case "animplay":
                {
                    // animplay <entity id> <clip> [loop 0|1]: plays a clip on an entity view (.ani type/speed QA)
                    var p = rest.Split(' ');
                    var v = WorldController.Instance != null ? WorldController.Instance.ViewOf(int.Parse(p[0], CultureInfo.InvariantCulture)) : null;
                    if (v == null || v.Animator == null) return "no animator";
                    bool loop = p.Length > 2 && p[2] == "1";
                    string played = loop ? v.Animator.Play(true, p[1]) : v.Animator.PlayOnce(p[1]).Name;
                    return played == null ? "no clip " + p[1] : v.Animator.Describe();
                }
                default: return "unknown " + verb;
            }
        }

        GameObject _crowd;
        string _crowdNote = "no crowd";

        System.Collections.IEnumerator Crowd(int count, int[] bodies, int colours, Transform camera)
        {
            const int perRow = 10;
            var fwd = camera.forward; fwd.y = 0; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, fwd);
            var from = camera.position;
            var root = _crowd = new GameObject("qa crowd");
            var tasks = new System.Collections.Generic.List<System.Threading.Tasks.Task<OpenVCO.Rendering.ActorFactory.ActorData>>();
            float began = Time.realtimeSinceStartup, worst = 0f;
            for (int i = 0; i < count; i++)
            {
                int body = bodies[i % bodies.Length];
                bool woman = body % 2 == 0;
                tasks.Add(OpenVCO.Rendering.ActorFactory.Instance.GetAsync(woman ? 3001002 : 3001001, new System.Collections.Generic.Dictionary<string, int> { ["Face"] = woman ? 3101002 : 3101001, ["Hair"] = 0, ["BodyType"] = body, ["TexColor"] = i / bodies.Length % Math.Max(1, colours) }));
            }
            var made = new bool[count];
            int failed = 0;
            for (int left = count; left > 0;)
            {
                for (int i = 0; i < count; i++)
                {
                    if (made[i] || !tasks[i].IsCompleted) continue;
                    made[i] = true; left--;
                    if (root == null) yield break;
                    if (tasks[i].Exception != null || tasks[i].Result == null || !tasks[i].Result.Drawable) { failed++; continue; }
                    var at = from + fwd * (7f + i / perRow * 1.6f) + right * ((i % perRow - (perRow - 1) / 2f) * 1.1f);
                    float ground = float.MinValue;
                    foreach (var hit in Physics.RaycastAll(at + Vector3.up * 3f, Vector3.down, 60f))
                        if (hit.point.y > ground && hit.collider.GetComponentInParent<OpenVCO.World.EntityView>() == null) ground = hit.point.y;
                    at.y = ground > float.MinValue ? ground : from.y - 2f;
                    var go = OpenVCO.Rendering.ActorFactory.Instance.Instantiate(tasks[i].Result, root.transform);
                    go.transform.position = at;
                    go.transform.rotation = Quaternion.LookRotation(-fwd);
                    if (go.TryGetComponent(out OpenVCO.World.ActorAnimator anim)) OpenVCO.World.EntityView.PlayStanding(anim, 0);
                }
                yield return null;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            }
            if (root != null) _crowdNote = count + " figures, " + failed + " failed, " + F((Time.realtimeSinceStartup - began) * 1000f) + " ms to load, longest frame " + F(worst * 1000f) + " ms";
        }

        static System.Collections.IEnumerator MouseDrag(Vector2 from, Vector2 to, bool right, int frames)
        {
            var button = right ? UnityEngine.InputSystem.LowLevel.MouseButton.Right : UnityEngine.InputSystem.LowLevel.MouseButton.Left;
            var step = (to - from) / Mathf.Max(1, frames);
            for (int i = 0; i <= frames + 1; i++)
            {
                var m = UnityEngine.InputSystem.Mouse.current;
                if (m == null) yield break;
                var s = new UnityEngine.InputSystem.LowLevel.MouseState { position = from + step * Mathf.Min(i, frames), delta = i > 0 && i <= frames ? step : Vector2.zero };
                if (i <= frames) s = s.WithButton(button, true);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(m, s);
                yield return null;
            }
        }

        static System.Collections.IEnumerator MouseWheel(Vector2 at, int notches)
        {
            for (int i = 0; i < Mathf.Abs(notches) * 2; i++)
            {
                var m = UnityEngine.InputSystem.Mouse.current;
                if (m == null) yield break;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(m, new UnityEngine.InputSystem.LowLevel.MouseState { position = at, scroll = i % 2 == 0 ? new Vector2(0f, Mathf.Sign(notches) * 120f) : Vector2.zero });
                yield return null;
            }
        }

        // Local pose rehearsal. Use the same automatic left-hand selection as combat.
        // PlayOnce holds its last frame. In play, EntityView goes back to the guard when the blow is over.
        static System.Collections.IEnumerator BackToGuard(OpenVCO.World.EntityView figure, float after)
        {
            int once = figure.Animator.Once;
            yield return new WaitForSeconds(after);
            if (!figure || !figure.Animator || figure.Animator.Once != once) yield break;
            int main = figure.PreviewSet;
            figure.Animator.Play(true, main is 5 or 8 ? OpenVCO.World.OtherSide.GuardClip(main) : "standing" + main);
        }

        // No equipment, targets or attack commands are sent to the server.
        static System.Collections.IEnumerator SwordSeries(OpenVCO.World.EntityView figure, OpenVCO.World.OffhandArm arm)
        {
            int main = figure.PreviewSet;
            var attacks = main == 8 ? OpenVCO.World.OtherSide.AxeBlows(OpenVCO.World.OffhandArm.Modern(figure.BodyData))
                : new[] { $"attack{main}_2", $"attack{main}_3", $"attack{main}_6" };
            foreach (string right in attacks)
            {
                if (!figure || !figure.Animator || !arm || !arm.Ready || figure.BodyData?.Second == null) yield break;
                var struck = figure.Animator.PlayOnce(right);
                // PlayOnce holds its last frame. In play, EntityView resumes the paired guard as the clip ends.
                arm.StartCoroutine(BackToGuard(figure, struck.Length));
                yield return new WaitForSeconds(Mathf.Max(struck.Length + .1f, main == 5 ? 2.20f : 1.48f));
                if (!figure || !arm || !arm.Ready || figure.BodyData?.Second == null) yield break;
                arm.Strike(null);
                yield return new WaitForSeconds(1.48f);
            }
            if (figure && figure.Animator && figure.BodyData?.Second != null)
                figure.Animator.Play(true, main is 5 or 8 ? OpenVCO.World.OtherSide.GuardClip(main) : "standing" + main);
        }

        bool _weaponTrace;
        bool _filmSound; // "audio film 1": every film gets the game's own mix as sound.wav, in step with its pictures and unheard at the machine

        static void WriteWav(string path, System.Collections.Generic.List<float> mix, int channels, int rate)
        {
            using var w = new BinaryWriter(File.Create(path));
            int bytes = mix.Count * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2);
            w.Write((short)(channels * 2)); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float v in mix) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f));
        }
        static readonly int[] StepBones = { 3, 6, 7, 10, 11 }; // hips, ankles and toes

        // Only on explicit bridge request. Record the renderer's live holder, which
        // changes at the grip event. Reading the socket alone would miss a flying hilt.
        /// <summary>The finished pose after every layer (each bone against its parent), and how far the skin of the right and the left
        /// shoulder is stretched against the model at rest: the longest edge and the one that only 2 in 100 exceed.</summary>
        static void TracePose(StringBuilder log, int frame)
        {
            var self = NetSession.Instance?.Client?.World.Self;
            var view = WorldController.Instance != null && self != null ? WorldController.Instance.ViewOf(self.Id) : null;
            if (view == null || !view.Animator || view.BodyData?.Skeleton == null || view.Animator.Bones.Count != OpenVCO.World.OtherSide.Bones) return;
            var bones = view.Animator.Bones;
            log.Append(frame).Append('\t').Append(view.Animator.CurrentClip).Append('\t');
            for (int side = 0; side < 2; side++)
            {
                var ratios = new System.Collections.Generic.List<float>();
                int collar = side == 0 ? 16 : 21;
                foreach (var skin in view.Animator.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = skin.sharedMesh;
                    var part = view.BodyData.Parts.Find(p => p.Mesh == mesh);
                    if (!mesh || !mesh.isReadable || part == null || part.IsHandItem) continue;
                    var at = mesh.vertices; var weights = mesh.boneWeights; var binds = mesh.bindposes; var own = skin.bones;
                    if (weights.Length != at.Length) continue;
                    var near = new bool[own.Length];
                    for (int b = 0; b < own.Length; b++) near[b] = own[b] && (own[b] == bones[collar] || own[b] == bones[collar + 1]);
                    var to = new Matrix4x4[own.Length];
                    for (int b = 0; b < own.Length; b++) if (own[b]) to[b] = own[b].localToWorldMatrix * binds[b];
                    float Share(BoneWeight w) => (near[w.boneIndex0] ? w.weight0 : 0f) + (near[w.boneIndex1] ? w.weight1 : 0f) + (near[w.boneIndex2] ? w.weight2 : 0f) + (near[w.boneIndex3] ? w.weight3 : 0f);
                    Vector3 Now(int v)
                    {
                        var w = weights[v];
                        return to[w.boneIndex0].MultiplyPoint3x4(at[v]) * w.weight0 + to[w.boneIndex1].MultiplyPoint3x4(at[v]) * w.weight1
                            + to[w.boneIndex2].MultiplyPoint3x4(at[v]) * w.weight2 + to[w.boneIndex3].MultiplyPoint3x4(at[v]) * w.weight3;
                    }
                    var triangles = mesh.triangles;
                    float scale = view.Animator.transform.lossyScale.y;
                    for (int t = 0; t < triangles.Length; t++)
                    {
                        int a = triangles[t], b = triangles[t % 3 == 2 ? t - 2 : t + 1];
                        if (Share(weights[a]) < .2f && Share(weights[b]) < .2f) continue;
                        float rest = (at[a] - at[b]).magnitude;
                        if (rest > .01f) ratios.Add((Now(a) - Now(b)).magnitude / (rest * scale));
                    }
                }
                ratios.Sort();
                log.AppendFormat(CultureInfo.InvariantCulture, "{0} {1:F2} {2:F2} ", side == 0 ? "R" : "L",
                    ratios.Count > 0 ? ratios[ratios.Count - 1] : 0f, ratios.Count > 0 ? ratios[(int)(ratios.Count * .98f)] : 0f);
            }
            log.Append('\t');
            for (int b = 0; b < bones.Count; b++)
            {
                var q = bones[b].localRotation;
                log.AppendFormat(CultureInfo.InvariantCulture, "{0}{1:F5} {2:F5} {3:F5} {4:F5}", b == 0 ? "" : " ", q.x, q.y, q.z, q.w);
            }
            log.AppendLine();
        }

        static void TraceWeapons(StringBuilder log, StringBuilder steps, int frame)
        {
            var self = NetSession.Instance?.Client?.World.Self;
            var view = WorldController.Instance != null && self != null ? WorldController.Instance.ViewOf(self.Id) : null;
            if (view == null || !view.Animator || view.BodyData?.Skeleton == null) return;
            var actor = view.Animator;
            var bones = actor.Bones;
            if (bones.Count != OpenVCO.World.OtherSide.Bones) return;
            var inverse = actor.transform.worldToLocalMatrix;
            // Keep the stride clock and the world-space feet across a model change.
            // Read the live actor here, since the one at the start of filming can be gone.
            steps.Append(frame).Append('\t').Append(actor.CurrentClip)
                .AppendFormat(CultureInfo.InvariantCulture, "\t{0:F6}\t{1:F5}", actor.Phase, Time.unscaledTime);
            foreach (int index in StepBones)
            {
                var point = bones[index].position;
                steps.AppendFormat(CultureInfo.InvariantCulture, "\t{0:F5} {1:F5} {2:F5}", point.x, point.y, point.z);
            }
            // A wrist joint is about a palm length away from the handle.
            // These rotations let the checks use each rig's own reachGrip.
            void Wrist(int index)
            {
                var q = OpenVCO.World.WornPlace.Turned(bones[index], actor.transform);
                steps.AppendFormat(CultureInfo.InvariantCulture, "\t{0:F6} {1:F6} {2:F6} {3:F6}", q.x, q.y, q.z, q.w);
            }
            Wrist(19);
            Wrist(24);
            // Stock geometry is off the muzzle axis. Record the visible fist
            // and the live holder's axes for an independent mesh check.
            if (view.BodyData.Stock != null)
            {
                var palm = bones[19].TransformPoint(OpenVCO.World.LeftBlow.V(view.BodyData.Stock.Palm));
                var p = inverse.MultiplyPoint3x4(palm);
                steps.AppendFormat(CultureInfo.InvariantCulture, "\t{0:F5} {1:F5} {2:F5}", p.x, p.y, p.z);
            }
            log.Append(frame).Append('\t').Append(actor.CurrentClip);
            void Point(Vector3 p) => log.AppendFormat(CultureInfo.InvariantCulture, "\t{0:F5} {1:F5} {2:F5}", p.x, p.y, p.z);
            foreach (var bone in bones) Point(inverse.MultiplyPoint3x4(bone.position));
            foreach (var mesh in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var part = view.BodyData.Parts.Find(p => p.Mesh == mesh.sharedMesh);
                if (part == null || !part.IsHandItem || part.Bone < 0 || part.Bone >= mesh.bones.Length) continue;
                var holder = mesh.bones[part.Bone];
                if (!holder) continue;
                // The axe handle can be offset from the model axis. Record
                // the actual palm and closest point on the fitted shaft, also
                // while the shoulder holder is carrying the weapon.
                if (actor.Shaft != null && part.Bone == OpenVCO.World.ShaftHand.Holding &&
                    string.Equals(part.Part.Section, "Weapon", StringComparison.OrdinalIgnoreCase))
                {
                    var palm = inverse.MultiplyPoint3x4(bones[19].TransformPoint(OpenVCO.World.LeftBlow.V(actor.Shaft.Palm)));
                    var at = inverse.MultiplyPoint3x4(holder.position);
                    var turn = OpenVCO.World.WornPlace.Turned(holder, actor.transform);
                    actor.Shaft.Nearest(OpenVCO.World.LeftBlow.N(palm), OpenVCO.World.LeftBlow.N(at),
                        OpenVCO.World.LeftBlow.N(turn), out var on, out _);
                    steps.AppendFormat(CultureInfo.InvariantCulture, "\t{0:F5} {1:F5} {2:F5}\t{3:F5} {4:F5} {5:F5}",
                        palm.x, palm.y, palm.z, on.X, on.Y, on.Z);
                }
                var matrix = inverse * holder.localToWorldMatrix * view.BodyData.Skeleton.Bindposes[part.Bone] *
                    OpenVCO.Rendering.ActorFactory.ToUnity(part.Mount);
                if (view.BodyData.Stock != null && string.Equals(part.Part.Section, "Weapon", StringComparison.OrdinalIgnoreCase))
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 axis = matrix.GetColumn(i);
                        steps.AppendFormat(CultureInfo.InvariantCulture, "\t{0:F6} {1:F6} {2:F6}", axis.x, axis.y, axis.z);
                    }
                log.Append('\t').Append(part.Part.Section);
                Point(matrix.MultiplyPoint3x4(Vector3.zero));
                Point(matrix.MultiplyPoint3x4(part.Axis * part.Reach));
                Point(matrix.MultiplyPoint3x4(part.Axis * (part.Reach - part.Length)));
            }
            steps.AppendLine();
            log.AppendLine();
        }

        System.Collections.IEnumerator Film(string folder, int frames, float fps, int at, string command)
        {
            Directory.CreateDirectory(folder);
            string note = "";
            var trace = _weaponTrace ? new StringBuilder() : null;
            // Keep event indices separate from the per-frame geometry. A smoke
            // particle can linger across several shots, especially during a volley.
            var shots = _weaponTrace ? new StringBuilder() : null;
            var grips = _weaponTrace ? new StringBuilder() : null;
            var steps = _weaponTrace ? new StringBuilder() : null;
            var poses = _weaponTrace ? new StringBuilder() : null;
            OpenVCO.World.SheathedWeapon worn = null;
            int frame = 0;
            OpenVCO.World.ActorAnimator actor = null;
            OpenVCO.World.OffhandArm arm = null;
            var contacts = _weaponTrace ? new StringBuilder() : null;
            void Contact(string hand, OpenVCO.Formats.Animation.AnimationEvent e)
            {
                string name = e.Name?.Trim() ?? "";
                if (name.StartsWith("asub", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("pat", StringComparison.OrdinalIgnoreCase))
                    contacts.Append(frame).Append('\t').Append(hand).Append('\t').AppendLine(name);
            }
            void Other(OpenVCO.Formats.Animation.AnimationEvent e) => Contact("OffHand", e);
            void Right(OpenVCO.Formats.Animation.AnimationEvent e)
            {
                Contact("Weapon", e);
                if (string.Equals(e.Name?.Trim(), "pat39", StringComparison.OrdinalIgnoreCase))
                    shots.Append(frame).AppendLine("\tWeapon");
            }
            void Left() => shots.Append(frame).AppendLine("\tOffHand");
            if (trace != null)
            {
                var self = NetSession.Instance?.Client?.World.Self;
                var view = self != null && WorldController.Instance != null ? WorldController.Instance.ViewOf(self.Id) : null;
                if (view != null)
                {
                    actor = view.Animator;
                    if (actor) actor.EventFired += Right;
                    view.TryGetComponent(out worn);
                    if (view.TryGetComponent(out arm)) { arm.ShotFired += Left; arm.EventFired += Other; }
                }
            }
            Time.captureDeltaTime = 1f / Mathf.Clamp(fps, 5f, 120f);
            // The renderer takes the mix off the device: nothing is heard at the machine while a film is made. Only then the effects sound.
            var config = OpenVCO.Core.ClientConfig.Current;
            int effects = config.SoundVolume, music = config.MusicVolume;
            var mix = _filmSound && AudioRenderer.Start() ? new System.Collections.Generic.List<float>() : null;
            int ears = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : AudioSettings.speakerMode == AudioSpeakerMode.Stereo ? 2 : 0;
            if (mix != null && ears == 0) { AudioRenderer.Stop(); mix = null; note = "no sound: neither mono nor stereo"; }
            if (mix != null) { config.SoundVolume = 100; config.MusicVolume = 0; OpenVCO.Audio.VcoAudio.Ensure().ApplyVolumes(); }
            try
            {
                for (int f = 0; f < frames; f++)
                {
                    frame = f;
                    if (f == at) { try { note = Run(command); } catch (Exception e) { note = "error " + e.Message; } }
                    yield return new WaitForEndOfFrame();
                    if (mix != null)
                        using (var part = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * ears, Unity.Collections.Allocator.Temp))
                        {
                            if (part.Length > 0 && AudioRenderer.Render(part)) mix.AddRange(part.ToArray());
                        }
                    if (trace != null)
                    {
                        TraceWeapons(trace, steps, f);
                        TracePose(poses, f);
                        grips.Append(f).Append('\t').Append(worn ? worn.Describe() : "-")
                            .Append('\t').AppendLine(arm ? arm.Describe() : "-");
                    }
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    try { File.WriteAllBytes(Path.Combine(folder, f.ToString("0000", CultureInfo.InvariantCulture) + ".jpg"), tex.EncodeToJPG(92)); }
                    finally { Destroy(tex); }
                }
            }
            finally
            {
                if (mix != null)
                {
                    config.SoundVolume = effects; config.MusicVolume = music;
                    OpenVCO.Audio.VcoAudio.Ensure().ApplyVolumes();
                    AudioRenderer.Stop();
                    WriteWav(Path.Combine(folder, "sound.wav"), mix, ears, AudioSettings.outputSampleRate);
                }
                Time.captureDeltaTime = 0f;
                if (actor) actor.EventFired -= Right;
                if (arm) { arm.ShotFired -= Left; arm.EventFired -= Other; }
            }
            if (trace != null)
            {
                File.WriteAllText(Path.Combine(folder, "weapons.tsv"), trace.ToString());
                File.WriteAllText(Path.Combine(folder, "shots.tsv"), shots.ToString());
                File.WriteAllText(Path.Combine(folder, "contacts.tsv"), contacts.ToString());
                File.WriteAllText(Path.Combine(folder, "grips.tsv"), grips.ToString());
                File.WriteAllText(Path.Combine(folder, "steps.tsv"), steps.ToString());
                File.WriteAllText(Path.Combine(folder, "bones.tsv"), poses.ToString());
            }
            File.WriteAllText(Path.Combine(folder, "done.txt"), note);
        }

        static System.Collections.IEnumerator Shot(string path)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally { Destroy(tex); }
        }

        System.Collections.IEnumerator ShotWithCursor(string path, int state, int x, int y)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                var cur = OpenVCO.UI.VcoCursor.FrameOf(state);
                if (cur != null)
                    for (int cy = 0; cy < cur.height; cy++)
                        for (int cx = 0; cx < cur.width; cx++)
                        {
                            // cursor rows run bottom-up like the screen texture; the hotspot is its top-left pixel
                            int sx = x + cx, sy = tex.height - 1 - y - (cur.height - 1 - cy);
                            if (sx < 0 || sy < 0 || sx >= tex.width || sy >= tex.height) continue;
                            var c = cur.GetPixel(cx, cy);
                            if (c.a <= 0f) continue;
                            tex.SetPixel(sx, sy, Color.Lerp(tex.GetPixel(sx, sy), new Color(c.r, c.g, c.b, 1f), c.a));
                        }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally { Destroy(tex); }
        }

        /// <summary>Centre of the entity's pick volume (what a click must hit).</summary>
        static Vector3 PickPoint(OpenVCO.World.EntityView v)
        {
            foreach (var col in v.GetComponents<Collider>()) if (col.enabled) return col.bounds.center;
            return v.transform.position + Vector3.up * 0.9f;
        }

        static string Screen(Vector3 world)
        {
            var cam = Camera.main;
            if (cam == null) return "-1 -1";
            var s = cam.WorldToScreenPoint(world);
            if (s.z < 0) return "-1 -1";
            return Mathf.RoundToInt(s.x) + " " + Mathf.RoundToInt(UnityEngine.Screen.height - s.y);
        }

        static string Status(GameClient c)
        {
            var sb = new StringBuilder();
            var ui = GameUi.Instance;
            sb.Append("flow ").Append(GameFlow.Instance != null ? GameFlow.Instance.State.ToString() : "?")
              .Append(" screen ").Append(ui != null && ui.Screen != null ? ui.Screen.GetType().Name : "-")
              .Append(" size ").Append(UnityEngine.Screen.width).Append('x').Append(UnityEngine.Screen.height).Append('\n');
            if (c != null && c.State == ClientState.InWorld)
            {
                var me = c.World.Self;
                var p = me.PositionAt(GameClient.Now);
                sb.Append("self ").Append(me.Id).Append(' ').Append(me.Name).Append(" scene ").Append(c.World.SceneId).Append(" at ").Append(F(p.X)).Append(' ').Append(F(p.Z))
                  .Append(" kind ").Append(me.Kind).Append(" HP ").Append(me.Int("HP")).Append('/').Append(me.Int("MaxHP"))
                  .Append(" SP ").Append(me.Int("SP")).Append('/').Append(me.Int("MaxSP")).Append(" money ").Append(me.Int("Money"))
                  .Append(" level ").Append(me.Int("Level")).Append(" ActionSet ").Append(me.Int("ActionSet")).Append('\n');
                sb.Append("target ").Append(ui != null ? ui.TargetId : 0).Append(" attack ").Append(WorldController.AttackTarget)
                  .Append(" hovered ").Append(WorldController.Hovered != null ? WorldController.Hovered.Entity.Id : 0).Append(" cursor ").Append(VcoCursor.Current).Append(" sailTarget ").Append(F(WorldController.LastSailTarget.x)).Append(' ').Append(F(WorldController.LastSailTarget.z)).Append('\n');
                sb.Append("sceneName ").Append(c.World.SceneProperties.TryGetValue("Name", out object n) ? n : "-").Append('\n');
                var self = WorldController.Instance != null ? WorldController.Instance.ViewOf(me.Id) : null;
                if (self != null) sb.Append("selfScreen ").Append(Screen(self.transform.position + Vector3.up)).Append(" anim ").Append(self.State).Append(" y ").Append(F(self.transform.position.y))
                    .Append(" view ").Append(F(self.transform.position.x)).Append(' ').Append(F(self.transform.position.z)).Append(" yaw ").Append(F(self.transform.eulerAngles.y)).Append('\n');
            }
            sb.Append("music ").Append(OpenVCO.Audio.VcoAudio.Ensure().CurrentMusic ?? "-").Append(" actorSounds ").Append(OpenVCO.Audio.ActorSounds.Fired).Append(" [").Append(string.Join(",", OpenVCO.Audio.ActorSounds.Recent)).Append(']')
              .Append(" camPatches ").Append(OpenVCO.CameraRig.CameraPatches.Count);
            var cam0 = Camera.main;
            var selfV = WorldController.Instance != null ? WorldController.Instance.ViewOf(1) : null;
            if (cam0 != null && selfV != null) sb.Append(" camDist ").Append(F(Vector3.Distance(cam0.transform.position, selfV.transform.position)));
            var cn = c != null ? c.World.TextTables : null;
            if (cn != null) { sb.Append(" buffs"); foreach (var r in cn.Rows(10, 1)) sb.Append(' ').Append(r.Key); }
            sb.Append('\n');
            var sfx = OpenVCO.World.SeaBattleFx.Instance;
            var cfx = OpenVCO.World.CombatFx.Instance;
            if (sfx != null || cfx != null)
                sb.Append("seafx alerts ").Append(sfx != null ? sfx.Alerts : 0).Append(" rams ").Append(sfx != null ? sfx.Rams : 0)
                  .Append(" boardings ").Append(sfx != null ? sfx.Boardings : 0).Append(" exp+ ").Append(sfx != null ? sfx.LastExpGain : 0)
                  .Append(" broadsides ").Append(cfx != null ? cfx.Broadsides : 0).Append(" volleys ").Append(cfx != null ? cfx.Volleys : 0)
                  .Append(" seaEvents ").Append(sfx != null ? sfx.SeaEvents : 0).Append(' ').Append(sfx != null ? sfx.LastSeaEvent : "")
                  .Append(" last '").Append(sfx != null ? sfx.LastAlert : "").Append("'\n");
            var wfx = OpenVCO.World.SeaWeaponFx.Instance;
            if (wfx != null)
                sb.Append("seaweapons mines ").Append(wfx.MinesShown).Append(" blasts ").Append(wfx.Blasts).Append(" accidents ").Append(wfx.Accidents)
                  .Append(" splashes ").Append(wfx.Splashes).Append(" throws ").Append(wfx.Throws).Append('\n');
            if (OpenVCO.World.MineAim.Instance != null && (OpenVCO.World.MineAim.Instance.Active || OpenVCO.World.MineAim.Instance.Placed > 0))
                sb.Append(OpenVCO.World.MineAim.Instance.Describe()).Append('\n');
            if (ui != null)
            {
                sb.Append("open");
                foreach (var panel in ui.Panels) if (panel.IsOpen) sb.Append(' ').Append(panel.GetType().Name);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        string _camMotion = "not measured";
        System.Collections.IEnumerator CamMotion(float seconds)
        {
            var oc = UnityEngine.Object.FindAnyObjectByType<OpenVCO.CameraRig.OrbitCamera>();
            var cam = Camera.main;
            if (oc == null || cam == null || oc.Target == null) { _camMotion = "no camera"; yield break; }
            float until = Time.unscaledTime + seconds, step = 0f, speed = 0f, jerk = 0f, last = 0f, low = 90f, high = -90f, slowest = 0f;
            int frames = 0, turns = 0, sign = 0;
            Vector3 off = default; float pitch = 0f;
            while (Time.unscaledTime < until && cam != null && oc != null && oc.Target != null)
            {
                yield return new WaitForEndOfFrame();
                float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
                var now = cam.transform.position - oc.Target.position;
                float p = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
                if (frames++ > 0)
                {
                    float v = (p - pitch) / dt;
                    step = Mathf.Max(step, (now - off).magnitude);
                    speed = Mathf.Max(speed, Mathf.Abs(v));
                    jerk = Mathf.Max(jerk, Mathf.Abs(p - pitch - last));
                    slowest = Mathf.Max(slowest, dt);
                    int s = v > 0.5f ? 1 : v < -0.5f ? -1 : 0;
                    if (s != 0 && sign != 0 && s != sign) turns++;
                    if (s != 0) sign = s;
                    last = p - pitch;
                }
                low = Mathf.Min(low, p); high = Mathf.Max(high, p);
                off = now; pitch = p;
            }
            _camMotion = "frames " + frames + " slowest " + F(slowest * 1000f) + " ms, largest step " + step.ToString("0.000", CultureInfo.InvariantCulture) + " units, tilt " + F(low) + ".." + F(high)
                + ", fastest " + F(speed) + " deg/s, most sudden change " + jerk.ToString("0.000", CultureInfo.InvariantCulture) + " deg a frame, up/down turns " + turns;
        }

        static string Entities(GameClient c, float radius)
        {
            if (c == null) return "no client";
            var sb = new StringBuilder();
            var me = c.World.Self.PositionAt(GameClient.Now);
            foreach (var e in c.World.Entities.Values)
            {
                var p = e.PositionAt(GameClient.Now);
                float d = Mathf.Sqrt((p.X - me.X) * (p.X - me.X) + (p.Z - me.Z) * (p.Z - me.Z));
                if (d > radius) continue;
                var v = WorldController.Instance != null ? WorldController.Instance.ViewOf(e.Id) : null;
                sb.Append(e.Id).Append('\t').Append(e.Category).Append('\t').Append(e.Name).Append('\t').Append(F(d))
                  .Append("\tsel ").Append(e.Int("SelectState", -1)).Append("\tm ").Append(e.Model)
                  .Append("\thp ").Append(e.Int("RatioHP", -1)).Append("\tat ").Append(F(p.X)).Append(' ').Append(F(p.Z))
                  .Append("\tscreen ").Append(v != null ? Screen(PickPoint(v)) : "-1 -1")
                  .Append("\tview ").Append(v != null ? F(v.transform.position.x) + " " + F(v.transform.position.y) + " " + F(v.transform.position.z) + (v.gameObject.activeInHierarchy ? "" : " inactive") : "-")
                  .Append("\tdead ").Append(e.Int("Dead")).Append("\tstate ").Append(v != null ? v.State + (v.IsCorpse ? " corpse" : "") + " " + v.LastAction : "-").Append('\n');
            }
            return sb.ToString();
        }

        static string Items(GameClient c, string which)
        {
            if (c == null) return "no client";
            var sb = new StringBuilder();
            foreach (var view in c.World.Views.Values)
            {
                if (which.Length > 0 && view.Id.ToString(CultureInfo.InvariantCulture) != which) continue;
                foreach (var pair in view.Items)
                    sb.Append(view.Id).Append(':').Append(pair.Key).Append('\t').Append(UiText.ItemName(pair.Value))
                      .Append(" x").Append(UiText.Int(pair.Value, "Amount", 1)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Active UI objects whose name contains the text: name, centre and size in client pixels, label text.</summary>
        static string UiFind(string text)
        {
            var sb = new StringBuilder();
            var corners = new Vector3[4];
            int n = 0;
            foreach (var rt in UnityEngine.Object.FindObjectsByType<RectTransform>())
            {
                if (!rt.gameObject.activeInHierarchy || rt.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var canvas = rt.GetComponentInParent<Canvas>();
                if (canvas == null) continue;
                rt.GetWorldCorners(corners);
                var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]), b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                var label = rt.GetComponentInChildren<UnityEngine.UI.Text>();
                sb.Append(NodePath(rt)).Append('\t').Append(Mathf.RoundToInt((a.x + b.x) / 2)).Append(' ').Append(Mathf.RoundToInt(UnityEngine.Screen.height - (a.y + b.y) / 2))
                  .Append('\t').Append(Mathf.RoundToInt(b.x - a.x)).Append('x').Append(Mathf.RoundToInt(b.y - a.y))
                  .Append('\t').Append(label != null ? label.text.Replace('\n', ' ') : "").Append('\n');
                if (++n >= 40) break;
            }
            return sb.ToString();
        }

        /// <summary>Every button, field, slider and item cell on the screen whose middle takes no click, and what lies over it (the face button of the
        /// chat lay under the shortcut bar at 1024x768). A line each: path, middle, cover.</summary>
        static string Covered()
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (events == null) return "no event system";
            var sb = new StringBuilder();
            var corners = new Vector3[4];
            var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            int seen = 0, covered = 0;
            void Look(RectTransform rt)
            {
                var canvas = rt.GetComponentInParent<Canvas>();
                if (canvas == null) return;
                rt.GetWorldCorners(corners);
                var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Vector2 at = RectTransformUtility.WorldToScreenPoint(cam, (corners[0] + corners[2]) / 2);
                // scrolled out of its list
                for (var up = rt.parent; up != null; up = up.parent)
                    if ((up.GetComponent<UnityEngine.UI.RectMask2D>() != null || up.GetComponent<UnityEngine.UI.Mask>() != null) && !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)up, at, cam)) return;
                seen++;
                hits.Clear();
                events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events) { position = at }, hits);
                Transform top = hits.Count > 0 ? hits[0].gameObject.transform : null;
                if (top != null && (top == rt || top.IsChildOf(rt))) return;
                bool outside = at.x < 0 || at.y < 0 || at.x > UnityEngine.Screen.width || at.y > UnityEngine.Screen.height;
                covered++;
                sb.Append(NodePath(rt)).Append('\t').Append(Mathf.RoundToInt(at.x)).Append(' ').Append(Mathf.RoundToInt(UnityEngine.Screen.height - at.y))
                  .Append('\t').Append(outside ? "outside the screen" : top != null ? "under " + NodePath(top) : "takes no click").Append('\n');
            }
            foreach (var part in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Selectable>())
                if (part.isActiveAndEnabled && part.IsInteractable()) Look((RectTransform)part.transform);
            foreach (var cell in UnityEngine.Object.FindObjectsByType<OpenVCO.UI.ItemSlot>())
                if (cell.isActiveAndEnabled && cell.GetComponent<UnityEngine.UI.Selectable>() == null) Look((RectTransform)cell.transform);
            return covered + " of " + seen + " without a click at " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height + "\n" + sb;
        }

        static string NodePath(Transform t)
        {
            string p = t.name;
            for (int i = 0; i < 2 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        static OpenVCO.UI.ItemSlot FindSlot(string window, string cell)
        {
            if (!OpenVCO.UI.VcoUi.OpenWindows.TryGetValue(window, out var w) || w == null) return null;
            foreach (var s in w.GetComponentsInChildren<OpenVCO.UI.ItemSlot>(false))
                if (s.name == cell) return s;
            return null;
        }

        static string HeldText()
        {
            var h = OpenVCO.UI.ItemSlot.Held;
            if (h == null) return "holding nothing";
            string name = h.Payload is System.Collections.Generic.IDictionary<string, object> d && d.TryGetValue("Name", out var n) ? System.Convert.ToString(n) : System.Convert.ToString(h.Payload);
            return "holding " + name + " (view " + h.View + " index " + h.Index + (h.Tag != 0 ? " tag " + h.Tag : "") + ", from " + (h.Origin != null ? h.Origin.name : "?") + ")";
        }
    }
}
