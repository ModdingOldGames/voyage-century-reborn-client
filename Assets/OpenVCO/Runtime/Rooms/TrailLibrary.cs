using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;
using UnityEngine;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// The small outdoor maps of the overland expeditions (StreamingAssets/Trails/*.trail, made by the server repository's
    /// tools/OpenVCO.Trails): which there are, the one in use, and what the rest of the client asks about a scene. Main thread only.
    /// </summary>
    public static class TrailLibrary
    {
        static Dictionary<int, string> _files;
        static TrailFile _last;
        static TrailFile _entered;
        static Sprite _plan;
        static IniFile _map;

        static Dictionary<int, string> Files()
        {
            if (_files != null) return _files;
            _files = new Dictionary<int, string>();
            string folder = Path.Combine(Application.streamingAssetsPath, "Trails");
            if (Directory.Exists(folder))
                foreach (string f in Directory.GetFiles(folder, "*" + TrailFile.Extension, SearchOption.AllDirectories))
                    try { int scene = TrailFile.SceneOf(f); if (scene != 0) _files[scene] = f; else Debug.LogWarning("[OpenVCO] trail " + f + ": of another version"); }
                    catch (IOException e) { Debug.LogWarning("[OpenVCO] trail " + f + ": " + e.Message); }
            if (_files.Count > 0) Debug.Log($"[OpenVCO] trails: {_files.Count} found");
            return _files;
        }

        public static bool Has(int scene) => RoomFile.IsRoom(scene) && Files().ContainsKey(scene);

        /// <summary>The map with this number, or null; the last one asked for is kept.</summary>
        public static TrailFile Of(int scene)
        {
            if (_last != null && _last.Scene == scene) return _last;
            if (!Has(scene)) return null;
            try { return _last = TrailFile.Load(Files()[scene]); }
            catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException) { Debug.LogWarning($"[OpenVCO] trail {scene}: {e.Message}"); Files().Remove(scene); return null; }
        }

        /// <summary>Stands in for the 0.70 scene ini: open country with the sky of a town's outskirts.</summary>
        internal static SceneDefinition Scene(TrailFile t) =>
            SceneDefinition.Parse(IniFile.Parse("LOCATION\nWEATHER\nCITY\nVIDICON=little\nFOGTYPE=city\nWEATHERINI=RESOURCE\\INI\\weather\\cityweather.ini\n" + (t.Music.Length > 0 ? "SOUNDPEACE=" + t.Music + "\n" : "")), t.Scene);

        internal static void Enter(TrailFile t, byte[] plan)
        {
            Forget();
            _entered = t;
            var tex = new Texture2D(TrailPlan.Size, TrailPlan.Size, TextureFormat.RGBA32, false) { name = "plan " + t.Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixelData(RoomLibrary.Flipped(plan, TrailPlan.Size * 4), 0);
            tex.Apply(false, true);
            _plan = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            var (x, z, side) = TrailPlan.Area(t);
            _map = IniFile.Parse(FormattableString.Invariant($"centerx={x}\ncenterz={z}\nwidth={side}\nheight={side}\nweather=true\n"));
            RoomLibrary.Changed();
        }

        internal static void Leave(TrailFile t)
        {
            if (t == null || t != _entered) return;
            Forget();
            RoomLibrary.Changed();
        }

        static void Forget()
        {
            if (_plan) { UnityEngine.Object.Destroy(_plan.texture); UnityEngine.Object.Destroy(_plan); }
            _plan = null; _map = null; _entered = null;
        }

        internal static Sprite Map(int scene) => _entered != null && _entered.Scene == scene ? _plan : null;
        internal static IniFile MapIni(int scene) => _entered != null && _entered.Scene == scene ? _map : null;
    }
}
