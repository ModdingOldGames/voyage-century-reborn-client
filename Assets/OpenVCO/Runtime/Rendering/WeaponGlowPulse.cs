using UnityEngine;

namespace OpenVCO.Rendering
{
    /// <summary>0.70 weapons drawn without their glow (owner, 2026-12-27): the smiths sell them as plain steel
    /// (data/game/weapon-vendors.json of the server). No other article wears these models, so the glowing quest weapons keep theirs.</summary>
    public static class PlainWeapons
    {
        static readonly System.Collections.Generic.HashSet<int> Models = new System.Collections.Generic.HashSet<int>
        {
            4003023, 4003024, 4003027, 4003028, 4003043, 4003044, 4003047, 4003048, 4003053,
            4003063, 4003064, 4003067, 4003068, 4003083, 4003084, 4003087, 4003088
        };

        /// <summary>The recipe a part comes from, "...weapon/0/4003027.ini", is one of theirs.</summary>
        public static bool NoGlow(string source)
            => int.TryParse(System.IO.Path.GetFileNameWithoutExtension((source ?? "").Replace('\\', '/')), out int model) && Models.Contains(model);
    }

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
