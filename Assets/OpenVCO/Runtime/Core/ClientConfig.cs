using System;
using System.IO;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>User settings persisted to persistentDataPath/openvco.json.
    /// ClientPath points at the original game's "voyage" folder; assets are read from it at runtime
    /// and never copied into the project.</summary>
    [Serializable]
    public sealed class ClientConfig
    {
        /// <summary>Default install: the 0.70 client (Sept 2009, the primary target); beta 1.21 still works.</summary>
        public const string DefaultClientPath = @"C:\Games\Voyage Century Online 0.70\voyage";
        /// <summary>The pre-0.70 default (beta 1.21); configs that still hold it move to the 0.70 install when it exists.</summary>
        public const string Beta121ClientPath = @"C:\Games\Voyage Century Online\voyage";
        public string ClientPath = DefaultClientPath;
        /// <summary>Settings schema: 2 = 0.70 is the default target, 3 = mouse roles follow the install's system_set.ini,
        /// 4 = Auto loot defaults to Yes.</summary>
        public int ConfigVersion = 4;
        public bool OfflineMode = true;          // play on the local server (Start-Server.cmd) against bots
        /// <summary>Offline mode: spawn the bundled server when none listens on 127.0.0.1:ListPort (off: start it with
        /// Start-Server.cmd; -startserver on the command line turns it on for one run).</summary>
        public bool AutoStartLocalServer = false;
        /// <summary>0.70 login "Save Account": keep the account name for the next start (off: the field starts empty).</summary>
        public bool SaveAccount = true;
        /// <summary>0.70 server list "Record the servers you log onto often." (Login_set.INI [LastServer] Save, shipped 1):
        /// remember the last server entered and show it in the field next to the box (the install's file is never written).</summary>
        public bool RecordServer = true;
        /// <summary>Name of the last server entered (0.70 server list field).</summary>
        public string LastServer = "";
        /// <summary>Game option "Enable cheats (local game only)" (Control Panel GAME FUNCTIONS, default No): the server this
        /// computer runs for offline play (auto-started by the client or Start-Server.cmd) is started with --local-cheats-file
        /// pointing at this file and, while this is true, lets the players on this computer use its GM commands (/money, /go,
        /// /devstate ...; the server's docs/gm-commands.md). Read by the server live. Never sent to any server: a remote server's
        /// owners decide who may use GM commands there.</summary>
        public bool EnableCheats = false;
        /// <summary>"Profession outfits in shops" (the launcher's Options, default No): the local server reads this from the same file
        /// when it starts and then lets merchants sell the profession outfits. The game itself only keeps the value, so that
        /// saving its settings does not drop it.</summary>
        public bool OutfitVendors = false;
        /// <summary>Server exe for offline mode; empty = auto (see <see cref="ResolveServerExecutable"/>).</summary>
        public string ServerExecutable = "";
        [NonSerialized] public string Password = "player";
        public string ServerHost = "127.0.0.1";
        public int ListPort = 3000;
        public int GamePort = 3001;
        public string Account = "player";
        public int BotCount = 3;
        /// <summary>Offline mode: living bot population hosted by the local server (abstract + promoted to full near the player).</summary>
        public int Population = 1000;
        /// <summary>Offline mode: max bots simulated as full clients at once (those near the player / in the party).</summary>
        public int FullBots = 20;

        // ---- Control Panel options (defaults = the shipped system_set.ini) ----------------------------------------
        /// <summary>OPERATION page ([con]): mouse button per role, 0 left, 1 middle, 2 right. Defaults come from the install's
        /// system_set.ini (<see cref="ApplyInstallControls"/>): beta 1.21 select 0 / camera 0 / move 2 (left drag orbits),
        /// 0.70 select 0 / camera 2 / move 0 (left selects and walks, right drag orbits; live 0.70, audit 101).</summary>
        public int ControlSelect = 0, ControlCamera = 0, ControlMove = 2;

        /// <summary>Mouse roles from system_set.ini [con] of the configured install (the shipped defaults).</summary>
        public void ApplyInstallControls()
        {
            try
            {
                string path = Path.Combine(ClientPath ?? "", "system_set.ini");
                if (!File.Exists(path)) return;
                var con = OpenVCO.Formats.Ini.IniFile.Load(path).GetSection("con");
                if (con == null) return;
                ControlSelect = Mathf.Clamp(con.GetInt("select") ?? ControlSelect, 0, 2);
                ControlCamera = Mathf.Clamp(con.GetInt("camera") ?? ControlCamera, 0, 2);
                ControlMove = Mathf.Clamp(con.GetInt("move") ?? ControlMove, 0, 2);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] system_set.ini [con]: " + e.Message); }
        }
        /// <summary>GAME FUNCTIONS ([game]): team and buy (others may invite / ask to trade; told to the server by AutoPlayHelpers.Allows),
        /// lookname (permanent player names), showmap (small-map background), ShowMapName (NPC names on the big map). The
        /// counter-attack (retort) is the character's own setting: AutopilotProfile.PassiveAttack.</summary>
        public bool AllowTeam = true, AllowTrade = true, ShowPlayerNames = false, SmallMapBack = true, BigMapNames = true;
        /// <summary>SET CHAT ([chat]): receive ordinary / private / common / party chat / battle info.</summary>
        public bool ChatNormal = true, ChatPrivate = true, ChatPublic = true, ChatTeam = true, ChatFight = true;
        /// <summary>SET CHAT "Use custom color" for normal / private / public / team / city / guild lines: 0xRRGGBB, -1 = the game's own.</summary>
        public int[] ChatColors = new int[0];
        public int ChatColorOf(int kind) => ChatColors != null && kind >= 0 && kind < ChatColors.Length ? ChatColors[kind] : -1;
        /// <summary>GAME FUNCTIONS ([game]): PromptMessage (the window of an "[Information]" line) and TabPlayer (TAB also chooses players).</summary>
        public bool InformationWindow = true, TabPlayers = false;
        public int ChatBackground = 82; // ~61% black, as BBO (user choice; 0.70 default 20)
        /// <summary>SET DISPLAY ([display]): brightness 0..1000 (default 475), preset name and custom flags.</summary>
        public int Brightness = 475;
        public string DisplayType = "display_custom";
        public bool FxPlayer = true, DynamicLight = true, SceneShadow = true, WaterReflection = true, WaterBubbles = true, WaterRipple = true;
        public int FxParticles = 100, FxOthers = 20, ReflectionAmount = 100, RoleShadow = 100, ModelDistance = 75;
        /// <summary>SET SOUND ([sound]) 0..100.</summary>
        public int SoundVolume = 100, MusicVolume = 100;
        /// <summary>SET SOUND "Voices" 0..100 (Audio/PeopleVoices.cs), 0 = off; -1 = never set: as loud as the other sounds, so that an
        /// update is not suddenly heard by a player who plays without sound.</summary>
        public int VoiceVolume = -1;
        public int VoicePercent => VoiceVolume < 0 ? SoundVolume : VoiceVolume;
        /// <summary>0.70 Control Panel "OldAction" (system_set.ini [game] OldAction; the install's file is never written):
        /// -1 = follow system_set.ini, 1 = old action set (resource/animation), 0 = the new set (resource/animation_new).</summary>
        public int OldAction = -1;

        // ---- OpenVCO extensions (defaults = the original 1.21 behaviour) ---------------------------------------------
        /// <summary>SET DISPLAY "Weather effects" of the city weather (World/Sky/CityWeatherFx.cs): 2 detailed, 1 simple (fewer drops,
        /// no splashes, puddles or rings on the water), 0 off (sky, light and sound still follow the weather).</summary>
        public int WeatherEffects = 2;
        /// <summary>SET DISPLAY "Lightning flashes": off, no lightning brightens the screen anywhere (light-sensitive players);
        /// the thunder stays.</summary>
        public bool LightningFlashes = true;
        /// <summary>Windows can be dragged by their background. The original's cannot: a drag over a window orbits the
        /// camera (second audit section 28), so this is off by default.</summary>
        public bool DraggableWindows = false;
        /// <summary>Game option "Show firing arcs (OpenVCO)" (Control Panel GAME FUNCTIONS): faint broadside sectors on the
        /// water around the own ship, red while the fire target is inside one (World/Sea/FiringArcs.cs). An OpenVCO addition:
        /// 0.70 draws the arcs only on the minimap (dlgMap) and has no such setting, so this is off by default.</summary>
        public bool ShowFiringArcs = false;
        /// <summary>Game option "Market price in tooltips" (Control Panel GAME FUNCTIONS): the "Market price: 1,234" line at
        /// the bottom of item tips (UI/MarketQuotes.cs, the server's market, docs/market-prices.md). An OpenVCO addition, on
        /// by default; No hides the line.</summary>
        public bool MarketPriceInTooltips = true;
        /// <summary>The window an NPC talks in (Control Panel OPERATION "Conversation window"): 0 OpenVCO's (default, also for
        /// players who update), 1 the classic one of 0.70. Switches at once.</summary>
        public int ConversationWindow = 0;
        /// <summary>Letters of OpenVCO's conversation window: 0 normal, 1 large.</summary>
        public int ConversationTextSize = 0;
        /// <summary>Volume (0..100, on top of SET SOUND) of UI click sounds (tabs, buttons). Inaudible in the original
        /// (most of those files are not installed), so kept low.</summary>
        public int UiClickVolume = 15;
        /// <summary>Graphics option "HD textures": load upscaled overrides (.dds/.png made by the local night job
        /// VCO/hd-pipeline) from <see cref="HdTexturePath"/> instead of the original .tx when one exists. Nothing changes
        /// while the folder is absent; textures already loaded keep their source until the next start.</summary>
        public bool HdTextures = true;
        public const string DefaultHdTexturePath = @"C:\Games\OpenVCO-HD";
        public string HdTexturePath = DefaultHdTexturePath;

        /// <summary>A Bounty Bay Online 1.9 install's "voyage" folder with loose RESOURCE files (not the packed BBO-client copy),
        /// read only for the few pictures the 0.70 install lacks (docs/proprietary-assets.md section B, e.g. the big map's
        /// "my position" button). Empty or missing: those extras are left out.</summary>
        public const string DefaultBboPath = "";
        public string BboPath = DefaultBboPath;

        /// <summary>Character packs (alternative player models, separate downloads): besides the Models folder next to the game,
        /// these folders (';'-separated) are scanned for &lt;pack&gt;/model.json. Empty = only the Models folder.</summary>
        public string CharacterPacksPath = "";
        /// <summary>Our own item, ship and prop models (docs/item-models.md): besides StreamingAssets/ItemModels, these folders
        /// (';'-separated) are searched first, e.g. a delivery folder while a model is being made. Empty = only the shipped
        /// ones. Not the Models folder: that is for character packs.</summary>
        public string ItemModelsPath = "";
        /// <summary>Rooms of our own (docs/item-models.md, "Rooms"): besides StreamingAssets/Rooms, these folders (';'-separated) are
        /// searched first, for a room being made. Empty = only the shipped ones.</summary>
        public string RoomsPath = "";
        /// <summary>Most characters drawn with a character pack model at once; the others keep the native look.</summary>
        public int MaxPackAvatars = 24;
        /// <summary>Character pack chosen at creation for own characters (by character name): shown in character select and sent
        /// to the server (/charmodel) on entering the world, so other players and the paper doll see it too.</summary>
        public System.Collections.Generic.List<CharacterModelChoice> CharacterModels = new System.Collections.Generic.List<CharacterModelChoice>();
        /// <summary>Where the player left movable HUD parts and notices (chat history, System Broadcast): UiDragHandle.</summary>
        public System.Collections.Generic.List<WindowPlace> WindowPlaces = new System.Collections.Generic.List<WindowPlace>();

        public WindowPlace WindowPlace(string name) => WindowPlaces?.Find(p => p.Name == name);

        public void SetWindowPlace(string name, Vector2 at)
        {
            WindowPlaces ??= new System.Collections.Generic.List<WindowPlace>();
            var place = WindowPlace(name);
            if (place == null) WindowPlaces.Add(place = new WindowPlace { Name = name });
            place.X = at.x;
            place.Y = at.y;
        }

        /// <summary>The pack id chosen for an own character, or null (the native look).</summary>
        public string CharacterModelOf(string character)
        {
            if (string.IsNullOrEmpty(character) || CharacterModels == null) return null;
            foreach (var c in CharacterModels)
                if (string.Equals(c.Name, character, StringComparison.OrdinalIgnoreCase)) return string.IsNullOrEmpty(c.Model) ? null : c.Model;
            return null;
        }

        /// <summary>Remembers (model null / empty: forgets) the pack of an own character and saves the settings.</summary>
        public void SetCharacterModel(string character, string model)
        {
            if (string.IsNullOrEmpty(character)) return;
            CharacterModels ??= new System.Collections.Generic.List<CharacterModelChoice>();
            WindowPlaces ??= new System.Collections.Generic.List<WindowPlace>();
            CharacterModels.RemoveAll(c => string.Equals(c.Name, character, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(model)) CharacterModels.Add(new CharacterModelChoice { Name = character, Model = model });
            Save();
        }
        /// <summary>Graphics option "Water quality" (Control Panel SET DISPLAY): 0 Original (the faithful Sea.dll look),
        /// 1 Enhanced (default: wind-driven waves, reflections, shore swash and foam), 2 Enhanced High. See World/Sea/EnhancedWater.cs.</summary>
        public int WaterQuality = 1;
        // Zero until SET DISPLAY has been used to choose a size or mode.
        public int ScreenWidth, ScreenHeight;
        public bool Windowed;
        public int FpsLimit; // 0 keeps the original uncapped frame rate.
        /// <summary>Game option "Auto Navigate" (Control Panel GAME FUNCTIONS): the high-seas button that sails the ship to a
        /// chosen port's berth and stops on any encounter (Game/AutoNavigator.cs). Off hides the button and ends a voyage.</summary>
        public bool AutoNavigate = true;
        /// <summary>Auto Navigate's recent destinations: berth scene ids, newest first.</summary>
        public int[] AutoNavigateRecent = new int[0];
        /// <summary>Game option "Find NPC" (Control Panel GAME FUNCTIONS): the land button / Ctrl+J that walks to an NPC of the
        /// city group and opens his dialogue, stopping on any attack (Game/NpcFinderController.cs). Off hides it and ends a walk.</summary>
        public bool FindNpc = true;
        /// <summary>Control Panel OPERATION "Swift Stride view effect": the darker screen edge and the slightly wider view while
        /// Swift Stride is on (Game/SwiftStride.cs). Off: neither, the status icon stays.</summary>
        public bool SwiftStrideView = true;
        /// <summary>Game option "Drag and drop items" (Control Panel GAME FUNCTIONS): false (default) = the original's sticky
        /// item move (a left click picks an item up, its icon is the cursor, the next left click puts it down, a right click
        /// or Escape cancels; UI/ItemPickup.cs); true = drag and drop. Both send the same requests.</summary>
        public bool DragAndDropItems = false;
        /// <summary>Game option "Auto loot" (Control Panel GAME FUNCTIONS): true (default, OpenVCO) = everything a kill drops is
        /// taken at once, without the window, each article with its "[Gain]" notice (UI/GainNotices.cs); false = the original
        /// spoils window (dlgCollect, item view 25: a click takes an item) (UI/Panels/LootPanel.cs).</summary>
        public bool AutoLoot = true;
        /// <summary>Game option "Spoils of the sea" (Control Panel GAME FUNCTIONS): the small list of what a sunk or taken ship left
        /// (UI/SeaFinds.cs). No: the chat lines and the notice boxes only.</summary>
        public bool SeaSpoilsWindow = true;
        /// <summary>Control Panel OPERATION "Camera collision": the follow camera stops at the solid geometry of every land
        /// scene, towns included (CameraRig.CameraPatches). No = the original (collision in caves, interiors and the wild only).</summary>
        public bool CameraCollision = true;
        /// <summary>OPERATION "Fade objects in the way": posts, trees and people between the camera and the player are dithered.</summary>
        public bool CameraFade = true;
        /// <summary>OPERATION "Free camera": pitch from slightly below the horizon to almost straight down, zoom from 1.5 m to
        /// ~3x the original far limit (larger at sea); No = the 0.70 limits (vidicon.ini). On the world map
        /// the usual view stays until the player tilts it (3 deg above the horizon to straight down).</summary>
        public bool FreeCamera = true;
        /// <summary>OPERATION "Camera follows behind": the view turns behind the player / ship while it moves.</summary>
        public bool CameraFollowBehind = false;
        /// <summary>Last camera view per context (yaw, pitch, distance): land, sea, world map.</summary>
        public float[] CameraLand = new float[0], CameraSea = new float[0], CameraMap = new float[0];
        /// <summary>The line about the Home key was shown when the player first tilted the world map's view.</summary>
        public bool MapViewHintSeen = false;
        /// <summary>Find NPC: open the dialogue on arrival (false: only walk there).</summary>
        public bool FindNpcTalk = true;
        /// <summary>Find NPC's recent picks: NPC ids, newest first.</summary>
        public int[] FindNpcRecent = new int[0];
        /// <summary>Game language (Settings and Control Panel GAME FUNCTIONS "Language"): en (default), de, fr, es, tr, zh
        /// (OpenVCO.Formats.I18n.Languages). The UI is translated by Core/Loc.cs; the login tells the server, which sends its
        /// text in that language. English wherever a table has no translation.</summary>
        public string Language = "en";

        public string ResourcePath => Path.Combine(ClientPath, "resource");

        string _versionFor, _version;
        /// <summary>"0.70" or "1.21" (OpenVCO.Formats.ClientVersion.Detect) for <see cref="ClientPath"/>; null when it is no install.</summary>
        public string InstallVersion
        {
            get
            {
                if (_versionFor != ClientPath) { _versionFor = ClientPath; try { _version = OpenVCO.Formats.ClientVersion.Detect(ClientPath); } catch (Exception) { _version = null; } }
                return _version;
            }
        }
        /// <summary>True when the configured install is the 0.70 client.</summary>
        public bool Is070 => InstallVersion == OpenVCO.Formats.ClientVersion.V070;
        /// <summary>The wire protocol to imitate: 0.70 for a 0.70 install, the beta's otherwise.</summary>
        public OpenVCO.Protocol.ProtocolVersion ProtocolVersion => Is070 ? OpenVCO.Protocol.ProtocolVersion.V070 : OpenVCO.Protocol.ProtocolVersion.Beta121;
        /// <summary>"0.70" / "beta 1.21" / "unknown" for labels.</summary>
        public static string DescribeVersion(string path)
        {
            string v = null;
            try { v = OpenVCO.Formats.ClientVersion.Detect(path); } catch (Exception) { }
            return v == OpenVCO.Formats.ClientVersion.V070 ? "0.70" : v == OpenVCO.Formats.ClientVersion.V121 ? "beta 1.21" : "unknown";
        }

        // Installed releases keep their profile and generated world together. An editor or
        // standalone development build still has the original per-user Unity preferences.
        static string FilePath => Path.Combine(!Application.isEditor && File.Exists(Path.Combine(AppFolder, "installed.local"))
            ? AppFolder : Application.persistentDataPath, "openvco.json");
        public static string FilePathForDisplay => FilePath;

        static ClientConfig _current;
        public static ClientConfig Current => _current ??= WithArguments(Load());

        // settings that hold a value of this run only: field name -> what openvco.json keeps, what the run uses
        readonly System.Collections.Generic.Dictionary<string, (object Saved, object Run)> _forRun = new System.Collections.Generic.Dictionary<string, (object, object)>();

        /// <summary>Gives a setting another value for this run (command line, captures, audits). <see cref="Save"/> keeps
        /// writing the player's own value, unless the player changes the setting during the run.</summary>
        public void ForRun(string field, object value)
        {
            var f = typeof(ClientConfig).GetField(field) ?? throw new ArgumentException("no setting " + field);
            _forRun[field] = (_forRun.TryGetValue(field, out var o) && Equals(f.GetValue(this), o.Run) ? o.Saved : f.GetValue(this), value);
            f.SetValue(this, value);
        }

        /// <summary>The settings as openvco.json gets them: without the values that are for this run only.</summary>
        string SavedJson()
        {
            var run = new System.Collections.Generic.List<(System.Reflection.FieldInfo Field, object Value)>();
            foreach (var o in _forRun)
            {
                var f = typeof(ClientConfig).GetField(o.Key);
                if (Equals(f.GetValue(this), o.Value.Run)) { run.Add((f, o.Value.Run)); f.SetValue(this, o.Value.Saved); }
            }
            try { return JsonUtility.ToJson(this, true); }
            finally { foreach (var (f, v) in run) f.SetValue(this, v); }
        }

        /// <summary>"-account NAME" on the command line logs in with that account (automation: a fresh character).
        /// Everything set here goes through <see cref="ForRun"/>, so it is never saved (tools/ClientChecks).</summary>
        static ClientConfig WithArguments(ClientConfig c)
        {
            var args = ClientArgs.All;
            int i = Array.IndexOf(args, "-account");
            if (i >= 0 && i + 1 < args.Length) c.ForRun(nameof(Account), args[i + 1]);
            // -listport N: the list server of this run (an agent's own test server), the saved ListPort is untouched
            int lp = Array.IndexOf(args, "-listport");
            if (lp >= 0 && lp + 1 < args.Length && int.TryParse(args[lp + 1], out int listPort) && listPort > 0) c.ForRun(nameof(ListPort), listPort);
            // -itemmodels DIR: a folder of our own models being tested (docs/item-models.md), the saved ItemModelsPath is untouched
            int im = Array.IndexOf(args, "-itemmodels");
            if (im >= 0 && im + 1 < args.Length) c.ForRun(nameof(ItemModelsPath), args[im + 1]);
            // -rooms DIR: a folder of rooms being tested, the saved RoomsPath is untouched
            int ro = Array.IndexOf(args, "-rooms");
            if (ro >= 0 && ro + 1 < args.Length) c.ForRun(nameof(RoomsPath), args[ro + 1]);
            // -lang CODE: the language of this run (QA pictures), the saved Language is untouched
            int la = Array.IndexOf(args, "-lang");
            if (la >= 0 && la + 1 < args.Length) c.ForRun(nameof(Language), OpenVCO.Formats.I18n.Languages.Normalize(args[la + 1]));
            // -bots N: playerbots hosted by the local server for this run (QA playthroughs), the saved BotCount is untouched
            int b = Array.IndexOf(args, "-bots");
            if (b >= 0 && b + 1 < args.Length && int.TryParse(args[b + 1], out int bots) && bots >= 0) c.ForRun(nameof(BotCount), bots);
            // Quick Start presets (Game/QuickStart.cs) may name the account and the playerbots of the run
            var quick = Game.QuickStart.Active;
            if (quick != null && !string.IsNullOrWhiteSpace(quick.Account) && i < 0) c.ForRun(nameof(Account), quick.Account.Trim());
            if (quick != null && quick.Bots >= 0 && b < 0) c.ForRun(nameof(BotCount), quick.Bots);
            return c;
        }

        public static ClientConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var loaded = JsonUtility.FromJson<ClientConfig>(File.ReadAllText(FilePath)) ?? new ClientConfig();
                    // configs written before 0.70 became the target (no ConfigVersion in the file) kept the beta default
                    if (!File.ReadAllText(FilePath).Contains("\"ConfigVersion\""))
                    {
                        if (string.Equals(NormalizeClientPath(loaded.ClientPath)?.TrimEnd('\\', '/'), Beta121ClientPath, StringComparison.OrdinalIgnoreCase)
                            && Directory.Exists(Path.Combine(DefaultClientPath, "resource")))
                        {
                            Debug.Log("[OpenVCO] config: default install moved from beta 1.21 to 0.70 (" + DefaultClientPath + ")");
                            loaded.ClientPath = DefaultClientPath;
                        }
                        loaded.ConfigVersion = 2;
                        loaded.Save();
                    }
                    // schema 3: the mouse roles were the beta's (0/0/2) for every install; untouched ones now follow the
                    // install's system_set.ini (0.70: right drag turns the camera)
                    if (loaded.ConfigVersion < 3)
                    {
                        if (loaded.ControlSelect == 0 && loaded.ControlCamera == 0 && loaded.ControlMove == 2) loaded.ApplyInstallControls();
                        loaded.ConfigVersion = 3;
                        loaded.Save();
                    }
                    // schema 4: Auto loot became the default (it was No, the original spoils window, before)
                    if (loaded.ConfigVersion < 4)
                    {
                        loaded.AutoLoot = true;
                        loaded.ConfigVersion = 4;
                        loaded.Save();
                    }
                    // An external generator never rewrites an active player's profile.
                    string enable = Path.Combine(AppFolder, "GameData", "HD-job", "enable-next-start");
                    if (!Application.isEditor && File.Exists(enable) && File.Exists(Path.Combine(AppFolder, "installed.local")))
                    {
                        loaded.HdTexturePath = Path.Combine(AppFolder, "GameData", "HD");
                        loaded.HdTextures = true;
                        try { loaded.Save(); File.Delete(enable); } catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    return loaded;
                }
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] config unreadable, using defaults: {e.Message}"); }
            var c = new ClientConfig();
            c.ApplyInstallControls();
            c.Save();
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, SavedJson());
        }

        /// <summary>Developer publish output (dotnet publish src/VoyageCentury.Server -p:PublishProfile=win-x64).</summary>
        public const string DevServerExecutable = @"..\vco-server-emulator\publish\win-x64\VoyageCentury.Server.exe";
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        public const string ServerExeName = "VoyageCentury.Server.exe";
#else
        public const string ServerExeName = "VoyageCentury.Server";
#endif

        /// <summary>Folder of the player exe (the project folder in the editor).</summary>
        public static string AppFolder
        {
            get
            {
                string dir = Path.GetDirectoryName(Application.dataPath);
                if (Application.platform == RuntimePlatform.OSXPlayer && dir.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                    return Path.GetDirectoryName(dir);
                return dir;
            }
        }

        /// <summary>The server exe offline mode starts: an explicitly configured one, else the one bundled next to the player
        /// (Server/ beside OpenVCO2007.exe, copied by the build), else the developer publish output. Null when none exists;
        /// <paramref name="tried"/> lists the places looked at.</summary>
        public string ResolveServerExecutable(out System.Collections.Generic.List<string> tried)
        {
            tried = new System.Collections.Generic.List<string>();
            var candidates = new System.Collections.Generic.List<string>();
            // older openvco.json files saved the developer path as the setting: treat it as "auto"
            if (!string.IsNullOrWhiteSpace(ServerExecutable) && !string.Equals(ServerExecutable, DevServerExecutable, StringComparison.OrdinalIgnoreCase))
                candidates.Add(ServerExecutable);
            candidates.Add(Path.Combine(AppFolder, "Server", ServerExeName));
            candidates.Add(Path.Combine(AppFolder, ServerExeName));
            candidates.Add(DevServerExecutable);
            foreach (string c in candidates)
            {
                tried.Add(c);
                try { if (File.Exists(c)) return Path.GetFullPath(c); }
                catch (Exception) { }
            }
            return null;
        }

        /// <summary>Accepts the "voyage" folder or its parent ("Voyage Century Online"); returns the folder holding resource/.</summary>
        public static string NormalizeClientPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return path;
            path = path.Trim().Trim('"');
            try
            {
                if (Directory.Exists(Path.Combine(path, "resource"))) return path;
                string inner = Path.Combine(path, "voyage");
                if (Directory.Exists(Path.Combine(inner, "resource"))) return inner;
            }
            catch (Exception) { }
            return path;
        }

        /// <summary>Likely install folders of the original client that hold its resources (first-run setup).</summary>
        public static System.Collections.Generic.List<string> FindInstalls()
        {
            var found = new System.Collections.Generic.List<string>();
            var roots = new System.Collections.Generic.List<string>
            {
                AppFolder, Path.Combine(AppFolder, ".."),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games"),
            };
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                    if (d.DriveType == DriveType.Fixed && d.IsReady) { roots.Add(d.RootDirectory.FullName); roots.Add(Path.Combine(d.RootDirectory.FullName, "Games")); }
            }
            catch (Exception) { }
            string[] names = { "voyage", "Voyage Century Online", "VCO", "Voyage Century" };
            void Try(string p)
            {
                string n = NormalizeClientPath(p);
                var probe = new ClientConfig { ClientPath = n };
                if (!string.IsNullOrEmpty(n) && probe.ClientLooksValid(out _))
                {
                    string full = Path.GetFullPath(n);
                    if (!found.Exists(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase))) found.Add(full);
                }
            }
            foreach (string r in roots)
            {
                if (string.IsNullOrEmpty(r)) continue;
                foreach (string n in names) Try(Path.Combine(r, n));
            }
            string[] names070 = { "Voyage Century Online 0.70", "VCO 0.70", "Voyage Century 0.70" };
            foreach (string r in roots)
                if (!string.IsNullOrEmpty(r)) foreach (string n in names070) Try(Path.Combine(r, n));
            Try(DefaultClientPath);
            Try(Beta121ClientPath);
            // 0.70 first: it is the primary target
            found.Sort((a, b) => (OpenVCO.Formats.ClientVersion.Detect(a) == OpenVCO.Formats.ClientVersion.V070 ? 0 : 1)
                .CompareTo(OpenVCO.Formats.ClientVersion.Detect(b) == OpenVCO.Formats.ClientVersion.V070 ? 0 : 1));
            return found;
        }

        public bool ClientLooksValid(out string reason)
        {
            if (string.IsNullOrWhiteSpace(ClientPath)) { reason = "No client folder set"; return false; }
            if (!Directory.Exists(ResourcePath)) { reason = $"No resource folder at {ResourcePath}"; return false; }
            if (!File.Exists(Path.Combine(ResourcePath, "ini", "window", "control.ini")) && !File.Exists(Path.Combine(ResourcePath, "INI", "WINDOW", "control.ini")))
            { reason = "resource/ini/window/control.ini missing (not a Voyage Century 0.70 or 1.21 install?)"; return false; }
            if (!Directory.Exists(Path.Combine(ResourcePath, "MODELS"))) { reason = "resource/MODELS missing"; return false; }
            reason = null;
            return true;
        }
    }

    /// <summary>A moved HUD part or notice window (ClientConfig.WindowPlaces): anchored position.</summary>
    [Serializable]
    public sealed class WindowPlace
    {
        public string Name;
        public float X, Y;
    }

    /// <summary>An own character's character pack (ClientConfig.CharacterModels).</summary>
    [Serializable]
    public sealed class CharacterModelChoice
    {
        public string Name;
        public string Model;
    }
}
