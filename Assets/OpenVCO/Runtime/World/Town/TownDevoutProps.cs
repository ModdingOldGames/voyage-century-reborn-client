using System.Collections.Generic;
using OpenVCO.Formats.Actors;
using UnityEngine;

namespace OpenVCO.World.Town
{
    internal static partial class TownProps
    {
        /// <summary>The shapes of AlmsProps (bowls, cap, cloth, mats, beads, staff, felt hat) on the town's own surfaces.</summary>
        static bool Devout(Builder b, string name)
        {
            var parts = AlmsProps.Make(name);
            if (parts == null) return false;
            foreach (var part in parts)
            {
                if (WovenArt.Size(part.Tile, out _, out _)) continue; // with a picture of its own: Woven
                int tile = TileOf(part.Tile), first = 0;
                for (int i = 0; i < part.P.Count; i++)
                {
                    var p = part.P[i]; var uv = part.UV[i];
                    int k = b.Vertex(tile, new Vector3(p.X, p.Y, p.Z), uv.X, uv.Y);
                    if (i == 0) first = k;
                }
                for (int i = 0; i + 2 < part.T.Count; i += 3) b.Tri(first + part.T[i], first + part.T[i + 1], first + part.T[i + 2]);
            }
            return true;
        }

        static int TileOf(string tile)
        {
            switch (tile)
            {
                case "Clay": return Clay;
                case "Cheese": return Cheese;
                case "Ink": return Ink;
                case "Rind": return Rind;
                case "Rope": return Rope;
                case "Leather": return Leather;
                case "Linen": return Linen;
                case "Wax": return Wax;
                case "Cork": return Cork;
                case "Felt": return Felt;
                case "Brass": return Brass;
                case "Coin": return Coin;
                case "Straw": return Straw;
                case "China": return China;
                case "Glass": return Glass;
                default: return Handle;
            }
        }

        const int HoseRings = (Hose.Points - 1) * 2 + 1, HoseSides = 6;

        /// <summary>The hose of a water pipe: a tube in dark red with brass bands, its shape set each frame by HoseShape.</summary>
        internal static Mesh HoseMesh(Transform parent)
        {
            if (!_surface) _surface = Surface();
            var mesh = new Mesh { name = "hose" };
            mesh.MarkDynamic();
            // every piece between two rings has corners of its own, so that a band begins sharply
            var uv = new List<Vector2>(); var ix = new List<int>();
            for (int k = 0; k + 1 < HoseRings; k++)
            {
                int first = uv.Count, tile = k % 6 == 5 ? Brass : Wax;
                for (int e = 0; e < 2; e++)
                    for (int i = 0; i <= HoseSides; i++) uv.Add(UV(tile, (float)i / HoseSides, e));
                for (int i = 0; i < HoseSides; i++)
                {
                    int a = first + i, b = a + HoseSides + 1;
                    ix.Add(a); ix.Add(a + 1); ix.Add(b + 1); ix.Add(a); ix.Add(b + 1); ix.Add(b);
                }
            }
            HosePoints = new Vector3[uv.Count]; HoseNormals = new Vector3[uv.Count];
            mesh.SetVertices(HosePoints); mesh.SetUVs(0, uv); mesh.SetTriangles(ix, 0);
            mesh.bounds = default;
            var go = new GameObject("hose");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _surface;
            return mesh;
        }

        static Vector3[] HosePoints, HoseNormals;
        static readonly Vector3[] HoseLine = new Vector3[HoseRings];

        internal static void HoseShape(Mesh mesh, Hose hose)
        {
            for (int k = 0; k < HoseRings; k++) { var p = hose.On(k / 2f); HoseLine[k] = new Vector3(p.X, p.Y, p.Z); }
            var side = Vector3.Cross(HoseLine[1] - HoseLine[0], Vector3.up).normalized;
            if (side.sqrMagnitude < .5f) side = Vector3.right;
            var before = side;
            int at = 0;
            for (int k = 0; k + 1 < HoseRings; k++)
                for (int e = 0; e < 2; e++)
                {
                    int r = k + e;
                    var along = HoseLine[Mathf.Min(r + 1, HoseRings - 1)] - HoseLine[Mathf.Max(r - 1, 0)];
                    // the ring turns with the line and never twists
                    var x = Vector3.ProjectOnPlane(before, along).normalized; var y = Vector3.Cross(along, x).normalized;
                    if (e == 1) before = x;
                    for (int i = 0; i <= HoseSides; i++, at++)
                    {
                        float a = i * Mathf.PI * 2f / HoseSides;
                        HoseNormals[at] = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                        HosePoints[at] = HoseLine[r] + HoseNormals[at] * Hose.Radius;
                    }
                }
            mesh.SetVertices(HosePoints); mesh.SetNormals(HoseNormals);
            mesh.RecalculateBounds();
        }

        static readonly Dictionary<string, (Mesh Mesh, Material Material)> Weaves = new Dictionary<string, (Mesh, Material)>();
        static readonly HashSet<string> NotWoven = new HashSet<string>();

        /// <summary>The woven parts of a thing (rugs, straw mats, the beggar's rag), each with its picture from WovenArt; drawn once, shared by all.</summary>
        static void Woven(GameObject go, string name)
        {
            if (NotWoven.Contains(name)) return;
            if (!Weaves.TryGetValue(name, out var made) || !made.Mesh || !made.Material)
            {
                var part = AlmsProps.Make(name)?.Find(p => WovenArt.Size(p.Tile, out _, out _));
                if (part == null) { NotWoven.Add(name); return; }
                Weaves[name] = made = (WovenMesh(part), WovenSurface(part.Tile));
            }
            var child = new GameObject(name + " cloth");
            child.transform.SetParent(go.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = made.Mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = made.Material;
        }

        static Mesh WovenMesh(AlmsProps.Part part)
        {
            var mesh = new Mesh { name = part.Tile };
            mesh.SetVertices(part.P.ConvertAll(p => new Vector3(p.X, p.Y, p.Z)));
            mesh.SetUVs(0, part.UV.ConvertAll(p => new Vector2(p.X, p.Y)));
            mesh.SetTriangles(part.T, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Material WovenSurface(string name)
        {
            WovenArt.Size(name, out int width, out int height);
            // small pictures of itself for the distance, so that the knots do not flicker
            var picture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name, filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp
            };
            picture.SetPixelData(WovenArt.Draw(name), 0);
            picture.Apply(true, false);
            picture.Compress(true);
            picture.Apply(false, true);
            var material = new Material(Shader.Find("OpenVCO/SceneUnlit")) { name = name };
            material.SetTexture("_BaseMap", picture);
            material.SetFloat("_UseVertexColor", 0);
            return material;
        }
    }
}
