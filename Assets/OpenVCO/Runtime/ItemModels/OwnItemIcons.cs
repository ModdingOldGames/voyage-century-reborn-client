using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// The bag pictures of articles that wear a model of our own (docs/item-models.md, "Icons"): ItemModels/icons, made by
    /// tools/item-icons from the models themselves. The server still sends the article's 0.70 Photo, which the original client
    /// draws and this one falls back to when a picture is missing.
    /// </summary>
    public static class OwnItemIcons
    {
        static Dictionary<string, string[]> _articles;
        static string _folder;
        static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();

        /// <summary>The picture of an article, a woman's piece for a woman where both have one; null = use the Photo.</summary>
        public static Sprite Get(string article, bool female)
        {
            if (string.IsNullOrEmpty(article)) return null;
            Load();
            if (!_articles.TryGetValue(article, out var files)) return null;
            string file = files[female ? files.Length - 1 : 0];
            if (Sprites.TryGetValue(file, out var sprite)) return sprite;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "item icon " + file, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
                if (tex.LoadImage(File.ReadAllBytes(Path.Combine(_folder, file + ".png")), true))
                {
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                    sprite.name = tex.name;
                    sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning($"[OpenVCO] item icon {file} of {article}: {e.Message}; the 0.70 icon is used"); }
            return Sprites[file] = sprite;
        }

        static void Load()
        {
            if (_articles != null) return;
            _articles = new Dictionary<string, string[]>();
            _folder = Path.Combine(Application.streamingAssetsPath, "ItemModels", ItemModelPackage.IconFolder);
            try { _articles = ItemModelPackage.ReadIcons(Path.Combine(_folder, ItemModelPackage.IconFile)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { Debug.LogWarning("[OpenVCO] item icons: " + e.Message); }
        }
    }
}
