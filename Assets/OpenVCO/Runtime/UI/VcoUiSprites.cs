using System;
using System.Collections.Generic;
using OpenVCO.Formats.Textures;
using OpenVCO.Formats.Ui;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// Sprites for draw primitives and other interface pictures (item icons, maps, loading pictures). Textures are read from
    /// the client install through the shared <see cref="Rendering.VcoAssets"/> locator and uploaded once as uncompressed,
    /// unmipped RGBA32 with rows flipped to Unity's bottom-up order (the scene textures VcoAssets caches keep the D3D row
    /// order and mip chains, which suit meshes but blur and mirror UI sprites). One sprite per (texture, rect) is cached.
    /// Primitives whose texture this install lacks get a generated stand-in from <see cref="UiStyle"/>.
    /// </summary>
    public sealed class VcoUiSprites
    {
        readonly UiLibrary _lib;
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Sprite> _files = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        public VcoUiSprites(UiLibrary lib) { _lib = lib; }

        public int MissingTextures { get; private set; }

        /// <summary>1x1 white sprite for rect primitives and placeholders.</summary>
        public Sprite White => UiStyle.White;

        /// <summary>Sprite for a texture draw primitive, or null when the draw is not a texture or the file is missing.</summary>
        public Sprite Get(UiDraw draw)
        {
            if (draw == null || draw.Kind != UiDrawKind.Texture || draw.Texture == null || draw.Rect.IsEmpty) return null;
            string key = draw.Texture + "|" + draw.Rect;
            if (_sprites.TryGetValue(key, out var cached)) return PaintedCaptions.Now(cached);
            Sprite sprite = null;
            var tex = TextureOf(_lib.TexturePath(draw), draw.Texture);
            if (tex != null)
            {
                var r = draw.Rect;
                int left = Mathf.Clamp(r.Left, 0, tex.width), right = Mathf.Clamp(r.Right, 0, tex.width);
                int top = Mathf.Clamp(r.Top, 0, tex.height), bottom = Mathf.Clamp(r.Bottom, 0, tex.height);
                if (right > left && bottom > top)
                    sprite = Sprite.Create(tex, new Rect(left, tex.height - bottom, right - left, bottom - top), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                if (sprite != null) sprite.name = draw.Name;
            }
            _sprites[key] = sprite;
            if (sprite == null) return null;
            string path = _lib.TexturePath(draw);
            return PaintedCaptions.Localized(sprite, draw.Texture, draw.Rect.Left, draw.Rect.Top, draw.Rect.Right, draw.Rect.Bottom, () => Pixels(path, draw.Texture));
        }

        /// <summary>Sprite cut from an interface texture by pixel rect (left, top, right, bottom as in draw.ini), e.g.
        /// Sub("part003", 1, 116, 58, 291) for the HUD status frame; null when the install lacks the texture.</summary>
        public Sprite Sub(string interfaceTexture, int left, int top, int right, int bottom)
        {
            string rel = "TEXTURES/interface/" + interfaceTexture + ".tga.tx";
            string key = rel + "|" + left + "," + top + "," + right + "," + bottom;
            if (_sprites.TryGetValue(key, out var cached)) return PaintedCaptions.Now(cached);
            Sprite sprite = null;
            var tex = TextureOf(Rendering.VcoAssets.Instance.Locator.Find(rel), rel);
            if (tex != null)
            {
                int l = Mathf.Clamp(left, 0, tex.width), r = Mathf.Clamp(right, 0, tex.width);
                int t = Mathf.Clamp(top, 0, tex.height), b = Mathf.Clamp(bottom, 0, tex.height);
                if (r > l && b > t) sprite = Sprite.Create(tex, new Rect(l, tex.height - b, r - l, b - t), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                if (sprite != null) sprite.name = interfaceTexture + " " + left + "," + top;
            }
            _sprites[key] = sprite;
            return PaintedCaptions.Localized(sprite, rel, left, top, right, bottom, () => Pixels(Rendering.VcoAssets.Instance.Locator.Find(rel), rel));
        }

        /// <summary>Sprite cut from an interface texture of the BBO 1.9 install (ClientConfig.BboPath, loose
        /// RESOURCE/TEXTURES/interface/&lt;texture&gt;.tga.tx) for a picture the 0.70 install lacks; every use is listed in
        /// docs/proprietary-assets.md section B. Null when no BBO install is set or it lacks the file.</summary>
        public Sprite BboSub(string interfaceTexture, int left, int top, int right, int bottom)
        {
            string root = Core.ClientConfig.Current?.BboPath;
            if (string.IsNullOrWhiteSpace(root)) return null;
            string path = System.IO.Path.Combine(root, "RESOURCE", "TEXTURES", "interface", interfaceTexture + ".tga.tx");
            string key = "bbo:" + path + "|" + left + "," + top + "," + right + "," + bottom;
            if (_sprites.TryGetValue(key, out var cached)) return PaintedCaptions.Now(cached);
            Sprite sprite = null;
            if (System.IO.File.Exists(path))
            {
                var tex = TextureOf(path, "bbo " + interfaceTexture);
                if (tex != null)
                {
                    int l = Mathf.Clamp(left, 0, tex.width), r = Mathf.Clamp(right, 0, tex.width);
                    int t = Mathf.Clamp(top, 0, tex.height), b = Mathf.Clamp(bottom, 0, tex.height);
                    if (r > l && b > t) sprite = Sprite.Create(tex, new Rect(l, tex.height - b, r - l, b - t), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                    if (sprite != null) sprite.name = "bbo " + interfaceTexture + " " + left + "," + top;
                }
            }
            _sprites[key] = sprite;
            return sprite;
        }

        /// <summary>Sprite of a draw primitive by name (draw.ini / UI/draw section), null when unknown or missing.</summary>
        public Sprite Draw(string drawName) => Get(_lib.Draws.Get(drawName));

        /// <summary>Generated stand-in for a primitive whose texture is missing: a close cross for close buttons, else a frame.</summary>
        public static Sprite Fallback(UiDraw draw, int width, int height)
        {
            string n = draw?.Name ?? "";
            if (n.IndexOf("close", StringComparison.OrdinalIgnoreCase) >= 0 || (width <= 26 && height <= 26 && width > 0)) return UiStyle.Close;
            return UiStyle.Frame;
        }

        /// <summary>Whole picture under resource/ (e.g. "TEXTURES/scenepic/1024002.bmp"; ".tx" is appended when absent).</summary>
        public Sprite File(string relative)
        {
            if (string.IsNullOrEmpty(relative)) return null;
            if (!relative.EndsWith(".tx", StringComparison.OrdinalIgnoreCase)) relative += ".tx";
            if (_files.TryGetValue(relative, out var cached)) return cached;
            Sprite sprite = null;
            string path = Rendering.VcoAssets.Instance.Locator.Find(relative.Replace('\\', '/'));
            var tex = TextureOf(path, relative);
            if (tex != null) sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
            if (sprite != null) sprite.name = relative;
            _files[relative] = sprite;
            return sprite;
        }

        /// <summary>A whole picture with the sewing mark in its corner (<see cref="SkillMarks"/>), null when the install lacks it.</summary>
        public Sprite WithNeedle(string relative)
        {
            string key = "needle " + relative;
            if (_files.TryGetValue(key, out var cached)) return cached;
            Sprite sprite = null;
            string path = Rendering.VcoAssets.Instance.Locator.Find(relative + ".tx");
            if (path != null)
            {
                var (rgba, width, height) = Pixels(path, relative);
                var tex = new Texture2D(width * 2, height * 2, TextureFormat.RGBA32, false) { name = key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                tex.SetPixelData(SkillMarks.Needle(rgba, width, height), 0);
                tex.Apply(false, true);
                sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = key;
            }
            return _files[key] = sprite;
        }

        /// <summary>A whole picture with another drawing (draw.ini) small in its lower right corner, null when the install lacks either.</summary>
        public Sprite WithCorner(string relative, string drawing)
        {
            string key = "corner " + drawing + " " + relative;
            if (_files.TryGetValue(key, out var cached)) return cached;
            Sprite sprite = null, small = Draw(drawing);
            var locator = Rendering.VcoAssets.Instance.Locator;
            string path = locator.Find(relative + ".tx"), other = locator.Find("TEXTURES/interface/loginjm5.tga.tx"); // where draw.ini has all SKILL_*_icon
            if (path != null && other != null && small != null)
            {
                var (rgba, width, height) = Pixels(path, relative);
                var (cut, cutWidth, cutHeight) = Pixels(other, "loginjm5");
                var tex = new Texture2D(width * 2, height * 2, TextureFormat.RGBA32, false) { name = key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                tex.SetPixelData(SkillMarks.WithCorner(rgba, width, height, cut, cutWidth, cutHeight, small.rect.x, small.rect.y, small.rect.width), 0);
                tex.Apply(false, true);
                sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = key;
            }
            return _files[key] = sprite;
        }

        /// <summary>Item picture by its Photo property: TEXTURES/prop/&lt;photo&gt; (goods, gear, ammunition), else
        /// TEXTURES/interface/icon/&lt;photo&gt; (ships, portraits). 231000-235999 are the pictures of the discovery
        /// catalogue (TEXTURES/interface/finding).</summary>
        public Sprite Icon(int photo)
        {
            if (photo <= 0) return null;
            if (FindingCatalog.IsPicture(photo)) return FindingCatalog.Thumbnail(photo);
            return File("TEXTURES/prop/" + photo + ".tga") ?? File("TEXTURES/prop/" + photo + ".bmp")
                ?? File("TEXTURES/interface/icon/" + photo + ".tga") ?? File("TEXTURES/interface/icon/" + photo + ".bmp")
                ?? (photo > 200100 && photo < 200200 ? ShipPicture(photo - 200100) : null);
        }

        /// <summary>The picture of ship model 20110NN: icon 2001NN. The Poseidon Merchant Ship's (69) lies under her model
        /// number instead, so her place in the lists was blank.</summary>
        public Sprite ShipPicture(int number)
            => File("TEXTURES/interface/icon/" + (200100 + number) + ".tga") ?? File("TEXTURES/interface/icon/" + (2011000 + number) + ".tga");

        /// <summary>The picture of a ship, 0.70's or our own (the 0.70 hull ours stands in for).</summary>
        public Sprite ShipPictureOf(int model)
        {
            int number = ShipPictures.Number(model, ItemModels.ItemModelIds.IsOurs(model) ? ItemModels.ItemModelLibrary.Fallback(model) : 0);
            return number > 0 ? ShipPicture(number) : null;
        }

        /// <summary>The 0.70 creature icons have a 7 px matte around a 50 px portrait.
        /// Use just the portrait for pets, leaving prop icons and other HUD uses unchanged.</summary>
        public Sprite PetPortrait(int photo)
        {
            // 3205099 is the tiger of 0.70 (Grained, White and Skewbald Tiger), the one pet outside the 33xxxxx series
            if (photo != 3205099 && (photo < 3300000 || photo >= 3400000)) return Icon(photo);
            string file = "icon/" + photo;
            var sprite = File("TEXTURES/interface/" + file + ".tga");
            if (sprite == null || sprite.rect.width != 64 || sprite.rect.height != 64) return Icon(photo);
            string key = "pet " + photo;
            if (_sprites.TryGetValue(key, out var cached) && cached != null) return cached;
            var cut = Sub(file, 7, 7, 57, 57);
            if (cut == null) return sprite;
            // half a pixel inside the picture: an enlarged interface else blends the light matte into its edge
            var r = cut.rect;
            cut = Sprite.Create(cut.texture, new Rect(r.x + 0.5f, r.y + 0.5f, r.width - 1f, r.height - 1f), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
            cut.name = "pet " + photo;
            _sprites[key] = cut;
            return cut;
        }

        /// <summary>Loading / title picture: the scene ini's SCENEPIC when this install has it, else one of the generic
        /// switch01-08 pictures picked by scene, else launch.</summary>
        public Sprite LoadingPicture(int sceneId, string scenePic)
        {
            Sprite s = null;
            if (!string.IsNullOrEmpty(scenePic)) s = File("TEXTURES/" + scenePic.Replace('\\', '/'));
            if (s == null && sceneId > 0) s = File("TEXTURES/scenepic/switch0" + (1 + (sceneId / 1000 + sceneId % 1000) % 8) + ".bmp");
            return s ?? File("TEXTURES/scenepic/launch.bmp");
        }

        /// <summary>Scene map (TEXTURES/interface/map/&lt;scene&gt;.bmp) for the minimap and the world map.</summary>
        public Sprite Map(int sceneId) => OpenVCO.Formats.Scenes.RoomFile.IsRoom(sceneId) ? Rooms.RoomLibrary.Map(sceneId) : File("TEXTURES/interface/map/" + sceneId + ".bmp") ?? File("TEXTURES/interface/map/" + sceneId + ".tga");

        /// <summary>The scene whose minimap (picture and window/map ini square) a scene shows: itself, or for a stand-in
        /// tavern / church with no picture of its own (OpenVCO.Formats.Scenes.SceneStandIns, our addition) the template
        /// room it is built from; the stand-in's own map ini describes a room 0.70 never shipped.</summary>
        public int MapSceneOf(int sceneId) =>
            OpenVCO.Formats.Scenes.SceneStandIns.IsStandIn(sceneId) && Map(sceneId) == null ? OpenVCO.Formats.Scenes.SceneStandIns.FilesOf(sceneId) : sceneId;

        /// <summary>
        /// Front-end art whose alpha is made to blend as the original's: D3D8 blends in gamma space, this project renders in
        /// linear space, where a dark near-opaque panel (LoginInServerList's map: alpha 246) lets a bright scene show through
        /// clearly (audit 102 side-by-side: ship and quay visible through the server list). For a dark colour over a
        /// background B the gamma blend leaves (1-a)^2.2 of B in linear light, so the alpha becomes 1-(1-a)^2.2 (exact for
        /// black, close for these dark frames, buttons and ribbons). Only these login / server-list / character-select sheets,
        /// and role.tga (the 0.70 Character Property sheet: its title band, alpha 242, let the HUD money figure behind it
        /// show through as a faint "1,000" next to "Stats"; the 0.70 capture 11-outfits/01-wardrobe shows none),
        /// and part8.tga (the 347 x 269 window frame of the shop, warehouse, bank and stall windows, body alpha 179: the
        /// 1.21 captures 17-shop / 18-city-npcs show the body as (11..17, 8..10, 27..34) over the quay, the gamma blend),
        /// and part11.tga (the notice box frame, UI/GainNotices.cs, body black at alpha 74: the 1.21 capture
        /// 80-audit3/21-gather-1 shows it clearly darkening the grass behind, the linear blend left the beach sand bright).
        /// </summary>
        static readonly string[] GammaBlendedTextures = { "LoginInServerList", "DLJM03", "role.tga", "part8.tga", "part11.tga" };

        static bool GammaBlended(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string t in GammaBlendedTextures)
                if (name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static byte[] _gammaAlpha;

        static void GammaAlpha(byte[] rgba)
        {
            if (_gammaAlpha == null)
            {
                _gammaAlpha = new byte[256];
                for (int i = 0; i < 256; i++) _gammaAlpha[i] = (byte)Mathf.RoundToInt(255f * (1f - Mathf.Pow(1f - i / 255f, 2.2f)));
            }
            for (int i = 3; i < rgba.Length; i += 4) rgba[i] = _gammaAlpha[rgba[i]];
        }

        /// <summary>A texture's pixels as they are uploaded: rows bottom-up, the front-end sheets' alpha adjusted.</summary>
        static (byte[] Rgba, int Width, int Height) Pixels(string path, string name)
        {
            if (Rendering.BoardPapers.Icon(path, out var own, out int ownWidth, out int ownHeight)) return (own, ownWidth, ownHeight);
            var tx = TxTexture.Load(path);
            byte[] rgba = tx.DecodeRgba32();
            int stride = tx.Width * 4;
            var flipped = new byte[rgba.Length];
            for (int y = 0; y < tx.Height; y++)
                Buffer.BlockCopy(rgba, y * stride, flipped, (tx.Height - 1 - y) * stride, stride);
            if (GammaBlended(name)) GammaAlpha(flipped);
            return (flipped, tx.Width, tx.Height);
        }

        Texture2D TextureOf(string path, string name)
        {
            string key = path ?? ("missing:" + name);
            if (_textures.TryGetValue(key, out var cached)) return cached;
            Texture2D tex = null;
            if (path == null) MissingTextures++;
            else
            {
                try
                {
                    var (flipped, width, height) = Pixels(path, name);
                    tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
                    {
                        name = name,
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear,
                    };
                    tex.SetPixelData(flipped, 0);
                    tex.Apply(false, true);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[OpenVCO.UI] texture " + path + ": " + e.Message);
                    MissingTextures++;
                }
            }
            _textures[key] = tex;
            return tex;
        }
    }
}
