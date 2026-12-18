using UnityEngine;

namespace OpenVCO.Rendering
{
    // The 0.70 hand-weapon motives scale to their middle key on frame 15 and
    // return to rest on frame 30 at 30 fps. Skinning then carries both planes.
    public sealed class WeaponGlowPulse : MonoBehaviour
    {
        internal SkinnedMeshRenderer Target;
        void Update()
        {
            if (Target != null && Target.isVisible)
                Target.SetBlendShapeWeight(0, Mathf.PingPong(Time.time * 2f, 1f) * 100f);
        }
    }
}
