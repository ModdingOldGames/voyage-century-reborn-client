using System;
using System.Numerics;

namespace OpenVCO.CameraRig
{
    /// <summary>
    /// Mazes and passages: with a wall behind it the camera does not come close, it rises and looks down more steeply, as far as the
    /// ceiling or the open top leaves room (<see cref="OrbitCamera"/> eases towards it). Without Unity, for tools/ClientChecks.
    /// </summary>
    public sealed class WallRise
    {
        /// <summary>The steepest view (degrees) and the steps in which a rise is looked for.</summary>
        public const float Top = 78f, Step = 7f;
        /// <summary>With the back to a wall even <see cref="Top"/> leaves the captain filling the picture. Only when nothing up to there gives
        /// <see cref="Decent"/> metres the search goes on, to a view almost straight down.</summary>
        public const float Steepest = 88f, Decent = 4f;
        /// <summary>A view closer than this shows little but the captain: every metre won counts.</summary>
        public const float Close = 1.5f;
        /// <summary>A view this far back is far enough (m): no rise for more. And what a rise has to win to be worth it.</summary>
        public const float Enough = 14f, Gain = 2f;
        /// <summary>How long another rise has to be wanted (s): longer on the way down, so that a corner or a pillar passed does not rock the view.</summary>
        public const float UpAfter = 0.15f, DownAfter = 0.7f;

        public float To { get; private set; }
        float _since = float.NaN;

        /// <summary>The least rise that gives a view far enough back, else the one that gives the farthest; 0 when none is worth it.
        /// <paramref name="reach"/>: free length at a pitch, for a wanted length.</summary>
        public static float Wanted(Func<float, float, float> reach, float pitch, float distance)
        {
            float want = Math.Min(distance, Enough), best = reach(pitch, want), rise = 0f;
            if (best >= want - 0.3f) return 0f;
            best += (best < Close ? 1f : Gain) - 0.5f;
            bool won = false;
            for (float r = Step; pitch + r <= Top; r += Step)
            {
                float far = reach(pitch + r, want);
                if (far >= want - 0.3f) return r;
                if (far > best + 0.5f) { best = far; rise = r; won = true; }
            }
            if (best - (won ? 0f : 0.5f) >= Decent) return rise;
            for (float p = Top; p <= Steepest; p += 2f)
            {
                if (p <= pitch + rise) continue;
                float far = reach(p, want);
                if (far > best + 0.5f) { best = far; rise = p - pitch; }
                if (far >= Decent) return rise;
            }
            return rise;
        }

        /// <summary>Under a low ceiling there may be nothing to win: how far the own captain is faded (0..0.9) when the camera is this
        /// close to his chest (m), so that he does not fill the picture.</summary>
        public static float CaptainFade(float distance) => 0.9f * Math.Max(0f, Math.Min(1f, (1.4f - distance) / 0.5f));

        /// <summary>The share of the wider sphere's margin (CameraPatches.SoftMargin, the glide towards walls ahead) that is kept at a view so
        /// steep. A steep view runs along the wall the captain stands at: 72 cm from it (Crete -121.3 / 86.9) the wide sphere touched it
        /// at once and held the camera at half a metre, although the way up was free.</summary>
        public static float SoftShare(float rise, float viewPitch)
            => rise <= 0f ? 1f : 1f - Math.Max(0f, Math.Min(1f, (viewPitch - 45f) / 25f));

        /// <summary>One frame. The clock runs as long as another rise than the present one is wanted, whichever: on a winding way the wish
        /// itself changes all the time.</summary>
        public float Tick(bool on, Func<float, float, float> reach, float pitch, float distance, float now)
        {
            float wish = on ? Wanted(reach, pitch, distance) : 0f, want = Math.Min(distance, Enough);
            // a rise that still serves about as well as the new one is kept
            bool good = wish == To || (wish > 0f && To > 0f && pitch + To <= Steepest + 1f && reach(pitch + To, want) >= reach(pitch + wish, want) - 1f);
            if (good) { _since = float.NaN; return To; }
            if (float.IsNaN(_since)) _since = now;
            if (now - _since >= (wish > To ? UpAfter : DownAfter)) { To = wish; _since = float.NaN; }
            return To;
        }
    }

    /// <summary>
    /// Caves whose rock leans over the ways: the captain's feet stand in the open, his chest, about which the camera turns, lies behind the
    /// rock (Mallorca -145 / 293: by 1 cm). The camera was held there at once and saw the back of the rock. The point is moved out of
    /// it, sideways, away from the face. Without Unity, for tools/ClientChecks.
    /// </summary>
    public static class FreeFocus
    {
        /// <summary>Distance kept from the face (m): outside the camera's sphere; and the least, which is kept in every frame.</summary>
        public const float Room = 0.45f, Least = 0.05f;
        /// <summary>Height (m) over the feet from which the way up to the chest is looked at.</summary>
        public const float Knee = 0.4f;
        const float Most = 1.5f;

        /// <summary>The first face between two points, with the normal towards the first.</summary>
        public delegate bool Hit(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal);

        /// <summary>How far the point has to move from <paramref name="focus"/>, beginning with the move <paramref name="start"/>. Where moving
        /// aside does not help (a low roof, a cleft) it stays under the rock, on the line from the knee.</summary>
        public static Vector3 Shift(Hit hit, Vector3 knee, Vector3 focus, Vector3 start, float room)
        {
            Vector3 shift = start;
            for (int i = 0; i < 4; i++)
            {
                if (!hit(knee, focus + shift, out Vector3 point, out Vector3 normal)) return shift;
                var side = new Vector3(normal.X, 0f, normal.Z);
                float flat = side.Length();
                if (flat < 0.2f) break;
                Vector3 next = shift + side / flat * ((room - Vector3.Dot(focus + shift - point, normal)) / flat);
                if ((next - start).Length() > Most) break;
                shift = next;
            }
            if (!hit(knee, focus + shift, out Vector3 at, out _)) return shift;
            Vector3 way = at - knee;
            return knee + way * Math.Max(0f, 1f - Math.Min(room, 0.35f) / Math.Max(0.01f, way.Length())) - focus;
        }
    }
}
