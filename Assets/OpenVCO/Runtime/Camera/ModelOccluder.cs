using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.CameraRig
{
    /// <summary>One screen-door mask for all meshes of a world actor, including rigid attachments.</summary>
    public sealed class ModelOccluder : MonoBehaviour
    {
        static readonly HashSet<ModelOccluder> Active = new HashSet<ModelOccluder>();
        static readonly int FadeId = Shader.PropertyToID("_VcoModelFade");
        static MaterialPropertyBlock _block;
        static bool _wasOn;
        readonly List<(Renderer renderer, int slot)> _targets = new List<(Renderer, int)>();
        float _height, _radius;
        bool _self;
        // -1: nothing written yet, so the first Apply sets _VcoModelFade on every part. A part whose material keeps the
        // shader's default -1 (scenery) would otherwise be dithered by fragment position in the sight tube like a wall,
        // even while the actor is solid (step 0 was never written).
        int _step = -1, _entity;

        /// <summary><paramref name="entity"/>: the actor's object id (0 = none), so the player's target stays solid.</summary>
        public void Bind(Renderer[] parts, float height, bool self, int entity = 0)
        {
            _entity = entity;
            _step = -1;
            _height = height;
            // The picking collider can be several times wider than the character.
            _radius = Mathf.Min(height * 0.19f, 1.5f);
            _self = self;
            _block ??= new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                if (!(part is MeshRenderer || part is SkinnedMeshRenderer)) continue;
                _targets.Add((part, -1));
                // PackAvatar has indexed overrides for skin and clothes. Unity gives these
                // precedence over renderer-wide blocks, so update those slots as well.
                if (!part.HasPropertyBlock()) continue;
                int count = part.sharedMaterials.Length;
                for (int i = 0; i < count; ++i)
                {
                    part.GetPropertyBlock(_block, i);
                    if (!_block.isEmpty) _targets.Add((part, i));
                }
            }
        }

        void OnEnable() => Active.Add(this);
        void OnDisable()
        {
            Active.Remove(this);
            Apply(0);
        }

        internal static void UpdateAll(bool on, Vector3 camera, Vector3 target)
        {
            if (!on && !_wasOn) return;
            _wasOn = on;
            Vector3 ray = target - camera;
            float length = ray.magnitude;
            if (length > 0f) ray /= length;
            // the actor the player fights or has selected is never screened out for standing in the line of sight: a deck
            // captain in melee between the camera and the player was drawn dithered at 75 % (boarding audit 02); only the
            // near-lens cut applies to him, as to the player
            int attack = Game.WorldController.AttackTarget, selected = UI.GameUi.Instance != null ? UI.GameUi.Instance.TargetId : 0;
            foreach (var model in Active)
            {
                bool solid = model._entity != 0 && (model._entity == attack || model._entity == selected);
                model.Apply(on ? model.Occlusion(camera - model.transform.position, ray, length, solid) : 0f);
            }
        }

        // Closest approach of the sight line to the actor's vertical axis, in metres relative to its feet.
        float Occlusion(Vector3 eye, Vector3 ray, float length, bool solid)
        {
            float low = _radius, high = _height - _radius;
            Vector3 axis = Vector3.up * Mathf.Clamp(eye.y, low, high);
            float lens = (eye - axis).magnitude;
            // Hide even the innermost face when the near plane enters a head. Keep ordinary
            // close-ups of the camera's own subject solid.
            float near = Mathf.InverseLerp(_radius + (_self ? 0.13f : 0.7f), _radius + 0.04f, lens);
            if (_self && CameraPatches.Passages) near = Mathf.Max(near, WallRise.CaptainFade(length));
            if (_self || solid || length <= 1.2f || near >= 1f || lens > length + _radius + 1f) return near;

            float horizontal = ray.x * ray.x + ray.z * ray.z;
            float t = horizontal > 0.000001f
                ? Mathf.Clamp(-(eye.x * ray.x + eye.z * ray.z) / horizontal, 0f, length) : length * 0.5f;
            axis.y = Mathf.Clamp(eye.y + t * ray.y, low, high);
            t = Vector3.Dot(axis - eye, ray);
            if (t <= 0f || t >= length) return near;
            float distance = (eye + ray * t - axis).magnitude;
            float width = Mathf.Lerp(0.6f, CameraPatches.FadeRadius, t / length);
            float through = Mathf.Clamp01((width + _radius - distance) / width);
            return Mathf.Max(near, 0.75f * through * Mathf.Clamp01((length - t) / 0.6f));
        }

        void Apply(float fade)
        {
            int step = Mathf.RoundToInt(fade * 16f); // 4x4 Bayer pattern
            if (step == _step) return;
            _step = step;
            foreach (var (part, slot) in _targets)
            {
                if (!part) continue;
                if (slot < 0) part.GetPropertyBlock(_block);
                else part.GetPropertyBlock(_block, slot);
                _block.SetFloat(FadeId, step / 16f);
                if (slot < 0) part.SetPropertyBlock(_block);
                else part.SetPropertyBlock(_block, slot);
            }
        }
    }
}
