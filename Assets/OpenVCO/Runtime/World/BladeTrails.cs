using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ini;
using OpenVCO.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.World
{
    /// <summary>
    /// Weapon swing trails of the 0.70 client (DLL/SaberArc.dll "MainSaber", RE of the shipped binary):
    /// GameProj sends message 0x12fe9 for the LeftWeapon / RightWeapon model of every role with its WeaponEffect property
    /// (public U32, 0 from both servers). SaberArc pairs the model's labels of group "paticles_equip" by name: one ending in
    /// b/B (begin) with one ending in e/E whose name starts with the begin's name minus that letter (blade2_b + blade2_e),
    /// and styles the arc from resource/ini/blade.ini section = begin name with its last letter replaced by the digit
    /// WeaponEffect (blade2_b, effect 0 -&gt; [blade2_0]): alpha1/red1/green1/blue1 (defaults 128, 22, 46, 190),
    /// alpha2/red2/green2/blue2 (0, 255, 0, 0), "life time" in ms (100) and texture (none).
    /// GameProj switches an arc on (0x12fe8 with 2.0) while the role's current action starts with "attack" (or "skill") and off
    /// (0.0) when it ends, which also clears the arc. While on, every frame shifts a ring of 64 entries (begin and end point
    /// in world space, remaining life), puts the current blade points in entry 0 with life = "life time", and subtracts the
    /// frame time from the others; entries with life left are drawn as a triangle strip from entry 0: colour (all four
    /// channels) from colour1 at age 0 to colour2 at age = life time, u = entry / live count (0 at the blade), v = 0 at the
    /// begin point and 1 at the end. DLL/Techniques/Effects/blade.sha draws it with srcalpha / one blending, colour =
    /// texture x vertex colour, alpha = vertex alpha only (OpenVCO/BladeTrail), no z write, no culling, clamped UVs. The
    /// original is not tied to a display option.
    /// [approx] 64 entries is 64 frames: at frame rates above the original's the longest trails (blade1_0, 10 s) are shorter
    /// in time; the 100 ms default trails are the same.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class BladeTrails : MonoBehaviour
    {
        public const int Entries = 64;

        sealed class Style
        {
            public Color32 C1, C2;
            public float LifeMs;
            public Material Material;
        }

        sealed class Arc
        {
            public string Prefix, Section;
            public int Bone;
            public Vector3 Begin, End;
            public Renderer Part;
            public readonly Vector3[] A = new Vector3[Entries], B = new Vector3[Entries];
            public readonly float[] Age = new float[Entries];
            public int Count, Level = -1;
            public Style Style;
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer Renderer;
        }

        static IniFile _ini;
        static readonly Dictionary<string, Style> Styles = new Dictionary<string, Style>(StringComparer.OrdinalIgnoreCase);
        static int[] _indices;
        static Shader _shader;
        static bool _warned;

        readonly List<Arc> _arcs = new List<Arc>();
        readonly Vector3[] _v = new Vector3[Entries * 2];
        readonly Color32[] _c = new Color32[Entries * 2];
        readonly Vector2[] _uv = new Vector2[Entries * 2];
        ActorPoints _points;
        ActorAnimator _anim;
        OffhandArm _second;
        bool _paired; // a second weapon with blade points
        Func<int> _weaponEffect;
        Func<bool> _noTrail;

        /// <summary>Total live trail entries drawn this frame (QA).</summary>
        public static int LiveEntries { get; private set; }
        static int _liveFrame;

        /// <summary>Adds the arcs of the actor's weapon parts; returns null when it has none. noTrail: true while the
        /// weapon in hand draws none (our own guns: their blade points only mark the muzzle).</summary>
        public static BladeTrails Attach(GameObject model, ActorFactory.ActorData data, Func<int> weaponEffect, Func<bool> noTrail = null)
        {
            if (model == null || data == null) return null;
            var old = model.GetComponent<BladeTrails>();
            if (old != null) Destroy(old);
            var arcs = new List<Arc>();
            var begins = new List<ActorFactory.ActorPoint>();
            var ends = new List<ActorFactory.ActorPoint>();
            foreach (var part in data.Parts)
            {
                if (!part.UsesAttachmentSocket) continue;
                string section = part.Part.Section;
                begins.Clear(); ends.Clear();
                foreach (var p in data.Points)
                {
                    if (p.Section != section || p.Bone < 0 || string.IsNullOrEmpty(p.Name) || p.Name.Length < 2) continue;
                    if (!string.Equals(p.Group, "paticles_equip", StringComparison.OrdinalIgnoreCase)) continue;
                    char last = p.Name[p.Name.Length - 1];
                    if (last == 'b' || last == 'B') begins.Add(p);
                    else if (last == 'e' || last == 'E') ends.Add(p);
                }
                foreach (var b in begins)
                {
                    string stem = b.Name.Substring(0, b.Name.Length - 1);
                    foreach (var e in ends)
                    {
                        if (!e.Name.StartsWith(stem, StringComparison.Ordinal)) continue;
                        arcs.Add(new Arc { Prefix = stem, Section = section, Bone = b.Bone, Begin = b.Position, End = e.Position });
                        break;
                    }
                }
            }
            if (arcs.Count == 0) return null;
            var t = model.AddComponent<BladeTrails>();
            t._points = ActorPoints.Attach(model, data);
            t._anim = model.GetComponent<ActorAnimator>();
            t._weaponEffect = weaponEffect;
            t._noTrail = noTrail;
            foreach (var a in arcs)
            {
                var child = model.transform.Find(a.Section);
                a.Part = child != null ? child.GetComponent<Renderer>() : null;
                t._arcs.Add(a);
                t._paired |= a.Section == OffhandArm.Slot;
            }
            return t;
        }

        bool Swinging()
        {
            if (_anim == null || _anim.CurrentStopped) return false;
            string clip = _anim.CurrentClip;
            return clip != null && (clip.StartsWith("attack", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("skill", StringComparison.OrdinalIgnoreCase));
        }

        void LateUpdate()
        {
            if (_liveFrame != Time.frameCount) { _liveFrame = Time.frameCount; LiveEntries = 0; }
            bool main = Swinging() && !(_noTrail != null && _noTrail());
            // the second weapon has its own blows: 0.70 knows none, so its trail follows the arm, and no pistol leaves one
            if (_paired && !_second) _second = GetComponentInParent<OffhandArm>();
            bool second = _second && _second.Swings;
            int level = 0;
            if ((main || second) && _weaponEffect != null)
                try { level = Mathf.Clamp(_weaponEffect(), 0, 9); } catch (Exception) { level = 0; }
            float dt = Time.deltaTime * 1000f;
            foreach (var a in _arcs)
            {
                bool shown = a.Part == null || (a.Part.enabled && a.Part.gameObject.activeInHierarchy);
                bool left = a.Section == OffhandArm.Slot;
                if (!(left ? second : main) || !shown) { Clear(a); continue; }
                if (a.Level != level) { a.Level = level; a.Style = StyleOf((left ? a.Prefix.Substring(OffhandArm.Slot.Length) : a.Prefix) + (char)('0' + level)); }
                if (a.Style == null || a.Style.Material == null) { Clear(a); continue; }
                int n = Mathf.Min(a.Count + 1, Entries);
                for (int k = n - 1; k > 0; k--) { a.A[k] = a.A[k - 1]; a.B[k] = a.B[k - 1]; a.Age[k] = a.Age[k - 1] + dt; }
                a.A[0] = _points.World(a.Bone, a.Begin);
                a.B[0] = _points.World(a.Bone, a.End);
                a.Age[0] = 0f;
                float life = a.Style.LifeMs;
                int live = 0;
                while (live + 1 < n && a.Age[live + 1] < life) live++;
                a.Count = live + 1;
                Draw(a, live);
            }
        }

        void Draw(Arc a, int live)
        {
            if (live < 1) { if (a.Go != null) a.Go.SetActive(false); return; }
            if (a.Go == null)
            {
                a.Go = new GameObject("blade trail " + a.Prefix);
                a.Mesh = new Mesh { name = "blade trail" };
                a.Mesh.MarkDynamic();
                a.Go.AddComponent<MeshFilter>().sharedMesh = a.Mesh;
                a.Renderer = a.Go.AddComponent<MeshRenderer>();
                a.Renderer.shadowCastingMode = ShadowCastingMode.Off;
                a.Renderer.receiveShadows = false;
            }
            a.Renderer.sharedMaterial = a.Style.Material;
            if (!a.Go.activeSelf) a.Go.SetActive(true);
            var s = a.Style;
            for (int k = 0; k <= live; k++)
            {
                float t = k == 0 ? 0f : Mathf.Clamp01(a.Age[k] / s.LifeMs);
                var c = Color32.Lerp(s.C1, s.C2, t);
                float u = k == 0 ? 0f : (float)k / live;
                _v[2 * k] = a.A[k]; _c[2 * k] = c; _uv[2 * k] = new Vector2(u, 1f);
                _v[2 * k + 1] = a.B[k]; _c[2 * k + 1] = c; _uv[2 * k + 1] = new Vector2(u, 0f);
            }
            int verts = 2 * (live + 1);
            Indices();
            a.Mesh.Clear();
            a.Mesh.SetVertices(_v, 0, verts);
            a.Mesh.SetColors(_c, 0, verts);
            a.Mesh.SetUVs(0, _uv, 0, verts);
            a.Mesh.SetIndices(_indices, 0, live * 6, MeshTopology.Triangles, 0);
            LiveEntries += live;
        }

        static void Clear(Arc a)
        {
            a.Count = 0;
            if (a.Go != null && a.Go.activeSelf) a.Go.SetActive(false);
        }

        static void Indices()
        {
            if (_indices != null) return;
            _indices = new int[(Entries - 1) * 6];
            for (int k = 0; k < Entries - 1; k++)
            {
                int v = 2 * k, i = 6 * k;
                _indices[i] = v; _indices[i + 1] = v + 1; _indices[i + 2] = v + 2;
                _indices[i + 3] = v + 1; _indices[i + 4] = v + 3; _indices[i + 5] = v + 2;
            }
        }

        static Style StyleOf(string section)
        {
            if (Styles.TryGetValue(section, out var cached)) return cached;
            _ini ??= VcoIni.Load("ini/blade.ini");
            var s = _ini?.GetSection(section);
            byte B(string key, int fallback) => (byte)Mathf.Clamp(VcoIni.I(s, key, fallback), 0, 255);
            var style = new Style
            {
                C1 = new Color32(B("red1", 22), B("green1", 46), B("blue1", 190), B("alpha1", 128)),
                C2 = new Color32(B("red2", 255), B("green2", 0), B("blue2", 0), B("alpha2", 0)),
                LifeMs = Mathf.Max(1f, VcoIni.F(s, "life time", 100f)),
            };
            string tex = s?.Get("texture");
            if (tex != null)
            {
                int c = tex.IndexOf(';');
                if (c >= 0) tex = tex.Substring(0, c);
                tex = tex.Trim().Replace('\\', '/');
            }
            // no texture: the original draws with texture stage 0 unset; nothing in the shipped data does that
            string path = string.IsNullOrEmpty(tex) ? null : VcoAssets.Instance.Locator.FindTexture(tex);
            if (path != null)
            {
                _shader ??= Shader.Find("OpenVCO/BladeTrail");
                if (_shader != null)
                {
                    style.Material = new Material(_shader) { name = "blade " + section };
                    style.Material.SetTexture("_BaseMap", VcoAssets.Instance.Texture(path));
                }
                else if (!_warned) { _warned = true; Debug.LogWarning("[OpenVCO] shader OpenVCO/BladeTrail missing: no weapon trails"); }
            }
            Styles[section] = style;
            return style;
        }

        void OnDisable()
        {
            foreach (var a in _arcs) Clear(a);
        }

        void OnDestroy()
        {
            foreach (var a in _arcs)
            {
                if (a.Go != null) Destroy(a.Go);
                if (a.Mesh != null) Destroy(a.Mesh);
            }
        }
    }
}
