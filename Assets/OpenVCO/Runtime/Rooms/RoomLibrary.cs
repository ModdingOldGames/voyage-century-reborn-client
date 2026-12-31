using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// The rooms of our own this client has (docs/item-models.md, "Rooms"): StreamingAssets/Rooms/&lt;name&gt;/places.json, and
    /// before them the folders of openvco.json RoomsPath, for rooms being made. Also what the rest of the client asks about a
    /// scene and 0.70 answers from its files: scene ini, map picture and its square, name. Main thread only.
    /// </summary>
    public static class RoomLibrary
    {
        public sealed class Info { public int Room; public string Folder = "", Name = "", Title = "", Music = ""; public bool Sky; /* a camp's 0.70 map, or 0 */ public int Map; }

        static Dictionary<int, Info> _infos;
        static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();
        static RoomModel _model;
        static Sprite _plan;
        static IniFile _map;

        /// <summary>Goes up when the map of the room one is in has been drawn: the minimap looks again.</summary>
        public static int Version { get; private set; }

        public static IEnumerable<string> Roots()
        {
            string extra = Core.ClientConfig.Current.RoomsPath;
            if (!string.IsNullOrWhiteSpace(extra))
                foreach (string p in extra.Split(';')) if (p.Trim().Length > 0) yield return p.Trim();
            yield return Path.Combine(Application.streamingAssetsPath, "Rooms");
        }

        public static Info Of(int scene)
        {
            return RoomFile.IsRoom(scene) && Infos().TryGetValue(scene, out var info) && info.Map == 0 ? info : null;
        }

        /// <summary>The camps of ours that belong on this 0.70 map.</summary>
        public static List<Info> CampsOn(int map) => Infos().Values.Where(i => i.Map != 0 && i.Map == map).OrderBy(i => i.Room).ToList();

        static Dictionary<int, Info> Infos()
        {
            if (_infos == null)
            {
                _infos = new Dictionary<int, Info>();
                foreach (string root in Roots())
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (string dir in Directory.GetDirectories(root))
                    {
                        string file = RoomModel.PlacesPath(dir);
                        if (!File.Exists(file)) continue;
                        try
                        {
                            var j = JsonValue.Parse(File.ReadAllText(file));
                            var i = new Info { Room = j["room"].Int(), Folder = dir, Name = j["name"].Text(""), Title = j["title"].Text(""), Music = j["look"]["music"].Text(""), Sky = j["look"]["sky"].Bool(), Map = j["kind"].Text("") == "camp" ? j["map"]["scene"].Int() : 0 };
                            if (!_infos.ContainsKey(i.Room)) _infos[i.Room] = i;
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { Debug.LogWarning($"[OpenVCO] room {dir}: {e.Message}"); }
                    }
                }
                if (_infos.Count > 0) Debug.Log($"[OpenVCO] rooms: {_infos.Values.Count(i => i.Map == 0)} found, camps: {_infos.Values.Count(i => i.Map != 0)}");
            }
            return _infos;
        }

        /// <summary>Stands in for the 0.70 scene ini: a roofed place in a town, without weather.</summary>
        public static SceneDefinition Scene(int scene)
        {
            if (TrailLibrary.Of(scene) is OpenVCO.Formats.Trails.TrailFile trail) return TrailLibrary.Scene(trail);
            string music = Of(scene)?.Music ?? "";
            return SceneDefinition.Parse(IniFile.Parse("LOCATION\nCITY\nAMBIENT=196,141,113\nVIDICON=little\nFOGTYPE=city\nWEATHERDIR=RESOURCE\\INI\\weather\\city\\\n" + (music.Length > 0 ? "SOUNDPEACE=" + music + "\n" : "")), scene);
        }

        /// <summary>The room's name in the player's language, "" when nobody knows it.</summary>
        public static string Title(int scene)
        {
            var world = Net.NetSession.Instance?.Client?.World;
            // the server's word for the room one is in comes translated
            if (world != null && world.SceneId == scene && world.SceneProperties.TryGetValue("Name", out object n) && n != null && n.ToString().Trim().Length > 0) return n.ToString().Trim();
            string title = TrailLibrary.Of(scene)?.Title ?? Of(scene)?.Title;
            return string.IsNullOrEmpty(title) ? "" : Core.Loc.Tr(title);
        }

        // ---- the room one is in ------------------------------------------------------------------------------------

        internal static void Enter(RoomModel model, byte[] plan)
        {
            var old = _model;
            _model = model;
            // what both rooms use stays
            Forget(old);
            ForgetPlan();
            var tex = new Texture2D(RoomPlan.Size, RoomPlan.Size, TextureFormat.RGBA32, false) { name = "plan " + model.File.Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixelData(Flipped(plan, RoomPlan.Size * 4), 0);
            tex.Apply(false, true);
            _plan = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            var (x, z, side) = RoomPlan.Area(model.Room);
            _map = IniFile.Parse(FormattableString.Invariant($"centerx={x}\ncenterz={z}\nwidth={side}\nheight={side}\nweather=false\n"));
            Version++;
        }

        /// <summary>The scene of this model is gone: its pictures and its map go too.</summary>
        internal static void Leave(RoomModel model)
        {
            if (model == null || model != _model) return;
            _model = null;
            Forget(model);
            ForgetPlan();
            Version++;
        }

        static void ForgetPlan()
        {
            if (_plan) { UnityEngine.Object.Destroy(_plan.texture); UnityEngine.Object.Destroy(_plan); }
            _plan = null; _map = null;
        }

        // ---- the camps on the map one is on ------------------------------------------------------------------------

        static readonly List<RoomModel> Camps = new List<RoomModel>();

        internal static void EnterCamp(RoomModel model) => Camps.Add(model);

        internal static void LeaveCamp(RoomModel model)
        {
            if (model != null && Camps.Remove(model)) Forget(model);
        }

        /// <summary>The pictures of a model that is gone, but those the room one is in or a camp still uses.</summary>
        static void Forget(RoomModel model)
        {
            if (model == null) return;
            foreach (string key in model.Images.Keys.Where(IsKey).ToList())
            {
                if (_model?.Images.ContainsKey(key) == true || Camps.Exists(c => c.Images.ContainsKey(key))) continue;
                if (Textures.TryGetValue(key, out var t) && t) UnityEngine.Object.Destroy(t);
                Textures.Remove(key);
                VcoAssets.Instance.Forget(key);
            }
        }

        /// <summary>The map's picture and its ini, as 0.70 has them under interface/map and ini/window/map; null until the room stands.</summary>
        public static Sprite Map(int scene) => _model != null && _model.File.Room == scene ? _plan : TrailLibrary.Map(scene);
        public static IniFile MapIni(int scene) => _model != null && _model.File.Room == scene ? _map : TrailLibrary.MapIni(scene);
        internal static void Changed() => Version++;

        public static bool IsKey(string path) => path != null && path.StartsWith(RoomModel.Prefix, StringComparison.Ordinal);

        /// <summary>A picture out of the room's own files, on the graphics card from its first use on.</summary>
        public static Texture2D Texture(string key)
        {
            if (Textures.TryGetValue(key, out var t) && t) return t;
            PngImage img = null;
            if (_model?.Images.TryGetValue(key, out img) != true && !Camps.Exists(c => c.Images.TryGetValue(key, out img))) return null;
            return Textures[key] = ItemModelLibrary.Upload(img, key.Substring(RoomModel.Prefix.Length));
        }

        internal static byte[] Flipped(byte[] rgba, int row)
        {
            var to = new byte[rgba.Length];
            for (int y = 0; y < rgba.Length / row; y++) Buffer.BlockCopy(rgba, y * row, to, rgba.Length - (y + 1) * row, row);
            return to;
        }
    }
}
