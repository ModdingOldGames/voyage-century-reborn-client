using System;
using System.Numerics;

namespace OpenVCO.World
{
    /// <summary>Barrel direction in the collar's space at each discharge of a left-hand volley.
    /// Blend the references between shots, leaving the arm's recoil in the clip.</summary>
    internal sealed class VolleyAim
    {
        readonly float[] _frames;
        readonly Vector3[] _barrels;
        public float Start => Math.Max(1f, _frames[0] - 4f);
        public float End => _frames[^1];

        public VolleyAim(float[] frames, Func<float, Vector3> sample)
        {
            _frames = frames;
            _barrels = Array.ConvertAll(frames, f => Vector3.Normalize(sample(f)));
        }

        public Vector3 At(float frame)
        {
            if (frame <= _frames[0]) return _barrels[0];
            for (int i = 1; i < _frames.Length; i++)
            {
                if (frame > _frames[i]) continue;
                float t = (frame - _frames[i - 1]) / (_frames[i] - _frames[i - 1]);
                var first = _barrels[i - 1];
                var turn = OtherSide.Between(first, _barrels[i]);
                // Two discharges can be only one source frame apart. Across
                // such a short gap, easing would increase the peak correction.
                if (_frames[i] - _frames[i - 1] > 2f) t = t * t * (3f - 2f * t);
                return Vector3.Transform(first, Quaternion.Slerp(Quaternion.Identity, turn, t));
            }
            return _barrels[^1];
        }
    }

    /// <summary>Clearance of a pair of swords in the final, interpolated pose. Work in
    /// figure space before the root reflection. The striking wrist clears the floor. The guard
    /// opens at the shoulder and wrist. Distances are estimated clearances in metres.</summary>
    internal sealed class SwordGuard
    {
        public readonly struct Sword
        {
            public readonly Vector3 Grip, Tip;
            public readonly float Tail;
            public Sword(Vector3 grip, Vector3 tip, float tail = 0f) { Grip = grip; Tip = tip; Tail = tail; }
            public Vector3 Butt => Tail > 0f ? Grip - Vector3.Normalize(Tip - Grip) * Tail : Grip;
        }

        public Quaternion Shoulder { get; private set; } = Quaternion.Identity;
        public Quaternion Wrist { get; private set; } = Quaternion.Identity;
        public Quaternion LeadShoulder { get; private set; } = Quaternion.Identity;
        public Quaternion LeadWrist { get; private set; } = Quaternion.Identity;
        int _hand;

        public void Reset()
        {
            _hand = 0;
            Shoulder = Wrist = LeadShoulder = LeadWrist = Quaternion.Identity;
        }

        // Surface clearance, with a little room for sleeves, guards and boot tops.
        public static float Space(Vector3[] at, int hand, Vector3 elbow, Sword guard, Sword lead)
        {
            int other = hand == 24 ? 19 : 24;
            var a = guard.Butt;
            var b = guard.Tip;
            float gap = Math.Min(a.Y, b.Y) - .055f;
            void Keep(Vector3 p, Vector3 q, float radius)
                => gap = Math.Min(gap, OtherSide.Apart(a, b, p, q) - radius);
            Keep(at[3], at[14], .21f);
            Keep(at[14], at[15], .16f);
            Keep(at[4], at[5], .115f);
            Keep(at[8], at[9], .115f);
            Keep(at[5], at[6], .09f);
            Keep(at[9], at[10], .09f);
            Keep(lead.Butt, lead.Tip, .07f);
            Keep(at[other - 1], lead.Grip, .10f);
            var fore = Vector3.Lerp(elbow, guard.Grip, .25f);
            gap = Math.Min(gap, OtherSide.Apart(fore, guard.Grip, at[3], at[14]) - .18f);
            gap = Math.Min(gap, OtherSide.Apart(elbow, guard.Grip, lead.Butt, lead.Tip) - .095f);
            return Math.Min(gap, OtherSide.Apart(fore, guard.Grip, at[other - 1], lead.Grip) - .13f);
        }

        static Quaternion Floor(Vector3 blade, float height)
        {
            float length = Math.Max(.01f, blade.Length());
            float up = MathF.Asin(Math.Clamp((.10f - height) / length, -1, 1))
                     - MathF.Asin(Math.Clamp(blade.Y / length, -1, 1));
            var axis = Vector3.Cross(blade, Vector3.UnitY);
            axis = axis.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(axis);
            return Quaternion.CreateFromAxisAngle(axis, Math.Clamp(up, 0, 1.2f));
        }

        public Sword Fit(Vector3[] at, int hand, Sword guard, Sword lead, float dt, bool aimed = false)
        {
            if (_hand != hand) { Reset(); _hand = hand; }
            int active = hand == 24 ? 19 : 24;
            var pivot = at[active];
            float tail = lead.Tail;
            LeadShoulder = Quaternion.Identity;
            LeadWrist = aimed ? Quaternion.Identity : Floor(lead.Tip - pivot, pivot.Y);
            lead = new Sword(pivot + Vector3.Transform(lead.Grip - pivot, LeadWrist),
                             pivot + Vector3.Transform(lead.Tip - pivot, LeadWrist));
            // The newer falchion backswing can bring the edge close to the ribs.
            // Turn only as far as necessary, keeping the hilt on the same wrist.
            float clearance = OtherSide.Apart(lead.Grip, lead.Tip, at[3], at[14]);
            if (!aimed && clearance < .20f)
            {
                var original = lead;
                var pitch = LeadWrist;
                var axis = Vector3.Cross(lead.Tip - pivot, lead.Grip - at[14]);
                if (axis.LengthSquared() > 1e-8f)
                {
                    axis = Vector3.Normalize(axis);
                    for (int i = 1; i <= 8 && clearance < .20f; i++)
                    {
                        var q = Quaternion.CreateFromAxisAngle(axis, i * .05f);
                        var candidate = new Sword(pivot + Vector3.Transform(original.Grip - pivot, q),
                                                  pivot + Vector3.Transform(original.Tip - pivot, q));
                        float space = OtherSide.Apart(candidate.Grip, candidate.Tip, at[3], at[14]);
                        if (space <= clearance || candidate.Tip.Y < .055f) continue;
                        clearance = space;
                        lead = candidate;
                        LeadWrist = q * pitch;
                    }
                }
            }
            // The lowered pistol may graze the thigh at the start of the lift.
            // Leave a raised barrel alone so the aim and muzzle event agree.
            if (aimed && lead.Tip.Y < at[3].Y)
            {
                float leg = Math.Min(OtherSide.Apart(lead.Grip, lead.Tip, at[8], at[9]),
                                     OtherSide.Apart(lead.Grip, lead.Tip, at[4], at[5]));
                leg = Math.Min(leg, Math.Min(OtherSide.Apart(lead.Grip, lead.Tip, at[9], at[10]),
                                             OtherSide.Apart(lead.Grip, lead.Tip, at[5], at[6])));
                if (leg < .12f)
                {
                    var ray = lead.Tip - pivot;
                    var away = Vector3.Normalize(hand == 19 ? at[8] - at[4] : at[4] - at[8]);
                    LeadWrist = OtherSide.Between(ray, ray + away * (.12f - leg) * 2f);
                    lead = new Sword(pivot + Vector3.Transform(lead.Grip - pivot, LeadWrist),
                                     pivot + Vector3.Transform(ray, LeadWrist));
                }
            }
            // A haft or pommel can extend behind the grip. Open the striking elbow
            // without yawing the edge away from the contact point.
            lead = new Sword(lead.Grip, lead.Tip, tail);
            if (tail > 0f)
            {
                float Margin(Sword s)
                {
                    var butt = s.Butt;
                    float m = OtherSide.Apart(butt, s.Tip, at[3], at[14]) - .19f;
                    for (int k = 4; k <= 8; k += 4)
                    {
                        m = Math.Min(m, OtherSide.Apart(butt, s.Tip, at[k], at[k + 1]) - .10f);
                        m = Math.Min(m, OtherSide.Apart(butt, s.Tip, at[k + 1], at[k + 2]) - .10f);
                    }
                    return Math.Min(m, Math.Min(butt.Y, s.Tip.Y) - .055f);
                }
                float margin = Margin(lead);
                if (margin < 0f)
                {
                    var start = lead;
                    var shoulderAt = at[active - 2];
                    var armRay = pivot - shoulderAt;
                    var outwards = Vector3.Normalize(shoulderAt - at[hand - 2]);
                    // If the shoulder already points outwards, a further lateral
                    // reach barely moves the pommel. Try lifting the arm as well.
                    for (int i = 1; i <= 8 && margin < 0f; i++)
                    for (int direction = 0; direction < 4 && margin < 0f; direction++)
                    {
                        var offset = direction switch
                        {
                            0 => outwards,
                            1 => Vector3.UnitY,
                            2 => Vector3.UnitZ,
                            _ => -Vector3.UnitZ
                        };
                        var lift = OtherSide.Between(armRay, armRay + offset * (.04f * i));
                        var delta = Vector3.Transform(armRay, lift) - armRay;
                        var candidate = new Sword(start.Grip + delta, start.Tip + delta, tail);
                        float space = Margin(candidate);
                        if (space <= margin) continue;
                        LeadShoulder = lift;
                        lead = candidate;
                        margin = space;
                    }
                    LeadWrist *= Quaternion.Inverse(LeadShoulder);
                }
            }
            var shoulder = at[hand - 2];
            var elbow = at[hand - 1];
            var wrist = at[hand];
            var across = shoulder - at[hand == 24 ? 17 : 22];
            var outward = Vector3.Normalize(across);
            var upper = OtherSide.Between(wrist - shoulder, wrist - shoulder + outward * .32f);
            float best = float.MaxValue;
            var arm = Quaternion.Identity;
            var palm = Quaternion.Identity;
            // Do not chase individual candidate directions on successive frames.
            float Cost(Quaternion a, Quaternion b) => 1f - Math.Abs(Quaternion.Dot(a, b));
            float Try(Quaternion lift, Quaternion turn)
            {
                var joint = shoulder + Vector3.Transform(wrist - shoulder, lift);
                var fore = shoulder + Vector3.Transform(elbow - shoulder, lift);
                var q = turn * lift;
                var hilt = joint + Vector3.Transform(guard.Grip - wrist, q);
                var tip = joint + Vector3.Transform(guard.Tip - wrist, q);
                float space = Space(at, hand, fore, new Sword(hilt, tip, guard.Tail), lead);
                float score = Math.Max(0, .02f - space) * 25f +
                    2f * Cost(lift, Quaternion.Identity) + Cost(turn, Quaternion.Identity) +
                    .6f * (Cost(lift, Shoulder) + Cost(turn, Wrist));
                if (score < best) { best = score; arm = lift; palm = turn; }
                return space;
            }

            float relax = Math.Clamp(dt * 12f, 0, 1);
            var home = Quaternion.Slerp(Shoulder, Quaternion.Identity, relax);
            var straight = Quaternion.Slerp(Wrist, Quaternion.Identity, relax);
            if (Try(home, straight) < .02f)
            {
                Try(Shoulder, Wrist);
                for (int i = 0; i <= 3; i++)
                {
                    var lift = Quaternion.Slerp(Quaternion.Identity, upper, i / 3f);
                    var blade = Vector3.Transform(guard.Tip - wrist, lift);
                    float height = (shoulder + Vector3.Transform(wrist - shoulder, lift)).Y;
                    // Smallest upward pitch that clears the floor, then yaw around obstacles.
                    var pitch = Floor(blade, height);
                    var axis = Vector3.Cross(blade, Vector3.UnitY);
                    axis = axis.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(axis);
                    if (Try(lift, pitch) >= .02f) continue;
                    for (int j = 1; j <= 5; j++)
                    {
                        float angle = j * .18f;
                        Try(lift, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle) * pitch);
                        Try(lift, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -angle) * pitch);
                        Try(lift, Quaternion.CreateFromAxisAngle(axis, angle) * pitch);
                    }
                }
            }
            // A cross-body cut can trap the guarding elbow behind the blade.
            // Move the guard forward or back if opening sideways was insufficient.
            if (best > .35f)
            {
                var forward = Vector3.Cross(outward, Vector3.UnitY);
                for (float offset = -.25f; offset <= .25f; offset += .5f)
                {
                    var lift = OtherSide.Between(wrist - shoulder,
                        wrist - shoulder + outward * .28f + forward * offset);
                    var blade = Vector3.Transform(guard.Tip - wrist, lift);
                    Try(lift, Floor(blade, (shoulder + Vector3.Transform(wrist - shoulder, lift)).Y));
                }
            }
            Shoulder = arm;
            Wrist = palm;
            return lead;
        }
    }
}
