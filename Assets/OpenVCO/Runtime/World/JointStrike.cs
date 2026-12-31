using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    // Both weapons in one blow. The primary 0.70 clip gives the clock, the hit marker and the length, each school's
    // clip the extended arm. The body is ours: it winds up away from the target, then pelvis, chest, arm and weapon
    // arrive one after the other, go past the target and settle in the guard.
    public sealed partial class OtherSide
    {
        /// <summary>Different joint strikes: from above, from both sides, one hand after the other.</summary>
        public const int JointForms = 3;

        /// <summary>Clip frames by which the second blade follows the first. A pistol fires on the marker.</summary>
        /// <paramref name="after"/>: frames the clip has after its marker; a short one leaves no room for a late hand.
        /// Two weapons of one kind are hard to tell apart, there the second one keeps a frame more distance.
        public static float Lag(int form, int second, int after, int main = 0) => second == 5 ? 0f : (form == 2 && after > 6 ? 2f : 1f) + (main == second && form == 0 && after > 7 ? SameKind : 0f);
        const float SameKind = 1f;

        /// <summary>How far a blade reaches, metres: a monster, another captain (the server's CombatRuleSet.MeleeReach and PvpRules.MeleeReach).</summary>
        public const float BladeReach = 2.5f, BladeReachCaptain = 3.5f;

        /// <summary>A pistol in the right hand also fires from afar: the blade in the left joins in only where it reaches him.
        /// A <paramref name="distance"/> below 0 is unknown, then the pistol fires alone. All other pairs strike together anywhere.</summary>
        internal static bool Reaches(int main, int left, float distance, bool captain) =>
            main != 5 || left == 5 || distance >= 0f && distance <= (captain ? BladeReachCaptain : BladeReach);

        /// <summary>Every third blow in which both weapons reach is one with both.</summary>
        internal static bool Joint(ref int blows, int main, int left, float distance, bool captain) =>
            Reaches(main, left, distance, captain) && ++blows % 3 == 0;

        /// <summary>How far away the one is whom a figure faces, places seen from the figure; -1 when nobody is there, or when someone
        /// out of a blade's reach stands on the same line and may be the one. The server turns a figure to its target before a blow.</summary>
        internal static (float Distance, bool Captain) Faced(IEnumerable<(float X, float Z, bool Captain)> others, float yaw)
        {
            const float farthest = 20f, beside = .6f, spread = .07f;
            float sin = MathF.Sin(yaw * MathF.PI / 180f), cos = MathF.Cos(yaw * MathF.PI / 180f);
            (float Distance, bool Captain) found = (-1f, false);
            foreach (var o in others)
            {
                float ahead = o.X * sin + o.Z * cos, side = MathF.Abs(o.X * cos - o.Z * sin), distance = MathF.Sqrt(o.X * o.X + o.Z * o.Z);
                if (distance > farthest || distance > beside && (ahead <= 0f || side > beside + spread * ahead)) continue;
                if (distance > (o.Captain ? BladeReachCaptain : BladeReach)) return (-1f, false);
                if (found.Distance < 0f || distance < found.Distance) found = (distance, o.Captain);
            }
            return found;
        }

        /// <summary>The next call of a clip that is due at <paramref name="now"/>, in order and each one once.</summary>
        internal static bool Due(List<(float At, AnimationEvent Event)> calls, ref int fired, float now, out AnimationEvent call)
        {
            call = null;
            if (calls == null || fired >= calls.Count || now < calls[fired].At) return false;
            call = calls[fired++].Event;
            return true;
        }

        /// <summary>Clip frames from the click of the hammer to the shot, 0.4 s (ours: no clip of 0.70 shows the hammer drawn).</summary>
        internal const int HammerLead = 6;

        /// <summary>The sound of cocking a pistol. 0.70 has none: ours, made in code (tools/weapon-sounds), chosen by the owner.</summary>
        internal const string HammerSound = "own/cock-pistol";
        /// <summary>The heavier lock of a musket, before each plain shot of a long gun; ours as well. No bolt after it: these guns have none.</summary>
        internal const string LockSound = "own/cock-musket";
        /// <summary>Volume of our own locks (ours): the shot is far louder. The files are levelled for it.</summary>
        internal const float CockLoudness = .5f;

        /// <summary>What is heard when the weapon of a plain shot is cocked; null for every other clip.</summary>
        internal static string Cocking(AnimationClip clip) => clip == null ? null
            : clip.Name.StartsWith("attack5_", StringComparison.OrdinalIgnoreCase) ? HammerSound
            : clip.Name.StartsWith("attack6_", StringComparison.OrdinalIgnoreCase) ? LockSound : null;

        /// <summary>The frame at which the hammer of a gun in the right hand is drawn, on the way up to a plain shot; -1 for every other clip.</summary>
        internal static int Hammer(AnimationClip clip)
        {
            if (Cocking(clip) == null) return -1;
            foreach (var e in clip.Events)
                if (string.Equals(e.Name?.Trim(), "pat39", StringComparison.OrdinalIgnoreCase)) return Math.Max(0, e.ClampedFrame(clip) - clip.StartFrame - HammerLead);
            return -1;
        }

        static bool Marks(AnimationEvent e)
        {
            string n = (e.Name ?? "").Trim();
            return n.StartsWith("asub", StringComparison.OrdinalIgnoreCase) || n.StartsWith("pat", StringComparison.OrdinalIgnoreCase);
        }

        static float FirstMark(List<(float At, AnimationEvent Event)> calls)
        {
            foreach (var c in calls) if (Marks(c.Event)) return c.At;
            return -1f;
        }

        /// <summary>The captain's own shout ("t, 133, s_head"), which 0.70 has at the contact of many blows.</summary>
        internal static bool Shout(AnimationEvent e) => (e.Name ?? "").Replace(" ", "").EndsWith(",s_head", StringComparison.OrdinalIgnoreCase);

        /// <summary>A plain blow's calls on the clock of an arm that strikes at <paramref name="hit"/>.</summary>
        internal static List<(float At, AnimationEvent Event)> Fitted(List<(float At, AnimationEvent Event)> calls, float hit, float length)
        {
            float first = FirstMark(calls), scale = first > 0f ? hit / first : 1f;
            var fitted = new List<(float, AnimationEvent)>();
            foreach (var c in calls) fitted.Add((MathF.Min(c.At * scale, length), c.Event));
            return fitted;
        }

        /// <summary>What is heard of the second blade in a joint strike, in clip frames of that strike: the calls of its school's plain
        /// blow around its own contact. Sounds only, the damage stays with the first weapon. There is one captain: he does not shout
        /// again when the first weapon's clip has his shout.</summary>
        internal static List<(float At, AnimationEvent Event)> SecondSounds(List<(float At, AnimationEvent Event)> plain,
            List<(float At, AnimationEvent Event)> main, float contact)
        {
            var calls = new List<(float, AnimationEvent)>();
            float hit = FirstMark(plain);
            if (hit < 0f) return calls;
            bool shouted = main.Exists(c => Shout(c.Event));
            foreach (var c in plain)
                if (!(shouted && Shout(c.Event))) calls.Add((MathF.Max(0f, contact + (c.At - hit) * Fps), c.Event));
            return calls;
        }

        /// <summary>The same sound twice at one moment is only 3 dB louder than once, not 6.</summary>
        internal static float SecondLoudness(bool sameSound, bool sameMoment) => sameSound && sameMoment ? .41f : 1f;

        /// <summary>When each part of the body moves, in clip frames. A part that is "early" arrives that much before the hit.</summary>
        readonly struct Tempo
        {
            readonly float _start, _lead, _hit, _follow, _back, _last, _drive;
            public Tempo(int hit, int last, bool heavy)
            {
                _hit = hit; _last = last;
                // a clip with a late marker waits in its guard first, a blow is no slower for it
                _lead = MathF.Min(hit, heavy ? 13f : 11f);
                _start = hit - _lead;
                // an axe is slow to start, a blade quick
                _drive = _lead * (heavy ? .44f : .37f);
                float left = last - hit;
                _follow = MathF.Min(heavy ? 3f : 2.6f, left * .4f);
                _back = MathF.Min(heavy ? 7.5f : 7f, left - _follow);
            }
            /// <summary>From here on the weapons go back to the guard.</summary>
            public float Home => _hit + _follow * .9f;
            public float Again => MathF.Min(_last, Home + _back * .8f);
            public float Start => _start;
            public float Lead => _lead;
            /// <summary>The blow itself takes the last part of the way to the marker.</summary>
            public float Drive(float f, float early) => Even((f - _hit + _drive + early) / _drive);
            public float Wind(float f, float early) => Even((f - _start) / (_lead * .5f - early * .5f)) * (1f - Drive(f, early));
            public float Rest(float f, float early) => Even((f - _hit - _follow + early) / _back);
            /// <summary>Past the target and a little back again.</summary>
            public float After(float f) => MathF.Sin(MathF.PI * Math.Clamp((f - _hit) / MathF.Max(2f, _follow + _back * .6f), 0f, 1f));
            /// <summary>The last small sway behind the guard before he stands.</summary>
            public float Settle(float f)
            {
                float from = _hit + _follow + _back * .62f;
                return from >= _last - 1f ? 0f : MathF.Sin(MathF.PI * Math.Clamp((f - from) / (_last - from), 0f, 1f));
            }
        }

        // How far the body goes with it, metres and radians: back and up, forward and down, twist, bend.
        readonly struct Weight
        {
            public readonly float Back, Rise, Forward, Drop, Wind, Through, Arch, Bow, Side;
            Weight(float back, float rise, float forward, float drop, float wind, float through, float arch, float bow, float side)
            { Back = back; Rise = rise; Forward = forward; Drop = drop; Wind = wind; Through = through; Arch = arch; Bow = bow; Side = side; }
            public static Weight Of(int main, int left, int form)
            {
                if (main == 5 && left == 5) return new Weight(.05f, .01f, .10f, .07f, .10f, .06f, .08f, .30f, 0f);
                float k = main == 8 || left == 8 ? 1.12f : main == 5 || left == 5 ? .92f : 1f;
                return form switch
                {
                    0 => new Weight(.085f * k, .025f, .24f, .13f * k, .16f, .16f, .26f * k, .62f * k, 0f),
                    1 => new Weight(.075f * k, 0f, .23f, .15f * k, .30f * k, .34f * k, .20f, .62f * k, .035f),
                    _ => new Weight(.078f * k, 0f, .25f, .11f * k, .52f * k, .46f * k, .16f, .58f * k, .05f),
                };
            }
        }

        /// <summary>Two blades go one short step forward, metres. The figure itself stays where the server has it.</summary>
        public static float StepOf(int main, int left) => main is 2 or 4 && left is 2 or 4 ? .22f : 0f;

        float _leave, _left, _home, _again;
        /// <summary>How much of the guard (<see cref="PairGuard"/>) shows in this frame of a joint strike: he leaves it as he winds
        /// up and comes back to it, without the clip's own low guard in between.</summary>
        public float GuardShare(float frame) => MathF.Max(1f - Even((frame - _leave) / MathF.Max(1f, _left - _leave)),
            Even((frame - _home) / MathF.Max(1f, _again - _home)));

        /// <summary>How far a plain blow of the right hand has come back to the guard: a stroke of ours by its own tempo, a clip of 0.70 in its last pictures.</summary>
        public static float Return(OtherSide made, float frame, int last) => made != null && made._again > made._home ? Even((frame - made._home) / MathF.Max(1f, made._again - made._home))
            : Even((frame - last + 6f) / 6f);

        const float MostWaist = .62f;
        static float Bounded(float v, float least, float most)
        {
            float middle = (least + most) / 2f, half = (most - least) / 2f, x = MathF.Abs(v - middle) / half;
            return x <= .7f ? v : middle + MathF.Sign(v - middle) * half * (.7f + .3f * MathF.Tanh((x - .7f) / .3f));
        }

        static OtherSide JointBody(Skeleton skeleton, AnimationClip clip, AnimationClip guard, int main, int left, int form, out int hit, out Tempo tempo)
        {
            hit = -1; tempo = default;
            if (clip == null || guard == null || skeleton.BoneCount != Bones) return null;
            foreach (var e in clip.Events)
                if ((clip.Name.StartsWith("attack5_", StringComparison.OrdinalIgnoreCase) ? string.Equals(e.Name?.Trim(), "pat39", StringComparison.OrdinalIgnoreCase) : Strikes(e.Name))
                    && (hit < 0 || e.Frame < hit)) hit = e.Frame;
            if (hit <= clip.StartFrame || hit >= clip.EndFrame) return null;
            hit -= clip.StartFrame;
            int last = clip.EndFrame - clip.StartFrame, footing = guard.StartFrame, n = last + 1;
            var an = skeleton.Animation;
            if (clip.StartFrame < 0 || clip.EndFrame >= an.FrameCount || footing < 0 || footing >= an.FrameCount) return null;
            var made = new OtherSide { _skeleton = skeleton, Turns = new Quaternion[n][], Root = new Vector3[n], Ankles = new Vector3[n][], Hinges = new Vector3[2] };
            var bind = new Quaternion[Bones];
            var own = new Quaternion[Bones];
            var stand = new Vector3[Bones];
            Pose(skeleton, 0, bind, stand);
            Pose(skeleton, footing, own, stand);
            for (int side = 0; side < 2; side++)
            {
                var joint = an.Rotations[Legs[side][1]];
                var hinge = Vector3.Zero;
                for (int f = clip.StartFrame; f <= clip.EndFrame; f++)
                {
                    var q = joint[f] * Quaternion.Inverse(joint[0]);
                    var axis = new Vector3(q.X, q.Y, q.Z);
                    if (axis.LengthSquared() > hinge.LengthSquared()) hinge = axis;
                }
                made.Hinges[side] = hinge.LengthSquared() > .0001f ? Vector3.Normalize(hinge)
                    : Vector3.Transform(Vector3.UnitX, Quaternion.Inverse(bind[Legs[side][0]]));
            }
            tempo = new Tempo(hit, last, main == 8 || left == 8);
            made._leave = tempo.Start; made._left = tempo.Start + tempo.Lead * .45f; made._home = tempo.Home; made._again = tempo.Again;
            var weight = Weight.Of(main, left, form);
            // Most guards stand side-on, by up to 77 degrees. The chest squares up to the enemy as it strikes: with the blow's own
            // turn on top of the stance it showed him the back, and both arms had to reach across the body.
            var facing = Vector3.Transform(Vector3.UnitZ, own[Chest] * Quaternion.Inverse(bind[Chest]));
            float side0 = MathF.Atan2(facing.X, facing.Z);
            float square = MathF.Sign(side0) * MathF.Min(MathF.Abs(side0) * .8f, 1.05f);
            // a waist turns no further than in 0.70's own blows; from a side-on stance there is less left to turn through
            float waist = About(Quaternion.Inverse(own[Hips] * Quaternion.Inverse(bind[Hips])) * own[Chest] * Quaternion.Inverse(bind[Chest]), Vector3.UnitY);
            float aside = MathF.Min(1f, MathF.Abs(side0) / .8f), through = weight.Through * (1f - .85f * aside);
            int front = stand[Legs[0][2]].Z > stand[Legs[1][2]].Z + .02f ? 0 : 1;
            float step = StepOf(main, left);
            var turns = new Quaternion[n][];
            var places = new Vector3[n][];
            var lower = new float[n];
            for (int f = 0; f < n; f++)
            {
                const float pelvisEarly = 1.7f, chestEarly = .8f;
                float w = tempo.Wind(f, pelvisEarly), d = tempo.Drive(f, pelvisEarly) * (1f - tempo.Rest(f, .8f));
                float cw = tempo.Wind(f, chestEarly), cd = tempo.Drive(f, chestEarly) * (1f - tempo.Rest(f, 0f));
                float after = tempo.After(f), settle = tempo.Settle(f);
                float yaw = .13f * (d - w) * (1f - aside) - .15f * MathF.Sign(side0) * MathF.Max(d, w) * aside - .02f * settle;
                float twist = through * cd - weight.Wind * cw - square * MathF.Max(cd, cw) + .10f * through * after;
                twist = Bounded(waist + twist, -MostWaist, MostWaist * .72f) - Bounded(waist, -MostWaist, MostWaist * .72f);
                float lean = weight.Bow * cd - weight.Arch * cw + .16f * weight.Bow * after - .05f * settle;
                var turn = turns[f] = new Quaternion[Bones];
                var place = places[f] = (Vector3[])stand.Clone();
                var pelvis = Turn(Vector3.UnitY * yaw);
                for (int b = 0; b < Bones; b++) turn[b] = own[b];
                for (int b = 0; b <= Hips; b++) turn[b] = pelvis * own[b];
                var up = Vector3.Normalize(stand[Chest] - stand[Hips]);
                for (int b = Waist; b <= Chest; b++)
                    turn[b] = Turn(Vector3.UnitX * (lean * (b - Waist + 1) / 3f)) * Turn(up * (twist * (b == Waist ? .25f : b == Chest ? 1f : .62f))) * pelvis * own[b];
                // the eyes stay on the enemy
                turn[Head] = Turn(Vector3.UnitX * (lean * .3f)) * own[Head];
                foreach (int hand in new[] { RightHand, LeftHand })
                    for (int b = hand - 3; b <= hand + 1; b++) turn[b] = Quaternion.Normalize(turn[skeleton.Parents[b]] * an.Rotations[b][footing]);
                var to = stand[Hips] + new Vector3(weight.Side * (cw - cd), weight.Rise * w - weight.Drop * (d + .10f * after) + .012f * settle,
                    weight.Forward * d - weight.Back * w - .10f * weight.Forward * settle);
                Places(skeleton, turn, place);
                place[0] += to - place[Hips];
                Places(skeleton, turn, place);
                var ankles = new[] { stand[Legs[0][2]], stand[Legs[1][2]] };
                if (step > 0f)
                {
                    // one step with the front foot into the blow and back into the guard; the other foot stays
                    float out_ = Even((f - hit + 4.6f) / 4.2f), home = Even((f - hit - 1.6f) / MathF.Max(3f, last - hit - 2.2f));
                    float gone = out_ * (1f - home), lifted = 4f * (out_ * (1f - out_) + home * (1f - home));
                    ankles[front] += new Vector3(0f, .045f * lifted, step * gone);
                    place[0] += new Vector3(0f, 0f, .36f * step * gone);
                    Places(skeleton, turn, place);
                }
                made.Ankles[f] = ankles;
                foreach (var leg in Legs)
                {
                    var ankle = ankles[leg[0] == 4 ? 0 : 1];
                    float reach = MathF.Max(Vector3.Distance(stand[leg[0]], stand[leg[2]]), (skeleton.Offsets[leg[1]].Length() + skeleton.Offsets[leg[2]].Length()) * .97f);
                    var way = place[leg[0]] - ankle;
                    if (way.Length() > reach) lower[f] = MathF.Max(lower[f], way.Y - MathF.Sqrt(MathF.Max(0f, reach * reach - way.X * way.X - way.Z * way.Z)));
                }
                made.Opened = MathF.Max(made.Opened, MathF.Abs(yaw));
            }
            var soft = Softened(lower);
            for (int f = 0; f < n; f++)
            {
                places[f][0].Y -= soft[f];
                Places(skeleton, turns[f], places[f]);
                for (int side = 0; side < 2; side++) Leg(skeleton, made.Hinges[side], turns[f], places[f], Legs[side], made.Ankles[f][side]);
                made.Root[f] = places[f][0];
                made.Lowered = MathF.Max(made.Lowered, soft[f]);
                made.Turns[f] = new Quaternion[Bones];
                made.Turns[f][0] = turns[f][0];
                for (int b = 1; b < Bones; b++) Local(made, turns, f, b, skeleton.Parents[b]);
            }
            return made;
        }

        /// <summary>One blow with both weapons. <paramref name="left"/> 0: the right hand alone, the left keeps its guard.
        /// <paramref name="form"/>: which of the <see cref="JointForms"/>.</summary>
        public static OtherSide Together(Skeleton skeleton, AnimationClip clip, AnimationClip guard,
            AnimationClip secondary, int main, int left, Vector3 barrel, out int hit, int form = 0)
        {
            hit = -1;
            if (secondary == null) return null;
            var motion = JointBody(skeleton, clip, guard, main, left, form, out hit, out var tempo);
            if (motion == null) return null;
            var bind = new Quaternion[Bones];
            var at = new Vector3[Bones];
            Pose(skeleton, 0, bind, at);
            int impact = hit, last = motion.Root.Length - 1;
            void Arm(AnimationClip source, int school, bool other)
            {
                bool gun = school == 5, cut = school is 2 or 8;
                int hand = other ? LeftHand : RightHand;
                float side = other ? 1 : -1;
                Vector3 axis = gun ? barrel : LeftBlade;
                if (!other) axis.Y *= -1;
                var frame = new Quaternion[Bones];
                var best = new Quaternion[Bones];
                var elbow = new Elbow();
                float longest = -1;
                for (int i = source.StartFrame; i <= source.EndFrame; i++)
                {
                    Pose(skeleton, i, frame, at);
                    Quaternion Copy(int b) => other ? Mirrored(frame[Partner(b)] * Quaternion.Inverse(bind[Partner(b)])) * bind[b] : frame[b];
                    elbow.Sample(skeleton, hand, Copy(hand - 2), Copy(hand - 1));
                    var reach = at[RightHand] - at[RightHand - 2];
                    float score = reach.Length() + .25f * reach.Z;
                    if (score <= longest) continue;
                    longest = score;
                    for (int b = hand - 2; b <= hand + 1; b++) best[b] = Copy(b);
                }
                var upper = Vector3.Transform(skeleton.Offsets[hand - 1], best[hand - 2]);
                var lower = Vector3.Transform(skeleton.Offsets[hand], best[hand - 1]);
                float flex = Flexion(upper, lower);
                var straighten = Between(upper + lower, Vector3.UnitZ);
                var align = Between(Vector3.Transform(axis, straighten * best[hand]), Vector3.UnitZ) * straighten;
                bool heavy = school == 8;
                // from above, crossing from both sides, and one after the other: there the first axe comes nearly level, the second from above
                float diagonal = form == 1 ? (heavy ? .52f : .61f) : form == 0 ? .30f : other ? (heavy ? .36f : .45f) : heavy ? .75f : .66f;
                if (cut) align = EdgeRoll(align * best[hand], other, diagonal) * align;
                float lag = other ? Lag(form, school, last - impact, main) : 0f;
                for (int f = 0; f <= last; f++)
                {
                    float t = f - lag;
                    float wind = tempo.Wind(t, 0f), drive = tempo.Drive(t, 0f);
                    if (school == 4 && (main == 8 || left == 8)) drive = MathF.Pow(drive, 1.7f); // beside an axe a thrust waits, then goes
                    float lift = Even((t - tempo.Start) / (tempo.Lead * .6f));
                    float follow = Even((t - impact) / 2f);
                    // both hands are home when the clip ends
                    float rest = MathF.Max(tempo.Rest(t, 0f), Even((f - last + 3f) / 3f));
                    var ready = new Vector3(side * .39f, -.62f, .69f);
                    Vector3 direction, point;
                    float bend, roll = 0f;
                    if (cut)
                    {
                        ChopArc(t, impact, tempo.Lead, other ? 3.3f : 3f, lift, rest, side, diagonal, heavy, out direction, out point, out bend, out roll);
                    }
                    else
                    {
                        // a thrust is drawn back beside the ribs or the shoulder, then goes out straight; a pistol comes up, fires and kicks
                        var start = gun ? new Vector3(side * .54f, -.18f, .76f)
                            : form == 0 ? new Vector3(side * .48f, -.22f, .32f)
                            : form == 1 ? new Vector3(side * .50f, -.62f, .26f)
                            : new Vector3(side * .44f, -.78f, .18f);
                        var end = new Vector3(side * .14f, gun ? .02f : -.46f, .90f);
                        float kick = gun ? Kick(t - impact) : 0f;
                        Vector3 Path(Vector3 contact) => Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(
                            ready, start, lift), contact, drive), end, follow), ready, rest);
                        direction = Path(new Vector3(side * .04f, gun ? -.05f : -.50f, 1));
                        point = Path(new Vector3(0, 0, 1));
                        if (!gun)
                        {
                            // the point stays on the enemy while the arm is drawn back
                            var aim = Vector3.Normalize(new Vector3(side * .10f, form == 0 ? -.10f : .10f, 1f));
                            point = Vector3.Lerp(point, aim, .75f * wind);
                        }
                        direction.Y += .30f * kick;
                        point.Y += .75f * kick;
                        bend = (.54f + (gun ? .63f : 1.05f) * lift) * (1 - drive) + (gun ? .10f + .5f * kick : .34f) * follow + .25f * rest;
                    }
                    var pose = motion.Turns[f];
                    float mostWrist = (cut ? 52f : 65f) - (cut ? 22f : 9f) * Even((t - impact - .5f) / 1.5f);
                    int collar = hand - 3;
                    var chest = motion.At(pose, motion.Root[f], skeleton.Parents[collar]).turn;
                    // Away from the target the arm goes with the chest, at the hit it belongs to the target.
                    var guarded = motion.At(motion.Turns[0], motion.Root[0], skeleton.Parents[collar]).turn;
                    var swung = Quaternion.Slerp(Quaternion.Identity, chest * Quaternion.Inverse(guarded), .55f * wind);
                    direction = Vector3.Transform(direction, swung);
                    if (cut) point = Vector3.Transform(point, swung);
                    elbow.Aim(direction, side, cut ? bend : flex + bend, out var shoulder, out var forearm, .4f * wind - (cut || gun ? 0f : .3f) * follow * (1f - rest));
                    // The collar bone belongs to the chest. Held square to the enemy it was turned up to 87 degrees
                    // against a turned chest, and the skin of the shoulder tore open.
                    pose[collar] = Quaternion.Normalize(Quaternion.Inverse(bind[skeleton.Parents[collar]]) * bind[collar]);
                    var parent = chest * pose[collar];
                    var held = Quaternion.Identity;
                    for (int b = hand - 2; b <= hand + 1; b++)
                    {
                        var world = b == hand - 2 ? shoulder : b == hand - 1 ? forearm :
                            Between(Vector3.UnitZ, point) * Turn(Vector3.UnitZ * roll) * align * best[b];
                        // the wrist bends no further than in 0.70's own blows; what is missing the weapon does not reach
                        if (b == hand)
                        {
                            var along = Vector3.Normalize(Vector3.Transform(skeleton.Offsets[hand], forearm));
                            held = Straightened(skeleton, hand, world, along, mostWrist);
                        }
                        if (b >= hand) world = held * world;
                        pose[b] = Quaternion.Normalize(Quaternion.Inverse(parent) * world);
                        parent = world;
                    }
                }
            }
            Arm(clip, main, false);
            if (left != 0) Arm(secondary, left, true);
            for (int f = 0; f <= last; f++)
            {
                ShoulderRange.Keep(skeleton, motion.Turns[f], false, 1f, Wrist(main is 2 or 8, f, impact));
                if (left != 0) ShoulderRange.Keep(skeleton, motion.Turns[f], true, 1f, Wrist(left is 2 or 8, f, impact + (int)Lag(form, left, last - impact, main)));
            }
            return motion;
        }

        // From the wrist to the grip, in the right hand's space (0.70's weapon mounts of both figures).
        static readonly Vector3 Grip = Vector3.Normalize(new Vector3(.111f, .0157f, -.0278f));

        // up at once, down slowly
        static float Kick(float after) => after <= 0f ? 0f : after < 1f ? after : MathF.Exp(-(after - 1f) / 2.2f);

        // As CutArc, with a clock of its own: the weapon goes up and back over the shoulder, waits there for the
        // chest, comes down through the target and swings out before the arm takes it home.
        static void ChopArc(float f, int hit, float lead, float shortest, float lift, float recover, float side, float diagonal, bool heavy,
            out Vector3 arm, out Vector3 edge, out float bend, out float roll)
        {
            float before = Math.Clamp((hit - f) / Math.Clamp(lead * .36f, shortest, heavy ? 3.7f : shortest), 0f, 1f);
            float after = Math.Clamp((f - hit) / (heavy ? 3.4f : 2.6f), 0f, 1f);
            float rise = MathF.Sin(before * MathF.PI * .5f);
            float fall = MathF.Sin(after * MathF.PI * .5f);
            float cock = heavy ? 1.8f : 1.7f;
            var low = new Vector3(side * .36f, -.84f, .52f);
            var carry = new Vector3(side * .48f, .26f, .87f);
            var high = new Vector3(side * .50f, heavy ? .42f : .28f, .76f);
            var through = new Vector3(side * .16f, -.69f, .73f);
            var swing = new Vector3(side * diagonal, MathF.Sqrt(1f - diagonal * diagonal), 0);
            float pitch = cock * rise - (heavy ? .46f : .38f) * fall + .075f;
            var shaft = swing * MathF.Sin(pitch) + Vector3.UnitZ * MathF.Cos(pitch);
            shaft.X += side * (.025f + .15f * fall);
            var delivery = Vector3.Lerp(through, high, rise * rise);
            arm = Vector3.Lerp(Vector3.Lerp(low, delivery, lift), low, fall * .80f + recover * .20f);
            edge = Vector3.Lerp(Vector3.Lerp(carry, shaft, lift), carry, recover);
            bend = .14f + (heavy ? 1.05f : .85f) * rise + .34f * fall;
            roll = side * (.20f + (.16f + .50f * diagonal) * Math.Max(fall, 1f - lift));
        }
    }
}
