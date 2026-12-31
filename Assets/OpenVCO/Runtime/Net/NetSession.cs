using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Client;
using OpenVCO.Client.Hosting;
using OpenVCO.Core;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.Net
{
    /// <summary>Owns the headless GameClient (shared with bots) and, in offline mode, the local server process.
    /// All client events are raised from Pump() on the Unity main thread.</summary>
    public sealed class NetSession : MonoBehaviour
    {
        public static NetSession Instance { get; private set; }
        public GameClient Client { get; private set; }
        public ServerProcess LocalServer { get; private set; }
        public string Status { get; private set; } = "idle";

        public static NetSession Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[OpenVCO NetSession]");
            DontDestroyOnLoad(go);
            return Instance = go.AddComponent<NetSession>();
        }

        /// <summary>
        /// Offline mode: the local server runs on its own (Start-Server.cmd next to the player: 127.0.0.1, list port
        /// ListPort); this checks that it listens and returns its list port. Only with the option "Start local server
        /// automatically" (openvco.json AutoStartLocalServer, or -startserver on the command line) does the client spawn one
        /// itself when nothing listens. That server runs on the same port, so a second game or Start-Server.cmd finds it, and it
        /// saves and stops when this client ends, however it ends (ServerProcess.WatchesParent).
        /// </summary>
        public async Task<int> EnsureServerAsync(ClientConfig cfg)
        {
            if (!cfg.OfflineMode) return cfg.ListPort;
            if (LocalServer != null && !LocalServer.HasExited) return LocalServer.ListPort;
            Status = "looking for the local server...";
            if (await ProbeAsync("127.0.0.1", cfg.ListPort, 1500)) { LocalServerSeen = true; return cfg.ListPort; }
            LocalServerSeen = false;
            if (!cfg.AutoStartLocalServer && !AutoStartArgument) throw new LocalServerNotRunningException(cfg.ListPort);
            {
                Status = "starting local server...";
                string exe = cfg.ResolveServerExecutable(out var tried);
                if (exe == null)
                    throw new InvalidOperationException("The local server was not found. Looked for " + ClientConfig.ServerExeName + " in:\n"
                        + string.Join("\n", tried) + "\nRebuild the player (it bundles the server in Server/) or set ServerExecutable in " + ClientConfig.FilePathForDisplay + ".");
                Debug.Log("[OpenVCO] local server " + exe);
                try
                {
                    LocalServer = await ServerProcess.StartAsync(new ServerProcessOptions
                    {
                        ServerPath = exe,
                        WaitsForFile = file => Status = file == null ? "starting local server..." : $"waiting for a save file that another program has locked: {file}",
                        ListPort = cfg.ListPort,
                        StopWithParent = true,
                        ClientPath = cfg.ClientPath,
                        Bots = 0,                                        // legacy scripted BotDirector off
                        StartTimeout = TimeSpan.FromMinutes(3), // safety margin: the server reports Ready in seconds now (population warms up after it)
                    ExtraArguments = "--playerbots " + cfg.BotCount + " --population " + cfg.Population + " --full-bots " + cfg.FullBots // OpenVCO.Bots playerbots hosted by the server
                        // Options "Enable cheats (local game only)": this local server reads EnableCheats from openvco.json, live
                        + " --local-cheats-file \"" + ClientConfig.FilePathForDisplay + "\"",
                    });
                }
                catch (Exception e)
                {
                    // somebody else's server came up on this world meanwhile (a second game, Start-Server.cmd): play on that one
                    if (await ProbeAsync("127.0.0.1", cfg.ListPort, 1500)) { LocalServerSeen = true; return cfg.ListPort; }
                    string failure = DescribeStartFailure(exe, e);
                    throw new InvalidOperationException(e is SaveFileStartException save ? DescribeSaveFile(save) : failure, e);
                }
                LocalServer.Output += line => Debug.Log("[server] " + line);
                // The job object ends the server on the spot, without a save: only for a server too old to watch this process.
                if (!LocalServer.WatchesParent) ChildProcessJob.Adopt(LocalServer.ProcessId);
            }
            return LocalServer.ListPort;
        }

        /// <summary>The server left the save files as they are and did not start: which file, and what to do.</summary>
        static string DescribeSaveFile(SaveFileStartException save)
            => save.Damaged
                ? $"The game could not start: the save file with your characters is damaged.\n{save.File}\nIt was left as it is. Copy its folder to a safe place, then put back accounts.json from a backup."
                : $"The game could not start: another program has locked a save file.\n{save.File}\nNothing was changed or lost. Close the program that uses it (backup, virus scanner, cloud folder, editor) or restart the computer, then try again.";

        /// <summary>A short, readable reason for a failed server start (the full output goes to server-start.log).</summary>
        static string DescribeStartFailure(string exe, Exception e)
        {
            string detail = e.Message ?? "";
            string logPath = System.IO.Path.Combine(Application.persistentDataPath, "server-start.log");
            try { System.IO.File.WriteAllText(logPath, exe + "\n" + e); } catch (Exception) { }
            Debug.LogWarning("[OpenVCO] local server failed to start: " + e);
            var lines = new List<string>();
            foreach (string l in detail.Split('\n'))
            {
                string t = l.Trim();
                if (t.Length == 0 || t.StartsWith("server failed to start", StringComparison.Ordinal)) continue;
                lines.Add(t.Length > 120 ? t.Substring(0, 117) + "..." : t);
            }
            string tail = lines.Count == 0 ? "(no output)" : string.Join("\n", lines.GetRange(Math.Max(0, lines.Count - 2), Math.Min(2, lines.Count)));
            string why = e is System.ComponentModel.Win32Exception ? "Windows could not run it"
                : detail.StartsWith("server failed to start", StringComparison.Ordinal) ? "it stopped, or did not report ready within 30 s" : "it could not be run";
            return "The local server could not start (" + why + ").\n" + exe + "\n" + tail + "\nFull log: " + logPath;
        }

        /// <summary>The list server's game servers (server-select screen).</summary>
        public async Task<IReadOnlyList<ServerEntry>> GetServersAsync(ClientConfig cfg)
        {
            int listPort = await EnsureServerAsync(cfg);
            Status = "fetching the server list...";
            var servers = await GameClient.GetServerListAsync(cfg.OfflineMode ? "127.0.0.1" : cfg.ServerHost, listPort, TimeSpan.FromSeconds(10));
            Status = "server list received";
            return servers;
        }

        /// <summary>Connects (to the chosen game server, or the list's first) and logs in; returns the character list.</summary>
        public async Task<CharacterListMessage> ConnectAndLoginAsync(ClientConfig cfg, ServerEntry server = null)
        {
            int listPort = await EnsureServerAsync(cfg);
            Status = "connecting...";
            Client?.Dispose();
            string host = cfg.OfflineMode ? "127.0.0.1" : cfg.ServerHost;
            if (server != null && !string.IsNullOrEmpty(server.Address) && server.Address != "0.0.0.0" && !cfg.OfflineMode) host = server.Address;
            Client = new GameClient(new GameClientOptions
            {
                Host = host,
                ListPort = listPort,
                // On a slow local drive the first scene can be queued behind population loading.
                ResponseTimeout = TimeSpan.FromSeconds(cfg.OfflineMode ? 120 : 15),
                GamePort = server != null ? server.Port : 0,
                Account = cfg.Account,
                Password = cfg.Password,
                // the wire order of the client generation whose files are drawn (docs/protocol.md section 12)
                ClientVersion = cfg.ProtocolVersion,
                // the server sends its text in this language (login tail "OVL:xx"; the original servers ignore it)
                Language = OpenVCO.Core.Loc.LoginLanguage,
                // halls and dungeons of our own (Rooms/RoomView): the doors open, no doorkeeper
                OpensRooms = true,
            });
            // the autopilot knows the server's lines by their English words
            Client.ToEnglish = OpenVCO.Core.Loc.ToEnglish;
            Debug.Log("[OpenVCO] client install " + (cfg.InstallVersion ?? "unknown") + ", protocol " + cfg.ProtocolVersion);
            Client.Disconnected += e => { Status = "disconnected" + (e != null ? ": " + e.Message : ""); Debug.LogWarning("[OpenVCO] " + Status); };
            await Client.ConnectAsync();
            Status = "logging in...";
            var list = await Client.LoginAsync();
            Status = "logged in";
            return list;
        }

        /// <summary>-startserver on the command line: spawn the local server when none listens (QA, one-exe play).</summary>
        public static bool AutoStartArgument => Array.IndexOf(Environment.GetCommandLineArgs(), "-startserver") >= 0;

        /// <summary>Last probe result of the offline server (login screen status line).</summary>
        public bool? LocalServerSeen { get; private set; }

        /// <summary>True when something accepts a TCP connection on host:port within timeoutMs.</summary>
        public static async Task<bool> ProbeAsync(string host, int port, int timeoutMs)
        {
            using (var tcp = new System.Net.Sockets.TcpClient())
            {
                try
                {
                    var connect = tcp.ConnectAsync(host, port);
                    var done = await Task.WhenAny(connect, Task.Delay(timeoutMs));
                    if (done != connect) return false;
                    await connect;
                    return tcp.Connected;
                }
                catch (Exception) { return false; }
            }
        }

        float _nextProbe;
        bool _probing;
        /// <summary>Refreshes <see cref="LocalServerSeen"/> every 2 s (login screen); no-op online or while a spawned server runs.</summary>
        public void PollLocalServer(ClientConfig cfg)
        {
            if (!cfg.OfflineMode || _probing || Time.unscaledTime < _nextProbe) return;
            if (LocalServer != null && !LocalServer.HasExited) { LocalServerSeen = true; return; }
            _probing = true;
            _nextProbe = Time.unscaledTime + 2f;
            ProbeAsync("127.0.0.1", cfg.ListPort, 800).ContinueWith(t =>
            {
                LocalServerSeen = t.Status == TaskStatus.RanToCompletion && t.Result;
                _probing = false;
            });
        }

        Task _saving;

        void OnEnable() => Application.wantsToQuit += SaveBeforeQuit;
        void OnDisable() => Application.wantsToQuit -= SaveBeforeQuit;

        /// <summary>The X, Alt+F4 and Quit: the window stays, with a message, until the server this client started has saved.</summary>
        bool SaveBeforeQuit()
        {
            var server = LocalServer;
            if (server == null || server.HasExited) return true;
            if (_saving == null)
            {
                Game.GameFlow.Instance?.ShowSaving();
                _saving = Task.Run(() => server.Stop());
            }
            return _saving.IsCompleted;
        }

        void Update()
        {
            Client?.Pump();
            if (_saving != null && _saving.IsCompleted) { Game.QuitReason.Mark("the local server has saved after a quit"); Application.Quit(); }
        }

        void OnApplicationQuit() => Shutdown();
        void OnDestroy() => Shutdown();

        /// <summary>Drops the game connection but keeps the local server running (logout, back to login).</summary>
        public void Disconnect()
        {
            try { Client?.Disconnect(); } catch (Exception) { }
            Client = null;
            Status = "idle";
        }

        public void Shutdown()
        {
            try { Client?.Disconnect(); } catch (Exception) { }
            Client = null;
            try { LocalServer?.Stop(); LocalServer?.Dispose(); } catch (Exception) { }
            LocalServer = null;
        }
    }

    /// <summary>Offline mode without auto-start: nothing listens on the local list port (start Start-Server.cmd).</summary>
    public sealed class LocalServerNotRunningException : InvalidOperationException
    {
        public LocalServerNotRunningException(int port)
            : base("Local server not running - start Start-Server.cmd (next to OpenVCO2007.exe), wait for \"Ready\", then Retry.\n(nothing listens on 127.0.0.1:" + port + ")") { }
    }
}
