using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Game;
using UnityEditor;
using UnityEngine;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// OpenVCO &gt; Quick Start: presets that boot Play mode straight into a game state (Game/QuickStart.cs). The active preset
    /// and the preset list live in UserSettings/OpenVCOQuickStart.json (per user, not committed). "None" = the normal login.
    /// The scene field searches the server's generated scene list (names from data/game/generated/scenes.json).
    /// </summary>
    public sealed class QuickStartWindow : EditorWindow
    {
        QuickStartFile _file;
        int _selected;
        string _search = "";
        Vector2 _scroll, _sceneScroll;
        static List<(int Id, string Name)> _scenes;

        [MenuItem("OpenVCO/Quick Start")]
        static void Open() => GetWindow<QuickStartWindow>("Quick Start");

        [MenuItem("OpenVCO/Quick Start (play active preset)")]
        static void PlayActive() => EditorApplication.EnterPlaymode();

        static QuickStartFile LoadOrCreate()
        {
            var f = QuickStart.LoadFile(QuickStart.EditorFilePath);
            if (f == null || f.Presets.Count == 0)
            {
                f = new QuickStartFile();
                f.Presets.AddRange(QuickStart.BuiltIn.Select(p => p.Copy()));
            }
            return f;
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(QuickStart.EditorFilePath));
            File.WriteAllText(QuickStart.EditorFilePath, JsonUtility.ToJson(_file, true));
        }

        static List<(int Id, string Name)> Scenes()
        {
            if (_scenes != null) return _scenes;
            _scenes = new List<(int Id, string Name)>();
            string exe = Core.ClientConfig.Current.ServerExecutable ?? "";
            foreach (string root in new[] { Path.GetDirectoryName(exe) ?? "", Path.Combine(Path.GetDirectoryName(exe) ?? "", "..", "..") })
            {
                string path = Path.Combine(root, "data", "game", "generated", "scenes.json");
                if (!File.Exists(path)) continue;
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), "\"Id\":\\s*(\\d+),\\s*\"Name\":\\s*\"([^\"]*)\""))
                    _scenes.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value));
                break;
            }
            return _scenes;
        }

        void OnGUI()
        {
            _file ??= LoadOrCreate();
            var names = new List<string> { "None (normal login)", QuickStart.ContinueName };
            names.AddRange(_file.Presets.Select(p => p.Name));
            int active = Mathf.Max(0, names.IndexOf(string.IsNullOrEmpty(_file.Active) ? names[0] : _file.Active));
            int chosen = EditorGUILayout.Popup("Active on Play", active, names.ToArray());
            if (chosen != active) { _file.Active = chosen == 0 ? "" : names[chosen]; Save(); }
            if (GUILayout.Button("Play with the active preset")) { Save(); EditorApplication.EnterPlaymode(); }
            EditorGUILayout.Space();

            _selected = Mathf.Clamp(_selected, 0, Mathf.Max(0, _file.Presets.Count - 1));
            _selected = EditorGUILayout.Popup("Edit preset", _selected, _file.Presets.Select(p => p.Name).ToArray());
            if (_file.Presets.Count == 0) return;
            var p = _file.Presets[_selected];
            EditorGUI.BeginChangeCheck();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            p.Name = EditorGUILayout.TextField("Name", p.Name);
            p.Account = EditorGUILayout.TextField(new GUIContent("Account", "empty = saved account; a missing character is created"), p.Account);
            p.Scene = EditorGUILayout.IntField("Scene id", p.Scene);
            _search = EditorGUILayout.TextField("Find scene", _search);
            if (_search.Length >= 2)
            {
                _sceneScroll = EditorGUILayout.BeginScrollView(_sceneScroll, GUILayout.Height(110));
                foreach (var (id, name) in Scenes().Where(s => s.Name.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) >= 0 || s.Id.ToString().Contains(_search)).Take(40))
                    if (GUILayout.Button(id + "  " + name, EditorStyles.miniButton)) { p.Scene = id; _search = ""; GUI.FocusControl(null); }
                EditorGUILayout.EndScrollView();
            }
            p.Pos = EditorGUILayout.TextField(new GUIContent("Position x,z", "empty = the scene's arrival point"), p.Pos);
            p.Sea = EditorGUILayout.Toggle("At sea (ship)", p.Sea);
            p.Hour = EditorGUILayout.IntSlider(new GUIContent("Hour (-1 = clock)"), p.Hour, -1, 23);
            p.Weather = EditorGUILayout.IntSlider(new GUIContent("Weather (-1 = world)"), p.Weather, -1, 10);
            p.Level = EditorGUILayout.IntField(new GUIContent("Fighting level (0 = keep)"), p.Level);
            p.Money = EditorGUILayout.IntField(new GUIContent("Money (-1 = keep)"), p.Money);
            p.Bots = EditorGUILayout.IntField(new GUIContent("Playerbots (-1 = saved)"), p.Bots);
            p.Repair = EditorGUILayout.Toggle("Repair ship", p.Repair);
            p.Female = EditorGUILayout.Toggle(new GUIContent("Female (new character)", "A character created for an empty account is female"), p.Female);
            EditorGUILayout.HelpBox(p.DevStateCommand() ?? "(no state change)", MessageType.None);
            EditorGUILayout.EndScrollView();
            if (EditorGUI.EndChangeCheck()) Save();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("New")) { _file.Presets.Add(new QuickStartPreset { Name = "Preset " + (_file.Presets.Count + 1) }); _selected = _file.Presets.Count - 1; Save(); }
            if (GUILayout.Button("Duplicate")) { var c = p.Copy(); c.Name += " copy"; _file.Presets.Add(c); _selected = _file.Presets.Count - 1; Save(); }
            if (GUILayout.Button("Delete") && _file.Presets.Count > 1) { _file.Presets.RemoveAt(_selected); _selected = 0; Save(); }
            if (GUILayout.Button("Reset built-ins")) { _file = new QuickStartFile { Active = _file.Active }; _file.Presets.AddRange(QuickStart.BuiltIn.Select(x => x.Copy())); Save(); }
            EditorGUILayout.EndHorizontal();
        }
    }
}
