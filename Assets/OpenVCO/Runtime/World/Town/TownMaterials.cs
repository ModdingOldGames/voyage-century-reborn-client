using System.Collections.Generic;
using System.IO;
using OpenVCO.Core;
using OpenVCO.Formats.Textures;
using UnityEngine;

namespace OpenVCO.World.Town
{
    internal static partial class TownProps
    {
        const int Crust = 0, Crumb = 1, Cheese = 2, Rind = 3, Roast = 4, Slice = 5, Broth = 6, Bone = 7,
            Apple = 8, Pear = 9, Leaf = 10, Grape = 11, China = 12, Clay = 13, Pewter = 14, Glass = 15,
            Staves = 16, Lid = 17, Timber = 18, Pale = 19, Iron = 20, Band = 21, Rope = 22, Linen = 23,
            Leather = 24, Paper = 25, Handle = 26, Steel = 27, Ink = 28, Edge = 29, Wax = 30, Cork = 31,
            Brass = 32, Coin = 33, Straw = 34, Felt = 35;

        // One atlas and material for the whole town. Extend the edges of each tile
        // through a gutter so bilinear filtering doesn't sample the adjoining dish.
        const int Cell = 256, Pad = 8, Rows = 5;
        static Vector2 UV(int tile, float u, float v) => new Vector2(
            (tile % 8 + (Pad + .5f + u * (Cell - 2 * Pad - 1)) / Cell) / 8,
            (tile / 8 + (Pad + .5f + v * (Cell - 2 * Pad - 1)) / Cell) / Rows);

        static Material Surface()
        {
            var atlas = new Texture2D(8 * Cell, Rows * Cell, TextureFormat.RGBA32, true)
            {
                name = "Town goods",
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            var pixels = new Color32[Cell * Cell];
            var source = Resources.Load<Texture2D>("TavernSurfaces");
            var food = source.GetPixels32();
            var sheets = new Dictionary<string, (byte[] rgba, int width, int height)>();
            // Rectangles use the original file's top-left origin. Decode each
            // Athens texture once, only when this install has it.
            void Tile(int slot, string file, int fallback, float light,
                float x = 0, float y = 0, float w = 1, float h = 1, Color? tint = null)
            {
                (byte[] rgba, int width, int height) sheet = default;
                if (file != null && !sheets.TryGetValue(file, out sheet))
                {
                    var path = Path.Combine(ClientConfig.Current.ClientPath, "resource", "textures", "scene", "024", "001", file + ".bmp.tx");
                    try
                    {
                        if (File.Exists(path))
                        {
                            var tx = TxTexture.Load(path);
                            sheet = (tx.DecodeRgba32(), tx.Width, tx.Height);
                        }
                    }
                    catch (System.Exception e) { Debug.LogWarning($"Town texture {file}: {e.Message}"); }
                    sheets[file] = sheet;
                }
                var (data, width, height) = sheet;
                if (data == null)
                {
                    width = source.width; height = source.height;
                    x = (fallback % 4 + .045f) / 4;
                    y = (fallback / 4 + .045f) / 4;
                    w = h = .2275f;
                }
                var dye = tint ?? Color.white;
                float Unit(int i) => Mathf.Clamp01((i - Pad + .5f) / (Cell - 2 * Pad));
                for (int j = 0; j < Cell; j++)
                {
                    float v = Unit(j);
                    int row = (int)((y + (1 - v) * h) * (height - 1));
                    float k = light * (.88f + .12f * Mathf.Sin(Mathf.PI * v));
                    for (int i = 0; i < Cell; i++)
                    {
                        int col = (int)((x + Unit(i) * w) * (width - 1));
                        int p = 4 * (row * width + col);
                        var c = data != null ? new Color32(data[p], data[p + 1], data[p + 2], 255)
                            : food[(height - 1 - row) * width + col];
                        pixels[j * Cell + i] = new Color32((byte)Mathf.Min(255f, k * dye.r * c.r), (byte)Mathf.Min(255f, k * dye.g * c.g), (byte)Mathf.Min(255f, k * dye.b * c.b), 255);
                    }
                }
                atlas.SetPixels32(slot % 8 * Cell, slot / 8 * Cell, Cell, Cell, pixels);
            }
            for (int i = 0; i < 16; i++) Tile(i, null, i, .79f);
            Tile(Staves, "018s", Crust, .91f, 0, 0, 1, .492f);
            Tile(Lid, "018s", Crust, .91f, .012f, .498f, .525f, .5f);
            Tile(Timber, "025s", Crust, .89f, .05f, .04f, .44f, .88f);
            Tile(Pale, "014s", Crust, .94f, .04f, .75f, .91f, .23f);
            Tile(Iron, "014s", Pewter, .91f, 0, .51f, 1, .22f);
            Tile(Band, "018s", Pewter, .81f, 0, .054f, 1, .032f);
            Tile(Rope, "TX_W_iron_clubgrib", Rind, .94f);
            Tile(Linen, "huo1", China, .69f);
            Tile(Leather, null, Clay, .54f);
            Tile(Paper, "yd028", Crumb, .84f, .12f, .1f, .76f, .61f);
            Tile(Handle, "tong", Crust, .91f, .285f, .26f, .69f, .6f);
            Tile(Steel, null, Pewter, .94f);
            Tile(Ink, null, Roast, .37f);
            Tile(Edge, "014s", Pewter, .94f, .69f, .24f, .14f, .23f);
            Tile(Wax, null, Apple, .68f);
            Tile(Cork, null, Crust, .7f);
            Tile(Brass, null, Pewter, .95f, tint: new Color(1f, .84f, .48f));
            Tile(Coin, null, Pewter, 1.5f, tint: new Color(1f, .92f, .80f));
            Tile(Straw, "TX_W_iron_clubgrib", Cheese, 2.5f, tint: new Color(1f, .88f, .80f));
            Tile(Felt, "huo1", China, .74f, tint: new Color(1f, .74f, .47f));
            atlas.Apply(true, true);
            Resources.UnloadAsset(source);
            var material = new Material(Shader.Find("OpenVCO/SceneUnlit")) { name = "Town goods" };
            material.SetTexture("_BaseMap", atlas);
            material.SetFloat("_UseVertexColor", 0); // follow actors through dusk and lamplight
            return material;
        }
    }
}
