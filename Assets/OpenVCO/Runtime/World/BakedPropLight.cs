using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The scene's baked light for a thing that stands still in it but is no part of it: our own props (notice boards),
    /// pieces cut out of scene models, 0.70 objects used as furniture. Houses and streets are drawn as texture x baked
    /// colour (.COL); an object has none and gets one brightness for the whole scene, so in a shaded lane it shines. This
    /// reads the light off the surfaces around it, by direction (what faces the same way counts), writes it into the vertex
    /// colours and draws the object with the scenery's rule: fog, sun shadow, occlusion and the change of the hour are then
    /// the same too. <see cref="Apply"/> once after the object is in place; it needs no other care.
    /// </summary>
    public sealed class BakedPropLight : MonoBehaviour
    {
        const float Reach = 12f;
        /// <summary>Darkest light (gamma) a prop gets, so a board under a roof can still be read.</summary>
        const float Darkest = 0.16f;

        static readonly List<BakedPropLight> All = new List<BakedPropLight>();
        static readonly Dictionary<Material, Material> LitMaterials = new Dictionary<Material, Material>();
        static GameObject _scene;
        static int _version;
        static bool _busy;

        sealed class Part { public Renderer Renderer; public Mesh Mesh; }
        readonly List<Part> _parts = new List<Part>();
        int _done;
        Vector3 _at;

        /// <summary>Gives everything drawn under this object the light of its place. For things that do not move.</summary>
        /// <param name="grey">0..1: how much of the light's colour is taken out. The painters tinted shade and night strongly to suit green
        /// and yellow ground; white canvas would come out bright blue.</param>
        public static BakedPropLight Apply(GameObject root, float grey = 0f)
        {
            if (root == null) return null;
            if (root.TryGetComponent<BakedPropLight>(out var had)) return had;
            had = root.AddComponent<BakedPropLight>();
            had._grey = grey;
            return had;
        }

        float _grey;

        /// <summary>A scene was built: the props standing in it are lit from it.</summary>
        internal static void SceneBuilt(GameObject root) { _scene = root; _version++; LitMaterials.Clear(); }

        /// <summary>The scene took another hour's colours, which fade in from the old ones (_VcoColFrom): so do the props'.</summary>
        internal static void HourChanged()
        {
            foreach (var p in All) foreach (var part in p._parts) part.Mesh.SetUVs(2, Fade(part.Mesh.colors32));
            _version++;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
        void OnDestroy() { foreach (var p in _parts) if (p.Mesh) Destroy(p.Mesh); }

        void LateUpdate()
        {
            // put somewhere else after all (a prop of a scene being built): read again
            if (_done == _version && (transform.position - _at).sqrMagnitude > 0.04f) _done = 0;
            if (_done != _version && !_busy && _scene) LightAll();
        }

        static async void LightAll()
        {
            _busy = true;
            try
            {
                int version = _version;
                var props = new List<BakedPropLight>();
                var probes = new List<Vector3>();
                foreach (var p in All)
                {
                    if (p._done == version) continue;
                    p._done = version;
                    p._at = p.transform.position;
                    var rs = p.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    props.Add(p);
                    float edge = Mathf.Min(0.3f, b.extents.y);
                    probes.Add(new Vector3(b.center.x, b.min.y + edge, b.center.z));
                    probes.Add(new Vector3(b.center.x, b.max.y - edge, b.center.z));
                }
                var scenery = new List<(GmModel Model, Matrix4x4 Place)>();
                foreach (var l in _scene.GetComponentsInChildren<BakedLight>(false))
                    if (l.TimeOfDay == 0 && l.Model != null) scenery.Add((l.Model, l.transform.localToWorldMatrix));
                if (props.Count == 0 || scenery.Count == 0) return; // a scene without baked light: objects stay as they are
                var light = await Task.Run(() => Read(scenery, probes));
                for (int i = 0; i < props.Count; i++)
                    if (props[i] && light[2 * i] != null) props[i].Paint(light[2 * i], light[2 * i + 1] ?? light[2 * i], probes[2 * i].y, probes[2 * i + 1].y);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] prop light: " + e.Message); }
            finally { _busy = false; }
        }

        /// <summary>The baked colour (gamma) round each point as seen by a surface looking to +X, -X, +Y, -Y, +Z, -Z; null where
        /// there is no scenery within reach.</summary>
        static Vector3[][] Read(List<(GmModel Model, Matrix4x4 Place)> scenery, List<Vector3> probes)
        {
            var sum = new Vector4[probes.Count, 6];
            foreach (var (model, place) in scenery)
                foreach (var obj in model.Objects)
                {
                    if (obj.TriangleCount == 0 || obj.VertexCount == 0 || !VcoAssets.Drawn(obj)) continue;
                    var buffer = model.Buffers[obj.BufferIndex];
                    if (buffer.Colors.Length < obj.FirstVertex + obj.VertexCount || buffer.Normals.Length < obj.FirstVertex + obj.VertexCount) continue;
                    Vector3 P(int v) { var p = buffer.Positions[v]; return place.MultiplyPoint3x4(new Vector3(p.X, p.Y, p.Z)); }
                    Vector3 N(int v) { var n = buffer.Normals[v]; return place.MultiplyVector(new Vector3(n.X, n.Y, n.Z)); }
                    Vector3 C(int v) { uint c = buffer.Colors[v]; return new Vector3((c >> 16) & 255, (c >> 8) & 255, c & 255) / 255f; }
                    foreach (var (ia, ib, ic) in model.ObjectTriangles(obj))
                    {
                        Vector3 a = P(ia), b = P(ib), c = P(ic), lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                        int cuts = 0;
                        for (int k = 0; k < probes.Count; k++)
                        {
                            var at = probes[k];
                            if (at.x < lo.x - Reach || at.x > hi.x + Reach || at.z < lo.z - Reach || at.z > hi.z + Reach || at.y < lo.y - Reach || at.y > hi.y + Reach) continue;
                            // big faces (a street, a wall) count piece by piece, so that the near part of them gives the light
                            if (cuts == 0) cuts = Mathf.Clamp(Mathf.CeilToInt((hi - lo).magnitude / 1.5f), 1, 12);
                            float area = Vector3.Cross(b - a, c - a).magnitude / 2f / (cuts * cuts);
                            for (int u = 0; u < cuts; u++)
                                for (int v = 0; v < cuts - u; v++)
                                    for (int half = 0; half < (u + v < cuts - 1 ? 2 : 1); half++)
                                    {
                                        float fb = (u + (half == 0 ? 1f : 2f) / 3f) / cuts, fc = (v + (half == 0 ? 1f : 2f) / 3f) / cuts, fa = 1f - fb - fc;
                                        float d2 = (a * fa + b * fb + c * fc - at).sqrMagnitude;
                                        if (d2 > Reach * Reach) continue;
                                        var n = (N(ia) * fa + N(ib) * fb + N(ic) * fc).normalized;
                                        var col = C(ia) * fa + C(ib) * fb + C(ic) * fc;
                                        float w = area / ((d2 + 1f) * (d2 + 1f));
                                        for (int axis = 0; axis < 6; axis++)
                                        {
                                            float dot = (axis & 1) == 0 ? n[axis / 2] : -n[axis / 2];
                                            // a little of every direction, where nothing faces that way
                                            float share = w * (0.002f + (dot > 0f ? dot * dot : 0f));
                                            sum[k, axis] += new Vector4(col.x * share, col.y * share, col.z * share, share);
                                        }
                                    }
                        }
                    }
                }
            var light = new Vector3[probes.Count][];
            for (int k = 0; k < probes.Count; k++)
            {
                if (sum[k, 0].w <= 0f) continue;
                light[k] = new Vector3[6];
                for (int axis = 0; axis < 6; axis++) light[k][axis] = (Vector3)sum[k, axis] / sum[k, axis].w;
            }
            return light;
        }

        void Paint(Vector3[] low, Vector3[] high, float yLow, float yHigh)
        {
            if (_parts.Count == 0) Adopt();
            foreach (var part in _parts)
            {
                if (!part.Renderer || !part.Mesh) continue;
                var pos = part.Mesh.vertices;
                var nrm = part.Mesh.normals;
                var place = part.Renderer.transform.localToWorldMatrix;
                var col = new Color32[pos.Length];
                for (int v = 0; v < pos.Length; v++)
                {
                    float h = yHigh > yLow ? Mathf.InverseLerp(yLow, yHigh, place.MultiplyPoint3x4(pos[v]).y) : 0f;
                    var n = v < nrm.Length ? place.MultiplyVector(nrm[v]).normalized : Vector3.up;
                    Vector3 sum = Vector3.zero;
                    for (int i = 0; i < 3; i++) { int axis = 2 * i + (n[i] < 0f ? 1 : 0); sum += Vector3.Lerp(low[axis], high[axis], h) * (n[i] * n[i]); }
                    if (_grey > 0f) sum = Vector3.Lerp(sum, Vector3.one * (sum.x * .3f + sum.y * .59f + sum.z * .11f), _grey);
                    float top = Mathf.Max(sum.x, Mathf.Max(sum.y, sum.z));
                    if (top < Darkest) sum = top > 0.001f ? sum * (Darkest / top) : Vector3.one * Darkest;
                    col[v] = new Color(sum.x, sum.y, sum.z, 1f);
                }
                bool first = part.Mesh.colors32.Length == 0;
                part.Mesh.colors32 = col;
                if (first) part.Mesh.SetUVs(2, Fade(col));
            }
            foreach (var part in _parts)
            {
                if (!part.Renderer) continue;
                var mats = part.Renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = Lit(mats[i]);
                part.Renderer.sharedMaterials = mats;
            }
        }

        /// <summary>Own copies of the meshes: the originals are shared with things standing elsewhere.</summary>
        void Adopt()
        {
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                var filter = r.GetComponent<MeshFilter>();
                var skin = r as SkinnedMeshRenderer;
                var shared = skin ? skin.sharedMesh : filter ? filter.sharedMesh : null;
                if (shared == null || !shared.isReadable || !Array.TrueForAll(r.sharedMaterials, IsScenery)) continue; // glows, blob shadows
                var mesh = Instantiate(shared);
                mesh.name = shared.name + " lit";
                mesh.colors32 = Array.Empty<Color32>();
                if (skin) skin.sharedMesh = mesh; else filter.sharedMesh = mesh;
                _parts.Add(new Part { Renderer = r, Mesh = mesh });
            }
        }

        static bool IsScenery(Material m) => m && m.HasProperty("_UseVertexColor");

        static Material Lit(Material m)
        {
            if (!IsScenery(m) || m.GetFloat("_UseVertexColor") > 0.5f) return m;
            if (LitMaterials.TryGetValue(m, out var lit) && lit) return lit;
            lit = new Material(m) { name = m.name + " lit" };
            lit.SetFloat("_UseVertexColor", 1f);
            lit.SetFloat("_ColorScale", 1f);
            lit.SetFloat("_GammaScale", 0f);
            return LitMaterials[m] = lit;
        }

        static List<Vector4> Fade(Color32[] col)
        {
            var uv = new List<Vector4>(col.Length);
            foreach (var c in col) uv.Add(new Vector4(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            return uv;
        }
    }
}
