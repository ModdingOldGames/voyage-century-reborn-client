using System.Collections.Generic;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Scenes;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Loading picture as the original shows it: the artwork (logo and "LOADING......" painted in) letterboxed in black with
    /// its aspect kept, and one tip line centred in the bottom black band. Picture: switchscene.ini [selectpic] for the
    /// scene, else the scene's SCENEPIC, else a random [piclib] picture; tip: a random switchscene.ini [infolib] line
    /// ("[Game Instruction]The EXP you gained ..."; the file stores spaces as 0x03).
    /// </summary>
    public sealed class LoadingScreen : UiScreen
    {
        VcoWindow _w;
        RawImage _picture;
        Text _tip;
        Image _bar;
        int _scene = -1;
        float _started;
        static IniFile _switch;
        static readonly List<string> Tips = new List<string>(), Pictures = new List<string>();

        static void LoadTables()
        {
            if (_switch != null) return;
            _switch = VcoIni.Load("ini/window/switchscene.ini") ?? IniFile.Parse("");
            var info = _switch.GetSection("infolib");
            if (info != null) foreach (var e in info.Entries) if (!string.IsNullOrWhiteSpace(e.Value)) Tips.Add(Clean(e.Value));
            var pics = _switch.GetSection("piclib");
            if (pics != null) foreach (var e in pics.Entries) if (!string.IsNullOrWhiteSpace(e.Value)) Pictures.Add(e.Value.Trim());
        }

        /// <summary>The localised INI text keeps spaces as 0x03 and a bracketed category before the tip.</summary>
        public static string Clean(string s) => s.Replace('\u0003', ' ').Replace("\t", " ").Trim();

        public static string RandomTip()
        {
            LoadTables();
            return Tips.Count > 0 ? Tips[Random.Range(0, Tips.Count)] : "";
        }

        public override void Enter()
        {
            LoadTables();
            _w = UiKit.ScreenHolder("loadingScreen");
            _w.GetComponent<Image>().color = Color.black;
            _picture = UiKit.Backdrop(_w.transform, VcoUi.Sprites.LoadingPicture(0, null), Color.white);
            Fit();
            // the logo and "LOADING......" are part of the scenepic artwork; the tip sits centred in the bottom black band
            _tip = UiKit.Label(_w.transform, 40, 694, 944, 18, RandomTip(), 12, Color.white, TextAnchor.MiddleCenter, "tip");
            // OpenVCO addition: a thin progress bar over the tip (scene build, then the actors in view). switchscene.ini
            // defines only pictures and tips, no 0.70 bar art was found. The world is revealed when the bar is full
            // (Game/WorldController.WaitForActors).
            _bar = UiKit.Bar(_w.transform, 312, 680, 400, 6, new Color(0.86f, 0.68f, 0.32f, 1f), out var barText, "progress");
            barText.text = "";
            _bar.fillAmount = 0f;
            _started = Time.unscaledTime;
        }

        /// <summary>Letterbox: the artwork keeps its aspect, centred above the tip band.</summary>
        void Fit()
        {
            var fitter = _picture.GetComponent<AspectRatioFitter>();
            if (fitter != null) fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        }

        string PictureFor(int scene)
        {
            string pic = _switch?.GetSection("selectpic")?.Get(scene.ToString())?.Trim();
            if (!string.IsNullOrEmpty(pic)) return pic;
            try
            {
                string ini = VcoAssets.Instance.Locator.FindScene(scene);
                pic = ini != null ? SceneDefinition.Load(ini).Header.Get("SCENEPIC") : null;
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO.UI] scenepic: " + e.Message); }
            if (!string.IsNullOrEmpty(pic) && VcoAssets.Instance.Locator.Find("TEXTURES/" + pic.Replace('\\', '/') + ".tx") != null) return pic;
            return Pictures.Count > 0 ? Pictures[Random.Range(0, Pictures.Count)] : null;
        }

        public override void Tick()
        {
            var c = Client;
            int scene = c != null ? c.World.SceneId : 0;
            if (scene != _scene && scene != 0)
            {
                _scene = scene;
                UiKit.SetBackdrop(_picture, VcoUi.Sprites.LoadingPicture(scene, PictureFor(scene)), Color.white);
                Fit();
                if (_bar != null) _bar.fillAmount = 0f;
            }
            var wc = OpenVCO.Game.WorldController.Instance;
            // never runs backwards within one entry (the actor share can drop when more actors arrive)
            if (_bar != null && wc != null && wc.Loading) _bar.fillAmount = Mathf.Max(_bar.fillAmount, wc.LoadProgress);
        }

        public override void Exit()
        {
            VcoUi.Close("loadingScreen");
        }
    }
}
