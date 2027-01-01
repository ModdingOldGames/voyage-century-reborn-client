using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Models;

namespace OpenVCO.Rendering
{
    /// <summary>Where the drawn fist lies against the skeleton's hand point (ActorFactory.FistShift).</summary>
    /// <remarks>Some 0.70 heads carry hand labels too, and the head comes before the body in the recipe. The cut-down heads under
    /// a hat (head/1, head/2) often have other labels than the full head of the same face, so every weapon sat up to 7.5 cm
    /// elsewhere in the hand as soon as a hat was on. A hat does not move the hand: it is measured without one.</remarks>
    public static class FistPoint
    {
        /// <summary>The look with the hat taken off: no hat, and the head drawn without it.</summary>
        public static Func<string, int?> Bare(Func<string, int?> look, int bareHair) =>
            name => name == "Hat" ? 0 : name == "Hair" ? bareHair : look(name);

        public static Vector3 Shift(IEnumerable<(ActorPart Part, GmModel Model)> models, int handBone)
        {
            Vector3? skeleton = null, body = null;
            foreach (var (part, model) in models)
            {
                if (model.Labels == null) continue;
                foreach (var l in model.Labels)
                {
                    if (l.BoneIndex != handBone + 1 || l.Name == null || !l.Name.EndsWith("Finger0Nub", StringComparison.OrdinalIgnoreCase)) continue;
                    if (part.Visible) body ??= l.Matrix.Translation; else skeleton ??= l.Matrix.Translation;
                }
            }
            return skeleton.HasValue && body.HasValue ? body.Value - skeleton.Value : Vector3.Zero;
        }
    }
}
