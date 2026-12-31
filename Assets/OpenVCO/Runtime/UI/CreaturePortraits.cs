using System;
using System.Collections;
using System.Collections.Generic;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// Portraits of the creatures and people without a picture in 0.70's TEXTURES/interface/icon (Black Widow, Mayan Grave
    /// Robber, any later one): the model itself stands once before a camera and is kept for the session. Laid out as the 0.70
    /// portraits: 64 x 64 with a free border of 7 around a 50 x 50 picture, head and shoulders of a person, the head and
    /// front of an animal, before mottled dark red. The light is fixed, so the hour of the day does not show in it.
    /// </summary>
    public sealed class CreaturePortraits : MonoBehaviour
    {
        const int Layer = 30, Scale = 2, Inner = 50 * Scale, Border = 7 * Scale, Whole = Inner + 2 * Border;
        /// <summary>Drawn this many times larger, then averaged.</summary>
        const int Fine = 4;
        /// <summary>Away from the paper doll, the ship doll and the Codex' preview, which use the same layer.</summary>
        static readonly Vector3 Origin = new Vector3(-6000, -2000, 0);
        /// <summary>Three-quarter view; seconds a model may take to load.</summary>
        const float Yaw = -32f, Pitch = 5f, Patience = 20f;

        static readonly Dictionary<int, Sprite> Done = new Dictionary<int, Sprite>();
        static readonly List<int> Queue = new List<int>();
        static CreaturePortraits _instance;

        /// <summary>A model that can have a portrait: the people (32xxxxx) and creatures (33xxxxx, some with more digits) of
        /// 0.70, not crops, trees and ore, and the creatures of our own.</summary>
        public static bool Creature(int model)
        {
            if (ItemModels.ItemModelIds.IsCreature(model)) return true;
            while (model >= 10000000) model /= 10;
            return model / 100000 == 32 || model / 100000 == 33;
        }

        /// <summary>The model's portrait, null while it is being made (<see cref="Waiting"/>) and for one that cannot be drawn.</summary>
        public static Sprite Of(int model)
        {
            if (Done.TryGetValue(model, out var sprite)) return sprite;
            if (!Creature(model)) return null;
            if (!Queue.Contains(model)) Queue.Add(model);
            if (_instance == null)
            {
                var go = new GameObject("[CreaturePortraits]");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<CreaturePortraits>();
                _instance.StartCoroutine(_instance.Work());
            }
            return null;
        }

        public static bool Waiting(int model) => Queue.Contains(model);

        /// <summary>The 0.70 picture <paramref name="photo"/>, else the portrait of the model, put on the image as soon as it is
        /// there.</summary>
        public static void Fill(Image image, int photo, int model)
        {
            if (image == null) return;
            if (image.TryGetComponent(out Late old)) old.Model = 0; // the image shows someone else now
            if (VcoUi.Sprites.Icon(photo) != null) return;
            var drawn = Of(model);
            if (drawn != null) Set(image, drawn);
            else if (Waiting(model)) (old != null ? old : image.gameObject.AddComponent<Late>()).Model = model;
        }

        static void Set(Image image, Sprite sprite) { image.sprite = sprite; image.color = Color.white; image.preserveAspect = true; }

        sealed class Late : MonoBehaviour
        {
            public int Model;
            void Update()
            {
                if (Model == 0) return;
                var sprite = Of(Model);
                if (sprite == null && Waiting(Model)) return;
                if (sprite != null && TryGetComponent(out Image image)) Set(image, sprite);
                Model = 0;
            }
        }

        Camera _cam;
        RenderTexture _rt;

        IEnumerator Work()
        {
            var camGo = new GameObject("portraitCamera");
            camGo.transform.SetParent(transform, false);
            _cam = camGo.AddComponent<Camera>();
            _cam.enabled = false;
            _cam.orthographic = true;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.cullingMask = 1 << Layer;
            _cam.nearClipPlane = 0.05f;
            _cam.farClipPlane = 120f;
            while (true)
            {
                if (Queue.Count == 0) { yield return null; continue; }
                int model = Queue[0];
                Sprite made = null;
                System.Threading.Tasks.Task<ActorFactory.ActorData> load = null;
                try { load = ActorFactory.Instance.GetAsync(model, new Dictionary<string, int>()); }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] portrait " + model + ": " + e.Message); }
                float until = Time.unscaledTime + Patience;
                while (load != null && !load.IsCompleted && Time.unscaledTime < until) yield return null;
                GameObject body = null;
                try
                {
                    if (load != null && load.IsCompleted && load.Exception == null && load.Result != null && load.Result.Drawable)
                    {
                        var pivot = new GameObject("pivot").transform;
                        pivot.SetParent(transform, false);
                        pivot.position = Origin;
                        body = pivot.gameObject;
                        var actor = ActorFactory.Instance.Instantiate(load.Result, pivot);
                        actor.transform.localPosition = Vector3.zero;
                        actor.transform.localRotation = Quaternion.identity;
                        if (actor.TryGetComponent(out ActorAnimator anim)) EntityView.PlayStanding(anim, 0);
                    }
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] portrait " + model + ": " + e.Message); }
                if (body != null)
                {
                    // the idle clip poses it first
                    for (int i = 0; i < 4; i++)
                    {
                        if (Camera.main != null) Camera.main.cullingMask &= ~(1 << Layer);
                        foreach (var t in body.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                        yield return null;
                    }
                    try { if (Aim(body, load.Result)) made = Draw(model); }
                    catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] portrait " + model + ": " + e.Message); }
                    Destroy(body);
                }
                Done[model] = made;
                Queue.Remove(model);
                yield return null;
            }
        }

        /// <summary>Points the camera at the head, wherever the figure carries it: the points that follow the head's bone (the label
        /// s_head or "Bip01 Head" of the 0.70 model). A model without that label: the top of an upright figure, the front of an
        /// animal, the whole of a flat or long low one (spider, dolphin).</summary>
        bool Aim(GameObject body, ActorFactory.ActorData data)
        {
            var points = new List<Vector3>();
            var face = new List<Vector3>();
            Transform head = Head(body, data);
            var toBody = body.transform.worldToLocalMatrix;
            var baked = new Mesh();
            foreach (var r in body.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null) { skin.BakeMesh(baked, true); mesh = baked; }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var m = toBody * r.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var bones = head != null && r is SkinnedMeshRenderer s ? s.bones : null;
                var weights = bones != null ? ((SkinnedMeshRenderer)r).sharedMesh.boneWeights : null;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = m.MultiplyPoint3x4(vertices[i]);
                    points.Add(p);
                    if (weights != null && i < weights.Length && weights[i].weight0 >= 0.5f && weights[i].boneIndex0 < bones.Length
                        && bones[weights[i].boneIndex0] != null && bones[weights[i].boneIndex0].IsChildOf(head)) face.Add(p);
                }
            }
            Destroy(baked);
            if (points.Count == 0) return false;
            Vector3 min = points[0], max = points[0];
            foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            var size = max - min;
            body.transform.rotation = Quaternion.Euler(0, Yaw, 0);
            // a stooped figure looks at the ground: seen from a little below, its face shows
            float highest = float.MinValue;
            foreach (var p in face) highest = Mathf.Max(highest, p.y);
            bool stooped = face.Count >= FewestPoints && size.y > 0.85f * size.z && max.y - highest > 0.06f * size.y;
            var view = Quaternion.Euler(stooped ? -12f : Pitch, 180f, 0);
            var seen = Quaternion.Inverse(view) * body.transform.rotation;
            bool upright = size.y > 0.85f * size.z, low = size.y < 0.45f * Mathf.Max(size.x, size.z);
            Vector2 centre;
            float side;
            if (face.Count >= FewestPoints)
            {
                // without the outermost points: a feather or a horn does not push the face aside
                var xs = new List<float>();
                var ys = new List<float>();
                foreach (var p in face) { Vector2 q = seen * p; xs.Add(q.x); ys.Add(q.y); }
                xs.Sort(); ys.Sort();
                int cut = face.Count / 50, last = face.Count - 1 - cut;
                float tall = Mathf.Max(xs[last] - xs[cut], ys[last] - ys[cut]);
                // the animals of 0.70 without a biped rig hang only the snout on that bone
                side = Mathf.Min(Mathf.Max(1.75f * tall, upright ? 0f : 0.38f * size.z), 1.06f * Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
                centre = new Vector2((xs[cut] + xs[last]) * 0.5f, (ys[cut] + ys[last]) * 0.5f - (upright ? 0.16f : 0.05f) * tall);
            }
            else if (upright)
            {
                // the top of the head, not of a staff or a feather above it: a hundredth of the points may stand higher
                points.Sort((a, b) => a.y.CompareTo(b.y));
                float top = points[(points.Count - 1) * 99 / 100].y;
                side = 0.27f * (top - min.y);
                // the head is where most of the points just below that are
                Vector2 sum = Vector2.zero;
                int n = 0;
                foreach (var p in points)
                    if (p.y > top - 0.13f * (top - min.y) && p.y <= top) { sum += (Vector2)(seen * p); n++; }
                centre = sum / Mathf.Max(1, n);
                centre.y = (seen * new Vector3(0, top, 0)).y + 0.08f * side - side * 0.5f;
            }
            else
            {
                float from = low ? float.MinValue : max.z - 0.42f * size.z;
                Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
                foreach (var p in points)
                {
                    if (p.z < from) continue;
                    Vector2 q = seen * p;
                    lo = Vector2.Min(lo, q);
                    hi = Vector2.Max(hi, q);
                }
                side = Mathf.Max(hi.x - lo.x, hi.y - lo.y) * 1.06f;
                centre = (lo + hi) * 0.5f;
                if (!low)
                {
                    // nearer to the head: the legs may leave the picture
                    side *= 0.78f;
                    centre = new Vector2(centre.x, hi.y + 0.03f * side - side * 0.5f);
                }
            }
            _cam.orthographicSize = side * 0.5f;
            _cam.transform.rotation = view;
            _cam.transform.position = Origin + view * new Vector3(centre.x, centre.y, -40f);
            return true;
        }

        const int FewestPoints = 12;

        /// <summary>The bone of the model's head label, null when it names none.</summary>
        static Transform Head(GameObject body, ActorFactory.ActorData data)
        {
            foreach (var point in data.Points)
            {
                if (point.Bone < 0 || !(point.Name == "s_head" || point.Name == "Bip01 HeadNub" || point.Group == "Bip01 Head")) continue;
                foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t.name == "bone" + point.Bone) return t;
            }
            return null;
        }

        static readonly string[] Lights = { "_VcoLighting", "_VcoKeyStrength", "_VcoLampGain", "_VcoShadow", "_VcoAo", "_VcoTintSet" };
        static readonly float[] Studio = { 1f, 0.85f, 0f, 0f, 0f, 0f }; // the last: no tint of the hour

        Sprite Draw(int model)
        {
            const int px = Inner * Fine;
            _rt = RenderTexture.GetTemporary(px, px, 24, RenderTextureFormat.ARGB32);
            var read = new Texture2D(px, px, TextureFormat.RGB24, false);
            var was = new float[Lights.Length];
            for (int i = 0; i < was.Length; i++) was[i] = Shader.GetGlobalFloat(Lights[i]);
            var dir = Shader.GetGlobalVector("_VcoKeyDir");
            var colour = Shader.GetGlobalColor("_VcoKeyColor");
            bool fog = RenderSettings.fog;
            Color32[] onBlack, onWhite;
            try
            {
                for (int i = 0; i < was.Length; i++) Shader.SetGlobalFloat(Lights[i], Studio[i]);
                Shader.SetGlobalVector("_VcoKeyDir", (_cam.transform.rotation * new Vector3(0.5f, -0.6f, 1f)).normalized);
                Shader.SetGlobalColor("_VcoKeyColor", Color.white);
                RenderSettings.fog = false;
                _cam.targetTexture = _rt;
                onBlack = Shot(read, Color.black);
                onWhite = Shot(read, Color.white);
            }
            finally
            {
                _cam.targetTexture = null;
                RenderSettings.fog = fog;
                for (int i = 0; i < was.Length; i++) Shader.SetGlobalFloat(Lights[i], was[i]);
                Shader.SetGlobalVector("_VcoKeyDir", dir);
                Shader.SetGlobalColor("_VcoKeyColor", colour);
                RenderTexture.ReleaseTemporary(_rt);
                Destroy(read);
            }
            var picture = new Color[Whole * Whole];
            var figure = new Color[Inner * Inner]; // linear; alpha: the ground that shows
            float covered = 0f, bright = 0f;
            for (int y = 0; y < Inner; y++)
                for (int x = 0; x < Inner; x++)
                {
                    // what the white ground adds is what the model leaves open
                    float r = 0, g = 0, b = 0, open = 0;
                    for (int v = 0; v < Fine; v++)
                        for (int u = 0; u < Fine; u++)
                        {
                            int i = (y * Fine + v) * px + x * Fine + u;
                            Color k = ((Color)onBlack[i]).linear, w = ((Color)onWhite[i]).linear;
                            r += k.r; g += k.g; b += k.b;
                            open += Mathf.Clamp01(w.g - k.g);
                        }
                    const float n = 1f / (Fine * Fine);
                    open *= n;
                    covered += 1f - open;
                    var c = new Color(r * n, g * n, b * n, open);
                    bright += c.gamma.grayscale;
                    figure[y * Inner + x] = c;
                }
            if (covered < 0.02f * Inner * Inner) return null; // nothing to see of it
            // a dark figure in dark clothes: lit more, so its face shows in the small frame
            float light = Mathf.Pow(Mathf.Clamp(0.33f / Mathf.Max(0.01f, bright / covered), 1f, 1.5f), 2.2f);
            for (int y = 0; y < Inner; y++)
                for (int x = 0; x < Inner; x++)
                {
                    var c = figure[y * Inner + x];
                    var shown = (new Color(c.r * light, c.g * light, c.b * light) + Ground(x, y).linear * c.a).gamma;
                    shown.a = 1f;
                    picture[(y + Border) * Whole + x + Border] = shown;
                }
            var tex = new Texture2D(Whole, Whole, TextureFormat.RGBA32, true) { name = "portrait " + model, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels(picture);
            tex.Apply(true, false);
            var sprite = Sprite.Create(tex, new Rect(0, 0, Whole, Whole), new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = tex.name;
            return sprite;
        }

        Color32[] Shot(Texture2D read, Color ground)
        {
            _cam.backgroundColor = ground;
            _cam.Render();
            var was = RenderTexture.active;
            RenderTexture.active = _rt;
            read.ReadPixels(new Rect(0, 0, read.width, read.height), 0, 0);
            RenderTexture.active = was;
            return read.GetPixels32();
        }

        /// <summary>The mottled dark red behind the figure.</summary>
        static Color Ground(int x, int y)
        {
            float u = (float)x / Inner, v = (float)y / Inner;
            float cloud = 0.6f * Mathf.PerlinNoise(3.1f + u * 3f, 7.7f + v * 3f) + 0.4f * Mathf.PerlinNoise(11f + u * 8f, 5f + v * 8f);
            return Color.Lerp(new Color(0.17f, 0.045f, 0.03f), new Color(0.50f, 0.17f, 0.09f), Mathf.Clamp01(1.5f * cloud - 0.25f));
        }
    }
}
