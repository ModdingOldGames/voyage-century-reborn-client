using System.Collections.Generic;
using OpenVCO.Core;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// First-run setup, shown instead of the original front end while ClientPath does not point at a Voyage Century 0.70
    /// (or beta 1.21) install (the 2007 UI itself is read from that install, so this one is plain IMGUI). Lists the installs found in the
    /// usual places, validates a typed path (the "voyage" folder or its parent) and shows which local server offline mode
    /// will start. Continue saves openvco.json and lets the original UI load.
    /// </summary>
    public sealed class FirstRunSetup : MonoBehaviour
    {
        public static bool Active { get; private set; }
        /// <summary>Raised once a valid client folder was saved.</summary>
        public static event System.Action Completed;

        string _path;
        List<string> _found;
        string _server;
        List<string> _serverTried;
        GUIStyle _title, _body, _bad, _good, _box;

        public static void Show(GameObject host)
        {
            var s = host.GetComponent<FirstRunSetup>() ?? host.AddComponent<FirstRunSetup>();
            s.enabled = true;
            Active = true;
        }

        void OnEnable()
        {
            var cfg = ClientConfig.Current;
            _path = cfg.ClientPath;
            _found = ClientConfig.FindInstalls();
            _server = cfg.ResolveServerExecutable(out _serverTried);
            Debug.Log("[OpenVCO] first-run setup: ClientPath '" + cfg.ClientPath + "' invalid; found " + _found.Count + " install(s)");
        }

        void Styles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.85f, 0.45f) } };
            _body = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.92f, 0.9f, 0.82f) } };
            _bad = new GUIStyle(_body) { normal = { textColor = new Color(1f, 0.45f, 0.4f) } };
            _good = new GUIStyle(_body) { normal = { textColor = new Color(0.55f, 0.95f, 0.55f) } };
            var bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0.05f, 0.08f, 0.16f, 0.96f));
            bg.Apply();
            _box = new GUIStyle(GUI.skin.box) { normal = { background = bg }, padding = new RectOffset(16, 16, 14, 14) };
        }

        void OnGUI()
        {
            Styles();
            float w = Mathf.Min(640, Screen.width - 40), h = Mathf.Min(430, Screen.height - 40);
            GUILayout.BeginArea(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), _box);
            GUILayout.Label(Core.Branding.ProductTitle + " - first-run setup", _title);
            GUILayout.Space(6);
            GUILayout.Label("Reborn draws the game with the files of your own Voyage Century Online install (0.70 from 2009, the "
                + "target; beta 1.21 also works); nothing of it is shipped with this client. Choose the install's \"voyage\" folder (the one that holds resource\\).", _body);
            GUILayout.Space(8);
            if (_found.Count > 0)
            {
                GUILayout.Label("Installs found on this computer:", _body);
                foreach (string f in _found)
                    if (GUILayout.Button("[" + ClientConfig.DescribeVersion(f) + "]  " + f, GUILayout.Height(22))) _path = f;
            }
            else GUILayout.Label("No install was found in the usual places (next to this program, Program Files, drive roots, Games).", _body);
            GUILayout.Space(8);
            GUILayout.Label("Client folder:", _body);
            GUILayout.BeginHorizontal();
            _path = GUILayout.TextField(_path ?? "", GUILayout.Height(22));
            if (GUILayout.Button("Search again", GUILayout.Width(110), GUILayout.Height(22))) _found = ClientConfig.FindInstalls();
            GUILayout.EndHorizontal();
            string normalized = ClientConfig.NormalizeClientPath(_path);
            var probe = new ClientConfig { ClientPath = normalized };
            bool ok = probe.ClientLooksValid(out string why);
            GUILayout.Label(ok ? "OK (" + ClientConfig.DescribeVersion(normalized) + "): " + normalized : why, ok ? _good : _bad);
            GUILayout.Space(8);
            var cfg = ClientConfig.Current;
            if (cfg.OfflineMode)
            {
                if (_server != null) GUILayout.Label("Offline play starts the local server: " + _server, _body);
                else GUILayout.Label("Offline play needs the local server (" + ClientConfig.ServerExeName + "), which was not found in:\n  "
                    + string.Join("\n  ", _serverTried) + "\nThe Windows build bundles it in Server\\ next to OpenVCO2007.exe.", _bad);
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUI.enabled = ok;
            if (GUILayout.Button("Continue", GUILayout.Width(140), GUILayout.Height(28)))
            {
                cfg.ClientPath = normalized;
                cfg.Save();
                Active = false;
                enabled = false;
                Debug.Log("[OpenVCO] first-run setup: ClientPath = " + normalized);
                Completed?.Invoke();
            }
            GUI.enabled = true;
            if (GUILayout.Button("Quit", GUILayout.Width(90), GUILayout.Height(28))) GameFlow.Instance?.Quit();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
