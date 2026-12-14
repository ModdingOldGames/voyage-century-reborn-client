using System;
using System.IO;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    // The generator runs independently, including while the game is closed.
    public sealed class HdGeneratorPanel : UiPanel
    {
        static readonly string[] Groups = { "all", "ports", "actors", "ships", "other" };
        static readonly string[] Names = { "All textures", "Ports and terrain", "Characters", "Ships and sails", "Other objects and effects" };
        static string Root => ClientConfig.AppFolder;
        static string Job => Path.Combine(Root, "GameData", "HD-job");
        static string Tool => Path.Combine(Root, "Tools", Application.platform == RuntimePlatform.WindowsPlayer ? "GenerateHD.exe" : "GenerateHD");
        public static bool Available => !Application.isEditor && File.Exists(Tool) && File.Exists(Path.Combine(Root, "installed.local"));

        int _group;
        float _next;
        Text _status;
        Button _scope, _start, _preview, _view, _pause, _resume, _stop;

        protected override VcoWindow Build()
        {
            var w = UiKit.Panel("hdGenerator", "HD Texture Generator", 460, 315);
            var t = w.transform;
            UiKit.Label(t, 18, 38, 424, 44, "Create 2x textures locally. A full run can take hours. Allow 7 GB free. You can play or close the game while it runs.", 12, UiStyle.Caption, TextAnchor.UpperLeft, "explain", true);
            _scope = UiKit.Button(t, 18, 83, 218, 26, Names[0], () => {
                _group = (_group + 1) % Groups.Length;
                _scope.GetComponentInChildren<Text>().text = Names[_group];
            }, "hdGroup");
            _preview = UiKit.Button(t, 244, 83, 92, 26, "Preview", () => StartJob(true), "hdPreview");
            _view = UiKit.Button(t, 343, 83, 99, 26, "View PNG", () => Application.OpenURL(new Uri(Path.Combine(Job, "preview.png")).AbsoluteUri), "hdView");
            _status = UiKit.Label(t, 18, 121, 424, 76, "", 12, UiStyle.Caption, TextAnchor.UpperLeft, "hdStatus", true);
            _status.supportRichText = false;
            _start = UiKit.Button(t, 18, 203, 140, 25, "Start / Continue", () => StartJob(false), "hdStart");
            _pause = UiKit.Button(t, 167, 203, 84, 25, "Pause", () => Signal("pause"), "hdPause");
            _resume = UiKit.Button(t, 258, 203, 90, 25, "Resume", () => Signal("resume"), "hdResume");
            _stop = UiKit.Button(t, 355, 203, 87, 25, "Stop", () => Signal("stop"), "hdStop");
            UiKit.Label(t, 18, 235, 424, 35, "Completed textures are kept. Restart the game to load the latest results. Original files stay untouched.", 11, UiStyle.TextDim, TextAnchor.UpperLeft, "hdInfo", true);
            UiKit.Button(t, 183, 277, 94, 24, "Close", Hide, "hdClose");
            return w;
        }

        void Signal(string action)
        {
            try { File.WriteAllText(Path.Combine(Job, "command"), action); }
            catch (Exception e) { _status.text = e.Message; }
        }

        void StartJob(bool preview)
        {
            try
            {
                var info = new System.Diagnostics.ProcessStartInfo {
                    FileName = Tool, WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
                    Arguments = "--background --group " + Groups[_group] + (preview ? " --preview" : "")
                };
                using (System.Diagnostics.Process.Start(info)) { }
                _status.text = "Starting local generator...";
                _start.interactable = _preview.interactable = false;
                _next = Time.realtimeSinceStartup + 2;
            }
            catch (Exception e) { _status.text = e.Message; }
        }

        public override void Tick()
        {
            if (Time.realtimeSinceStartup >= _next) Refresh();
        }

        public override void Refresh()
        {
            _next = Time.realtimeSinceStartup + 1;
            var status = Path.Combine(Job, "status.txt");
            var run = Path.Combine(Job, "running");
            try
            {
                bool busy = File.Exists(run) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(run)).TotalSeconds < 12;
                string message = File.Exists(status) ? File.ReadAllText(status) : "Click the group name to select textures. Preview compares one original texture (left) with the HD result (right).";
                if (!busy && (message.StartsWith("Running") || message.StartsWith("Paused"))) message = "Interrupted. Start again to continue.";
                _status.text = message;
                _start.interactable = _preview.interactable = _scope.interactable = !busy;
                _stop.interactable = busy;
                _pause.interactable = busy && !message.StartsWith("Paused");
                _resume.interactable = busy && !_pause.interactable;
                _view.interactable = File.Exists(Path.Combine(Job, "preview.png"));
            }
            catch (IOException) { } // atomic status replacement
        }
    }
}
