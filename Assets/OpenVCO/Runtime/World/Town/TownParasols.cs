using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.ItemModels;
using OpenVCO.Rendering;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Some of the well-dressed women in the streets carry a parasol, another kind in every culture (our own models 4995001-4995006,
    /// NEW-ITEM-MODELS-PROMPT.md; server docs/city-life.md "Parasols"). The clip walks on; only the right arm is posed after it, the
    /// forearm raised and the shaft leaning back a little over the shoulder. Near doors and at night she folds it. Without the
    /// model file she simply carries nothing.
    /// </summary>
    public sealed partial class TownLife
    {
        sealed class Parasol { public GameObject Root; public float Open; public bool Up = true; public float Sway, NextLook, FoldedAt = -100f; public MeshFilter Filter; public Mesh Spread, Furled; }

        sealed partial class Folk
        {
            public Parasol Parasol;
            /// <summary>Extra room (m) the open canopy asks of others.</summary>
            public float Wide => Parasol != null && Parasol.Root && Parasol.Open > .3f ? .3f : 0f;
        }

        /// <summary>The share of the well-dressed women with a parasol in the sun, and of the East Asian ones with oiled paper in the rain; none at night.</summary>
        public static float ParasolShare = .34f, ParasolRain = .6f;
        /// <summary>The fist from the right shoulder joint (right, up, forward; m) and the shaft's lean back and outwards (degrees).</summary>
        public static Vector3 ParasolHold = new Vector3(.03f, -.16f, .24f);
        public static float ParasolBack = 12f, ParasolOut = 6f;

        // fine dresses of the pools, picked by eye: no apron, patches, bare calves or veil that hides the hands
        static readonly HashSet<int> Ladies = new HashSet<int>
        {
            3201004, 3201027, 3201040, 3201041, 3201042, 3201066, 3201075, 3201076,
            3202032, 3202033, 3202034, 3202041,
            3203004,
            3205005, 3205013, 3205030, 3205045, 3205106, 3205107,
        };

        /// <summary>The East Asian and Indian dresses come in three texture variants (3205xxx, 3206xxx, 3207xxx).</summary>
        static bool Lady(int model) => Ladies.Contains(model) || model / 1000 is 3206 or 3207 && Ladies.Contains(3205000 + model % 1000);

        static int ParasolOf(string culture)
        {
            switch (culture)
            {
                case "ottoman": case "maghreb": case "arabia": return 4995002;
                case "africa": return 4995003;
                case "china": case "korea": return 4995004;
                case "japan": return 4995005;
                case "india": case "southeast": return 4995006;
                default: return 4995001;
            }
        }

        bool OpenAir => _place == "city" || _place == "dock";

        /// <summary>By day a town shows one lady with a parasol, a busy one two: the dress for the next walker, or 0.</summary>
        int LadyWanted()
        {
            if (!OpenAir || Night || !Sunny && !PaperUmbrella || _folk.Count < 5 || !ItemModelLibrary.Known.Contains(ParasolOf(_culture))) return 0;
            int have = 0;
            foreach (var f in _folk) if (f.Parasol != null) have++;
            if (have >= (_folk.Count >= 12 ? 2 : 1)) return 0;
            var list = _pool.Women.Where(Lady).ToArray();
            return list.Length > 0 ? list[Random.Range(0, list.Length)] : 0;
        }

        void MaybeParasol(Folk f, bool sure)
        {
            if (!f.Woman || f.Role != Role.Walker && f.Role != Role.Gentry || !OpenAir || Night || !Sunny && !PaperUmbrella || !Lady(f.Model)) return;
            if (!sure && Random.value > (Raining ? ParasolRain : ParasolShare)) return;
            f.Parasol = new Parasol { Sway = Random.Range(0f, 6f) };
            f.Pace = Mathf.Min(f.Pace, Random.Range(.92f, 1.08f));
        }

        // arches, awnings and stall roofs an open canopy would cut through; read off the main thread for the first lady of a town
        Task<OpenVCO.Formats.Navigation.Headroom> _headroom;

        bool HeadroomRead()
        {
            if (_headroom == null)
            {
                string path = VcoAssets.Instance.Locator.ResourceRoot; int scene = _scene;
                _headroom = Task.Run(() => OpenVCO.Formats.Navigation.Headroom.Get(path, scene));
            }
            return _headroom.IsCompleted;
        }

        bool LowOverhead(Folk f)
        {
            if (!HeadroomRead() || _headroom.Status != TaskStatus.RanToCompletion || _headroom.Result == null) return false;
            // she folds it before she gets there: 1.1 s at a stroll
            var ahead = f.P + f.Vel * 1.2f;
            return _headroom.Result.LowNear(f.P.x, f.P.y, .45f) || _headroom.Result.LowNear(ahead.x, ahead.y, .45f);
        }

        static readonly Dictionary<int, (Mesh Mesh, Mesh Furled, Material[] Materials)> ParasolMeshes = new Dictionary<int, (Mesh, Mesh, Material[])>();

        /// <summary>The same parasol folded: the canopy drawn in to the shaft and hanging down along it.</summary>
        static Mesh Furl(Mesh open)
        {
            var mesh = Instantiate(open);
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float r = new Vector2(v[i].x, v[i].y).magnitude;
                if (r < .025f) continue;
                float to = .025f + (r - .025f) * .09f;
                v[i] = new Vector3(v[i].x * to / r, v[i].y * to / r, v[i].z - (r - .025f) * .85f);
            }
            mesh.vertices = v;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        async Task OpenParasol(Folk f)
        {
            int id = ParasolOf(_culture), colour = f.Model % 3;
            ItemModel model = null;
            try { model = await ItemModelLibrary.LoadAsync(id, colour); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] town life: parasol " + id + ": " + e.Message); }
            if (!f.Root || f.Parasol == null) return;
            if (model?.Main == null || !RigOf(f).Ok) { f.Parasol = null; return; }
            int key = id + colour * 1000;
            if (!ParasolMeshes.TryGetValue(key, out var drawn) || !drawn.Mesh || drawn.Materials.Any(m => !m))
            {
                var gm = model.Main;
                var mesh = VcoAssets.BuildMesh(gm, "parasol " + id, out int[] materials, false);
                drawn = ParasolMeshes[key] = (mesh, Furl(mesh), materials.Select(mi =>
                {
                    int t = mi >= 0 && mi < gm.Materials.Length ? gm.Materials[mi].DiffuseTexture : -1;
                    string path = t >= 0 && t < gm.Textures.Length ? model.Dyed(gm.Textures[t], colour) : null;
                    return VcoAssets.Instance.ActorMaterial(path, 0f, ItemModelLibrary.Opaque(path), -1f, mi >= 0 && mi < gm.Materials.Length && GlbModels.OneSided(gm.Materials[mi]));
                }).ToArray());
            }
            var go = new GameObject("parasol");
            go.transform.SetParent(f.Root.transform, false);
            f.Parasol.Filter = go.AddComponent<MeshFilter>();
            f.Parasol.Filter.sharedMesh = f.Parasol.Spread = drawn.Mesh;
            f.Parasol.Furled = drawn.Furled;
            go.AddComponent<MeshRenderer>().sharedMaterials = drawn.Materials;
            f.Parasol.Root = go;
            f.Parts = null; f.AppliedOpacity = -1f; // fades with her
        }

        /// <summary>After the clip and the sitting pose: the fist before the shoulder, the shaft over it, swaying a little with the steps.</summary>
        void CarryParasol(Folk f)
        {
            var p = f.Parasol;
            if (p == null || !p.Root) return;
            var rig = RigOf(f);
            var root = f.Root.transform;
            if (Time.time >= p.NextLook)
            {
                p.NextLook = Time.time + .25f;
                bool clear = !Night && (Sunny || PaperUmbrella) && !f.Departing && !NearDoor(f.P, 1.6f) && !AtThreshold(f.P) && !LowOverhead(f);
                if (!clear) p.FoldedAt = Time.time;
                p.Up = clear && Time.time - p.FoldedAt > 5f; // no opening and folding in turn
            }
            p.Open = Mathf.MoveTowards(p.Open, p.Up ? 1f : 0f, Time.deltaTime / 1.1f);
            float open = Mathf.SmoothStep(0f, 1f, p.Open), time = Time.time + p.Sway;
            float raise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(open / .4f)); // furled first, only then lowered
            float step = Mathf.Clamp01(f.Vel.magnitude);
            Vector3 up = Vector3.up, fwd = root.forward, right = root.right;
            var at = rig.Upper[0].position + right * ParasolHold.x + up * (ParasolHold.y + .008f * step * Mathf.Sin(time * 7f)) + fwd * ParasolHold.z;
            var frame = Quaternion.LookRotation((fwd + up * .25f - right * .12f).normalized, up);
            var fist = Hold(rig, 0, at, frame, right * .45f - up - fwd * .25f, raise);
            float back = ParasolBack + 2.2f * Mathf.Sin(time * 1.1f) + 1.2f * step * Mathf.Sin(time * 3.5f), aside = ParasolOut + 1.8f * Mathf.Sin(time * .83f);
            var raised = Quaternion.AngleAxis(-back, right) * Quaternion.AngleAxis(-aside, fwd) * up;
            var hanging = (f.Sitting != null ? fwd * .85f - up * .5f + right * .1f : fwd * .45f - up * .9f + right * .15f).normalized; // folded, held low before her
            var shaft = Vector3.Slerp(hanging, raised, raise).normalized;
            p.Root.transform.SetPositionAndRotation(fist, Quaternion.LookRotation(shaft, fwd));
            bool furled = open < .4f;
            var shown = furled ? p.Furled : p.Spread;
            if (p.Filter.sharedMesh != shown) p.Filter.sharedMesh = shown;
            float width = furled ? Mathf.Lerp(1f, 1.8f, open / .4f) : Mathf.Lerp(.25f, 1f, (open - .4f) / .6f);
            p.Root.transform.localScale = new Vector3(width, width, 1f);
        }

        bool AtThreshold(Vector2 p)
        {
            foreach (var t in _thresholds) if ((t - p).sqrMagnitude < 3f) return true;
            return false;
        }

        /// <summary>For a line spoken over her head: above the canopy.</summary>
        static float SayHeight(Folk f, float height) => f.Wide > 0f ? height + .35f : height;
    }
}
