using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.World
{
    /// <summary>
    /// The supporting right hand on the shaft of an axe, halberd or hammer. A correction of ours: 0.70's own clips of that stance (1)
    /// were drawn for the man, and on the woman's arms the hand misses the shaft by 5 to 25 cm when she runs and strikes, open
    /// in the run. The clip leads: the weapon stays in the left hand exactly as 0.70 moves it (hits and trails too); the right
    /// hand goes to the nearest point of the shaft, turns in line with it and closes, and the elbow follows on its own side.
    /// Where a skill takes the hand away on purpose, it lets go. 0.70's files stay as they are.
    /// All in bone spaces, so nothing here knows the engine.
    /// </summary>
    public sealed class ShaftHand
    {
        public const int Collar = 16, Upper = 17, Fore = 18, Hand = 19, Fingers = 20, Holding = 24, Stance = 1;
        /// <summary>Metres from the shaft up to which the hand belongs to it, and from where it has been taken away.</summary>
        const float Near = .27f, Away = .42f;
        const float Step = .05f, Thick = .12f;
        /// <summary>When the arm is too short: degrees the shoulder may come forward, and the least the hand must lie in line.</summary>
        const float Shrug = 22f, InLine = .4f;

        /// <summary>The middle of the shaft every 5 cm, in the space of the hand that carries the weapon, up from that hand.</summary>
        public Vector3[] Shaft;
        /// <summary>The middle of the closed right hand and the way a shaft runs through it, in that hand's space.</summary>
        public Vector3 Palm, Through;

        /// <summary>Null when the model has no shaft two hands can hold.</summary>
        /// <param name="weapon">The weapon's model, its Z along the shaft.</param>
        /// <param name="toHolding">From the model to the space of the bone that carries it.</param>
        /// <param name="palm">The label of the right hand's weapons, in the space of that bone.</param>
        public static ShaftHand Of(GmModel weapon, Matrix4x4 toHolding, Matrix4x4 palm)
        {
            var points = new List<Vector3>();
            for (float z = .1f; z < 2f; z += Step)
            {
                if (!Middle(weapon, z, out var at)) { if (points.Count > 0) break; continue; }
                points.Add(Vector3.Transform(new Vector3(at, z), toHolding));
            }
            if (points.Count < 5) return null;
            return new ShaftHand { Shaft = points.ToArray(), Palm = palm.Translation, Through = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, palm)) };
        }

        // Both mounting and the motion checks must use the same handedness.
        internal static bool MirrorModel(GmModel model)
        {
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var b = model.Buffers[obj.BufferIndex];
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    float x = b.Positions[v].X;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                }
            }
            return maxX > -minX + 0.02f;
        }

        // A gun is held at the fore-end by the left hand. Measure the stock
        // behind that hand in model space, including its slope and sideways cast.
        internal static ShaftHand Stock(GmModel gun, Matrix4x4 toHolding, Matrix4x4 palm)
        {
            var points = new List<Vector3>();
            for (int cm = 20; cm <= 60; cm += 2)
            {
                float z = -.01f * cm;
                if (!Middle(gun, z, out var at, .24f)) break;
                points.Add(Vector3.Transform(new Vector3(at, z), toHolding));
            }
            if (points.Count < 6) return null;
            points.RemoveRange(points.Count - 2, 2); // leave room for the fist before the butt
            points.Reverse();
            return new ShaftHand { Shaft = points.ToArray(), Palm = palm.Translation };
        }

        internal static bool CarryingGun(string clip) => clip is
            "standing6" or "walking6" or "running6" or "attacking6";

        /// <summary>The middle of the shaft where the plane at that depth cuts it; false where there is none or the head begins.</summary>
        static bool Middle(GmModel model, float z, out Vector2 middle, float width = Thick)
        {
            var lo = new Vector2(float.MaxValue);
            var hi = new Vector2(float.MinValue);
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var b = model.Buffers[obj.BufferIndex];
                for (int t = 0; t < obj.TriangleCount; t++)
                    for (int e = 0; e < 3; e++)
                    {
                        int first = (obj.FirstTriangle + t) * 3;
                        var p = b.Positions[obj.FirstVertex + model.Indices[first + e]];
                        var q = b.Positions[obj.FirstVertex + model.Indices[first + (e + 1) % 3]];
                        if ((p.Z - z) * (q.Z - z) >= 0f) continue;
                        var cut = p + (q - p) * ((z - p.Z) / (q.Z - p.Z));
                        lo = Vector2.Min(lo, new Vector2(cut.X, cut.Y));
                        hi = Vector2.Max(hi, new Vector2(cut.X, cut.Y));
                    }
            }
            middle = (lo + hi) * .5f;
            return hi.X >= lo.X && hi.X - lo.X < width && hi.Y - lo.Y < width;
        }

        /// <summary>The arm as the clip has it, and as it holds the shaft.</summary>
        public struct Arm
        {
            public Vector3 Collar, Shoulder, Elbow, Wrist;
            public Quaternion Blade, Upper, Fore, Hand; // Blade: the shoulder blade, bone Collar
        }

        /// <summary>Lays the hand on the shaft. <paramref name="weight"/> 0..1; returns how much of it was used (0: the clip has
        /// taken the hand away). All in one space, <paramref name="at"/> and <paramref name="turn"/> are the carrying hand's.</summary>
        public float Hold(ref Arm arm, Vector3 at, Quaternion turn, float weight)
        {
            var palm = arm.Wrist + Vector3.Transform(Palm, arm.Hand);
            float gap = Nearest(palm, at, turn, out var on, out var along);
            float k = Math.Clamp((Away - gap) / (Away - Near), 0f, 1f);
            weight *= k * k * (3f - 2f * k);
            if (weight <= .001f) return 0f;
            var clip = arm;
            var goal = Vector3.Lerp(palm, on, weight);
            var inLine = OtherSide.Between(Vector3.Transform(Through, arm.Hand), along);
            Quaternion Laid(float part) => Quaternion.Slerp(Quaternion.Identity, inLine, part * weight) * clip.Hand;
            var hand = Laid(1f);
            var wrist = goal - Vector3.Transform(Palm, hand);
            float upper = Vector3.Distance(arm.Shoulder, arm.Elbow), fore = Vector3.Distance(arm.Elbow, arm.Wrist), reach = (upper + fore) * .99f;
            // the blow swings the shaft out of the short arm's reach for a moment: the shoulder comes forward as far as it must,
            // then the hand lies less in line, then it slides along the shaft
            if (Vector3.Distance(wrist, arm.Shoulder) > reach)
            {
                var forward = OtherSide.Between(arm.Shoulder - arm.Collar, wrist - arm.Collar);
                float most = Math.Min(1f, Shrug / 57.3f / Math.Max(.001f, 2f * MathF.Acos(Math.Clamp(MathF.Abs(forward.W), 0f, 1f))));
                Quaternion Shrugged(float part) => Quaternion.Slerp(Quaternion.Identity, forward, part);
                Vector3 Shoulder(float part) => clip.Collar + Vector3.Transform(clip.Shoulder - clip.Collar, Shrugged(part));
                float used = Least(part => Vector3.Distance(wrist, Shoulder(part * most)) <= reach) * most;
                var to = Shoulder(used);
                arm.Elbow += to - arm.Shoulder; arm.Wrist += to - arm.Shoulder; arm.Shoulder = to;
                arm.Blade = Shrugged(used) * arm.Blade;
            }
            if (Vector3.Distance(wrist, arm.Shoulder) > reach)
            {
                var from = arm.Shoulder;
                float less = Least(part => Vector3.Distance(goal - Vector3.Transform(Palm, Laid(1f - part * (1f - InLine))), from) <= reach);
                hand = Laid(1f - less * (1f - InLine));
                wrist = goal - Vector3.Transform(Palm, hand);
            }
            var way = wrist - arm.Shoulder;
            if (way.Length() > reach)
            {
                float half = Vector3.Dot(way, along), rest = half * half - way.LengthSquared() + reach * reach;
                float slide = half > 0f ? -half + MathF.Sqrt(MathF.Max(0f, rest)) : -half - MathF.Sqrt(MathF.Max(0f, rest));
                float up = Vector3.Dot(goal - at, along); // no further than the ends of the shaft
                slide = Math.Clamp(up + slide, Math.Min(up, LowEnd), Math.Max(up, HighEnd)) - up;
                way += along * slide;
                wrist = arm.Shoulder + (way.Length() > reach ? Vector3.Normalize(way) * reach : way);
            }
            // Keep a bend direction even when the new wrist passes directly
            // in line with the shoulder and elbow. The elbow hinges around Y.
            var toward = arm.Elbow - arm.Shoulder;
            var axis = Vector3.Normalize(wrist - arm.Shoulder);
            var pole = Vector3.Cross(Vector3.Transform(Vector3.UnitY, arm.Fore), axis);
            var elbow = OtherSide.Knee(arm.Shoulder, wrist, toward + pole * .05f, upper, fore);
            arm.Upper = OtherSide.Between(arm.Elbow - arm.Shoulder, elbow - arm.Shoulder) * arm.Upper;
            arm.Fore = OtherSide.Between(arm.Wrist - arm.Elbow, wrist - elbow) * arm.Fore;
            arm.Hand = hand; arm.Elbow = elbow; arm.Wrist = wrist;
            return weight;
        }

        float LowEnd => Vector3.Dot(Shaft[0], Vector3.Normalize(Shaft[Shaft.Length - 1] - Shaft[0]));
        float HighEnd => Vector3.Dot(Shaft[Shaft.Length - 1], Vector3.Normalize(Shaft[Shaft.Length - 1] - Shaft[0]));

        /// <summary>The smallest part, 0 to 1, that is enough; 1 when none is.</summary>
        static float Least(Func<float, bool> enough)
        {
            float low = 0f, high = 1f;
            for (int i = 0; i < 10; i++) { float middle = (low + high) * .5f; if (enough(middle)) high = middle; else low = middle; }
            return high;
        }

        /// <summary>The point of the shaft nearest to the palm and the shaft's way there; returns the metres between.</summary>
        public float Nearest(Vector3 palm, Vector3 at, Quaternion turn, out Vector3 on, out Vector3 along)
        {
            var p = Vector3.Transform(palm - at, Quaternion.Inverse(turn));
            float best = float.MaxValue;
            on = along = default;
            for (int i = 0; i + 1 < Shaft.Length; i++)
            {
                var way = Shaft[i + 1] - Shaft[i];
                var c = Shaft[i] + way * Math.Clamp(Vector3.Dot(p - Shaft[i], way) / way.LengthSquared(), 0f, 1f);
                float d = Vector3.Distance(p, c);
                if (d < best) { best = d; on = c; }
            }
            // one direction for the whole shaft: from piece to piece the hand would jerk
            along = Vector3.Transform(Vector3.Normalize(Shaft[Shaft.Length - 1] - Shaft[0]), turn);
            on = at + Vector3.Transform(on, turn);
            return best;
        }

        /// <summary>A clip of the two-handed stance: standing1, walking1, running1, attacking1, attack1_3, skill1_2, wound1.</summary>
        public static bool Of(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return false;
            int digit = 0;
            while (digit < clip.Length && !char.IsDigit(clip[digit])) digit++;
            if (digit >= clip.Length || clip[digit] != '1' || digit + 1 < clip.Length && clip[digit + 1] != '_') return false;
            foreach (string name in new[] { "standing", "walking", "running", "attacking", "attack", "skill", "wound" })
                if (digit == name.Length && clip.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
