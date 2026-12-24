using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.World.Town
{
    // One small shared mesh per prop. No physics, navigation obstacles
    // or primitive colliders. +Y is up, hand tools have their origin in the grip.
    internal static partial class TownProps
    {
        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();
        static Material _surface;

        public static GameObject Make(string key, Transform parent)
        {
            if (!_surface) _surface = Surface();
            if (!Cache.TryGetValue(key, out var mesh) || !mesh)
                Cache[key] = mesh = Build(key);
            var go = new GameObject(key);
            go.transform.SetParent(parent, false);
            if (mesh.vertexCount > 0)
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = _surface;
            }
            Woven(go, key);
            return go;
        }

        // Revolve a silhouette in the local XY plane around Y. Duplicate only
        // the UV seam and blend its normals. A zero radius closes the end.
        sealed class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<int> _ix = new List<int>();
            readonly List<(int a, int b)> _seams = new List<(int, int)>();

            public int Vertex(int tile, Vector3 p, float u, float v)
            {
                _v.Add(p); _uv.Add(UV(tile, u, v));
                return _v.Count - 1;
            }

            public void Tri(int a, int b, int c)
            {
                _ix.Add(a); _ix.Add(b); _ix.Add(c);
            }

            public void Face(int tile, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = Vertex(tile, a, 0, 0);
                Vertex(tile, b, 1, 0);
                Vertex(tile, c, 1, 1);
                Vertex(tile, d, 0, 1);
                Tri(i, i + 1, i + 2);
                Tri(i, i + 2, i + 3);
            }

            public void Box(int tile, Vector3 p, float w, float h, float depth, float tilt = 0)
            {
                var rot = Quaternion.Euler(0, 0, tilt);
                var x = rot * Vector3.right * (w * .5f); var y = rot * Vector3.up * (h * .5f); var z = Vector3.forward * (depth * .5f);
                void Side(Vector3 o, Vector3 u, Vector3 v)
                {
                    if ((u.sqrMagnitude > v.sqrMagnitude) == (tile == Timber || tile == Handle)) (u, v) = (v, -u);
                    Face(tile, p + o - u - v, p + o + u - v, p + o + u + v, p + o - u + v);
                }
                Side(z, x, y); Side(-z, -x, y); Side(x, -z, y); Side(-x, z, y); Side(y, x, -z); Side(-y, x, z);
            }

            public void Turn(int tile, Vector3 centre, int sides, float depth, params (float y, float r)[] profile)
            {
                bool organic = tile == Apple || tile == Pear || tile == Roast || tile == Crust || tile == Slice;
                for (int j = 0; j < profile.Length; j++)
                {
                    (float y, float r) = profile[j];
                    float v = j / (profile.Length - 1f);
                    for (int i = 0; i <= sides; i++)
                    {
                        float u = (float)i / sides, a = u * Mathf.PI * 2;
                        float size = organic ? r * (1 + .044f * Mathf.Cos(a * 5 + v) + .032f * Mathf.Sin(a * 3 - v)) : r;
                        var p = new Vector3(Mathf.Sin(a) * size, y, Mathf.Cos(a) * size * depth);
                        int k = Vertex(tile, centre + p, u, v);
                        if (i == sides) _seams.Add((k, k - sides));
                        if (i == 0 || j == 0) continue;
                        int prev = k - sides - 1;
                        if (profile[j - 1].r > 0) Tri(prev - 1, prev, k);
                        if (r > 0) Tri(prev - 1, k, k - 1);
                    }
                }
            }

            public void Disc(int tile, Vector3 p, float r, float depth, int sides, bool down = false)
            {
                int c = Vertex(tile, p, .5f, .5f);
                for (int i = 0; i <= sides; i++)
                {
                    float a = Mathf.PI * 2 * i / sides;
                    float x = Mathf.Sin(a), z = Mathf.Cos(a);
                    int k = Vertex(tile, p + new Vector3(r * x, 0, r * z * depth), .5f + .5f * x, .5f + .5f * z);
                    if (i > 0) Tri(c, down ? k : k - 1, down ? k - 1 : k);
                }
            }

            public void Round(int tile, float y, float top, float r, float end, int sides = 12, float x = 0, float z = 0)
            {
                Turn(tile, new Vector3(x, 0, z), sides, 1, (y, r), (top, end));
                Disc(tile, new Vector3(x, y, z), r, 1, sides, true);
                Disc(tile, new Vector3(x, top, z), end, 1, sides);
            }

            public Mesh Finish(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v); m.SetUVs(0, _uv);
                m.SetTriangles(_ix, 0); m.RecalculateNormals();
                var normals = m.normals;
                foreach (var (a, b) in _seams) normals[a] = normals[b] = (normals[a] + normals[b]).normalized;
                m.normals = normals;
                m.RecalculateBounds();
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
                    b.Turn(Staves, Vector3.zero, 32, 1, (-.285f, .181f), (-.24f, .191f), (-.1f, .211f), (0, .215f),
                        (.1f, .211f), (.24f, .191f), (.285f, .181f));
                    for (int i = -1; i <= 1; i += 2)
                    {
                        b.Disc(Lid, P(0, i * .279f), .181f, 1, 32, i < 0);
                        b.Turn(Timber, P(0, i * .282f), 32, 1, (-.005f, .172f), (-.005f, .182f), (.005f, .182f), (.005f, .172f), (-.005f, .172f));
                        void Hoop(float y, float radius, float taper)
                        {
                            b.Turn(Band, P(0, i * y), 32, 1, (-.016f, radius + i * taper), (-.013f, radius + .005f + i * taper),
                                (.013f, radius + .005f - i * taper), (.016f, radius - i * taper));
                        }
                        Hoop(.24f, .191f, .003f);
                        Hoop(.102f, .211f, .0015f);
                    }
                    b.Round(Cork, .278f, .291f, .018f, .02f, 12, .098f);
                    break;
                case "Bale":
                    b.Box(Linen, Vector3.zero, .36f, .36f, .36f);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        b.Box(Rope, P(i * .074f, 0), .017f, .368f, .368f);
                        b.Box(Rope, P(0, 0, i * .074f), .368f, .37f, .017f);
                    }
                    break;
                case "Rib stand":
                case "Sawhorse":
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int j = -1; j <= 1; j += 2) b.Box(Timber, P(i * .53f + j * .14f, .37f, 0), .075f, .796f, .1f, j * 16);
                        b.Box(Band, P(i * .53f, .24f), .47f, .065f, .115f);
                        b.Box(Pale, P(i * .53f, .75f), .4f, .1f, .38f);
                    }
                    b.Box(Band, P(0, .35f), 1.22f, .064f, .072f);
                    b.Box(Pale, P(0, .84f), 1.93f, .08f, .23f);
                    if (name == "Rib stand")
                    {
                        // Upright clamped to the trestle. Its working face
                        // matches the distance to the rib in Athens.
                        b.Box(Timber, P(.215f, 1.38f, .118f), .244f, 1f, .18f);
                        b.Box(Band, P(.215f, .953f, .118f), .262f, .072f, .196f);
                        b.Box(Timber, P(-.102f, 1.066f, .12f), .064f, .555f, .092f, -47);
                        b.Box(Timber, P(.532f, 1.066f, .12f), .064f, .555f, .092f, 47);
                        b.Box(Band, P(.215f, 1.839f, .118f), .252f, .036f, .188f);
                        break;
                    }
                    b.Box(Pale, P(-.357f, .893f), 1.216f, .026f, .23f);
                    b.Box(Pale, P(.612f, .893f), .706f, .026f, .23f);
                    b.Box(Ink, P(.255f, .88f), .008f, .002f, .23f);
                    for (int i = 0; i < 4; i++) b.Round(Iron, .906f, .912f, .009f, .009f, 6, i % 2 == 0 ? -.55f : .55f, i < 2 ? .07f : -.07f);
                    break;
                case "Hammer":
                    b.Turn(Handle, Vector3.zero, 14, 1, (-.118f, 0), (-.117f, .023f), (-.105f, .026f),
                        (-.068f, .022f), (.058f, .02f), (.16f, .016f), (.26f, .021f), (.314f, .02f), (.318f, 0));
                    b.Round(Leather, -.082f, .063f, .023f, .021f, 14);
                    b.Box(Iron, P(0, .27f), .072f, .081f, .12f);
                    b.Box(Band, P(0, .27f, .068f), .055f, .057f, .02f);
                    b.Box(Steel, P(0, .27f, .091f), .071f, .072f, .026f);
                    b.Box(Iron, P(0, .27f, -.076f), .062f, .059f, .041f);
                    b.Box(Steel, P(0, .276f, -.11f), .055f, .026f, .034f);
                    break;
                case "Saw":
                    b.Round(Handle, -.09f, .09f, .021f, .02f, 14);
                    for (int i = -1; i <= 1; i += 2) b.Box(Handle, P(0, i * .077f, .06f), .04f, .035f, .156f);
                    b.Box(Handle, P(0, 0, .129f), .042f, .183f, .052f);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        float x = i * .002f;
                        b.Face(Steel, P(x, -.071f, .148f), P(x, .07f, .148f), P(x, -.002f, .755f), P(x, -.071f, .755f));
                        b.Face(Iron, P(x, -.071f, .148f), P(x, -.06f, .148f), P(x, -.06f, .755f), P(x, -.071f, .755f));
                        for (int j = -1; j <= 1; j++) b.Box(Edge, P(i * .022f, j * .05f, .129f), .003f, .012f, .012f);
                    }
                    for (int i = 0; i < 36; i++)
                    {
                        float z = .15f + i * .0168f;
                        int k = b.Vertex(Edge, P(0, -.071f, z), 0, 1);
                        b.Vertex(Edge, P(0, -.084f, z + .011f), .5f, 0);
                        b.Vertex(Edge, P(0, -.071f, z + .0168f), 1, 1);
                        b.Tri(k, k + 1, k + 2);
                    }
                    break;
                case "Fishing pole":
                    b.Round(Timber, -.27f, .38f, .022f, .018f, 8);
                    b.Round(Pale, .38f, 2.4f, .018f, .005f, 8);
                    for (int i = 0; i <= 6; i++)
                        b.Round(Band, .36f + i * .33f, .395f + i * .33f, .021f - i * .002f, .021f - i * .002f, 8);
                    b.Round(Band, -.15f, .12f, .023f, .023f, 8);
                    break;
                case "Lantern":
                    // hangs from the grip: a ring, a pierced cap and four panes of horn round a candle
                    b.Turn(Band, P(0, -.012f), 10, 1, (-.016f, .019f), (-.012f, .023f), (.012f, .023f), (.016f, .019f), (-.016f, .019f));
                    b.Round(Iron, -.075f, -.026f, .006f, .005f, 6);
                    b.Round(Band, -.112f, -.074f, .062f, .014f, 8);
                    b.Round(Iron, -.121f, -.111f, .072f, .072f, 8);
                    for (int i = 0; i < 4; i++) b.Box(Band, P(i < 2 ? -.052f : .052f, -.2f, i % 2 == 0 ? -.052f : .052f), .011f, .162f, .011f);
                    b.Round(Iron, -.291f, -.279f, .076f, .072f, 8);
                    b.Round(Paper, -.279f, -.212f, .017f, .016f, 8);
                    break;
                case "Line": b.Round(Paper, 0, 1, .003f, .003f, 4); break;
                case "Float": b.Round(Wax, -.045f, .058f, .022f, .008f, 8); break;
                case "Book":
                    for (int i = -1; i <= 1; i += 2)
                    {
                        b.Box(Leather, P(.093f * i, -.017f), .195f, .018f, .248f, i * 12);
                        b.Box(Paper, P(.093f * i, 0), .183f, .026f, .236f, i * 12);
                        for (int l = 0; l < 12; l++) b.Box(Ink, P(.09f * i, .014f, l * .016f - .09f), l % 4 == 0 ? .096f : .138f, .002f, .004f, i * 12);
                    }
                    b.Box(Band, P(0, -.032f), .028f, .03f, .25f);
                    b.Box(Wax, P(.032f, .001f, -.13f), .018f, .004f, .064f);
                    break;
                default: if (!Devout(b, name)) Tableware(b, name); break;
            }
            return b.Finish(name);
        }
    }
}
