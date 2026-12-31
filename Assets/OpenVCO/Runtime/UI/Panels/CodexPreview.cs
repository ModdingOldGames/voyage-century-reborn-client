using System.Collections.Generic;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 3D picture of a Codex page (server CodexView): a character wearing an article, a monster, an NPC, a pet or a
    /// ship, built with the game's own factories (ActorFactory as the character sheet's <see cref="PaperDoll"/>,
    /// ShipFactory as Ship Property's <see cref="ShipDoll"/>) far below the world on its own layer and camera, rendered
    /// into a RenderTexture only while the page is shown. It stands still in a three-quarter view and turns only by
    /// <see cref="Turn"/> (left-drag on the picture, <see cref="PreviewDrag"/>). Destroying it releases the texture.
    /// </summary>
    public sealed class CodexPreview : MonoBehaviour
    {
        const int Layer = 30;
        // apart from the paper doll (0, -2000, 0) and the ship doll (3000, -2000, 0): each camera sees the whole layer
        static readonly Vector3 Origin = new Vector3(-3000, -2000, 0);
        /// <summary>Behind the model: the character sheet's dark model box. The texture has no alpha (PaperDoll: the
        /// actor shader writes a gloss mask into alpha).</summary>
        static readonly Color Backdrop = new Color32(24, 23, 31, 255);
        /// <summary>Free space around the model, of the picture's height.</summary>
        const float Margin = 0.06f;
        /// <summary>Head-and-shoulders framing of hats: this part of the figure's height, from the top (ItemCapture).</summary>
        const float HatPart = 0.30f;

        public RenderTexture Texture { get; private set; }
        Camera _cam;
        Transform _pivot;
        GameObject _model;
        bool _ship, _hat;
        float _yaw, _pitch, _layerCheck;
        int _fitIn, _version;
        public bool Loading { get; private set; }
        /// <summary>The model could not be built (no such model in the installed 0.70 files).</summary>
        public bool Failed { get; private set; }

        public static CodexPreview Create(float width, float height)
        {
            var go = new GameObject("[CodexPreview]");
            DontDestroyOnLoad(go);
            go.transform.position = Origin;
            var p = go.AddComponent<CodexPreview>();
            int w = Mathf.Max(64, Mathf.RoundToInt(width * 2)), h = Mathf.Max(64, Mathf.RoundToInt(height * 2));
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565;
            p.Texture = new RenderTexture(w, h, 24, format) { name = "codex preview", antiAliasing = 4 };
            p._pivot = new GameObject("pivot").transform;
            p._pivot.SetParent(go.transform, false);
            var camGo = new GameObject("codexCamera");
            camGo.transform.SetParent(go.transform, false);
            p._cam = camGo.AddComponent<Camera>();
            p._cam.targetTexture = p.Texture;
            p._cam.clearFlags = CameraClearFlags.SolidColor;
            p._cam.backgroundColor = Backdrop;
            p._cam.cullingMask = 1 << Layer;
            p._cam.fieldOfView = 22f;
            p._cam.nearClipPlane = 0.05f;
            p._cam.farClipPlane = 80f;
            p._cam.aspect = (float)w / h;
            if (Camera.main != null) Camera.main.cullingMask &= ~(1 << Layer);
            return p;
        }

        /// <summary>Shows one model: "actor" (ActorFactory, with the world properties) or "ship" (ShipFactory).
        /// <paramref name="slot"/> "Hat" frames the head.</summary>
        public void Show(string kind, int model, Dictionary<string, int> props, string slot)
        {
            int version = ++_version;
            Clear();
            Failed = false;
            _ship = kind == "ship";
            _hat = slot == "Hat";
            // a three-quarter view: actors from their right (a weapon in the right hand faces the camera), ships as the
            // fleet window shows them
            _yaw = _ship ? 215f : -28f;
            _pitch = _ship ? 10f : _hat ? 4f : 6f;
            if (_ship) BuildShip(model, props, version);
            else BuildActor(model, props, version);
        }

        /// <summary>Shows a pack animal with its packs (ActorFactory.PackAnimals).</summary>
        public async void ShowPack(string kind, int[] grades)
        {
            int version = ++_version;
            Clear();
            Failed = _ship = _hat = false;
            _yaw = -52f;
            _pitch = 8f;
            Loading = true;
            try
            {
                var data = await ActorFactory.Instance.GetPackAnimalAsync(kind, grades);
                var body = await ActorFactory.Instance.PackBodyAsync(kind);
                if (this == null || version != _version) return;
                if (data == null || !data.Drawable) { Failed = true; return; }
                _model = ActorFactory.Instance.Instantiate(data, _pivot);
                _model.transform.localScale *= body.Scale;
                SetLayer();
                if (_model.TryGetComponent(out ActorAnimator anim)) { anim.Curve = true; anim.Play(true, "standing0"); }
                _fitIn = 4;
            }
            catch (System.Exception e) { Failed = true; Debug.LogWarning("[OpenVCO.UI] pack animal: " + e.Message); }
            finally { if (this != null && version == _version) Loading = false; }
        }

        void Clear()
        {
            if (_model != null) Destroy(_model);
            _model = null;
            _fitIn = 0;
            _pivot.localPosition = Vector3.zero;
            _pivot.localRotation = Quaternion.identity;
            _pivot.localScale = Vector3.one;
        }

        async void BuildActor(int model, Dictionary<string, int> props, int version)
        {
            Loading = true;
            try
            {
                var data = await ActorFactory.Instance.GetAsync(model, props);
                if (this == null || version != _version) return;
                if (data == null || !data.Drawable) { Failed = true; return; }
                _model = ActorFactory.Instance.Instantiate(data, _pivot);                _model.transform.localPosition = Vector3.zero;
                _model.transform.localRotation = Quaternion.identity;
                SetLayer();
                if (_model.TryGetComponent(out ActorAnimator anim))
                    EntityView.PlayStanding(anim, props != null && props.TryGetValue("ActionSet", out int set) ? set : 0);
                // let the idle clip pose it and late attachments (weapon sockets) come on before it is framed
                _fitIn = 4;
            }
            catch (System.Exception e) { Failed = true; Debug.LogWarning("[OpenVCO.UI] codex preview: " + e.Message); }
            finally { if (this != null && version == _version) Loading = false; }
        }

        async void BuildShip(int model, Dictionary<string, int> props, int version)
        {
            System.Func<string, int?> prop = n => props != null && props.TryGetValue(n, out int v) ? v : (int?)null;
            GameObject go = null;
            if (!ShipFactory.Ready(model, prop))
            {
                Loading = true;
                try { await ShipFactory.PrepareAsync(model, prop); }
                catch (System.Exception e) { Debug.LogWarning("[OpenVCO.UI] codex preview ship: " + e.Message); }
                if (this == null || version != _version) return;
                Loading = false;
            }
            try { go = ShipFactory.Instantiate(model, prop, _pivot); }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO.UI] codex preview ship: " + e.Message); }
            if (go == null) { Failed = true; return; }
            _model = go;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var info = go.GetComponent<ShipModel>();
            if (info != null && info.Seafoam != null) info.Seafoam.enabled = false; // no water band without a sea
            foreach (var trail in go.GetComponentsInChildren<TrailRenderer>(true)) trail.enabled = false;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
            SetLayer();
            _fitIn = 1;
        }

        void Update()
        {
            if (_model != null)
            {
                if (_fitIn > 0 && --_fitIn == 0) Fit();
                _pivot.localRotation = Quaternion.Euler(0, _yaw, 0);
                if (Time.unscaledTime > _layerCheck) { _layerCheck = Time.unscaledTime + 0.5f; SetLayer(); }
            }
            if (Camera.main != null && (Camera.main.cullingMask & (1 << Layer)) != 0) Camera.main.cullingMask &= ~(1 << Layer);
        }

        /// <summary>
        /// Frames the posed model, unturned: its drawn extent (skinned parts baked in the idle pose, weapons, rigging) is
        /// centred on the turning axis and fills the picture's height less the margin, far enough that it stays in the
        /// picture whichever way it is turned; a hat frames the top of the figure only.
        /// </summary>
        void Fit()
        {
            _pivot.localRotation = Quaternion.identity;
            _pivot.localScale = Vector3.one;
            var toPivot = _pivot.worldToLocalMatrix;
            bool any = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            void Add(Vector3 world)
            {
                var p = toPivot.MultiplyPoint3x4(world);
                if (!any) { min = max = p; any = true; }
                else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            }
            var baked = new Mesh();
            foreach (var r in _model.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    smr.BakeMesh(baked, true);
                    var m = smr.transform.localToWorldMatrix;
                    foreach (var v in baked.vertices) Add(m.MultiplyPoint3x4(v));
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    var m = r.transform.localToWorldMatrix;
                    foreach (var v in mf.sharedMesh.vertices) Add(m.MultiplyPoint3x4(v));
                }
            }
            Destroy(baked);
            if (!any) { min = new Vector3(-0.5f, 0, -0.5f); max = new Vector3(0.5f, 1.8f, 0.5f); }
            // the model's middle on the turning axis
            var middle = (min + max) * 0.5f;
            _model.transform.localPosition -= new Vector3(middle.x, 0, middle.z);
            max -= new Vector3(middle.x, 0, middle.z);
            min -= new Vector3(middle.x, 0, middle.z);
            if (_hat) min.y = Mathf.Max(min.y, max.y - (max.y - min.y) * HatPart);
            float halfH = (max.y - min.y) * 0.5f;
            // whichever way it turns, the widest it gets across the picture
            float radius = Mathf.Sqrt(Mathf.Max(min.x * min.x, max.x * max.x) + Mathf.Max(min.z * min.z, max.z * max.z));
            float across = _hat ? Mathf.Max(max.x - min.x, max.z - min.z) * 0.5f : radius;
            float tanV = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * Mathf.Max(0.1f, _cam.aspect);
            float dist = Mathf.Max(halfH / tanV, across / tanH) / (1f - 2f * Margin) + (_ship ? across * 0.3f : radius * 0.5f);
            // actors face +Z: the camera stands in front of them looking back; ships are seen from the stern quarter
            var rot = Quaternion.Euler(_pitch, _ship ? 0f : 180f, 0);
            var centre = new Vector3(0, (min.y + max.y) * 0.5f, 0);
            _cam.transform.localRotation = rot;
            _cam.transform.position = _pivot.TransformPoint(centre) - rot * Vector3.forward * dist;
            _cam.farClipPlane = dist + radius * 2f + 10f;
        }

        /// <summary>Turns the model by degrees (left-drag on the picture).</summary>
        public void Turn(float degrees) => _yaw = Mathf.Repeat(_yaw + degrees, 360f);

        void SetLayer()
        {
            if (_model == null) return;
            foreach (var t in _model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        }

        void OnDestroy()
        {
            if (_cam != null) _cam.targetTexture = null;
            if (Texture != null) { Texture.Release(); Destroy(Texture); }
        }
    }
}
