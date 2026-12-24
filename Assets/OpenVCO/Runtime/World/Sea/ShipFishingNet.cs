using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The fishing net over the ship's sides while she fishes (OpenVCO addition, not 0.70 behaviour). The server sets the ship
    /// property S/FishNet to 1 while the captain fishes at sea (vco-server-emulator ClientSession.FishingNet.cs, docs/protocol.md
    /// "Fishing net on the ship"); 0.70 always sends 0 and never draws a net (its ship inis keep the net sections commented
    /// out, GameProj.dll does not read the value). This hangs the 0.70 round net resource\MODELS\fishnet.gm (texture LS1, a
    /// rope grid; modelled hanging along its local -X and down from its origin) over port and starboard into the water, for
    /// the own ship and every other ship, and fades it in and out over <see cref="FadeSeconds"/>. The 0.70 INCLUDEADJ net
    /// sections stay off (ShipFactory never keys a ship on S/FishNet).
    /// Where the net hangs, from the hull's data only (no per-model table):
    /// - the hull's own side points: a fishnetNN label on each side whose |x| reaches the hull's side at its station and
    ///   height (0.70 hulls 2011025, 2011062, 2011063: deck level near the stern);
    /// - else (labels inside the hull or at the bow as on 2011064-2011070, a single one as on 2011001, or none): a point
    ///   15 % of the hull length aft of the middle, at the gunwale height found in the hull mesh, just outboard of the side.
    /// The net is scaled so its foot reaches below the waterline (y 0 in ship space), no longer than half the hull; a
    /// gunwale too high for the largest net puts the net lower down the side.
    /// </summary>
    public sealed class ShipFishingNet : MonoBehaviour
    {
        /// <summary>Fade in / out time of the net.</summary>
        public const float FadeSeconds = 0.5f;
        /// <summary>Height of fishnet.gm (its bounds: 6.75 x 3.88 x 7.41) and its length along the hull.</summary>
        const float NetDrop = 3.88f, NetLength = 7.41f;
        /// <summary>How far below the waterline the foot of the net goes.</summary>
        const float Immersion = 0.8f;
        const float MinScale = 0.6f, MaxScale = 3.5f;

        struct Mount { public Vector3 Pos; public float Scale; public bool Starboard; }
        static readonly Dictionary<int, Mount[]> Mounts = new Dictionary<int, Mount[]>();
        static readonly int DissolveId = Shader.PropertyToID("_VcoDissolve");
        static Mesh _mesh;
        static Material[] _materials;
        static bool _loadFailed;

        EntityView _view;
        ShipModel _builtFor;
        readonly List<GameObject> _nets = new List<GameObject>();
        readonly List<Renderer> _renderers = new List<Renderer>();
        MaterialPropertyBlock _block;
        float _alpha;

        public static void Attach(GameObject entityRoot)
        {
            if (entityRoot != null && entityRoot.GetComponent<ShipFishingNet>() == null) entityRoot.AddComponent<ShipFishingNet>();
        }

        static bool NetOut(Dictionary<string, object> props)
        {
            if (props == null || !props.TryGetValue("S/FishNet", out object v) || v == null) return false;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture) != 0; } catch (Exception) { return false; }
        }

        void Update()
        {
            if (_view == null) _view = GetComponent<EntityView>();
            var ship = _view != null ? _view.Ship : null;
            bool want = ship != null && ship.Model != null && !ship.Sinking && _view.Entity != null
                        && EntityView.OceanModel(_view.Entity) == 0 && NetOut(_view.Entity.Properties);
            if (_builtFor != null && (ship == null || ship.Model != _builtFor)) Clear(); // the ship was rebuilt or is gone
            float target = want ? 1f : 0f;
            if (_alpha == target && (target == 0f || _nets.Count > 0)) return;
            _alpha = Mathf.MoveTowards(_alpha, target, Time.deltaTime / FadeSeconds);
            if (_alpha <= 0f) { Clear(); return; }
            if (_nets.Count == 0 && !Build(ship.Model, EntityView.ModelOf(_view.Entity))) { _alpha = 0f; return; }
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetFloat(DissolveId, 1f - _alpha);
                r.SetPropertyBlock(_block);
            }
        }

        bool Build(ShipModel model, int shipModel)
        {
            if (!LoadNet()) return false;
            if (!Mounts.TryGetValue(shipModel, out var mounts)) Mounts[shipModel] = mounts = ComputeMounts(model, shipModel);
            foreach (var m in mounts)
            {
                var go = new GameObject(m.Starboard ? "fishing net (starboard)" : "fishing net (port)");
                go.transform.SetParent(model.transform, false);
                go.transform.localPosition = m.Pos;
                // fishnet.gm hangs along its local -X: port as modelled, starboard turned about the vertical
                go.transform.localRotation = m.Starboard ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                go.transform.localScale = Vector3.one * m.Scale;
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = _materials;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _nets.Add(go);
                _renderers.Add(mr);
            }
            _builtFor = model;
            return _nets.Count > 0;
        }

        void Clear()
        {
            foreach (var go in _nets) if (go != null) Destroy(go);
            _nets.Clear();
            _renderers.Clear();
            _builtFor = null;
            _alpha = 0f;
        }

        void OnDestroy() => Clear();

        static bool LoadNet()
        {
            if (_mesh != null) return true;
            if (_loadFailed) return false;
            try
            {
                var loc = VcoAssets.Instance.Locator;
                string file = loc.FindModel("fishnet.gm");
                if (file == null) throw new FileNotFoundException("MODELS/fishnet.gm");
                var gm = GmModel.Load(file);
                _mesh = VcoAssets.BuildMesh(gm, "fishnet", out var objMats, false);
                var folders = new List<string> { "object\\ship\\0\\", "object\\" };
                _materials = new Material[objMats.Length];
                for (int i = 0; i < objMats.Length; i++)
                {
                    string tex = null;
                    int mi = objMats[i];
                    if (mi >= 0 && mi < gm.Materials.Length)
                    {
                        int ti = gm.Materials[mi].DiffuseTexture;
                        if (ti >= 0 && ti < gm.Textures.Length) tex = loc.FindTexture(gm.Textures[ti], folders);
                    }
                    _materials[i] = VcoAssets.Instance.ActorMaterial(tex);
                }
                return true;
            }
            catch (Exception e)
            {
                _loadFailed = true;
                Debug.LogWarning("[OpenVCO] fishing net: " + e.Message);
                return false;
            }
        }

        // ---- placement -------------------------------------------------------------------------------------------

        static Mount[] ComputeMounts(ShipModel model, int shipModel)
        {
            var b = model.Bounds;
            float length = Mathf.Max(4f, b.size.z);
            Vector3[] hull = HullVertices(model);
            var labels = HullLabels(shipModel)
                .Where(l => l.Name.StartsWith("fishnet", StringComparison.OrdinalIgnoreCase))
                .Select(l => new Vector3(l.Position.X, l.Position.Y, l.Position.Z)).OrderBy(l => l.x).ToList();
            if (labels.Count >= 2)
            {
                Vector3 p = labels[0], s = labels[labels.Count - 1];
                // a side point reaches the hull's side at its own station and height (not inside the hull or at the bow)
                if (p.x < 0f && s.x > 0f && OnSide(hull, b, p) && OnSide(hull, b, s))
                {
                    (float scale, float top) = Fit(Mathf.Max(p.y, s.y), length);
                    return new[]
                    {
                        new Mount { Pos = new Vector3(p.x, Mathf.Min(p.y, top), p.z), Scale = scale },
                        new Mount { Pos = new Vector3(s.x, Mathf.Min(s.y, top), s.z), Scale = scale, Starboard = true },
                    };
                }
            }
            float z = b.center.z - 0.15f * length;
            float gunwale = Gunwale(hull, b, z);
            (float sc, float top2) = Fit(gunwale, length);
            float y = Mathf.Min(gunwale, top2);
            float half = HalfBeam(hull, b, z, y);
            if (half <= 0.1f) half = b.extents.x * 0.9f;
            const float outboard = 0.15f;
            return new[]
            {
                new Mount { Pos = new Vector3(-(half + outboard), y, z), Scale = sc },
                new Mount { Pos = new Vector3(half + outboard, y, z), Scale = sc, Starboard = true },
            };
        }

        /// <summary>Scale so the foot of the net reaches <see cref="Immersion"/> below the waterline from height y (no longer
        /// than half the hull, at most <see cref="MaxScale"/>), and the highest mount that still reaches it.</summary>
        static (float Scale, float Top) Fit(float y, float length)
        {
            float cap = Mathf.Clamp(length * 0.5f / NetLength, MinScale, MaxScale);
            float scale = Mathf.Clamp((y + Immersion) / NetDrop, MinScale, cap);
            return (scale, NetDrop * scale - Immersion);
        }

        static float Slice(Bounds b) => Mathf.Max(0.6f, b.size.z * 0.06f);

        /// <summary>A label on the hull's side: at least 80 % of the half beam at its own station and height.</summary>
        static bool OnSide(Vector3[] hull, Bounds b, Vector3 label)
        {
            float half = HalfBeam(hull, b, label.z, label.y);
            return half > 0.1f && Mathf.Abs(label.x) >= 0.8f * half;
        }

        /// <summary>The hull's half beam at station z within 1 m of height y (0 when the mesh cannot be read).</summary>
        static float HalfBeam(Vector3[] hull, Bounds b, float z, float y)
        {
            if (hull == null) return 0f;
            float slice = Slice(b), half = 0f;
            foreach (var v in hull)
                if (Mathf.Abs(v.z - z) <= slice && Mathf.Abs(v.y - y) <= 1f) half = Mathf.Max(half, Mathf.Abs(v.x));
            return half;
        }

        /// <summary>The gunwale at station z: the top of the hull vertices out at the side (|x| at least 70 % of the widest
        /// point above the waterline there).</summary>
        static float Gunwale(Vector3[] hull, Bounds b, float z)
        {
            float fallback = Mathf.Max(1f, b.center.y + b.extents.y * 0.3f);
            if (hull == null) return fallback;
            float slice = Slice(b), half = 0f;
            foreach (var v in hull)
                if (Mathf.Abs(v.z - z) <= slice && v.y > 0.1f) half = Mathf.Max(half, Mathf.Abs(v.x));
            if (half <= 0.1f) return fallback;
            float top = 0f;
            foreach (var v in hull)
                if (Mathf.Abs(v.z - z) <= slice && Mathf.Abs(v.x) >= 0.7f * half) top = Mathf.Max(top, v.y);
            return Mathf.Max(0.5f, top);
        }

        /// <summary>The hull mesh's vertices in ship space: the child of the ship root whose mesh bounds are the ship's.</summary>
        static Vector3[] HullVertices(ShipModel model)
        {
            foreach (Transform child in model.transform)
            {
                var mf = child.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mb = mf.sharedMesh.bounds;
                if ((mb.center - model.Bounds.center).sqrMagnitude > 1e-4f || (mb.size - model.Bounds.size).sqrMagnitude > 1e-4f) continue;
                var v = mf.sharedMesh.vertices;
                var m = model.transform.worldToLocalMatrix * child.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                return v;
            }
            return null;
        }

        /// <summary>The hull GM's labels (hull space = ship space; ShipFactory keeps the hull at the ship origin): the hull is
        /// the first visible MODEL section of ini/objects/&lt;model&gt;.ini that is not a mast, an include or a placed part.</summary>
        static IEnumerable<GmLabel> HullLabels(int shipModel)
        {
            if (ItemModels.ItemModelLibrary.Ready(shipModel) is { } ours) return ours.Main.Labels;
            try
            {
                var loc = VcoAssets.Instance.Locator;
                string iniPath = loc.Find($"ini/objects/{shipModel}.ini");
                if (iniPath == null) return Array.Empty<GmLabel>();
                foreach (IniSection s in IniFile.Load(iniPath).Sections)
                {
                    string mp = s.Get("MODEL");
                    if (string.IsNullOrWhiteSpace(mp) || s.Get("INCLUDE") != null) continue;
                    if (VcoIni.I(s, "MODVISIBLE", 1) == 0 || VcoIni.I(s, "MODELTYPE", 8) == 2) continue;
                    if (!string.IsNullOrEmpty(s.Get("POINT")?.Trim()) || mp.Contains("%d")) continue;
                    string file = loc.FindModel(mp.Trim() + ".GM");
                    return file != null ? GmModel.Load(file).Labels : Array.Empty<GmLabel>();
                }
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] fishing net {shipModel}: {e.Message}"); }
            return Array.Empty<GmLabel>();
        }

        // ---- attaching ------------------------------------------------------------------------------------------

        /// <summary>Puts a ShipFishingNet on every ship view (twice a second), like SeaBattleFx does for the ram glow.</summary>
        sealed class Driver : MonoBehaviour
        {
            float _next;

            void Update()
            {
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + 0.5f;
                var world = Game.WorldController.Instance;
                if (world == null) return;
                foreach (var v in world.Views.Values)
                    if (v != null && v.Entity != null && v.IsShip) Attach(v.gameObject);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Mounts.Clear();
            var go = new GameObject("[OpenVCO fishing nets]");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }
    }
}
