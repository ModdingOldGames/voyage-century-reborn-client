using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// A 0.70 blow struck with the other hand, made at run time from the player's own clip.
    /// Keep the main weapon's guard and one supporting foot, then solve the knees under the moving hips.
    /// The striking arm follows the mirrored clip or sweeps through the target for a redirected blow.
    /// Only for the two player skeletons (26 bones). Rotations are the skeleton's own, as the .an file has them.
    /// </summary>
    public sealed partial class OtherSide
    {
        public const int Bones = 26, Hips = 3;

        // A single pistol's narrow stance crosses the knees on a left lunge.
        // Paired pistols and pistol + blade share the wider sword guard between shots.
        public static string GuardClip(int main) => main is 2 or 8 ? "attacking2" : "attacking4";
        // OVR812 and OVR814 use the generic blade mount (stance 4)
        // but the item table and their cut tracks belong to the falchion school.
        public static int OffhandStance(int stance, string move)
            => stance is 2 or 4 ? (move == "cut" ? 2 : stance) : 5;

        /// <summary>The most a collar bone may be off the skeleton's first frame, degrees, for a movement file to have the skeleton's axes.
        /// 0.70's newer movement set holds the shoulders otherwise in that frame: 23 degrees with the man, 13 with the woman.</summary>
        public const float SameAxes = 30f;
        /// <summary>Thigh, calf, foot, toes of the right and the left leg.</summary>
        public static readonly int[][] Legs = { new[] { 4, 5, 6, 7 }, new[] { 8, 9, 10, 11 } };

        /// <summary>Frame, then bone: the turn against its parent.</summary>
        public Quaternion[][] Turns;
        Skeleton _skeleton;
        bool _pairedPistol;
        public const float FadeIn = .13f, FadeOut = .17f, Fps = 15f;
        public float Duration => (Root.Length - 1) / Fps;

        // Sample the same blend in the player and in the offline checks. The caller owns the pose buffers.
        public void Blend(Quaternion[] pose, ref Vector3 root, float time, float weight)
        {
            float frame = Math.Clamp(time * Fps, 0f, Root.Length - 1), w = Even(weight);
            // A planted shooting guard gives the knee less room to recover
            // during an interruption. Distribute the turn over more of the blend.
            if (_pairedPistol) w += .35f * (Even(w) - w);
            int a = (int)frame, b = Math.Min(a + 1, Root.Length - 1);
            float part = frame - a;
            var right = At(pose, root, 6).place;
            var left = At(pose, root, 10).place;
            for (int i = 0; i < Bones; i++)
                pose[i] = Quaternion.Slerp(pose[i], Quaternion.Slerp(Turns[a][i], Turns[b][i], part), w);
            root = Vector3.Lerp(root, Vector3.Lerp(Root[a], Root[b], part), w);
            for (int side = 0; side < 2; side++)
            {
                int thigh = Legs[side][0], shin = thigh + 1, foot = thigh + 2;
                var ankle = Vector3.Lerp(side == 0 ? right : left, Vector3.Lerp(Ankles[a][side], Ankles[b][side], part), w);
                var hip = At(pose, root, thigh);
                var end = At(pose, root, foot);
                if (Vector3.DistanceSquared(end.place, ankle) < 1e-8f) continue;
                var above = hip.turn * Quaternion.Inverse(pose[thigh]);
                Bend(ref hip.turn, ref pose[shin], Hinges[side], hip.place, ankle, _skeleton.Offsets[shin], _skeleton.Offsets[foot]);
                pose[thigh] = Quaternion.Normalize(Quaternion.Inverse(above) * hip.turn);
                pose[foot] = Quaternion.Normalize(Quaternion.Inverse(hip.turn * pose[shin]) * end.turn);
            }
        }

        (Vector3 place, Quaternion turn) At(Quaternion[] pose, Vector3 root, int bone)
        {
            var place = Vector3.Zero;
            var turn = Quaternion.Identity;
            for (int i = bone; i >= 0; i = _skeleton.Parents[i])
            {
                place = (i == 0 ? root : _skeleton.Offsets[i]) + Vector3.Transform(place, pose[i]);
                turn = pose[i] * turn;
                if (i == 0) break;
            }
            return (place, turn);
        }

        // A paired pistol opens into attacking4 from standing0. The two
        // stances put the feet nearly half a metre apart. Move one sole
        // at a time and preserve each knee's hinge during the weight shift.
        internal sealed class GuardStep
        {
            readonly float _startPhase;
            public float Duration => .48f * (1f - _startPhase);
            public float Phase(float progress) => _startPhase + (1f - _startPhase) * progress;
            public readonly Quaternion[] From = new Quaternion[12], To = new Quaternion[12];
            public Vector3 Start;
            readonly OtherSide _rig;
            readonly bool _opening;
            readonly Vector3[] _hinge = new Vector3[2];

            public GuardStep(Skeleton skeleton, bool opening, float startPhase = 0f)
            {
                _startPhase = startPhase;
                _rig = new OtherSide { _skeleton = skeleton };
                _opening = opening;
                for (int side = 0; side < 2; side++)
                {
                    var joint = skeleton.Animation.Rotations[Legs[side][1]];
                    var inverse = Quaternion.Inverse(joint[0]);
                    var axis = Vector3.Zero;
                    foreach (var key in joint)
                    {
                        var q = key * inverse;
                        var v = new Vector3(q.X, q.Y, q.Z);
                        if (v.LengthSquared() > axis.LengthSquared()) axis = v;
                        if (axis.LengthSquared() > .15f) break;
                    }
                    _hinge[side] = axis.LengthSquared() > .0001f ? Vector3.Normalize(axis) : Vector3.UnitX;
                }
            }

            public (Vector3 place, Quaternion turn) Foot(int side, Vector3 root) =>
                _rig.At(To, root, Legs[side][2]);

            public Vector3 Blend(Vector3 end, float progress)
            {
                var a = Foot(0, end);
                var b = Foot(1, end);
                // A second Z reverses the unfinished step. Start at the displayed
                // pose and cover just the remaining fraction of the original path.
                // Restricting a parabola to a shorter interval scales the height
                // above its chord by the square of that interval.
                float phase = Phase(progress);
                float span = Even(1f - _startPhase);
                float body = span > 0f ? 1f - Even(1f - phase) / span : progress;
                var root = Vector3.Lerp(Start, end, body);
                // Give the supporting knee room as the hips move over it.
                root.Y -= .14f * span * span * body * (1f - body);
                for (int j = 0; j < To.Length; j++) To[j] = Quaternion.Slerp(From[j], To[j], body);
                for (int side = 0; side < 2; side++)
                {
                    int thigh = Legs[side][0], shin = thigh + 1, foot = thigh + 2;
                    var before = _rig.At(From, Start, foot);
                    var after = side == 0 ? a : b;
                    int finish = _opening == (side == 0) ? 1 : 2;
                    float travel = Even(finish - 2f * _startPhase);
                    float step = travel > 0f ? 1f - Even(finish - 2f * phase) / travel : body;
                    var ankle = Vector3.Lerp(before.place, after.place, step);
                    ankle.Y += .25f * travel * travel * step * (1f - step);
                    var hip = _rig.At(To, root, thigh);
                    var above = hip.turn * Quaternion.Inverse(To[thigh]);
                    var offsets = _rig._skeleton.Offsets;
                    Bend(ref hip.turn, ref To[shin], _hinge[side], hip.place, ankle, offsets[shin], offsets[foot]);
                    To[thigh] = Quaternion.Normalize(Quaternion.Inverse(above) * hip.turn);
                    var sole = Quaternion.Slerp(before.turn, after.turn, step);
                    To[foot] = Quaternion.Normalize(Quaternion.Inverse(hip.turn * To[shin]) * sole);
                }
                return root;
            }
        }

        public Vector3[] Root;
        /// <summary>Where the right and the left ankle stand, in the figure's space.</summary>
        public Vector3[][] Ankles;
        /// <summary>The axis the right and the left knee bend about, in the thigh's space.</summary>
        public Vector3[] Hinges;
        /// <summary>The bone on the other side; the middle ones are their own.</summary>
        public static int Partner(int bone) => bone >= 4 && bone <= 7 ? bone + 4 : bone >= 8 && bone <= 11 ? bone - 4 : bone >= 16 && bone <= 20 ? bone + 5 : bone >= 21 && bone <= 25 ? bone - 5 : bone;

        static Quaternion Mirrored(Quaternion q) => new Quaternion(q.X, -q.Y, -q.Z, q.W);
        static Vector3 Mirrored(Vector3 v) => new Vector3(-v.X, v.Y, v.Z);

        // Keep the gun arm, aim, clip duration and events of the original shot.
        // Transfer weight over the paired guard so a right shot and a left strike
        // never have to exchange the lead foot during one crossfade.
        public static OtherSide PairedShot(Skeleton skeleton, AnimationClip clip, AnimationClip stance)
        {
            if (clip == null || !(clip.Name.StartsWith("attack5_", StringComparison.OrdinalIgnoreCase) ||
                clip.Name.StartsWith("skill5_", StringComparison.OrdinalIgnoreCase))) return null;
            return Make(skeleton, clip, stance, false, 0, out _, 0, true);
        }

        /// <summary>Build a left blow on the main weapon's footing. Keep the source hit time for blades.
        /// Pistols have a five-frame lead-in and aim from the main weapon's guard.</summary>
        public static OtherSide Of(Skeleton skeleton, AnimationClip clip, AnimationClip stanceClip, bool modern, float guard, out int hit, float second = .65f, bool cutting = false, int main = 0)
            => Make(skeleton, clip, stanceClip, modern, guard, out hit, second, false, cutting: cutting, main: main);

        static OtherSide Make(Skeleton skeleton, AnimationClip clip, AnimationClip stanceClip, bool modern,
            float guard, out int hit, float second, bool rightShot, bool pairedStrike = false, bool cutting = false, int main = 0)
        {
            hit = -1;
            if (clip == null || stanceClip == null) return null;
            foreach (var e in clip.Events)
                if ((rightShot && (!pairedStrike || clip.Name.StartsWith("attack5_")) ? string.Equals(e.Name?.Trim(), "pat39", StringComparison.OrdinalIgnoreCase) : Strikes(e.Name)) && (hit < 0 || e.Frame < hit)) hit = e.Frame;
            if (hit <= clip.StartFrame || hit >= clip.EndFrame) return null;
            bool pistol = rightShot || clip.Name.StartsWith("attack5_", StringComparison.OrdinalIgnoreCase);
            bool thrust = clip.Name.StartsWith("attack4_", StringComparison.OrdinalIgnoreCase);
            int first = pistol && !rightShot ? Math.Max(clip.StartFrame, hit - 5) : clip.StartFrame;
            hit -= first;
            int last = clip.EndFrame, footing = stanceClip.StartFrame;
            bool fromGuard = modern || pistol;
            var an = skeleton.Animation;
            if (skeleton.BoneCount != Bones || first < 0 || last >= an.FrameCount || footing < 0 || footing >= an.FrameCount) return null;
            int n = last - first + 1;
            var made = new OtherSide { _skeleton = skeleton, _pairedPistol = guard == 0f && !pistol, Turns = new Quaternion[n][], Root = new Vector3[n], Ankles = new Vector3[n][], Hinges = new Vector3[2] };
            var bind = new Quaternion[Bones];
            var at = new Vector3[Bones];
            Pose(skeleton, 0, bind, at);
            // The strongest bend gives the most stable hinge direction, in the thigh's local axes.
            for (int side = 0; side < 2; side++)
            {
                var joint = an.Rotations[Legs[side][1]];
                var hinge = Vector3.Zero;
                for (int f = first; f <= last; f++)
                {
                    var q = joint[f] * Quaternion.Inverse(joint[0]);
                    var axis = new Vector3(q.X, q.Y, q.Z);
                    if (axis.LengthSquared() > hinge.LengthSquared()) hinge = axis;
                }
                made.Hinges[side] = hinge.LengthSquared() > .0001f ? Vector3.Normalize(hinge)
                    : Vector3.Transform(Vector3.UnitX, Quaternion.Inverse(bind[Legs[side][0]]));
            }
            var world = new Quaternion[n][];
            var places = new Vector3[n][];
            var arms = new Quaternion[n][]; // the clip itself
            var hips = new float[n]; // its pelvis and its waist
            var waist = new float[n];
            for (int f = 0; f < n; f++)
            {
                Pose(skeleton, first + f, arms[f] = new Quaternion[Bones], places[f] = new Vector3[Bones]);
                world[f] = (Quaternion[])arms[f].Clone();
                if (fromGuard) Pose(skeleton, footing, world[f], places[f]);
                var pelvis = world[f][Hips] * Quaternion.Inverse(bind[Hips]);
                hips[f] = About(pelvis, Vector3.UnitY);
                waist[f] = About(Quaternion.Inverse(pelvis) * world[f][Chest] * Quaternion.Inverse(bind[Chest]), Vector3.UnitY);
                if (f > 0) hips[f] += Circle * MathF.Round((hips[f - 1] - hips[f]) / Circle);
            }
            var guarded = new Quaternion[Bones]; // the right arm against the chest, as the stance holds it
            for (int b = RightHand - 3; b <= RightHand + 1; b++) guarded[b] = Quaternion.Inverse(world[0][skeleton.Parents[b]]) * world[0][b];
            if (main is 2 or 4 or 8 && !rightShot)
            {
                var ready = PairGuard.ReadyRight(skeleton, main);
                var above = world[0][RightHand - 3];
                // the guard is squared up from the waist (PairGuard); against the chest the arm is the same there and here
                var faces = Vector3.Transform(Vector3.UnitZ, world[0][Chest] * Quaternion.Inverse(bind[Chest]));
                var squared = Quaternion.CreateFromAxisAngle(Vector3.UnitY, PairGuard.Squared(MathF.Atan2(faces.X, faces.Z)));
                for (int i = 0; i < 3; i++) ready[i] = squared * ready[i];
                for (int i = 0; i < 3; i++) { guarded[RightHand - 2 + i] = Quaternion.Normalize(Quaternion.Inverse(above) * ready[i]); above = ready[i]; }
            }
            var chestThen = Quaternion.Inverse(world[0][Chest]);
            // which way the pelvis opens: the striking shoulder comes forward
            float low = 0f, high = 0f, twist = waist[0], wound = waist[0];
            for (int f = 0; f < n; f++)
            {
                low = MathF.Min(low, hips[f] - hips[0]); high = MathF.Max(high, hips[f] - hips[0]);
                twist = Opening * MathF.Max(Opening * twist, Opening * waist[f]); wound = Opening * MathF.Min(Opening * wound, Opening * waist[f]);
            }
            float calmer = MathF.Min(1f, MostHips / MathF.Max(.01f, MathF.Max(-low, high)));
            float open = MathF.Min(MostHips, MathF.Max(-low, high));
            bool wideCut = !fromGuard && MathF.Max(-low, high) > 1.2f;
            float arc = 0f;
            if (fromGuard && !pistol)
            {
                foreach (var frame in arms)
                {
                    var hip = frame[Hips] * Quaternion.Inverse(bind[Hips]);
                    arc = MathF.Max(arc, MathF.Abs(About(Quaternion.Inverse(hip) * frame[Chest] * Quaternion.Inverse(bind[Chest]), Vector3.UnitY)));
                }
                arc = Math.Clamp(arc - .035f, 0f, .68f);
            }
            var lower = new float[n];
            // A spinning attack cannot keep its old steps when its pelvis no longer spins.
            // Start instead in the main hand's guard. Move only the right foot so the left stays planted.
            bool leftLeads = places[0][10].Z > places[0][6].Z;
            var feet = new Vector3[Bones];
            var stance = new Quaternion[Bones];
            Pose(skeleton, footing, stance, feet);
            float Step(int bone)
            {
                float distance = 0f;
                foreach (var frame in places) distance = MathF.Max(distance, Vector3.Distance(frame[bone], places[0][bone]));
                return distance;
            }
            int support = Step(6) < Step(10) ? 6 : 10;
            const int movingFoot = 6;
            // Tuned distances in metres. The two newer guards lead with opposite feet.
            // A long thrust draws the trailing right foot in or steps out on it, depending on the guard.
            float drive = pistol ? .205f : thrust ? .62f : .32f;
            for (int f = 0; f < n; f++)
            {
                // first the chest winds up, then pelvis, waist and chest open one after the other until it strikes
                float back = Even(MathF.Min(f / (hit * .45f), (hit * .95f - f) / (hit * .5f)));
                if (fromGuard && !pistol) back = Even(MathF.Min(f / MathF.Max(1f, MathF.Floor(hit * .5f)), (hit - f) / (hit * .5f)));
                float part = Even(MathF.Min((f - hit * .3f) / (hit * .55f), (n - 1.5f - f) / MathF.Max(1f, n - 2.5f - hit)));
                if (fromGuard && !pistol) part = Even(MathF.Min((f - hit * .5f) / (hit * .5f), (n - 1 - f) / (n - 1f - hit)));
                float later = Even(MathF.Min((f - hit * .45f) / (hit * .5f), (n - 1.5f - f) / MathF.Max(1f, n - 3f - hit)));
                var own = world[f];
                var ownAt = (Vector3[])places[f].Clone();
                var turn = world[f] = (Quaternion[])own.Clone();
                var place = places[f];
                float rightReach = Vector3.Distance(place[4], place[6]), leftReach = Vector3.Distance(place[8], place[10]);
                float to = (hips[f] - hips[0]) * calmer;
                to += (Opening * MathF.Max(0f, open - Opening * to)) * part;
                float push = Even(MathF.Min((f - hit * .18f) / (hit * .82f), (n - 1 - f) / (n - 1f - hit)));
                if (fromGuard)
                {
                    float sign = leftLeads ? 1f : -1f;
                    to = pistol ? sign * .068f * push : MostHips * ((thrust && leftLeads ? 1f : .85f) * back - (thrust ? 1f : .94f) * part);
                    if (!pistol)
                    {
                        float stride = Even(MathF.Min((f - hit * .25f) / (hit * .68f), (n - 1 - f) / (n - 1f - hit)));
                        ownAt[movingFoot] += new Vector3(!leftLeads && thrust ? .21f * stride : 0f, .20f * stride * (1f - stride), drive * (leftLeads ? .89f : thrust ? .34f : .58f) * stride);
                    }
                    ownAt[Hips] += new Vector3(!leftLeads && thrust ? .055f * push : 0f, -(pistol ? .05f : thrust ? (leftLeads ? .14f : .32f) : .18f) * push, drive * push);
                }
                else
                {
                    ownAt[support] = feet[support];
                    if (thrust) to *= .78f;
                    // In the low thrust the front foot holds the weight. Shorten the sweep of the free foot.
                    if (support == 6)
                    {
                        ownAt[10].Z += .15f * push;
                        // In the falchion guard the free ankle would jump to the sword
                        // stance, reverse, then take its step. Ease out of the actual guard.
                        if (stanceClip.Name == "attacking2")
                            ownAt[10] = Vector3.Lerp(feet[10], ownAt[10], Even(f / 6f));
                        ownAt[Hips].Z += .05f * push;
                        if (hit >= 8) to *= 1.10f;
                    }
                    // In a wide sword guard the back foot is already further behind the hip.
                    else if (thrust && feet[10].Z < -.2f)
                    {
                        ownAt[6].Z -= .105f * Even(MathF.Min(f / (float)hit, (n - 1f - f) / 3f));
                        ownAt[Hips].Z -= .085f * push;
                    }
                }
                if (!thrust && !fromGuard && !wideCut && feet[10].Z > -.2f) to *= .66f;
                if (wideCut) to = MostHips * (.14f * back - .96f * part);
                float turned = to - (hips[f] - hips[0]);
                var pelvis = Turn(Vector3.UnitY * turned);
                for (int b = 0; b <= Hips; b++) turn[b] = pelvis * own[b];
                // the upper spine takes what is left to this clip's own waist
                float more = Opening * MathF.Max(0f, Opening * (twist - waist[f])) * later;
                more += (Opening * MathF.Min(0f, Opening * (wound - waist[f] - more))) * back * .8f;
                if (fromGuard)
                {
                    float aim = arc;
                    more = (aim - waist[0]) * back - (aim + waist[0]) * later;
                    if (pistol) more = -waist[0] * .7f * push;

                }
                if (wideCut) more = (.35f - waist[f]) * back - (.35f + waist[f]) * later;
                var up = Vector3.Normalize(place[Chest] - place[Hips]);
                for (int b = Waist; b <= Chest; b++) turn[b] = Turn(up * (more * (b == Waist ? .15f : b == Chest ? 1f : .55f))) * pelvis * own[b];
                if (fromGuard)
                {
                    float lean = pistol ? .51f * push : thrust && arc < .55f ? .76f * part - .55f * back : .48f * part - .16f * back;
                    for (int b = Waist; b <= Chest; b++)
                        turn[b] = Turn(Vector3.UnitX * (lean * (b - Waist + 1) / 3f)) * turn[b];
                }
                if (fromGuard && !pistol)
                {
                    // Lean and yaw do not commute. Limit the resulting waist turn in pelvis space.
                    var body = turn[Hips] * Quaternion.Inverse(bind[Hips]);
                    float yaw = About(Quaternion.Inverse(body) * turn[Chest] * Quaternion.Inverse(bind[Chest]), Vector3.UnitY);
                    var axis = Vector3.Transform(Vector3.UnitY, body);
                    float excess = yaw - Math.Clamp(yaw, -arc - .03f, arc + .03f);
                    for (int b = Waist; b <= Chest; b++) turn[b] = Turn(-axis * (excess * (b - Waist + 1) / 3f)) * turn[b];
                }
                if (!fromGuard)
                {
                    turn[support] = Quaternion.Slerp(own[support], stance[support], .30f);
                    turn[support + 1] = Quaternion.Slerp(own[support + 1], stance[support + 1], .30f);
                }
                turn[Head] = own[Head];
                if (rightShot)
                {
                    for (int b = RightHand - 2; b <= RightHand + 1; b++) turn[b] = arms[f][b];
                    for (int b = LeftHand - 3; b <= LeftHand + 1; b++)
                        turn[b] = turn[skeleton.Parents[b]] * an.Rotations[b][footing];
                }
                else
                {
                    for (int b = RightHand - 3; b <= RightHand + 1; b++) turn[b] = turn[skeleton.Parents[b]] * guarded[b];
                    // when he bends forward the waiting weapon goes along only in part, or it would point into the ground
                    var bent = Vector3.Transform(Vector3.UnitY, turn[Chest] * chestThen);
                    var upright = Quaternion.Slerp(Quaternion.Identity, Between(bent, Vector3.UnitY), .65f);
                    for (int b = RightHand - 2; b <= RightHand + 1; b++) turn[b] = Quaternion.Normalize(upright * turn[b]);
                    var collar = Quaternion.Inverse(arms[f][Chest] * Quaternion.Inverse(bind[Chest])) * arms[f][RightHand - 3] * Quaternion.Inverse(bind[RightHand - 3]);
                    turn[LeftHand - 3] = turn[Chest] * Quaternion.Inverse(bind[Chest]) * Mirrored(collar) * bind[LeftHand - 3];
                    for (int b = LeftHand - 2; b <= LeftHand + 1; b++) turn[b] = Mirrored(arms[f][Partner(b)] * Quaternion.Inverse(bind[Partner(b)])) * bind[b];
                }
                // the root goes where it leaves the pelvis in its place
                place[0] = ownAt[0];
                Places(skeleton, turn, place);
                var off = ownAt[Hips] - place[Hips];
                place[0] += off;
                Places(skeleton, turn, place);
                made.Ankles[f] = new[] { ownAt[Legs[0][2]], ownAt[Legs[1][2]] };
                // a leg no straighter than the clip has it, or nearly straight
                foreach (var leg in Legs)
                {
                    float reach = MathF.Max(leg[0] == 4 ? rightReach : leftReach, (skeleton.Offsets[leg[1]].Length() + skeleton.Offsets[leg[2]].Length()) * .97f);
                    var way = place[leg[0]] - ownAt[leg[2]];
                    if (way.Length() > reach) lower[f] = MathF.Max(lower[f], way.Y - MathF.Sqrt(MathF.Max(0f, reach * reach - way.X * way.X - way.Z * way.Z)));
                }
                made.Opened = MathF.Max(made.Opened, MathF.Abs(to));
            }
            // A direct mirror can cut back through the ribs on the way to guard.
            // Guide the left arm around the chest through delivery and recovery.
            if (!pistol)
                Strike(skeleton, world, places, hit, thrust, clip.Name.EndsWith("_1", StringComparison.Ordinal) || clip.Name.EndsWith("_6", StringComparison.Ordinal), clip.Name == "attack4_2" || clip.Name == "attack4_5", cutting);
            var soft = Softened(lower);
            for (int f = 0; f < n; f++)
            {
                var turn = world[f];
                var place = places[f];
                place[0].Y -= soft[f];
                Places(skeleton, turn, place);
                for (int side = 0; side < 2; side++) Leg(skeleton, made.Hinges[side], turn, place, Legs[side], made.Ankles[f][side]);
                made.Root[f] = place[0];
                made.Lowered = MathF.Max(made.Lowered, soft[f]);
                var local = made.Turns[f] = new Quaternion[Bones];
                for (int b = 0; b < Bones; b++)
                {
                    int parent = skeleton.Parents[b];
                    local[b] = Quaternion.Normalize(b == 0 || parent < 0 ? turn[b] : Quaternion.Inverse(turn[parent]) * turn[b]);
                    if (f > 0 && Quaternion.Dot(local[b], made.Turns[f - 1][b]) < 0f) local[b] = Quaternion.Negate(local[b]);
                }
            }
            if (rightShot) return made;
            // before the blades are kept apart, which measures from here
            for (int f = 0; f < n; f++)
            {
                var pose = made.Turns[f];
                ShoulderRange.Keep(skeleton, pose, true, 1f, Wrist(cutting, f, hit));
                ShoulderRange.Keep(skeleton, pose, false, 1f, 44f);
                for (int b = 0; b < Bones; b++) { int parent = skeleton.Parents[b]; world[f][b] = b == 0 || parent < 0 ? pose[b] : Quaternion.Normalize(world[f][parent] * pose[b]); }
                Places(skeleton, world[f], places[f]);
            }
            made.Passed = Pass(made, skeleton, world, places, pistol, second);
            if (guard > 0f) made.Guarded = Guard(made, world, places, guard, second);
            return made;
        }

        public static string JointGuard(int main) => main is 5 or 8 ? GuardClip(main) : "standing" + main;

        // Set 8 opens opposite to the sword and falchion stance. A raw cross-fade
        // can spin the pelvis half a turn. Keep the 0.70 axe extension and hit clock,
        // driving the right arm alone from the paired cutting guard.
        public static OtherSide AxeStroke(Skeleton skeleton, AnimationClip clip, AnimationClip guard)
            => Together(skeleton, clip, guard, clip, 8, 0, Vector3.Zero, out _, form: Math.Max(0, clip.Name[^1] - '1') % JointForms);

        // A cutting edge must travel across the target while the haft is
        // extended. The elbow leads, then the wrist unrolls through contact.
        // Keep the follow-through on this hand's side for a simultaneous cut.
        static void CutArc(int f, int hit, int last, float side, float diagonal,
            out Vector3 arm, out Vector3 edge, out float bend, out float roll)
        {
            float lift = Even(f / Math.Max(1f, hit * .52f));
            float before = Math.Clamp((hit - f) / Math.Clamp(hit * .48f, 3.4f, 5f), 0f, 1f);
            float after = Math.Clamp((f - hit) / 2.5f, 0f, 1f);
            float recover = Even((f - hit - 2f) / Math.Max(1f, last - hit - 2f));
            float rise = MathF.Sin(before * MathF.PI * .5f);
            float fall = MathF.Sin(after * MathF.PI * .5f);
            // The haft crosses the palm. Lead the blade with the hand,
            // then let the head rise as the arm drops back to guard.
            var low = new Vector3(side * .38f, -1f, .25f);
            var carry = new Vector3(side * .48f, .26f, .87f);
            var high = new Vector3(side * .68f, .04f, .78f);
            var through = new Vector3(side * .16f, -.69f, .73f);
            var swing = new Vector3(side * diagonal, MathF.Sqrt(1f - diagonal * diagonal), 0);
            float pitch = 1.50f * rise - .36f * fall + .075f;
            var shaft = swing * MathF.Sin(pitch) + Vector3.UnitZ * MathF.Cos(pitch);
            shaft.X += side * (.025f + .15f * fall);
            var delivery = Vector3.Lerp(through, high, rise * rise);
            arm = Vector3.Lerp(Vector3.Lerp(low, delivery, lift), low, fall * .80f + recover * .20f);
            edge = Vector3.Lerp(Vector3.Lerp(carry, shaft, lift), carry, recover);
            bend = .14f + .68f * rise + .09f * fall;
            roll = side * (.20f + (.16f + .50f * diagonal) * Math.Max(fall, 1f - lift));
        }

        // The socket's X axis points across the head. Align the cutting
        // edge with the sweep after accounting for the right mount's half turn.
        internal static Vector3 CuttingEdge(bool other) =>
            Vector3.Normalize(new Vector3(.97473f, other ? .101f : -.101f, -.19924f));

        static Quaternion EdgeRoll(Quaternion forward, bool other, float diagonal)
        {
            var edge = Vector3.Transform(CuttingEdge(other), forward);
            float desired = MathF.Atan2(-1f, (other ? -1 : 1) * diagonal * .75f);
            return Quaternion.CreateFromAxisAngle(Vector3.UnitZ, desired - MathF.Atan2(edge.Y, edge.X));
        }

        // A straight arm has no reliable bend plane. Take the hinge from
        // a bent frame of the same attack, independently of the frame used
        // for reach and weapon orientation. Aim the elbow down and out in
        // the plane perpendicular to the reach, on its own side of the ribs.
        struct Elbow
        {
            Quaternion upper, lower;
            Vector3 arm, forearm, axis;
            float quality, angle;

            public void Sample(Skeleton skeleton, int hand, Quaternion shoulder, Quaternion elbow)
            {
                var a = Vector3.Transform(skeleton.Offsets[hand - 1], shoulder);
                var b = Vector3.Transform(skeleton.Offsets[hand], elbow);
                var cross = Vector3.Cross(a, b);
                if (cross.LengthSquared() <= quality && arm != Vector3.Zero) return;
                // A custom clip can contain only locked elbows.
                if (cross.LengthSquared() < 1e-12f)
                {
                    if (arm != Vector3.Zero) return;
                    cross = Vector3.Cross(a, Math.Abs(a.Y) < .9f * a.Length() ? Vector3.UnitY : Vector3.UnitX);
                    cross = Vector3.Normalize(cross) * 1e-7f;
                }
                quality = cross.LengthSquared();
                axis = Vector3.Normalize(cross);
                angle = MathF.Atan2(cross.Length(), Vector3.Dot(a, b));
                upper = shoulder;
                lower = elbow;
                arm = a;
                forearm = b;
            }

            public void Aim(Vector3 reach, float side, float flex, out Quaternion shoulder, out Quaternion elbow, float give = 0f)
            {
                var fold = Turn(axis * (Math.Clamp(flex, .10f, 2.2f) - angle));
                var line = Vector3.Normalize(arm + Vector3.Transform(forearm, fold));
                var forward = line.Z < -.999f
                    ? Between(Vector3.UnitX, Vector3.UnitZ) * Between(line, Vector3.UnitX)
                    : Between(line, Vector3.UnitZ);
                var pole = Vector3.Transform(arm, forward);
                float roll = MathF.Atan2(-.8f, side * .6f) + side * give - MathF.Atan2(pole.Y, pole.X);
                var turn = Between(Vector3.UnitZ, reach) * Turn(Vector3.UnitZ * roll) * forward;
                shoulder = turn * upper;
                elbow = turn * fold * lower;
            }
        }

        static float Flexion(Vector3 arm, Vector3 forearm) =>
            MathF.Atan2(Vector3.Cross(arm, forearm).Length(), Vector3.Dot(arm, forearm));

        // A spinning clip swings through the target on the far side of the turn. Once the
        // feet are planted that same arm can strike backwards. Take the clip's extended arm,
        // aim it at the opponent and sweep it about the shoulder through the hit marker.
        static void Strike(Skeleton skeleton, Quaternion[][] world, Vector3[][] places, int hit, bool thrust, bool low, bool sweep, bool cutting)
        {
            const int shoulder = LeftHand - 2;
            var blade = LeftBlade;
            int best = 0;
            float score = float.MinValue;
            for (int i = 0; i < world.Length; i++)
            {
                var reach = places[i][LeftHand] - places[i][shoulder];
                var edge = Vector3.Transform(blade, world[i][LeftHand]);
                float value = reach.Length() + .22f * reach.Z + .12f * edge.Z;
                if (value > score) { best = i; score = value; }
            }
            var reference = (Quaternion[])world[best].Clone();
            var along = places[best][LeftHand] - places[best][shoulder];
            var arm = places[best][shoulder + 1] - places[best][shoulder];
            var forearm = along - arm;
            var elbow = new Elbow();
            foreach (var frame in world)
                elbow.Sample(skeleton, LeftHand, frame[shoulder], frame[shoulder + 1]);
            float baseFlex = Flexion(arm, forearm);
            var extend = Between(along, Vector3.UnitZ);
            var grip = Between(Vector3.Transform(blade, extend * reference[LeftHand]), Vector3.UnitZ);
            float diagonal = sweep ? .78f : low ? .54f : .2f;
            if (cutting) grip = EdgeRoll(grip * extend * reference[LeftHand], true, diagonal) * grip;
            for (int i = 0; i < world.Length; i++)
            {
                float wind = Even(i / (hit * .52f));
                float swing = Even((i - hit * .50f) / (hit * .50f));
                float follow = Even((i - hit) / 3f);
                float settle = Even((i - hit - 3) / Math.Max(1f, world.Length - hit - 4f));
                var ready = new Vector3(.35f, -.75f, .55f);
                var start = thrust ? new Vector3(.50f, low ? -.60f : -.12f, .30f)
                    : new Vector3(.92f, low ? -.44f : .70f, .22f);
                var end = thrust ? new Vector3(.14f, -.46f, .90f) : new Vector3(-.6f, low ? .45f : -.55f, .70f);
                if (sweep)
                {
                    start = thrust ? new Vector3(.72f, -.30f, .42f) : new Vector3(.9f, .18f, .35f);
                    end = thrust ? new Vector3(-.10f, -.46f, .88f) : new Vector3(-.5f, -.3f, .82f);
                }
                var hand = places[i][shoulder];
                var through = new Vector3(-hand.X * .6f, Math.Clamp(1.21f - hand.Y, -.24f, .24f) - (thrust ? .20f : 0f), .65f);
                var delivery = Vector3.Lerp(Vector3.Lerp(ready, start, wind), through, swing);
                var direction = Vector3.Lerp(Vector3.Lerp(delivery, end, follow), ready, settle);
                // Fold at the elbow on the way in and out, preserving the original elbow plane.
                float flex = .65f * (1f - swing + follow);
                Vector3 edge = default;
                float roll = 0f;
                if (cutting)
                {
                    CutArc(i, hit, world.Length - 1, 1f, diagonal, out direction, out edge, out flex, out roll);
                }
                var pose = world[i];
                elbow.Aim(direction, 1f, cutting ? flex : baseFlex + flex, out pose[shoulder], out pose[shoulder + 1], cutting ? .25f * MathF.Exp(-.5f * (i - hit + 1f) * (i - hit + 1f)) : thrust ? .1f * wind * (1f - swing) : 0f);
                var target = new Vector3(-hand.X * .55f, low ? .06f : -.08f, 1f);
                var point = Between(Vector3.UnitZ, cutting ? edge : Vector3.Lerp(direction, target, swing - follow)) * Turn(Vector3.UnitZ * roll) * grip * extend;
                for (int b = LeftHand; b <= LeftHand + 1; b++) pose[b] = point * reference[b];
                if (thrust && !cutting)
                {
                    // the point looks at the enemy all the time, the wrist bends only as far as in 0.70's own thrusts
                    var fore = Vector3.Normalize(Vector3.Transform(skeleton.Offsets[LeftHand], pose[shoulder + 1]));
                    var aim = Vector3.Lerp(new Vector3(.02f, .10f, 1f), target, swing - .6f * settle);
                    var held = PairGuard.Laid(blade, CuttingEdge(true), aim, fore - .8f * Vector3.UnitY);
                    held = Straightened(skeleton, LeftHand, held, fore, 65f - 9f * follow) * held;
                    pose[LeftHand + 1] = held * Quaternion.Inverse(reference[LeftHand]) * reference[LeftHand + 1];
                    pose[LeftHand] = held;
                }
                Places(skeleton, pose, places[i]);
            }
        }

        /// <summary>The turn that brings a hand back to <paramref name="most"/> degrees of bend against its forearm.</summary>
        /// <summary>How far a wrist may bend to keep a weapon on its way: less in a cut, least after it.</summary>
        static float Wrist(bool cut, int frame, int hit) => !cut ? 60f : frame > hit + 1 ? 27f : 41f;
        internal static Quaternion Straightened(Skeleton skeleton, int hand, Quaternion held, Vector3 along, float most)
        {
            var bind = new Quaternion[Bones]; var at = new Vector3[Bones];
            Pose(skeleton, 0, bind, at);
            var straight = Vector3.Transform(Vector3.Normalize(Vector3.Transform(skeleton.Offsets[hand], bind[hand - 1])), Quaternion.Inverse(bind[hand]));
            var line = Vector3.Transform(straight, held);
            float angle = MathF.Acos(Math.Clamp(Vector3.Dot(along, line), -1f, 1f)) * 57.3f;
            return angle <= most ? Quaternion.Identity : Quaternion.Slerp(Quaternion.Identity, Between(line, along), 1f - most / angle);
        }

        static void Places(Skeleton skeleton, Quaternion[] turn, Vector3[] place)
        {
            for (int b = 1; b < Bones; b++) { int parent = skeleton.Parents[b]; if (parent >= 0) place[b] = place[parent] + Vector3.Transform(skeleton.Offsets[b], turn[parent]); }
        }

        /// <summary>The leg's ankle there, the foot turned as it was. The knee stays a hinge: it bends further or less about its own axis
        /// and the whole leg turns from the hip, so the shin is never twisted nor the knee pushed aside.</summary>
        static void Leg(Skeleton skeleton, Vector3 hinge, Quaternion[] turn, Vector3[] place, int[] leg, Vector3 ankle)
        {
            var foot = turn[leg[2]]; var toes = turn[leg[3]];
            var thigh = turn[leg[0]];
            var shin = Quaternion.Inverse(thigh) * turn[leg[1]];
            Bend(ref thigh, ref shin, hinge, place[leg[0]], ankle, skeleton.Offsets[leg[1]], skeleton.Offsets[leg[2]]);
            turn[leg[0]] = thigh; turn[leg[1]] = thigh * shin; turn[leg[2]] = foot; turn[leg[3]] = toes;
            Places(skeleton, turn, place);
        }

        /// <summary>See <see cref="Leg"/>: the thigh's turn, the shin's against it, the knee's axis in the thigh's space.</summary>
        public static void Bend(ref Quaternion thigh, ref Quaternion shin, Vector3 axis, Vector3 hip, Vector3 ankle, Vector3 toKnee, Vector3 toAnkle)
        {
            // |knee + turned shin| = distance: a + b cos + c sin = 0
            var s = Vector3.Transform(toAnkle, shin);
            var along = axis * Vector3.Dot(axis, s);
            var flat = s - along;
            var side = Vector3.Cross(axis, s);
            float dist = Vector3.Distance(hip, ankle);
            float a = toKnee.LengthSquared() + s.LengthSquared() + 2f * Vector3.Dot(toKnee, along) - dist * dist, b = 2f * Vector3.Dot(toKnee, flat), c = 2f * Vector3.Dot(toKnee, side);
            float size = MathF.Sqrt(b * b + c * c), top = MathF.Atan2(c, b);
            if (size > 1e-9f)
            {
                float half = MathF.Acos(Math.Clamp(-a / size, -1f, 1f));
                float one = MathF.IEEERemainder(top + half, Circle), two = MathF.IEEERemainder(top - half, Circle);
                shin = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, MathF.Abs(one) < MathF.Abs(two) ? one : two) * shin);
            }
            thigh = Quaternion.Normalize(Between(Vector3.Transform(toKnee + Vector3.Transform(toAnkle, shin), thigh), ankle - hip) * thigh);
        }

        /// <summary>The most the hips are lowered so that no leg is stretched, metres.</summary>
        public float Lowered { get; private set; }
        /// <summary>How far the pelvis turns from the guard, radians.</summary>
        public float Opened { get; private set; }

        const float Circle = 2f * MathF.PI;
        const int Waist = 12, Head = 15;
        // the figure's right is -X: a turn about up that brings the left shoulder forward is negative
        const float Opening = -1f;
        const float MostHips = 30f / 57.3f;

        static float Even(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }

        /// <summary>The angle of a turn about an axis.</summary>
        static float About(Quaternion q, Vector3 axis)
        {
            float a = 2f * MathF.Atan2(Vector3.Dot(new Vector3(q.X, q.Y, q.Z), Vector3.Normalize(axis)), q.W);
            return a - Circle * MathF.Round(a / Circle);
        }

        /// <summary>The way of a blade from the right fist (0.70's s_weapon label, measured on its sabres), in the hand's space. The left one is its mirror image.</summary>
        public static readonly Vector3 Blade = Vector3.Normalize(new Vector3(.1698f, .9649f, .2002f));
        static readonly Vector3 LeftBlade = new Vector3(Blade.X, -Blade.Y, Blade.Z);
        const int Belly = 3, Chest = 14, RightHand = 19, LeftHand = 24;
        const float Trunk = .15f, Clear = .04f, Between2 = .1f, MostTurn = 75f / 57.3f;
        /// <summary>The most the right hand is turned for its weapon, in degrees.</summary>
        public float Guarded { get; private set; }

        /// <summary>The most the striking arm is turned aside at the shoulder so that it passes the chest, in degrees.</summary>
        public float Passed { get; private set; }

        // The chest stands side-on, so the arm that strikes straight ahead would cut through it: it swings out by the least that is enough.
        static float Pass(OtherSide made, Skeleton skeleton, Quaternion[][] world, Vector3[][] places, bool pistol, float second)
        {
            const int upper = LeftHand - 2;
            var turns = Least(world.Length, f => Vector3.Normalize(places[f][LeftHand] - places[f][upper]), (f, t, margin) =>
            {
                var by = Turn(t);
                Vector3 shoulder = places[f][upper], elbow = shoulder + Vector3.Transform(places[f][upper + 1] - shoulder, by), fist = shoulder + Vector3.Transform(places[f][LeftHand] - shoulder, by);
                var blade = Vector3.Transform(Vector3.Transform(LeftBlade, world[f][LeftHand]), by);
                Vector3 low = places[f][Belly], high = places[f][Chest];
                // the sleeve may touch the vest, the fist and the blade may not
                if (pistol) return Apart(elbow, fist, low, high) >= Trunk + Clear + margin;
                if (Apart(Vector3.Lerp(elbow, fist, .25f), fist, low, high) < .20f + margin ||
                    Apart(fist, fist + blade * MathF.Max(.85f, second), low, high) < .24f + margin ||
                    Apart(fist, fist + blade * MathF.Max(.85f, second), high, places[f][Head]) < .19f + margin) return false;
                if ((fist + blade * second).Y < .08f) return false;
                return Apart(Vector3.Lerp(elbow, fist, .5f), fist, places[f][RightHand - 1], places[f][RightHand]) >= .1f + margin * .5f;
            });
            float most = 0f;
            for (int f = 0; f < world.Length; f++)
            {
                most = MathF.Max(most, turns[f].Length() * 57.3f);
                var by = Turn(turns[f]);
                for (int b = upper; b <= LeftHand + 1; b++) world[f][b] = by * world[f][b];
                Places(skeleton, world[f], places[f]);
                Local(made, world, f, upper, skeleton.Parents[upper]);
            }
            return most;
        }

        static void Local(OtherSide made, Quaternion[][] world, int f, int bone, int parent)
        {
            var local = Quaternion.Normalize(Quaternion.Inverse(world[f][parent]) * world[f][bone]);
            made.Turns[f][bone] = f > 0 && Quaternion.Dot(local, made.Turns[f - 1][bone]) < 0f ? Quaternion.Negate(local) : local;
        }

        // The arm that does not strike stays in its guard while the body turns under it: its wrist turns out by the least that keeps the weapon clear.
        static float Guard(OtherSide made, Quaternion[][] world, Vector3[][] places, float reach, float second)
        {
            var from = Array.ConvertAll(world, w => Vector3.Transform(Blade, w[RightHand]));
            var turns = Least(world.Length, f => from[f], (f, t, margin) => Free(world[f], places[f], Vector3.Transform(from[f], Turn(t)), reach, second, margin));
            float most = 0f;
            for (int f = 0; f < world.Length; f++)
            {
                most = MathF.Max(most, turns[f].Length() * 57.3f);
                world[f][RightHand] = Turn(turns[f]) * world[f][RightHand]; // the fingers go with the hand, their own turn is left
                Local(made, world, f, RightHand, RightHand - 1);
            }
            return most;
        }

        /// <summary>For every frame the least turn (axis times angle) that sets something free, evenly over the frames. <paramref name="about"/>:
        /// the direction that is turned.</summary>
        static Vector3[] Least(int n, Func<int, Vector3> about, Func<int, Vector3, float, bool> free)
        {
            var turns = new Vector3[n];
            // Smoothing can put a clear blade back inside the body. Project any remaining
            // violations once at the real clearance and do not smooth that last correction.
            const int final = 9;
            for (int round = 0; round <= final; round++)
            {
                float margin = round == final ? 0f : round * .02f;
                bool all = true;
                for (int f = 0; f < n; f++)
                {
                    if (free(f, turns[f], 0f)) continue;
                    all = false;
                    var from = about(f);
                    var u = Vector3.Normalize(Vector3.Cross(from, MathF.Abs(from.Y) < .9f ? Vector3.UnitY : Vector3.UnitX));
                    var v = Vector3.Cross(from, u);
                    // the least turn that is enough; of equal ones the one nearest to the frame before
                    var best = turns[f]; float least = 99f;
                    for (float angle = .1f; angle <= MostTurn && angle < least; angle += .1f)
                        for (int k = 0; k < 24; k++)
                        {
                            var t = (u * MathF.Cos(k * MathF.PI / 12f) + v * MathF.Sin(k * MathF.PI / 12f)) * angle;
                            if (!free(f, t, margin)) continue;
                            float cost = angle + .5f * (f > 0 ? Vector3.Distance(t, turns[f - 1]) : 0f);
                            if (cost < least) { least = cost; best = t; }
                        }
                    turns[f] = best;
                }
                if (all || round == final) break;
                var even = new Vector3[n];
                for (int f = 0; f < n; f++) even[f] = .25f * turns[Math.Max(0, f - 1)] + .5f * turns[f] + .25f * turns[Math.Min(n - 1, f + 1)];
                turns = even;
            }
            return turns;
        }

        static Quaternion Turn(Vector3 t) { float a = t.Length(); return a < 1e-5f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(t / a, a); }

        static bool Free(Quaternion[] turn, Vector3[] at, Vector3 blade, float reach, float second, float margin)
        {
            var fist = at[RightHand];
            if ((fist + blade * reach).Y < .08f) return false;
            if (Apart(fist + blade * .15f, fist + blade * reach, at[Belly], at[Chest]) < Trunk + Clear + margin) return false;
            var other = Vector3.Transform(LeftBlade, turn[LeftHand]);
            // hands that pass each other are the clip's own way
            return Apart(fist + blade * .1f, fist + blade * reach, at[LeftHand] + other * .1f, at[LeftHand] + other * second) >= MathF.Min(Between2, .8f * Vector3.Distance(fist, at[LeftHand])) + margin;
        }

        /// <summary>The distance between two straight pieces.</summary>
        public static float Apart(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 u = b - a, v = d - c, w = a - c;
            float uu = u.LengthSquared(), vv = v.LengthSquared(), uv = Vector3.Dot(u, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w);
            float den = uu * vv - uv * uv;
            float s = den > 1e-9f ? Math.Clamp((uv * vw - vv * uw) / den, 0f, 1f) : 0f;
            float t = vv > 1e-9f ? Math.Clamp((uv * s + vw) / vv, 0f, 1f) : 0f;
            s = uu > 1e-9f ? Math.Clamp((uv * t - uw) / uu, 0f, 1f) : 0f;
            return Vector3.Distance(a + u * s, c + v * t);
        }

        /// <summary>Hips that go down and up again without a jerk, never less than each frame needs.</summary>
        static float[] Softened(float[] need)
        {
            int n = need.Length;
            var wide = new float[n];
            var soft = new float[n];
            for (int i = 0; i < n; i++) for (int k = Math.Max(0, i - 1); k <= Math.Min(n - 1, i + 1); k++) wide[i] = MathF.Max(wide[i], need[k]);
            for (int i = 0; i < n; i++) soft[i] = MathF.Max(need[i], .25f * wide[Math.Max(0, i - 1)] + .5f * wide[i] + .25f * wide[Math.Min(n - 1, i + 1)]);
            return soft;
        }

        /// <summary>Turns and places of all bones in a frame of the skeleton's file, in the figure's space.</summary>
        public static void Pose(Skeleton skeleton, int frame, Quaternion[] turns, Vector3[] places)
        {
            var an = skeleton.Animation;
            for (int b = 0; b < Bones; b++)
            {
                int parent = skeleton.Parents[b];
                bool root = b == 0 || parent < 0;
                turns[b] = root ? an.Rotations[b][frame] : Quaternion.Normalize(turns[parent] * an.Rotations[b][frame]);
                places[b] = root ? an.RootPositions[frame] * skeleton.RootScale : places[parent] + Vector3.Transform(skeleton.Offsets[b], turns[parent]);
            }
        }

        /// <summary>The knee between hip and ankle, bent to the side <paramref name="towards"/> points.</summary>
        public static Vector3 Knee(Vector3 hip, Vector3 ankle, Vector3 towards, float thigh, float calf)
        {
            var way = ankle - hip;
            float far = way.Length();
            if (far < 1e-4f) return hip + Vector3.Normalize(towards) * thigh;
            var along = way / far;
            far = Math.Clamp(far, MathF.Abs(thigh - calf) + 1e-4f, (thigh + calf) * .9999f);
            var bend = towards - along * Vector3.Dot(towards, along);
            bend = bend.LengthSquared() < 1e-8f ? Vector3.UnitZ : Vector3.Normalize(bend);
            float a = (thigh * thigh + far * far - calf * calf) / (2f * far);
            return hip + along * a + bend * MathF.Sqrt(MathF.Max(0f, thigh * thigh - a * a));
        }

        /// <summary>The shortest turn from one direction to another.</summary>
        public static Quaternion Between(Vector3 from, Vector3 to)
        {
            from = Vector3.Normalize(from); to = Vector3.Normalize(to);
            float d = Vector3.Dot(from, to);
            if (d < -.9999f) return Quaternion.Identity;
            var c = Vector3.Cross(from, to);
            return Quaternion.Normalize(new Quaternion(c, 1f + d));
        }

        // Preview only. Set 8 is unused by equipped axes.
        public static string[] AxeBlows(bool modern) => modern
            ? new[] { "attack8_1", "attack8_2", "attack8_6" }
            : new[] { "attack8_1", "attack8_6", "attack8_3" };

        /// <summary>The clips a left hand strikes with, by turns: a stabbing blade, a cutting one, a pistol. Chosen by measure
        /// (docs of the server: design/dual-wielding.md): both weapons stay clear of the body and of each other, and the blow lands
        /// within the time the server gives it.
        /// <paramref name="modern"/>: 0.70's newer movements (folder animation_new), chosen in the Control Panel.</summary>
        public static string[] Blows(bool man, bool pistol, bool cuts, bool modern, bool pairedBlades = false)
            // The older set uses the transverse sweep for its third cut.
            => pairedBlades && cuts ? modern
                ? new[] { "attack2_1", man ? "attack2_4" : "attack2_5", man ? "attack2_5" : "attack2_3" }
                : new[] { "attack2_2", "attack2_6", "attack4_2" }
             : pairedBlades ? new[] { modern ? "attack4_1" : "attack4_6", "attack4_3", modern ? "attack4_5" : "attack4_2" }
             : pistol ? new[] { "attack5_1", "attack5_3" }
             : cuts ? modern ? new[] { "attack2_1", man ? "attack2_4" : "attack2_5" } : new[] { "attack2_2", "attack2_6" }
             : modern ? new[] { "attack4_1", "attack4_3" } : new[] { "attack4_6", "attack4_3" };

        // Follow the skill's original clock. Between two contacts retrace a
        // small part of the approach, keeping the planted hips and feet.
        public static float BladeTime(float now, float length, float[] contacts, float hit, float end)
        {
            if (now < contacts[0]) return hit * Math.Max(0, now) / contacts[0];
            for (int i = 1; i < contacts.Length; i++)
            {
                if (now >= contacts[i]) continue;
                float gap = contacts[i] - contacts[i - 1];
                float t = (now - contacts[i - 1]) / gap;
                float depth = Math.Min(hit * .55f, gap * .42f);
                float rise = 4f * t * (1f - t);
                return hit - depth * rise * rise;
            }
            float remaining = length - contacts[^1];
            if (remaining <= 0f) return hit;
            return hit + (end - hit) * Math.Clamp((now - contacts[^1]) / remaining, 0f, 1f);
        }

        /// <summary>Does this call of a clip mark its blow: the swing's own ("asuba4_6", the players' clips), or the weapon's sound.</summary>
        public static bool Strikes(string call)
        {
            call = (call ?? "").Replace(" ", "");
            return call.StartsWith("asuba", StringComparison.OrdinalIgnoreCase) || call.EndsWith(",s_weapon", StringComparison.OrdinalIgnoreCase);
        }
    }
}
