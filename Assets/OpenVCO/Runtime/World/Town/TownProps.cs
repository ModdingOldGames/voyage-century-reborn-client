using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.World.Town
{
    // One small shared mesh per prop. No physics, navigation layers, imported assets
    // or primitive colliders. +Y is up, hand tools have their origin in the grip.
    internal static class TownProps
    {
        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();
        static Material _surface;
        static readonly int Timber = 0x935729, Pale = 0xd59852, Band = 0x493122, Iron = 0x726958;

        public static GameObject Make(string key, Transform parent)
        {
            if (!_surface)
            {
                var tex = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = "Town prop grain" };
                var noise = new System.Random(184);
                for (int x = 0; x < 64; x++)
                {
                    float strip = (float)noise.NextDouble() * .09f;
                    for (int y = 0; y < 64; y++)
                    {
                        float v = .72f + strip + (float)noise.NextDouble() * .18f;
                        tex.SetPixel(x, y, new Color(v, v, v, 1));
                    }
                }
                tex.Apply(true, true);
                _surface = new Material(Shader.Find("OpenVCO/SceneUnlit")) { name = "Town goods" };
                _surface.SetTexture("_BaseMap", tex);
            }
            if (!Cache.TryGetValue(key, out var mesh) || !mesh)
                Cache[key] = mesh = Build(key);
            var go = new GameObject(key);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _surface;
            return go;
        }

        // Vertex lighting in the same convention as the harbour's baked scenery.
        sealed class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<int> _ix = new List<int>();
            readonly List<Color> _col = new List<Color>();
            public void Face(int rgb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float k = 1)
            {
                int i = _v.Count;
                var normal = Vector3.Cross(b - a, d - a).normalized;
                Color color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                color *= (.465f + .106f * normal.y + .055f * normal.x) * k;
                color.a = 1;
                _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
                _uv.Add(Vector2.zero); _uv.Add(Vector2.right); _uv.Add(Vector2.one); _uv.Add(Vector2.up);
                for (int n = 0; n < 4; n++) _col.Add(color);
                _ix.Add(i); _ix.Add(i + 1); _ix.Add(i + 2); _ix.Add(i); _ix.Add(i + 2); _ix.Add(i + 3);
            }
            public void Box(int color, Vector3 p, float w, float h, float depth, float tilt = 0)
            {
                var rot = Quaternion.Euler(0, 0, tilt);
                var x = rot * Vector3.right * (w * .5f); var y = rot * Vector3.up * (h * .5f); var z = Vector3.forward * (depth * .5f);
                void Side(Vector3 o, Vector3 u, Vector3 v) => Face(color, p + o - u - v, p + o + u - v, p + o + u + v, p + o - u + v);
                Side(z, x, y); Side(-z, -x, y); Side(x, -z, y); Side(-x, z, y); Side(y, x, -z); Side(-y, x, z);
            }
            public void Round(int color, float y, float top, float r, float end, int sides = 12, float x = 0, float z = 0, float depth = 1, bool staves = false)
            {
                var p = new Vector3(x, y, z); var q = new Vector3(x, top, z);
                Vector3 Dir(int j) { float a = 2 * Mathf.PI * j / sides; return new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a) * depth); }
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = Dir(i), b = Dir(i + 1);
                    float k = 1f - i % 3 * .045f;
                    Face(color, p + r * a, p + r * b, q + end * b, q + end * a, k);
                    Face(color, p, p + r * b, p + r * a, p, k);
                    Face(color, q + end * a, q + end * b, q, q, k);
                    if (staves) Face(Band, p + r * a * 1.005f, p + r * Vector3.Lerp(a, b, .055f) * 1.005f,
                        q + end * Vector3.Lerp(a, b, .055f) * 1.005f, q + end * a * 1.005f);
                }
            }
            public Mesh Finish(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v); m.SetUVs(0, _uv); m.SetColors(_col);
                m.SetTriangles(_ix, 0); m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
        }

        static Mesh Build(string name)
        {
            var b = new Builder();
            Vector3 P(float x, float y, float z = 0) => new Vector3(x, y, z);
            switch (name)
            {
                case "Cask":
                    b.Round(Timber, -.285f, 0, .184f, .216f, 14, staves: true);
                    b.Round(Timber, 0, .285f, .216f, .184f, 14, staves: true);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        b.Round(0x443935, i * .24f - .017f, i * .24f + .017f, .199f, .199f, 14);
                        b.Round(Iron, i * .24f - .013f, i * .24f + .011f, .2f, .2f, 14);
                        b.Round(0x493932, i * .09f - .012f, i * .09f + .012f, .215f, .215f, 14);
                    }
                    b.Round(Pale, .285f, .287f, .16f, .16f, 14);
                    for (int i = -2; i <= 2; i++) b.Box(Timber, P(i * .058f, .288f), .003f, .002f, .318f - .031f * i * i);
                    b.Round(Band, .287f, .296f, .022f, .023f, 8, .09f);
                    break;
                case "Bale":
                    b.Box(0xc1965d, Vector3.zero, .36f, .36f, .36f);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        b.Box(Band, P(i * .09f, 0), .018f, .37f, .37f);
                        b.Box(Band, P(0, 0, i * .09f), .37f, .37f, .018f);
                    }
                    break;
                case "Sawhorse":
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int j = -1; j <= 1; j += 2) b.Box(Timber, P(i * .53f + j * .14f, .37f, 0), .075f, .796f, .1f, j * 16);
                        b.Box(Band, P(i * .53f, .24f), .47f, .065f, .115f);
                        b.Box(Pale, P(i * .53f, .75f), .4f, .1f, .38f);
                    }
                    b.Box(Band, P(0, .35f), 1.22f, .064f, .072f);
                    b.Box(Timber, P(0, .85f), 1.93f, .1f, .23f);
                    b.Box(Pale, P(.01f, .903f), 1.89f, .006f, .215f);
                    b.Box(Band, P(.255f, .906f), .007f, .004f, .23f);
                    for (int i = 0; i < 4; i++) b.Round(Iron, .906f, .912f, .009f, .009f, 6, i % 2 == 0 ? -.55f : .55f, i < 2 ? .07f : -.07f);
                    break;
                case "Hammer":
                    b.Round(Pale, -.115f, .305f, .021f, .017f, 8);
                    b.Box(0x453e38, P(0, .27f), .075f, .081f, .183f);
                    b.Box(0xb4a38c, P(0, .27f, .096f), .069f, .074f, .016f);
                    b.Box(Iron, P(0, .27f, -.103f), .048f, .047f, .051f);
                    break;
                case "Saw":
                    b.Box(0x754421, P(0, 0), .05f, .17f, .044f);
                    for (int i = -1; i <= 1; i += 2) b.Box(Timber, P(0, i * .067f, .054f), .044f, .039f, .129f);
                    b.Box(Timber, P(0, 0, .104f), .046f, .16f, .04f);
                    b.Face(0xb4b2a1, P(0, -.071f, .12f), P(0, .07f, .12f), P(0, -.002f, .755f), P(0, -.071f, .755f));
                    for (int i = 0; i < 26; i++)
                    {
                        float z = .12f + i * .024f;
                        b.Face(Iron, P(0, -.071f, z), P(0, -.087f, z + .017f), P(0, -.071f, z + .024f), P(0, -.071f, z));
                    }
                    break;
                case "Fishing pole":
                    b.Round(Timber, -.27f, .38f, .022f, .018f, 8);
                    b.Round(Pale, .38f, 2.4f, .018f, .005f, 8);
                    for (int i = 0; i <= 6; i++)
                        b.Round(Band, .36f + i * .33f, .395f + i * .33f, .021f - i * .002f, .021f - i * .002f, 8);
                    b.Round(Band, -.15f, .12f, .023f, .023f, 8);
                    break;
                case "Line": b.Round(0xdac6a0, 0, 1, .003f, .003f, 4); break;
                case "Float": b.Round(0xab361e, -.045f, .058f, .022f, .008f, 8); break;
                case "Bottle":
                case "Wine":
                    int glass = name == "Wine" ? 0x566338 : 0x468586;
                    b.Round(glass, -.1f, .045f, .043f, .043f);
                    b.Round(glass, .045f, .087f, .043f, .017f);
                    b.Round(glass, .087f, .17f, .017f, .016f);
                    b.Round(0x93753f, .153f, .169f, .02f, .02f);
                    b.Round(0xc3a377, -.065f, -.008f, .044f, .044f);
                    b.Box(0xa6c0a3, P(-.012f, .014f, .04f), .006f, .049f, .006f);
                    break;
                case "Book":
                    for (int i = -1; i <= 1; i += 2)
                    {
                        b.Box(0x633221, P(.093f * i, -.017f), .195f, .018f, .248f, i * 12);
                        b.Box(0xf6d391, P(.093f * i, 0), .183f, .026f, .236f, i * 12);
                        for (int l = 0; l < 12; l++) b.Box(0x835b37, P(.09f * i, .014f, l * .016f - .09f), l % 4 == 0 ? .096f : .138f, .002f, .004f, i * 12);
                    }
                    b.Box(Band, P(0, -.032f), .028f, .03f, .25f);
                    b.Box(0x9b2b18, P(.032f, .001f, -.13f), .018f, .004f, .064f);
                    break;
                case "Bread":
                    b.Round(0xaf6427, -.039f, .01f, .056f, .063f, 10, depth: 1.55f);
                    b.Round(0xe4a451, .01f, .05f, .063f, .034f, 10, depth: 1.55f);
                    for (int i = -1; i <= 1; i++) b.Box(0xffda83, P(0, .05f, i * .03f), .06f, .006f, .008f);
                    break;
                case "Cheese":
                    b.Round(0xf8c143, -.035f, .034f, .079f, .078f, 3, depth: 1.36f);
                    b.Round(0xc98626, .034f, .039f, .08f, .08f, 3, depth: 1.36f);
                    break;
                case "Meat":
                    b.Round(0xe7d2a9, -.08f, .06f, .016f, .018f, 7);
                    b.Round(0x8c3c17, .005f, .081f, .025f, .055f, 10);
                    b.Round(0xb55220, .081f, .13f, .056f, .038f, 10);
                    break;
                case "Fruit bite":
                    b.Round(0xa32d1d, -.028f, .018f, .031f, .041f, 9);
                    b.Round(0xd85923, .018f, .038f, .041f, .027f, 9);
                    b.Round(Band, .034f, .051f, .004f, .003f, 5);
                    break;
                case "Spoon":
                    b.Box(Iron, P(0, .049f), .016f, .196f, .008f);
                    b.Round(0xcbbe97, .127f, .18f, .035f, .023f, 8, depth: .45f);
                    break;
                case "Stew":
                case "Supper":
                case "Fruit":
                    bool soup = name == "Stew";
                    float lip = soup ? .071f : .03f;
                    b.Round(0xa5744d, 0, lip, .11f, .175f, 16);
                    b.Round(0xf2daac, lip, lip + .008f, .175f, .175f, 16);
                    b.Round(soup ? 0x8b3e1a : 0xbf9561, lip + .008f, lip + .012f, .142f, .142f, 16);
                    if (soup)
                    {
                        // Cubed carrots and herbs breaking the surface.
                        for (int i = 0; i < 9; i++)
                        {
                            float radius = .035f + i * .009f;
                            b.Box(i % 3 == 0 ? 0x769034 : i % 3 == 1 ? 0xd7751c : 0xedbf72,
                                P(Mathf.Sin(i * 2.4f) * radius, .086f, Mathf.Cos(i * 2.4f) * radius), .031f, .013f, .024f);
                        }
                    }
                    else if (name == "Fruit")
                    {
                        for (int i = 0; i < 5; i++)
                        {
                            float x = Mathf.Sin(i * 1.57f) * .077f, z = Mathf.Cos(i * 1.57f) * .077f;
                            float bottom = i == 4 ? .092f : .042f;
                            if (i == 4) x = z = 0;
                            int rgb = i % 2 == 0 ? 0xbf3520 : 0xe9a526;
                            b.Round(rgb, bottom, bottom + .042f, .025f, .051f, 8, x, z);
                            b.Round(rgb, bottom + .042f, bottom + .079f, .051f, .029f, 8, x, z);
                            b.Round(Band, bottom + .079f, bottom + .095f, .004f, .003f, 5, x, z);
                            b.Box(0x68822b, P(x + .012f, bottom + .084f, z), .029f, .006f, .015f, 12);
                        }
                    }
                    else
                    {
                        b.Round(0x823817, .042f, .083f, .083f, .065f, 10, -.038f, 0, 1.39f);
                        for (int i = -1; i <= 1; i++) b.Box(0xaa4f21, P(-.038f, .085f, i * .052f), .116f, .016f, .038f);
                        for (int i = -1; i <= 1; i++)
                        {
                            b.Round(0x71802d, .042f, .062f, .042f, .036f, 7, .074f, i * .06f);
                            b.Round(0xe4ac50, .062f, .083f, .034f, .028f, 7, .078f, i * .06f);
                        }
                    }
                    break;
                default: throw new System.ArgumentException(name);
            }
            return b.Finish(name);
        }
    }
}
