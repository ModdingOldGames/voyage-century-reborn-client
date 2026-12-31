using System;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>Time and distance for the straight part of a draw. The arm clips give
    /// the approach and the turn. At the grip marker the palm travels along the weapon
    /// before the turn begins. Putting away traverses that same interval backwards.</summary>
    internal readonly struct DrawStroke
    {
        public readonly float Frame, Pull;
        public readonly bool Held;
        // [estimate] Time for the palm to clear the belt or the shoulder strap.
        public const float Duration = .20f;
        public const float Rate = .75f;
        public const float Blade = .20f, Pistol = .12f, Back = .16f;

        // [estimate] The newer male stride starts with the sword far behind
        // the hip. Both female solo reaches also start wide. Give the lift
        // 80 ms more, then resume normal speed before
        // the belt slide. Integrate the speed ramp so both arms see the same
        // time even on a frame spanning either end of the ramp.
        internal static float ReturnTime(float seconds)
        {
            if (seconds >= .25f) return seconds - .08f;
            float ramp = Math.Max(0f, seconds - .15f);
            return .6f * seconds + 2f * ramp * ramp;
        }

        // Decide before advancing either arm's clock. A wound or fall keeps the
        // current attachment. The next ordinary frame can resume the requested Z state.
        internal readonly struct Plan
        {
            public readonly bool Target, Start, Cancel, Rewind;
            public Plan(bool held, bool? drawing, bool wanted, bool hurry, bool freeze, bool reversible = false)
            {
                Target = freeze ? held : wanted;
                Start = !drawing.HasValue && Target != held && !hurry && !freeze;
                // Only a voluntary reversal can spend time retracing the clip.
                // Combat and travel keep their immediate attachment rules.
                Rewind = reversible && !freeze && !hurry && drawing.HasValue && Target != drawing.Value;
                Cancel = drawing.HasValue ? freeze || hurry || !Rewind && Target != drawing.Value
                                         : Target != held && !Start;
            }

            public float Advance(float elapsed, float delta) => Rewind ? Math.Max(0f, elapsed - delta) : elapsed + delta;
        }

        // Match a whole round, since the same foot position occurs on the
        // forward and return passes. Restrict this to the two player rigs.
        const int Samples = 32;
        internal static Vector3 Stride(Skeleton rig, LoopClip loop, float phase)
        {
            var cut = loop.At(phase);
            Vector3 Foot(int bone)
            {
                var point = Vector3.Zero;
                for (int b = bone; b > 0; b = rig.Parents[b])
                    point = rig.Offsets[b] + Vector3.Transform(point, LoopClip.Rotation(rig.Animation.Rotations[b], cut, false));
                return point;
            }
            return Vector3.Transform(Foot(6) - Foot(10), LoopClip.Rotation(rig.Animation.Rotations[0], cut, false));
        }

        internal static float Offset(Skeleton rig, LoopClip from, LoopClip to)
        {
            var a = new Vector3[Samples];
            var b = new Vector3[Samples];
            for (int i = 0; i < Samples; i++)
            {
                a[i] = Stride(rig, from, (float)i / Samples);
                b[i] = Stride(rig, to, (float)i / Samples);
            }
            float best = float.MaxValue;
            int shift = 0;
            for (int s = 0; s < Samples; s++)
            {
                float cost = 0;
                for (int i = 0; i < Samples; i++)
                    cost += Vector3.DistanceSquared(a[i], b[(i + s) % Samples]);
                if (cost < best) { best = cost; shift = s; }
            }
            return (float)shift / Samples;
        }

        internal static bool Travelling(string name) =>
            name != null && (name.StartsWith("jump", StringComparison.OrdinalIgnoreCase) ||
                             name.StartsWith("swimming", StringComparison.OrdinalIgnoreCase));

        // The wire school stays 2/4. The player files have separate two-handed
        // falchion and giant sword guards, with the supporting fist at the hilt.
        internal static int CarrySet(int school, bool both) =>
            both ? school switch { 2 => 9, 4 => 11, _ => school } : school;

        // Left fist behind the right on two-handed blades. Preserve the source
        // spacing where possible, leaving room for the little finger at the pommel.
        internal static float HiltDistance(float handle, float spacing) =>
            Math.Clamp(spacing, .078f, Math.Clamp(handle - .04f, .078f, .16f));

        // A gun hangs muzzle up. Lift it along the barrel, taking it below
        // the muzzle even on the shortest of the seven original models.
        internal static float GunGrab(float reach, float marker) =>
            Math.Min(marker, Math.Max(0f, reach - .065f));

        // [estimate] Fan the long stock behind the thigh for the first
        // part of the shoulder turn. Zero at the grab and on the straight pull.
        internal static float StockTilt(float frames)
        {
            float rise = Math.Clamp(frames / .85f, 0f, 1f);
            return 16f * rise * (2f - rise) * Smooth(Math.Clamp((3.5f - frames) / 2f, 0f, 1f));
        }

        internal static float GunStockShare(float along) =>
            Smooth(Math.Clamp(-along / .20f, 0f, 1f));

        internal static bool HiltGuard(string clip) => clip is
            "standing9" or "walking9" or "running9" or "attacking9" or
            "standing11" or "walking11" or "running11" or "attacking11";

        public static float Travel(string kind) => kind switch
        {
            "sword" or "sabre" or "handaxe" => Blade,
            "pistol" or "longpistol" => Pistol,
            "axe" or "polearm" or "greatsword" or "gun" => Back,
            _ => 0f
        };

        public DrawStroke(float elapsed, float fps, int grip, bool draw, float distance)
        {
            float frame = elapsed * fps;
            if (distance <= 0 || grip < 0)
            {
                Frame = frame;
                Pull = 0;
                Held = (frame >= grip) == draw;
                return;
            }

            float since = elapsed - grip / fps;
            float t = Math.Clamp(since / Duration, 0f, 1f);
            Frame = since < 0 ? frame : grip + Math.Max(0f, since - Duration) * fps;
            Held = draw ? since >= 0 : since < Duration;
            float outwards = draw ? t : 1 - t;
            // Blend back to the authored palm path over its next four frames.
            float leaving = Math.Clamp(Math.Abs(Frame - grip) / 4f, 0f, 1f);
            Pull = distance * Smooth(outwards) * (1f - Smooth(leaving));
        }

        // [estimate] Fan the second point away from the first blade as it
        // turns down. Return to the outfit's exact angle before sliding home.
        public static float ReturnAngle(float progress)
        {
            float t = Math.Clamp(progress, 0f, 1f);
            return 12f * Smooth(Math.Min(t / .65f, (1f - t) / .35f));
        }

        // [estimate] The newer female chair pose folds the right elbow too
        // far for a full pull. Shorten the slide without retiming either hand.
        internal static float ChairPull(float distance, bool woman, bool modern) =>
            woman && modern && distance == Blade ? .11f : distance;

        // Extra wrist turn in actor space, in degrees around the vector's own
        // axis. Fitted to the seated thigh and the opposite forearm on each
        // rig. The return clip starts from a different pose than the draw ends.
        internal static Vector3 ChairTurn(bool woman, bool modern, bool draw, float frame, int grip)
        {
            float past = draw ? frame - grip : grip - frame;
            float enter = Math.Clamp((past - .5f) / 3f, 0f, 1f);
            float leave = Math.Clamp(((draw ? 7.5f : grip) - past) / 3f, 0f, 1f);
            Vector3 degrees = (woman, modern, draw) switch
            {
                (true, true, true) => new Vector3(0, 13, -26),
                (true, true, false) => new Vector3(-10, 41, -31),
                (true, false, true) => new Vector3(13, 26, -14),
                (true, false, false) => new Vector3(23, 49, 7),
                (false, true, true) => new Vector3(21, -16, -38),
                (false, true, false) => new Vector3(10, 3, -21),
                (false, false, true) => new Vector3(-4, 45, -4),
                _ => new Vector3(-12, 14, -23)
            };
            return degrees * Smooth(enter * leave);
        }

        // The unarmed walking clip swings through the belt. Leave the
        // original arm swing alone where the elbow is already outside it.
        internal static float BeltSwing(float lateral, float stride, float reach)
        {
            float room = Math.Clamp((.36f - lateral) / .16f, 0f, 1f);
            return 21f * room * Smooth(stride) * (1f - Smooth(reach));
        }

        // After the straight pull the leading knee can meet the main
        // weapon. Roll the point out while it still hangs below the fist.
        internal static float StrideTurn(float frame)
        {
            float up = Math.Clamp((frame - 5f) / 2.5f, 0f, 1f);
            float down = Math.Clamp((12f - frame) / 3f, 0f, 1f);
            return 15f * Smooth(up) * Smooth(down);
        }

        // Usual female paired blades cross late on the way out and early
        // on the way in. Turn the left point clear while both hands are
        // free of the belt. Frames are on the authored 30 Hz arm clock.
        internal static Vector3 BladePass(bool chair, bool draw, float frame)
        {
            static float Ease(float t) => Smooth(Math.Clamp(t, 0f, 1f));
            float weight = draw ? Ease((frame - 6f) / 3.75f) * Ease((15f - frame) / 2.25f)
                                : Ease(frame / 2.0625f) * Ease((7.5f - frame) / 3f);
            var degrees = (chair, draw) switch
            {
                (true, true) => new Vector3(8, 3, 2),
                (true, false) => new Vector3(-12, 13, 9),
                (false, true) => new Vector3(19, 15, 12),
                _ => new Vector3(34, 35, 4)
            };
            return degrees * weight;
        }

        // Usual female grip paths with one or two pistols. The short
        // barrel comes down earlier than a sword point. Allow room at
        // the elbow as well as turning the wrist over the opposite knee.
        internal static (Vector3 Arm, Vector3 Wrist) PistolPass(bool leftPistol, bool chair, bool draw, float frame)
        {
            static float Ease(float t) => Smooth(Math.Clamp(t, 0f, 1f));
            float weight = draw ? Ease((frame - 5.25f) / (leftPistol ? 3f : 3.75f)) * Ease((15f - frame) / 2.25f)
                                : Ease(frame / 2.0625f) * Ease((7.5f - frame) / 3f);
            if (!leftPistol)
            {
                var blade = (chair, draw) switch
                {
                    (true, true) => new Vector3(31, 1, 8),
                    (true, false) => new Vector3(-3, 20, 9),
                    (false, true) => new Vector3(-4, -24, -13),
                    _ => new Vector3(-1, -17, -9)
                };
                return (Vector3.Zero, blade * weight);
            }
            var (arm, wrist) = (chair, draw) switch
            {
                (true, true) => (new Vector3(2, -17, 11), new Vector3(-4, 30, -26)),
                (true, false) => (new Vector3(15, -20, -6), new Vector3(5, 30, -1)),
                (false, true) => (new Vector3(16, -17, -6), new Vector3(-3, 16, -11)),
                _ => (new Vector3(20, -20, -3), new Vector3(-1, 8, -7))
            };
            return (arm * weight, wrist * weight);
        }

        // At the start of a moving return the two points can cross in
        // less than a 60 Hz tick. Fan the left blade out at the wrist
        // before the hands pass. Leave the straight belt slide untouched.
        internal static Vector3 ReturnFan(bool woman, bool modern, bool rightPistol, float frame)
        {
            var turn = (woman, modern, rightPistol) switch
            {
                (false, false, false) => new Vector3(-11, 27, -7),
                (false, false, true) => new Vector3(11, 23, 12),
                (false, true, true) => new Vector3(14, 16, 11),
                (true, true, _) => new Vector3(9, 16, 6),
                (true, false, false) => new Vector3(4, 5, 2),
                (true, false, true) => new Vector3(-16, 0, -4),
                _ => Vector3.Zero
            };
            float up = Math.Clamp(frame / (modern || woman ? 1.8f : 1.1f), 0f, 1f);
            float down = Math.Clamp((6.5f - frame) / 3f, 0f, 1f);
            return turn * (Smooth(up) * Smooth(down));
        }

        // A shorter grip brings the right edge inside the other sleeve
        // above the seated thigh. Rotate about the shoulders after the
        // ordinary chair arc, returning to the exact grip for the slide.
        internal static (Vector3 Right, Vector3 Left) ShortSeat(bool woman, bool modern, bool draw, float frame)
        {
            static float Ease(float t) => Smooth(Math.Clamp(t, 0f, 1f));
            float arc = draw ? Ease((frame - 5f) / 3f) * Ease((19.5f - frame) / 5f)
                             : Ease(frame / 2f) * Ease((8f - frame) / 3f);
            var (right, left) = (woman, modern, draw) switch
            {
                (false, false, true) => (new Vector3(-3, -3, 0), new Vector3(3, 3, -1)),
                (false, false, false) => (new Vector3(-1, -10, 2), new Vector3(-1, 1, 0)),
                (false, true, true) => (new Vector3(1, 2, 4), new Vector3(-4, -2, -5)),
                (false, true, false) => (new Vector3(1, 1, 2), new Vector3(0, 0, -1)),
                (true, true, true) => (new Vector3(-6, -14, 8), new Vector3(-1, -1, -1)),
                (true, true, false) => (new Vector3(-9, 2, 16), new Vector3(-3, 0, 1)),
                (true, false, true) => (new Vector3(-13, -11, 12), new Vector3(0, 10, -8)),
                _ => (new Vector3(-21, 9, 7), new Vector3(3, 10, -5))
            };
            return (right * arc, left * arc);
        }

        // Small rotations in actor space, fitted against the two weapon
        // axes, sleeves and legs in paired captures. Each key is a right
        // and left shoulder correction in degrees. The last vector steers
        // the left wrist through the middle of the arc. Input time is on
        // the 30 Hz arm clock, including the blend back into the guard.
        internal static (Vector3 Right, Vector3 Left, Vector3 Wrist) PairArc(
            bool woman, bool modern, bool chair, bool pistol, bool draw, float frame, bool shortMain = false, bool standing = false)
        {
            static float Ease(float x) => Smooth(Math.Clamp(x, 0f, 1f));
            if (draw && frame < 5f)
            {
                float cross = Ease(frame / 2.1f) * Ease((5f - frame) / 2.75f);
                if (chair)
                {
                    if (!woman) return default;
                    return modern
                        ? (new Vector3(-6, -4, 7) * cross, new Vector3(6, 1, 0) * cross, Vector3.Zero)
                        : (new Vector3(-3, 0, 4) * cross, new Vector3(3, -1, 0) * cross, Vector3.Zero);
                }
                if (standing)
                {
                    var (main, other) = (woman, modern) switch
                    {
                        (true, true) => (new Vector3(-7, 0, 1), new Vector3(4, -3, 4)),
                        (true, false) => (new Vector3(-6, -3, 5), new Vector3(6, -2, 0)),
                        _ => (new Vector3(-2, -1, 3), new Vector3(2, 0, 0))
                    };
                    return (main * cross, other * cross, Vector3.Zero);
                }
                var (right, left) = (woman, modern) switch
                {
                    (false, false) => (new Vector3(-5, -1, 7), new Vector3(1, 1, 3)),
                    (false, true) => (new Vector3(-5, -16, 3), new Vector3(7, -2, -1)),
                    (true, false) => (new Vector3(-13, -18, 7), new Vector3(4, -1, -2)),
                    _ => (new Vector3(-18, -18, -2), new Vector3(5, -8, 0))
                };
                return (right * cross, left * cross, Vector3.Zero);
            }
            // The usual female stride brings the right edge close to the
            // opposite cuff as the two wrists trade sides in front of her.
            if (woman && !modern && !chair && !standing && !pistol && !draw)
            {
                float pass = Ease((frame - .5f) / 2.5f) * Ease((6.5f - frame) / 2.5f);
                if (shortMain)
                    return (new Vector3(0, -13, -4) * pass, new Vector3(1, -19, -3) * pass,
                        new Vector3(1, 1, 2) * pass);
                return (new Vector3(-5, -4, -1) * pass, new Vector3(3, -8, -5) * pass,
                    new Vector3(-7, -1, -4) * pass);
            }
            if (woman && !modern && !standing || frame <= 0f || frame >= (draw ? 19.5f : 9f)) return default;
            var (start, a, b, c, end) = draw ? (5f, 8.75f, 11.75f, 14.75f, 19.5f) : (0f, 1.75f, 4.25f, 6.75f, 9f);
            float Key(float x, float y, float z) => Ease((frame - x) / (y - x)) * Ease((z - frame) / (z - y));
            float first = Key(start, a, b), middle = Key(a, b, c), last = Key(b, c, end);
            float roll = draw ? Ease((frame - 5f) / 3f) * Ease((18.75f - frame) / 4f)
                              : Ease(frame / 1.5f) * Ease((9f - frame) / 3f);
            (Vector3, Vector3, Vector3) Arc(Vector3 r1, Vector3 l1, Vector3 r2, Vector3 l2,
                Vector3 r3, Vector3 l3, Vector3 wrist) =>
                (first * r1 + middle * r2 + last * r3, first * l1 + middle * l2 + last * l3, roll * wrist);

            // Standing guards have a different shoulder position from
            // the travelling guards. The newer female pistol must also
            // clear the thigh on its way into the low guard.
            if (standing)
                return (woman, modern, pistol, draw) switch
                {
                    (false, false, _, true) => Arc(
                        new Vector3(-2, 7, 13), new Vector3(2, -2, -6), new Vector3(-3, 4, 8), new Vector3(3, 1, -2),
                        new Vector3(-2, 2, 4), new Vector3(2, 1, -1), new Vector3(2, 30, 3)),
                    (false, false, _, false) => Arc(
                        new Vector3(-4, -1, 8), new Vector3(7, 4, 0), new Vector3(-3, 7, 14), new Vector3(7, -1, -2),
                        new Vector3(-1, 4, 10), new Vector3(5, 0, -1), new Vector3(11, 32, 9)),
                    (false, true, _, true) => Arc(
                        new Vector3(10, -9, 22), new Vector3(11, -10, -7), new Vector3(2, -4, 12), new Vector3(7, -5, -3),
                        new Vector3(1, -2, 7), new Vector3(4, -3, -1), new Vector3(-11, 23, -10)),
                    (false, true, _, false) => Arc(
                        new Vector3(-2, 6, 10), new Vector3(6, -1, -2), new Vector3(-2, 14, 19), new Vector3(9, -7, -5),
                        new Vector3(-1, 9, 12), new Vector3(6, -5, -3), new Vector3(3, 15, 1)),
                    (true, true, false, true) => Arc(
                        new Vector3(-1, -18, 16), new Vector3(5, -12, 2), new Vector3(-8, -9, 7), new Vector3(7, -10, 5),
                        new Vector3(-4, -5, 4), new Vector3(4, -5, 3), new Vector3(-5, 30, -28)),
                    (true, true, false, false) => Arc(
                        new Vector3(-13, 1, 6), new Vector3(7, -3, 4), new Vector3(-21, 3, 13), new Vector3(11, -7, 5),
                        new Vector3(-12, -8, 19), new Vector3(6, -4, 3), new Vector3(7, 9, -2)),
                    (true, true, true, true) => Arc(
                        new Vector3(-6, -9, 17), new Vector3(4, -22, 3), new Vector3(-16, -4, 9), new Vector3(7, -18, 7),
                        new Vector3(-9, -2, 5), new Vector3(4, -10, 4), new Vector3(-8, 12, -16)),
                    (true, true, true, false) => Arc(
                        new Vector3(-8, 9, 8), new Vector3(7, -6, 0), new Vector3(-15, 16, 15), new Vector3(13, -10, 0),
                        new Vector3(-9, 9, 9), new Vector3(7, -6, -1), new Vector3(0, 0, 0)),
                    (true, false, _, true) => Arc(
                        new Vector3(6, 0, 20), new Vector3(5, -3, -8), new Vector3(-5, 0, 12), new Vector3(9, 2, 0),
                        new Vector3(-3, -1, 7), new Vector3(6, 1, 0), new Vector3(2, 20, 3)),
                    (true, false, _, false) => Arc(
                        new Vector3(-14, -1, 6), new Vector3(17, 2, 2), new Vector3(-9, 6, 12), new Vector3(13, -7, -1),
                        new Vector3(-6, 6, 10), new Vector3(10, -6, -1), new Vector3(18, pistol ? 10 : 16, 4)),
                };

            return (woman, modern, chair, pistol, draw) switch
            {
                (false, false, true, false, true) => Arc(
                    new Vector3(-8, -3, 1), new Vector3(16, 3, 8), new Vector3(-12, -3, -1), new Vector3(16, 2, 9),
                    new Vector3(-15, -4, -5), new Vector3(9, 1, 5), new Vector3(36, -1, 27)),
                (false, false, true, false, false) => Arc(
                    new Vector3(-9, -6, 1), new Vector3(-2, 2, 3), new Vector3(-10, -8, 4), new Vector3(1, 0, -6),
                    new Vector3(-5, -4, 2), new Vector3(0, 0, -5), new Vector3(-12, 9, -10)),
                (false, false, true, true, true) => Arc(
                    new Vector3(-13, -4, 12), new Vector3(-1, 5, -1), new Vector3(-17, -4, 9), new Vector3(-5, 9, 9),
                    new Vector3(-18, -3, 2), new Vector3(-3, 5, 5), new Vector3(-21, 40, -2)),
                (false, false, true, true, false) => Arc(
                    new Vector3(-10, -5, 6), new Vector3(-4, 11, 12), new Vector3(-11, -4, 14), new Vector3(0, 5, 0),
                    new Vector3(-7, -2, 9), new Vector3(1, 2, -2), new Vector3(-15, 43, -1)),
                (false, false, false, _, true) => Arc(
                    new Vector3(-5, -2, 6), new Vector3(6, 0, -2), new Vector3(-5, -1, 2), new Vector3(5, 1, 1),
                    new Vector3(-3, -1, -2), new Vector3(2, 1, 3), new Vector3(14, 15, 10)),
                (false, false, false, _, false) => Arc(
                    new Vector3(-8, 0, 3), new Vector3(7, -1, 4), new Vector3(-8, 1, 10), new Vector3(8, -3, -1),
                    new Vector3(-6, 1, 7), new Vector3(5, -2, -2), new Vector3(6, 13, 24)),
                (false, true, true, false, true) => Arc(
                    new Vector3(-2, -5, 11), new Vector3(-2, -4, -6), new Vector3(-2, -3, 6), new Vector3(0, -2, -2),
                    new Vector3(-1, -1, 3), new Vector3(0, -1, -1), new Vector3(14, -8, -12)),
                (false, true, true, false, false) => Arc(
                    new Vector3(0, 1, 7), new Vector3(-2, -6, -5), new Vector3(1, 1, 13), new Vector3(-5, -9, -9),
                    new Vector3(1, 2, 7), new Vector3(-3, -8, -10), new Vector3(0, -8, -6)),
                (false, true, true, true, true) => Arc(
                    new Vector3(5, 2, 22), new Vector3(-1, -5, -12), new Vector3(2, 1, 11), new Vector3(-6, 0, -3),
                    new Vector3(1, 1, 6), new Vector3(-3, 0, -2), new Vector3(-27, 27, -16)),
                (false, true, true, true, false) => Arc(
                    new Vector3(4, 5, 11), new Vector3(-8, -2, -3), new Vector3(8, 9, 20), new Vector3(-2, -5, -9),
                    new Vector3(5, 6, 13), new Vector3(-1, -4, -7), new Vector3(-41, 0, -29)),
                (false, true, false, _, true) => Arc(
                    new Vector3(-13, 9, 9), new Vector3(11, -4, -2), new Vector3(-9, 5, 3), new Vector3(6, -2, 2),
                    new Vector3(-5, 3, 2), new Vector3(4, -1, 1), new Vector3(10, 18, -4)),
                (false, true, false, _, false) => Arc(
                    new Vector3(-5, 10, 9), new Vector3(7, -2, -2), new Vector3(-6, 17, 15), new Vector3(10, -4, -4),
                    new Vector3(-1, 7, 9), new Vector3(6, -3, -4), new Vector3(5, 5, 1)),
                (true, true, true, false, true) => Arc(
                    new Vector3(-4, -4, 12), new Vector3(3, -2, -1), new Vector3(-5, -3, 7), new Vector3(1, -1, 0),
                    new Vector3(-4, -2, 3), new Vector3(1, 0, 0), new Vector3(1, 3, 0)),
                (true, true, true, false, false) => Arc(
                    new Vector3(-4, -5, 3), new Vector3(4, -5, -2), new Vector3(-5, -8, 5), new Vector3(6, -7, -3),
                    new Vector3(-3, -5, 3), new Vector3(3, -4, -2), new Vector3(2, 0, 1)),
                (true, true, true, true, true) => Arc(
                    new Vector3(-9, -6, 18), new Vector3(6, -8, -8), new Vector3(-5, -3, 8), new Vector3(-2, -2, 0),
                    new Vector3(-4, -3, 4), new Vector3(-1, -1, 0), new Vector3(-28, 25, -23)),
                (true, true, true, true, false) => Arc(
                    new Vector3(-5, -7, 8), new Vector3(-3, -4, 2), new Vector3(-8, -12, 12), new Vector3(5, -13, -5),
                    new Vector3(-5, -10, 8), new Vector3(4, -12, -7), new Vector3(-25, 20, -12)),
                (true, true, false, _, true) => Arc(
                    new Vector3(-11, -21, 9), new Vector3(4, -2, -1), new Vector3(-8, -10, 5), new Vector3(3, 2, 1),
                    new Vector3(-4, -6, 3), new Vector3(2, 1, 0), new Vector3(4, 41, -20)),
                (true, true, false, _, false) => Arc(
                    new Vector3(-10, -8, 9), new Vector3(7, -9, -1), new Vector3(-14, -14, 16), new Vector3(11, -18, -3),
                    new Vector3(-8, -17, 15), new Vector3(5, -7, -12), new Vector3(3, 25, -8)),
                _ => default
            };
        }

        /// <summary>Degrees about the line from the shoulder to the palm that bring an elbow to <paramref name="to"/>: 0 hangs straight down,
        /// 90 points forwards. The palm stays where it is.</summary>
        internal static float Hanging(Vector3 palm, Vector3 elbow, float to)
        {
            if (palm.LengthSquared() < 1e-6f) return 0f;
            var axis = Vector3.Normalize(palm);
            Vector3 Across(Vector3 v) => v - axis * Vector3.Dot(v, axis);
            Vector3 now = Across(elbow), down = Across(-Vector3.UnitY), ahead = Across(Vector3.UnitZ);
            if (now.LengthSquared() < 1e-5f || down.LengthSquared() < 1e-3f) return 0f;
            down = Vector3.Normalize(down); ahead -= down * Vector3.Dot(ahead, down);
            if (ahead.LengthSquared() < 1e-5f) return 0f;
            float r = to * MathF.PI / 180f;
            var wanted = down * MathF.Cos(r) + Vector3.Normalize(ahead) * MathF.Sin(r);
            return MathF.Atan2(Vector3.Dot(Vector3.Cross(now, wanted), axis), Vector3.Dot(now, wanted)) * 180f / MathF.PI;
        }

        /// <summary>The two arms pass each other in front of the body, reaching for the hips. Only the elbows swing about the lines from
        /// shoulder to palm, so the grips stay in the hands.</summary>
        internal readonly struct Crossing
        {
            /// <summary>How far both elbows hang (0 to 1). It outlasts the crossing: the right arm also pulls and brings back with the elbow low.</summary>
            public readonly float Hang;

            public Crossing(bool drawing, float frame, int grip, float weight)
            {
                static float Ease(float t) => Smooth(Math.Clamp(t, 0f, 1f));
                float past = drawing ? frame - grip : grip - frame;
                Hang = (drawing ? Ease(frame / 3f) : Ease(weight / .7f)) * Ease(1f - (past - 3f) / 6f);
            }
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);
    }
}
