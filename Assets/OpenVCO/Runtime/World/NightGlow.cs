using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>Additive glows (ship halo rings, lantern light) fade with daylight: faint by day, full at night, following
    /// the environment's darkness.</summary>
    public sealed class NightGlow : MonoBehaviour
    {
        Renderer _r;
        MaterialPropertyBlock _block;

        void Awake() { _r = GetComponent<Renderer>(); _block = new MaterialPropertyBlock(); }

        void LateUpdate()
        {
            if (_r == null) return;
            float night = SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : 0f;
            float k = DisplayOptions.Glows ? Mathf.Lerp(0.25f, 1f, night) : 0f;
            _r.enabled = k > 0f;
            _block.SetColor("_BaseColor", new Color(k, k, k, 1));
            _r.SetPropertyBlock(_block);
        }
    }
}
