using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using OpenVCO.Core;
using OpenVCO.Game;
using UnityEngine;

namespace OpenVCO.ClientChecks
{
    /// <summary>A run with command-line overrides must leave the player's openvco.json and quickstart-last.json as they are.
    /// The models of the townsfolk are checked as well (TownChecks). Exit code 0 when every check passes, 1 otherwise. Works in a temporary folder.</summary>
    static class Program
    {
        /// <summary>Every option that replaces a setting: arguments, the setting, its value in the run.</summary>
        static readonly (string Args, string Field, object Value)[] Overrides =
        {
            ("-account qa1", nameof(ClientConfig.Account), "qa1"),
            ("-listport 4310", nameof(ClientConfig.ListPort), 4310),
            ("-bots 7", nameof(ClientConfig.BotCount), 7),
            ("-lang de", nameof(ClientConfig.Language), "de"),
            ("-itemmodels D:/models", nameof(ClientConfig.ItemModelsPath), "D:/models"),
            ("-rooms D:/rooms", nameof(ClientConfig.RoomsPath), "D:/rooms"),
            ("-quickstart-file PRESETS -quickstart qa", nameof(ClientConfig.Account), "presetqa"),
            ("-quickstart-file PRESETS -quickstart qa", nameof(ClientConfig.BotCount), 9),
        };

        static int _failed;
        static string _root, _config, _last, _args;

        static int Main()
        {
            if (Environment.GetEnvironmentVariable("ONLY_LEFT_SOUNDS") != null) { LeftSounds.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", ".."))); return _failed == 0 ? 0 : 1; }
            if (Environment.GetEnvironmentVariable("ONLY_BODIES") != null) { BodyRoomChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", ".."))); return _failed == 0 ? 0 : 1; }
            if (Environment.GetEnvironmentVariable("ONLY_SHOULDERS") != null) { ShoulderLimits.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", ".."))); return _failed == 0 ? 0 : 1; }
            _root = Path.Combine(Path.GetTempPath(), "openvco-clientchecks-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Application.persistentDataPath = Path.Combine(_root, "data");
                Application.dataPath = Path.Combine(_root, "project", "Assets");
                _config = Path.Combine(_root, "data", "openvco.json");
                _last = Path.Combine(_root, "data", "quickstart-last.json");
                _args = Path.Combine(_root, "project", "Temp", "openvco-agent", "args.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(_config));
                Directory.CreateDirectory(Path.GetDirectoryName(_args));
                File.WriteAllText(Path.Combine(_root, "presets.json"), "{\"Active\":\"\",\"Presets\":[{\"Name\":\"qa\",\"Account\":\"presetqa\",\"Bots\":9,\"Scene\":1024002}]}");

                foreach (var o in Overrides) NotSaved(o.Args, o.Field, o.Value);
                NotSaved(string.Join(" ", Overrides.Take(4).Select(o => o.Args)), nameof(ClientConfig.ListPort), 4310);
                PlayersChoiceIsSaved();
                CapturesAreNotSaved();
                LastSession();
                EveryOptionIsListed();
                HatUnderCloth();
                TownChecks.Run(Check);
                ArmChecks.Run(Check);
                CreatureChecks.Run(Check);
                StanceChecks.Run(Check);
                HealthDelayChecks.Run(Check);
                PackTrailChecks.Run(Check);
                PackGaitChecks.Run(Check);
                OwnRigChecks.Run(Check, _root);
                LeftBlowChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                ShaftHandChecks.Run(Check);
                FistPointChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                GainNumberChecks.Run(Check);
                SlotFitChecks.Run(Check);
                ShipPictureChecks.Run(Check);
                ProvisionsChecks.Run(Check);
                LentBonesChecks.Run(Check, Runtime());
                EntryWaitChecks.Run(Check);
                HammerClickChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                WearFileChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                HandAxeChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                ArmLimits.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                ShoulderLimits.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                BodyRoomChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                LeftSounds.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..")));
                SkinChecks.Run(Check);
                TextureSizeChecks.Run(Check, _root);
                InputChecks.Run(Check, Runtime());
                OptionTipChecks.Run(Check, Runtime());
                RouteWindowChecks.Run(Check, Runtime());
                SkillTipChecks.Run(Check, Runtime());
                SpokenTextChecks.Run(Check, Runtime());
                WindowTextChecks.Run(Check, Runtime());
                SettingUseChecks.Run(Check, Runtime());
                ServerWordChecks.Run(Check, Runtime());
                GatherDotChecks.Run(Check, Runtime());
                ShopQuestionChecks.Run(Check);
                ShopRoomChecks.Run(Check, Runtime());
                ShipWindowChecks.Run(Check, Runtime());
                CompanyShipChecks.Run(Check, Runtime());
                SailChecks.Run(Check, Runtime());
                SeaHudChecks.Run(Check, Runtime());
                GroundSeatChecks.Run(Check);
                ChatChecks.Run(Check, Runtime());
                TabTargetChecks.Run(Check);
                StormMixChecks.Run(Check);
                FoeChecks.Run(Check, Runtime());
                DemandChecks.Run(Check);
                WallRiseChecks.Run(Check);
                ReportingChecks.Run(Check, Path.GetFullPath(Path.Combine(Runtime(), "..", "..", "..")), _root);
            }
            finally { try { Directory.Delete(_root, true); } catch (IOException) { } }
            Console.WriteLine(_failed == 0 ? "all checks passed" : _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "pass  " : "FAIL  ") + what);
            if (!ok) _failed++;
        }

        /// <summary>A new client start with these arguments, on the player's own files.</summary>
        static ClientConfig Start(string args)
        {
            typeof(ClientConfig).GetField("_current", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
            foreach (string f in new[] { "_resolved", "_testRun" }) typeof(QuickStart).GetField(f, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
            typeof(QuickStart).GetField("_active", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
            File.WriteAllText(_config, JsonUtility.ToJson(new ClientConfig { Account = "player", ListPort = 3000, BotCount = 2, ItemModelsPath = "C:/mine" }, true));
            File.WriteAllText(_last, "{\"Name\":\"Continue where I left off\",\"Account\":\"player\",\"Scene\":1024001,\"Pos\":\"1,2\"}");
            File.WriteAllText(_args, args.Replace("PRESETS", Path.Combine(_root, "presets.json")));
            return ClientConfig.Current;
        }

        static object Get(ClientConfig c, string field) => typeof(ClientConfig).GetField(field).GetValue(c);

        static void NotSaved(string args, string field, object value)
        {
            var c = Start(args);
            string before = File.ReadAllText(_config);
            Check(Equals(Get(c, field), value), args + ": the run uses " + field + " = " + value);
            c.Save();
            c.Save();
            Check(File.ReadAllText(_config) == before, args + ": openvco.json unchanged by a save");
            Check(Equals(Get(c, field), value), args + ": the run still uses it after the save");
        }

        static void PlayersChoiceIsSaved()
        {
            var c = Start("-account qa1 -listport 4310");
            c.Account = "other"; c.MusicVolume = 12;
            c.Save();
            var saved = JsonUtility.FromJson<ClientConfig>(File.ReadAllText(_config));
            Check(saved.Account == "other" && saved.MusicVolume == 12, "a setting the player changes during the run is saved");
            Check(saved.ListPort == 3000, "and the option beside it is not");
        }

        static void CapturesAreNotSaved()
        {
            var c = Start("");
            string before = File.ReadAllText(_config);
            c.ForRun("HdTextures", !c.HdTextures); c.ForRun("HdTextures", !c.HdTextures); c.ForRun("ClientPath", "D:/other");
            c.Save();
            Check(File.ReadAllText(_config) == before, "settings a capture or audit replaces (ForRun, twice too) are not saved");
        }

        /// <summary>An outfit with a turban, hood or veil shows no hat (Soldier96 ITEM-05); every other look stays as it is.</summary>
        static void HatUnderCloth()
        {
            var look = new Dictionary<string, int> { ["BodyType"] = 3402005, ["Hat"] = 4000193, ["CapColor"] = 2, ["Hair"] = 0 };
            var seen = World.HeadCloth.WithoutHiddenHat(look);
            Check(seen["Hat"] == 0 && seen["CapColor"] == 0 && seen["BodyType"] == 3402005 && look["Hat"] == 4000193, "a turban hides the hat, the worn look keeps it");
            foreach (int body in new[] { 3402007, 3402009, 3403111, 3401017 })
            {
                look["BodyType"] = body;
                Check(ReferenceEquals(World.HeadCloth.WithoutHiddenHat(look), look), "clothes " + body + " show the hat");
            }
            look["BodyType"] = 3402012;
            look["Hat"] = 0;
            Check(ReferenceEquals(World.HeadCloth.WithoutHiddenHat(look), look), "nothing to hide without a hat");
        }

        static void LastSession()
        {
            foreach (string args in new[] { "-account qa1", "-listport 4310", "-scene 1024002 -pos 5,6", "-quickstart Arena", "-quickstart-file PRESETS -quickstart qa", "-quickstart continue -listport 4310" })
            {
                Start(args);
                string before = File.ReadAllText(_last);
                QuickStart.RememberLast(1032999, 83f, 22.8f, false);
                Check(File.ReadAllText(_last) == before, args + ": quickstart-last.json unchanged");
            }
            foreach (string args in new[] { "", "-quickstart continue" })
            {
                Start(args);
                QuickStart.RememberLast(1032999, 83f, 22.8f, false);
                var p = JsonUtility.FromJson<QuickStartPreset>(File.ReadAllText(_last));
                Check(p.Scene == 1032999 && p.Account == "player", "\"" + args + "\": the player's own session is remembered");
            }
        }

        /// <summary>A new option in ClientConfig.WithArguments has to go through ForRun and into the list above; audits and
        /// captures must not write settings directly.</summary>
        static void EveryOptionIsListed()
        {
            string runtime = Runtime();
            string code = File.ReadAllText(Path.Combine(runtime, "Core", "ClientConfig.cs"));
            int at = code.IndexOf("static ClientConfig WithArguments(", StringComparison.Ordinal);
            string body = code.Substring(at, code.IndexOf("return c;", at, StringComparison.Ordinal) - at);
            Check(!Regex.IsMatch(body, @"\bc\.\w+\s*=[^=]"), "WithArguments sets nothing without ForRun");
            var listed = new HashSet<string>(Overrides.SelectMany(o => o.Args.Split(' ')));
            var missing = Regex.Matches(body, "\"(-[a-z]+)\"").Select(m => m.Groups[1].Value).Where(o => !listed.Contains(o)).ToList();
            Check(missing.Count == 0, "every option of WithArguments is in this check" + (missing.Count > 0 ? ": " + string.Join(", ", missing) + " missing" : ""));
            foreach (string f in Directory.GetFiles(Path.Combine(runtime, "Game"), "*.cs").Where(f => Regex.IsMatch(Path.GetFileName(f), "Audit|Capture|Sweep")))
                Check(!Regex.IsMatch(File.ReadAllText(f), @"\b(cfg|config|ClientConfig\.Current)\.[A-Z]\w*\s*=[^=>]"), Path.GetFileName(f) + " sets no setting without ForRun");
        }

        static string Runtime()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "Assets", "OpenVCO", "Runtime"))) return Path.Combine(d.FullName, "Assets", "OpenVCO", "Runtime");
            throw new InvalidOperationException("run it inside the client repository");
        }
    }
}
