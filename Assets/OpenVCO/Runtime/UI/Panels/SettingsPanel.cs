using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Small settings dialog of the login screen (the original had none: login.ini pointed at the server): client install
    /// path, offline mode (local server exe + bot count) or the online list server host/port. Saved to openvco.json.
    /// </summary>
    public sealed class SettingsPanel : UiPanel
    {
        InputField _path, _exe, _bots, _host, _port;
        Toggle _offline, _weather, _flashes, _drag, _hd, _light;
        InputField _click;
        Text _note, _language;
        int _languageIndex;

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("openvcoSettings", "Settings", 460, 476);
            var t = w.transform;
            float y = 40;
            UiKit.Label(t, 18, y, 420, 16, "Original client folder (the one that contains resource\\):", 12, UiStyle.Caption);
            _path = UiKit.Input(t, 18, y + 18, 424, 21, "", false, 0, "inputPath");
            y += 50;
            _offline = Toggle(t, 18, y, "Offline: start a local server with bots");
            y += 26;
            UiKit.Label(t, 18, y + 3, 90, 16, "Server exe", 12, UiStyle.Caption);
            _exe = UiKit.Input(t, 108, y, 334, 21, "", false, 0, "inputExe");
            y += 28;
            UiKit.Label(t, 18, y + 3, 90, 16, "Bots", 12, UiStyle.Caption);
            _bots = UiKit.Input(t, 108, y, 60, 21, "", false, 3, "inputBots");
            _bots.contentType = InputField.ContentType.IntegerNumber;
            y += 34;
            UiKit.Label(t, 18, y + 3, 90, 16, "Online server", 12, UiStyle.Caption);
            _host = UiKit.Input(t, 108, y, 200, 21, "", false, 0, "inputHost");
            UiKit.Label(t, 316, y + 3, 40, 16, "port", 12, UiStyle.Caption);
            _port = UiKit.Input(t, 352, y, 90, 21, "", false, 5, "inputPort");
            _port.contentType = InputField.ContentType.IntegerNumber;
            y += 32;
            // OpenVCO extensions; the defaults are the original 1.21 behaviour
            _weather = Toggle(t, 18, y, "Weather effects (rain, splashes, wet streets)");
            y += 22;
            _flashes = Toggle(t, 18, y, "Lightning flashes (off for light-sensitive eyes)");
            y += 22;
            _drag = Toggle(t, 18, y, "Draggable windows (the original's cannot be moved)");
            y += 22;
            // Graphics: upscaled overrides from ClientConfig.HdTexturePath (VCO/hd-pipeline output), applied at the next start
            bool generator = HdGeneratorPanel.Available;
            _hd = Toggle(t, 18, y, generator ? "HD textures (next start)" : "HD textures (upscaled overrides, from the next start)");
            if (generator) UiKit.Button(t, 312, y - 2, 130, 21, "Generate HD", () => Ui.Panel<HdGeneratorPanel>().Show(), "btnGenerateHD");
            y += 22;
            _light = Toggle(t, 18, y, "Dynamic lighting (sun, moon and lamps light characters)");
            y += 24;
            UiKit.Label(t, 18, y + 3, 200, 16, "UI click volume (0..100)", 12, UiStyle.Caption);
            _click = UiKit.Input(t, 200, y, 60, 21, "", false, 3, "inputClick");
            _click.contentType = InputField.ContentType.IntegerNumber;
            y += 30;
            // game language (Core/Loc.cs): applied at Save, the server is told at the next login (in game at once)
            UiKit.Label(t, 18, y + 3, 120, 16, "Language", 12, UiStyle.Caption);
            UiKit.Button(t, 140, y, 120, 21, "", NextLanguage, "btnLanguage");
            _language = t.Find("btnLanguage").GetComponentInChildren<Text>();
            y += 28;
            _note = UiKit.Label(t, 18, y, 424, 30, "", 11, UiStyle.TextDim, TextAnchor.UpperLeft, "note", true);
            UiKit.Button(t, 140, 438, 80, 24, "Save", Save, "btnSave");
            UiKit.Button(t, 240, 438, 80, 24, "Cancel", Hide, "btnCancel");
            return w;
        }

        static int LanguageIndex(string code)
        {
            var all = OpenVCO.Formats.I18n.Languages.All;
            for (int i = 0; i < all.Count; i++) if (all[i].Code == OpenVCO.Formats.I18n.Languages.Normalize(code)) return i;
            return 0;
        }

        void NextLanguage()
        {
            _languageIndex = (_languageIndex + 1) % OpenVCO.Formats.I18n.Languages.All.Count;
            ShowLanguage();
        }

        // the language's own name (never translated: LocSweep finds no table entry for it)
        void ShowLanguage()
        {
            if (_language == null) return;
            _language.font = UiStyle.Font; // 简体中文 needs a face with CJK glyphs whatever the current language
            _language.text = OpenVCO.Formats.I18n.Languages.All[_languageIndex].Native;
        }

        static Toggle Toggle(Transform parent, float x, float y, string caption)
        {
            var rt = UiKit.Node(parent, "toggle", x, y, 400, 18);
            var box = UiKit.Image(rt, "box", 0, 1, 16, 16, UiStyle.Slot, null, true);
            var mark = UiKit.Image(box.transform, "mark", 3, 3, 10, 10, UiStyle.White, UiStyle.Gold);
            UiKit.Label(rt, 22, 1, 370, 16, caption, 12, UiStyle.Text);
            var toggle = rt.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = mark;
            return toggle;
        }

        public override void Refresh()
        {
            var cfg = ClientConfig.Current;
            _path.text = cfg.ClientPath;
            _exe.text = cfg.ServerExecutable;
            _bots.text = cfg.BotCount.ToString();
            _host.text = cfg.ServerHost;
            _port.text = cfg.ListPort.ToString();
            _offline.isOn = cfg.OfflineMode;
            _weather.isOn = cfg.WeatherEffects > 0;
            _flashes.isOn = cfg.LightningFlashes;
            _drag.isOn = cfg.DraggableWindows;
            _hd.isOn = cfg.HdTextures;
            _light.isOn = cfg.DynamicLight;
            _click.text = cfg.UiClickVolume.ToString();
            _languageIndex = LanguageIndex(cfg.Language);
            ShowLanguage();
            _note.text = cfg.ClientLooksValid(out string why) ? "Settings are stored in " + Application.persistentDataPath + "/openvco.json" : "<color=#ff8060>" + why + "</color>";
        }

        void Save()
        {
            var cfg = ClientConfig.Current;
            bool pathChanged = cfg.ClientPath != _path.text.Trim();
            cfg.ClientPath = _path.text.Trim();
            cfg.ServerExecutable = _exe.text.Trim();
            int.TryParse(_bots.text, out cfg.BotCount);
            cfg.ServerHost = _host.text.Trim();
            int.TryParse(_port.text, out cfg.ListPort);
            cfg.OfflineMode = _offline.isOn;
            // on keeps the finer choice of SET DISPLAY (full / simple)
            cfg.WeatherEffects = !_weather.isOn ? 0 : cfg.WeatherEffects > 0 ? cfg.WeatherEffects : 2;
            cfg.LightningFlashes = _flashes.isOn;
            cfg.DraggableWindows = _drag.isOn;
            bool hdChanged = cfg.HdTextures != _hd.isOn;
            cfg.HdTextures = _hd.isOn;
            if (hdChanged) Rendering.VcoAssets.Instance.ReloadTextures();
            cfg.DynamicLight = _light.isOn;
            if (int.TryParse(_click.text, out int click)) cfg.UiClickVolume = Mathf.Clamp(click, 0, 100);
            Loc.Set(OpenVCO.Formats.I18n.Languages.All[_languageIndex].Code);
            World.DisplayOptions.Apply();
            cfg.Save();
            Hide();
            if (pathChanged) Ui.Panel<MessageBoxPanel>().Info("The client folder changed. Restart OpenVCO to load the new install.");
        }
    }
}
