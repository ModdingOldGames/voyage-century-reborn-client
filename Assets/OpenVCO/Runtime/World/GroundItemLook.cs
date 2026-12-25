using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// An article lying on the ground (server ClientSession.GroundItems, docs/ground-items.md): its 0.70 model is set on the
    /// ground by its lowest point, a long weapon lies flat, and crates and ship's gear are drawn smaller (0.70's crate is over a
    /// metre wide, its cannon almost two; the size is ours, a captain has to have carried it in a bag).
    /// </summary>
    public static class GroundItemLook
    {
        /// <summary>Longest side of a crate or of a ship's gear (m) [design].</summary>
        public const float Largest = 0.8f;

        /// <summary>Things no captain carries at their full size: crates, chests, cannon (the numbers below
        /// 3000000 are 0.70's ship parts). Everything else lies there as large as it is.</summary>
        public static bool Bulky(int model) => model == 4000118 || model == 4000224 || model == 4002326 || model >= 2000000 && model < 3000000;

        /// <summary>Size factor for a model this long, wide and high.</summary>
        public static float Scale(Vector3 size, bool bulky)
        {
            float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            return !bulky || longest <= Largest ? 1f : Largest / longest;
        }

        /// <summary>A sword or gun standing on its end is laid down; flasks, vessels and hats stay as they are.</summary>
        public static bool LayDown(Vector3 size) => size.y > 0.6f && size.y > 1.5f * Mathf.Min(size.x, size.z);

        /// <summary>Steepest ground an article leans with (degrees); on anything steeper it stays level.</summary>
        public const float SteepestLean = 40f;

        /// <summary>The turn from level ground to a slope with this normal.</summary>
        public static Quaternion Tilt(Vector3 normal)
        {
            if (normal.y < 0f) normal = -normal; // a walk surface seen from its other side
            return Vector3.Angle(Vector3.up, normal) > SteepestLean ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, normal);
        }

        /// <summary>Puts the model on its owner's origin; returns its size as it lies (m).</summary>
        public static Vector3 Settle(GameObject shown, Transform owner, int model)
        {
            var look = shown.transform;
            var turned = owner.rotation;
            owner.rotation = Quaternion.identity; // boxes along the axes of the article, not of the scene
            var box = Box(shown);
            bool bulky = Bulky(model);
            if (!bulky && LayDown(box.size)) { look.localRotation = Quaternion.Euler(90f, 0f, 0f) * look.localRotation; box = Box(shown); }
            float scale = Scale(box.size, bulky);
            if (scale < 1f) { look.localScale *= scale; box = Box(shown); }
            // over the point it was put on, a hair above the paving so that flat sheets do not flicker
            look.position += owner.position + Vector3.up * 0.01f - new Vector3(box.center.x, box.min.y, box.center.z);
            owner.rotation = turned;
            return box.size;
        }

        static Bounds Box(GameObject shown)
        {
            var parts = shown.GetComponentsInChildren<Renderer>();
            if (parts.Length == 0) return new Bounds(shown.transform.position, Vector3.one * 0.3f);
            var box = parts[0].bounds;
            foreach (var part in parts) box.Encapsulate(part.bounds);
            return box;
        }
    }
}
