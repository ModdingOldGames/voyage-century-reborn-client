using System;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// The guard with two weapons, laid over 0.70's standing clip (ours; the clip keeps the feet and the stance). Both weapons are
    /// held ready instead of hanging: an axe upright in front of the shoulder, a blade towards the enemy, a pistol muzzle up.
    /// He breathes, shifts his weight from one leg to the other and now and then takes another of the <see cref="Forms"/>.
    /// The feet stay where the clip has them. Rotations are the skeleton's own, as in <see cref="OtherSide"/>.
    /// </summary>
    public sealed class PairGuard
    {
        public const int Forms = 3;
        /// <summary>Seconds from one form to the next, and how long one is held.</summary>
        public const float Change = .9f, Shortest = 4.5f, Longest = 8f;

        /// <summary>One arm: where the upper arm, the forearm and the weapon point. X is outwards on that arm's own side.</summary>
        public readonly struct Hold
        {
            public readonly Vector3 Upper, Fore, Point;
            public Hold(Vector3 upper, Vector3 fore, Vector3 point) { Upper = Vector3.Normalize(upper); Fore = Vector3.Normalize(fore); Point = Vector3.Normalize(point); }
            public Hold(float ux, float uy, float uz, float fx, float fy, float fz, float px, float py, float pz)
                : this(new Vector3(ux, uy, uz), new Vector3(fx, fy, fz), new Vector3(px, py, pz)) { }
            public static Hold Mix(Hold a, Hold b, float t) => new Hold(Vector3.Lerp(a.Upper, b.Upper, t), Vector3.Lerp(a.Fore, b.Fore, t), Vector3.Lerp(a.Point, b.Point, t));
        }

        // Found by search: the elbow down and a little out, the forearm towards the enemy, with the upper arm no further turned and
        // the wrist no further bent than in 0.70's own one-handed clips on all four figures (tools/ClientChecks/ArmLimits.cs).
        // ready, low, raised or open
        static readonly Hold[] Axe = { new Hold(.31f, -.95f, -.07f, .09f, .31f, .95f, .07f, .91f, .41f), new Hold(.25f, -.95f, .05f, .12f, -.35f, .93f, .12f, .5f, .86f), new Hold(.43f, -.86f, .27f, .07f, .74f, .67f, .22f, .97f, -.12f) };
        static readonly Hold[] Sword = { new Hold(.22f, -.96f, -.10f, .08f, -.05f, 1f, -.05f, .45f, .89f), new Hold(.25f, -.95f, 0f, .15f, -.62f, .77f, 0f, .05f, 1f), new Hold(.40f, -.88f, .20f, .25f, -.25f, .93f, -.05f, .30f, .95f) };
        // a pistol is upright in all three, beside the face, the elbow bent and close (owner, 2027-01-01)
        static readonly Hold[] Pistol = { new Hold(.25f, -.93f, -.05f, .34f, .9f, .6f, .10f, .95f, .25f), new Hold(.32f, -.90f, .22f, .26f, .92f, .42f, .06f, .95f, .28f), new Hold(.36f, -.93f, .06f, .24f, .72f, .72f, .05f, .88f, .45f) };
        /// <summary>The left pistol's hold in a fight, while and shortly after the other hand strikes.</summary>
        static readonly Hold Level = new Hold(.3f, -.92f, .23f, .08f, -.04f, 1f, -.02f, .13f, .99f);
        /// <summary>Two pistols outside a fight (ours; owner, 2027-01-01): over 0.70's plain standing clip, the upper arms hanging at the body, the elbows bent, the
        /// pistols upright in front of the shoulders. The <see cref="Forms"/> are for the fight.</summary>
        static readonly Hold Calm = new Hold(.20f, -.97f, .06f, .08f, .85f, .72f, .08f, .93f, .34f);
        static Hold[] Of(int school) => school == 8 ? Axe : school == 5 ? Pistol : Sword;

        /// <summary>Which hold the right and the left arm take in a form: never the same on both sides.</summary>
        static readonly (int right, int left)[] Pairs = { (0, 1), (2, 0), (1, 2) };

        /// <summary>Whether he stands on his feet in the fight: "action" is the server's word while a blow or a skill is on, and it
        /// stays until the next order, so it is as good as "stand"; a flinch is not.</summary>
        public static bool Stands(string state, bool reacting) => state is "stand" or "action" && !reacting;

        /// <summary>The next form: any but the one before.</summary>
        public static int Next(int before, int forms, float chance)
        {
            int step = 1 + Math.Min(forms - 2, (int)(chance * (forms - 1)));
            return before < 0 ? Math.Min(forms - 1, (int)(chance * forms)) : (before + step) % forms;
        }

        /// <summary>By how many degrees (about the vertical, outwards) the arm that cocks the left pistol turns aside, so that hand and barrel stay a hand's
        /// width beside the face. All in the figure's space, <paramref name="grip"/> from the shoulder to the hand; <paramref name="barrel"/> is a direction.</summary>
        public static float Aside(Vector3 head, Vector3 shoulder, Vector3 grip, Vector3 barrel)
        {
            for (float turn = 0f; turn < MostAside; turn += 3f)
            {
                var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f);
                bool clear = true;
                for (int i = 0; i < 4 && clear; i++)
                {
                    var p = shoulder + Vector3.Transform(grip + barrel * (.12f * i), q) - head;
                    // from the height of the chest on, so that the arm is already aside when the barrel comes up
                    clear = p.Y < -.46f || p.X >= BesideFace;
                }
                if (clear) return turn;
            }
            return MostAside;
        }
        /// <summary><see cref="AsideSpeed"/> in degrees a second.</summary>
        public const float BesideFace = .17f, MostAside = 75f, AsideSpeed = 300f;

        /// <summary>How the arm makes that room: the shoulder turns out a little, <see cref="MostTurn"/> degrees at most ...</summary>
        public static Quaternion Out(float aside) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Min(aside * TurnShare, MostTurn) * MathF.PI / 180f);

        /// <summary>... and the elbow opens, so that he cocks at the height of the chest with the muzzle up and forward. Lowering the whole arm would push the
        /// elbow behind him. <paramref name="upper"/> and <paramref name="fore"/>: the ways of the two parts of the arm in the figure's space.</summary>
        public static Quaternion Down(float aside, Vector3 upper, Vector3 fore)
        {
            var axis = Vector3.Cross(fore, upper);
            if (axis.LengthSquared() < 1e-8f) return Quaternion.Identity;
            float bent = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(upper), Vector3.Normalize(fore)), -1f, 1f)) * 180f / MathF.PI;
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Min(MathF.Min(aside * LowerShare, MostLower), MathF.Max(0f, bent - 35f)) * MathF.PI / 180f);
        }
        const float TurnShare = .6f, MostTurn = 15f, LowerShare = .9f, MostLower = 45f;

        const float Square = .55f;
        /// <summary>Under a blow of the right hand the pistol arm hangs, up to this angle against the bowed chest (degrees); past it it goes along.</summary>
        const float Hangs = 60f;
        readonly Quaternion _chest;
        readonly Skeleton _skeleton;
        readonly OtherSide.GuardLegs _legs;
        readonly (Vector3 hinge, float bent, Quaternion lower)[] _elbow;
        /// <summary><paramref name="guard"/>: the primary weapon's guard clip. The arms do not depend on it, so they come to
        /// the same place whatever he did before.</summary>
        public PairGuard(Skeleton skeleton, AnimationClip guard)
        {
            _chest = Quaternion.Inverse(Quaternion.CreateFromRotationMatrix(skeleton.BindWorld[14]));
            _skeleton = skeleton; _legs = new OtherSide.GuardLegs(skeleton);
            _elbow = new[] { Elbow(skeleton, 17), Elbow(skeleton, 22) };
        }

        /// <summary><paramref name="blend"/>: from form <paramref name="from"/> to <paramref name="to"/>, 0 to 1.
        /// <paramref name="right"/> and <paramref name="left"/>: the weapons' directions in their hands. <paramref name="level"/>: how far a left pistol
        /// stays in its level hold. <paramref name="calm"/>: 1 outside a fight, 0 in it (two pistols).</summary>
        public void Lay(Quaternion[] pose, ref Vector3 root, float time, float weight, int from, int to, float blend,
            int main, int second, Vector3 right, Vector3 left, float leftArm = -1f, float level = 0f, float calm = 0f)
        {
            if (weight <= 0f && leftArm <= 0f) return;
            float w = Even(weight), t = Even(blend);
            float breath = MathF.Sin(time * 1.55f), shift = MathF.Sin(time * .63f) + .45f * MathF.Sin(time * 1.01f + 1.3f);
            var ankles = _legs.Ankles(pose, root);
            // outside a fight he only breathes
            float rest = main == 5 && second == 5 ? Even(calm) : 0f, alert = w * (1f - rest);
            // weight on one leg, then on the other; the knees give with it
            root += alert * new Vector3(.017f * shift, -.036f - .005f * breath - .004f * MathF.Abs(shift), .010f * MathF.Sin(time * .81f + .6f));
            Turn(pose, 3, Vector3.UnitY, .020f * shift * alert);
            Turn(pose, 13, Vector3.UnitX, (.055f + .018f * breath) * alert);
            Turn(pose, 14, Vector3.UnitY, -.028f * shift * alert);
            Turn(pose, 14, Vector3.UnitX, .016f * breath * w);
            // a stance with one shoulder far back is squared up from the waist, or that arm would have to reach through the ribs
            float yaw = Yaw(pose), square = -Squared(yaw) * w;
            if (square != 0f)
            {
                for (int b = 12; b <= 14; b++) Turn(pose, b, Vector3.UnitY, square / 3f);
                Turn(pose, 15, Vector3.UnitY, -square);
            }
            // the eyes stay on the enemy
            Turn(pose, 15, Vector3.UnitX, -(.055f + .034f * breath) * .8f * alert - .013f * breath * (w - alert));
            _legs.Plant(pose, root, ankles);
            // while the right hand strikes the left arm alone stays in the guard: the upper arm goes with the chest, the weapon half of it
            var along = Quaternion.Identity;
            if (leftArm >= 0f)
            {
                var chest = Quaternion.Normalize(World(pose, 14) * _chest);
                if (second == 5)
                {
                    // the pistol arm is quiet while the other hand strikes: it hangs from the shoulder and does not go up behind the back as the chest bows
                    var ahead = Vector3.Transform(Vector3.UnitZ, chest);
                    var turnedOnly = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(ahead.X, ahead.Z));
                    if (Quaternion.Dot(turnedOnly, chest) < 0f) turnedOnly = -turnedOnly;
                    float bow = 2f * MathF.Acos(Math.Clamp(Quaternion.Dot(turnedOnly, chest), -1f, 1f)) * 180f / MathF.PI;
                    chest = Quaternion.Slerp(turnedOnly, chest, bow > Hangs ? 1f - Hangs / bow : 0f);
                }
                if (chest.W < 0f) chest = -chest;
                along = Quaternion.Slerp(Quaternion.Identity, chest, 1f - Even(weight));
            }
            Arm(pose, 17, -1f, Hold.Mix(Hold.Mix(Of(main)[Pairs[from].right], Of(main)[Pairs[to].right], t), Calm, rest), right, w, breath, Quaternion.Identity);
            var other = Hold.Mix(Of(second)[Pairs[from].left], Of(second)[Pairs[to].left], t);
            other = Hold.Mix(other, Calm, rest);
            if (leftArm >= 0f && second == 5) other = Hold.Mix(other, Level, MathF.Max(1f - Even(weight), Even(level))); // level: a forearm raised steeply wrings the shoulder of a bowed man
            if (leftArm >= 0f) w = Even(leftArm);
            Arm(pose, 22, 1f, other, left, w, breath, along);
            if (rest > 0f) { Unwring(pose, 17, rest * w); Unwring(pose, 22, rest * w); }
            // on the way in and out of the guard as well
            float way = Even(weight); way = MathF.Min(1f, 4f * way * (1f - way));
            ShoulderRange.Keep(_skeleton, pose, true, weight > 0f ? way : w, 60f);
            if (way > 0f) ShoulderRange.Keep(_skeleton, pose, false, way, 60f);
            if (Hat == null || weight <= 0f) return;
            if (main == 5) Hat.Clear(_skeleton, pose, false, right, Even(weight), time);
            if (second == 5) Hat.Clear(_skeleton, pose, true, left, Even(weight) * (1f - Even(level)), time); // not while it is level after a shot
        }

        /// <summary>Two pistols on the move: the arms alone, in the hold they have in the guard, so that he starts and stops without a jump
        /// (ours; owner, 2027-01-01). Legs, hips and back stay the clip's. The arms give a little with the step, each against the
        /// leg of its own side, more the longer the stride.</summary>
        public void Carry(Quaternion[] pose, float time, float weight, float leftToo, int from, int to, float blend, Vector3 right, Vector3 left)
        {
            if (weight <= 0f) return;
            float w = Even(weight), t = Even(blend);
            float Ahead(int thigh) => Vector3.Normalize(Vector3.Transform(_skeleton.Offsets[thigh + 1], World(pose, thigh))).Z;
            float stride = Math.Clamp(Ahead(4) - Ahead(8), -1.2f, 1.2f), dip = stride * stride;
            // half of a small turn of the chest and never more than 11 degrees, so the hands stay in front of him and do not stand still in the air either
            var along = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .2f * MathF.Tanh(Yaw(pose) * 2.5f));
            Hold Given(Hold h, float side) => new Hold(h.Upper + new Vector3(0f, 0f, .05f * side * stride), h.Fore + new Vector3(0f, .05f - .09f * dip, .03f * side * stride), h.Point + new Vector3(0f, 0f, .05f * dip));
            Arm(pose, 17, -1f, Given(Hold.Mix(Pistol[Pairs[from].right], Pistol[Pairs[to].right], t), CarrySide), right, w, 0f, along);
            Arm(pose, 22, 1f, Given(Hold.Mix(Pistol[Pairs[from].left], Pistol[Pairs[to].left], t), -CarrySide), left, w * Even(leftToo), 0f, along);
            ShoulderRange.Keep(_skeleton, pose, true, w, 60f);
            ShoulderRange.Keep(_skeleton, pose, false, w, 60f);
            if (Hat == null) return;
            Hat.Clear(_skeleton, pose, false, right, w, time);
            Hat.Clear(_skeleton, pose, true, left, w * Even(leftToo), time);
        }
        const float CarrySide = -1f; // bones 4 and 17 are both on the right: an arm goes with the other leg

        /// <summary>The hat an upright pistol keeps clear of; null without one.</summary>
        public HatRoom Hat { get; set; }

        /// <summary>By how much a stance turned from the enemy is squared up.</summary>
        internal static float Squared(float yaw) => MathF.Sign(yaw) * Math.Clamp(MathF.Abs(yaw) - .18f, 0f, Square);

        void Arm(Quaternion[] pose, int shoulder, float side, Hold hold, Vector3 axis, float w, float breath, Quaternion turned)
        {
            if (w <= 0f) return;
            var parent = World(pose, _skeleton.Parents[shoulder]);
            Vector3 Out(Vector3 v) => Vector3.Transform(new Vector3(side * v.X, v.Y, v.Z), turned);
            var up = Out(hold.Upper);
            turned = Quaternion.Slerp(Quaternion.Identity, turned, .6f);
            var fore = Vector3.Normalize(Out(hold.Fore) + new Vector3(0f, .03f * breath, 0f));
            // 0.70's elbow turns about one axis only; it lies across both parts of the arm
            var (hinge, bent, lower) = _elbow[side > 0f ? 1 : 0];
            var across = Vector3.Normalize(Vector3.Cross(up, fore));
            var newUpper = Laid(_skeleton.Offsets[shoulder + 1], hinge, up, across);
            float flex = MathF.Acos(Math.Clamp(Vector3.Dot(up, fore), -1f, 1f));
            var newLower = newUpper * Quaternion.CreateFromAxisAngle(hinge, flex - bent) * lower;
            // the edge looks where the forearm goes, so the wrist only tips the weapon up; a barrel lies along the forearm, its sights up
            var thumb = side > 0f ? new Vector3(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z) : OtherSide.Blade;
            bool gun = MathF.Abs(Vector3.Dot(Vector3.Normalize(axis), thumb)) < .5f;
            var hand = gun ? Laid(axis, thumb, Out(hold.Point), Vector3.UnitY) : Laid(axis, OtherSide.CuttingEdge(side > 0f), Out(hold.Point), fore);
            pose[shoulder] = Quaternion.Slerp(pose[shoulder], Quaternion.Normalize(Quaternion.Inverse(parent) * newUpper), w);
            pose[shoulder + 1] = Quaternion.Slerp(pose[shoulder + 1], Quaternion.Normalize(Quaternion.Inverse(newUpper) * newLower), w);
            pose[shoulder + 2] = Quaternion.Slerp(pose[shoulder + 2], Quaternion.Normalize(Quaternion.Inverse(newLower) * hand), w);
        }

        /// <summary>0.70's upper arm tears open at the back of the shoulder when it is turned far about itself. With a bent elbow before the body the forearm
        /// takes most of that turn instead; where the arm points, and the forearm and hand, stay.</summary>
        void Unwring(Quaternion[] pose, int upper, float share)
        {
            Quaternion Rest(int bone) => Quaternion.CreateFromRotationMatrix(_skeleton.BindWorld[bone]);
            var axis = Vector3.Normalize(_skeleton.Offsets[upper + 1]);
            var turned = Quaternion.Inverse(Quaternion.Inverse(Rest(upper - 1)) * Rest(upper)) * pose[upper];
            float roll = 2f * MathF.Atan2(Vector3.Dot(new Vector3(turned.X, turned.Y, turned.Z), axis), turned.W);
            if (roll > MathF.PI) roll -= 2f * MathF.PI; else if (roll < -MathF.PI) roll += 2f * MathF.PI;
            float over = MathF.Abs(roll) - FreeTurn;
            if (over <= 0f) return;
            var back = Quaternion.CreateFromAxisAngle(axis, MathF.Sign(roll) * over * .75f * share);
            pose[upper] = Quaternion.Normalize(pose[upper] * Quaternion.Inverse(back));
            pose[upper + 1] = Quaternion.Normalize(back * pose[upper + 1]);
        }
        const float FreeTurn = .52f;

        /// <summary>Turns one direction onto another and the second, as far as it goes, onto a fourth.</summary>
        internal static Quaternion Laid(Vector3 main, Vector3 second, Vector3 onto, Vector3 towards)
        {
            onto = Vector3.Normalize(onto);
            var q = OtherSide.Between(main, onto);
            var x = Vector3.Transform(second, q); x -= onto * Vector3.Dot(x, onto);
            var y = towards - onto * Vector3.Dot(towards, onto);
            return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(onto, MathF.Atan2(Vector3.Dot(Vector3.Cross(x, y), onto), Vector3.Dot(x, y))) * q);
        }

        /// <summary>The right arm ready with a blade or an axe, in the figure's space: upper arm, forearm, hand. It stays so while the left hand strikes.</summary>
        internal static Quaternion[] ReadyRight(Skeleton skeleton, int school)
        {
            var hold = Of(school)[0];
            var (hinge, bent, lower) = Elbow(skeleton, 17);
            Vector3 Out(Vector3 v) => new Vector3(-v.X, v.Y, v.Z);
            Vector3 up = Out(hold.Upper), fore = Out(hold.Fore);
            var upper = Laid(skeleton.Offsets[18], hinge, up, Vector3.Cross(up, fore));
            return new[] { upper, upper * Quaternion.CreateFromAxisAngle(hinge, MathF.Acos(Math.Clamp(Vector3.Dot(up, fore), -1f, 1f)) - bent) * lower,
                Laid(OtherSide.Blade, OtherSide.CuttingEdge(false), Out(hold.Point), fore) };
        }

        // The hinge of an elbow in the upper arm's own space, with one bent forearm to turn from.
        static (Vector3 hinge, float bent, Quaternion lower) Elbow(Skeleton skeleton, int upper)
        {
            var a = Vector3.Normalize(skeleton.Offsets[upper + 1]);
            var best = (hinge: Vector3.UnitX, bent: 0f, lower: skeleton.Animation.Rotations[upper + 1][0]);
            float most = 0f;
            foreach (var key in skeleton.Animation.Rotations[upper + 1])
            {
                var b = Vector3.Transform(Vector3.Normalize(skeleton.Offsets[upper + 2]), key);
                var cross = Vector3.Cross(a, b);
                float length = cross.Length();
                if (length <= most) continue;
                most = length; best = (cross / length, MathF.Atan2(length, Vector3.Dot(a, b)), Quaternion.Normalize(key));
                if (most > .9f) break;
            }
            return best;
        }

        /// <summary>How far the chest is turned from the enemy.</summary>
        float Yaw(Quaternion[] pose)
        {
            var fore = Vector3.Transform(Vector3.UnitZ, World(pose, 14) * _chest);
            return MathF.Atan2(fore.X, fore.Z);
        }

        Quaternion World(Quaternion[] pose, int bone)
        {
            var q = Quaternion.Identity;
            for (int i = bone; i >= 0; i = _skeleton.Parents[i]) { q = pose[i] * q; if (i == 0) break; }
            return q;
        }

        // about an axis of the figure, through that bone
        void Turn(Quaternion[] pose, int bone, Vector3 axis, float angle)
        {
            var parent = World(pose, _skeleton.Parents[bone]);
            pose[bone] = Quaternion.Normalize(Quaternion.Inverse(parent) * Quaternion.CreateFromAxisAngle(axis, angle) * parent * pose[bone]);
        }

        static float Even(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
    }

    public sealed partial class OtherSide
    {
        /// <summary>Keeps both feet where they are while the hips move over them.</summary>
        public sealed class GuardLegs
        {
            readonly OtherSide _rig;
            readonly Vector3[] _hinge = new Vector3[2];
            public GuardLegs(Skeleton skeleton)
            {
                _rig = new OtherSide { _skeleton = skeleton };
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
            public (Vector3 place, Quaternion turn)[] Ankles(Quaternion[] pose, Vector3 root) => new[] { _rig.At(pose, root, Legs[0][2]), _rig.At(pose, root, Legs[1][2]) };
            public void Plant(Quaternion[] pose, Vector3 root, (Vector3 place, Quaternion turn)[] ankles)
            {
                for (int side = 0; side < 2; side++)
                {
                    int thigh = Legs[side][0], shin = thigh + 1, foot = thigh + 2;
                    var hip = _rig.At(pose, root, thigh);
                    var above = hip.turn * Quaternion.Inverse(pose[thigh]);
                    Bend(ref hip.turn, ref pose[shin], _hinge[side], hip.place, ankles[side].place, _rig._skeleton.Offsets[shin], _rig._skeleton.Offsets[foot]);
                    pose[thigh] = Quaternion.Normalize(Quaternion.Inverse(above) * hip.turn);
                    pose[foot] = Quaternion.Normalize(Quaternion.Inverse(hip.turn * pose[shin]) * ankles[side].turn);
                }
            }
        }
    }
}
