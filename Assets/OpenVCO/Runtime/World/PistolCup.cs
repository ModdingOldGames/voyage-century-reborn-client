using System;
using System.Numerics;

namespace OpenVCO.World
{
    /// <summary>
    /// One pistol in both hands of a character pack (ours; owner, 2027-01-01). 0.70's figure has closed fists, modelled to lie round the grip and
    /// round each other. A pack has open hands of other lengths: with the figure's turns alone the pistol lay against flat fingers, and the fingers
    /// of both hands went through each other. Here the weapon hand closes round the grip, and the second hand closes round it from the front.
    /// Found by search on the packs' own hands with the real pistol.
    /// Everything is told in the weapon hand's own space: X along the hand, Y towards the forefinger, Z = X x Y.
    /// </summary>
    public readonly struct PistolCup
    {
        /// <summary>Where the second hand's knuckles are (metres, from the weapon hand's knuckles).</summary>
        public readonly Vector3 Knuckles;
        /// <summary>The second hand's own X, Y, Z in that space.</summary>
        public readonly Quaternion Turn;
        /// <summary>How far its fingers close at the knuckle and at the joint after it, the forefinger first (radians): each lies on what is under it.</summary>
        public readonly Vector4 Near, Middle;
        public const float Tip = .6f;
        /// <summary>The first joint of its thumb, turned in its own space (axis times radians).</summary>
        public readonly Vector3 Thumb;

        /// <summary>The weapon hand: turned about its own Z (radians) while the pistol keeps its direction; the pistol moves so far (metres).</summary>
        public readonly float Lean;
        public readonly Vector3 Shift;
        /// <summary>How its fingers close: at the knuckle, at the next joint, and the forefinger's share, which lies at the trigger.</summary>
        public readonly float First, Second, Fore;
        /// <summary>Its thumb: the first joint (axis times radians), and both joints after it about Y.</summary>
        public readonly Vector3 GripThumb;
        public readonly float ThumbEnds;

        PistolCup(Vector3 knuckles, Quaternion turn, Vector4 near, Vector4 middle, Vector3 thumb, float lean, Vector3 shift, float first, float second, float fore, Vector3 gripThumb, float ends)
        {
            Knuckles = knuckles; Turn = Quaternion.Normalize(turn); Near = near; Middle = middle; Thumb = thumb;
            Lean = lean; Shift = shift; First = first; Second = second; Fore = fore; GripThumb = gripThumb; ThumbEnds = ends;
        }

        // The packs have two kinds of hands: the wrist joint 6.6 cm or 10.9 cm behind the knuckles.
        const float Short = .066f, Long = .109f;
        static readonly PistolCup OfShort = new PistolCup(new Vector3(.0438f, -.0385f, -.0251f), new Quaternion(-.4194f, -.4808f, -.0209f, .7697f), new Vector4(.956f, .916f, 1.002f, 1.076f), new Vector4(1.019f, .934f, 1.054f, 1.068f), new Vector3(.060f, .649f, -.018f),
            -.447f, new Vector3(.0068f, .0160f, -.0153f), .641f, 0f, .797f, new Vector3(-.071f, .147f, .056f), -.306f);
        static readonly PistolCup OfLong = new PistolCup(new Vector3(.0357f, -.0258f, -.0115f), new Quaternion(-.3398f, -.6615f, .0150f, .6684f), new Vector4(.165f, .236f, .266f, .308f), new Vector4(.427f, .364f, .328f, .270f), new Vector3(.179f, .801f, -.181f),
            -.31f, new Vector3(.0284f, .0002f, -.0333f), .272f, .299f, .819f, new Vector3(.513f, .182f, -.161f), -.614f);

        /// <summary>The hold of a hand whose knuckles are so far from its wrist joint (metres).</summary>
        public static PistolCup Of(float palm)
        {
            float t = Math.Clamp((palm - Short) / (Long - Short), 0f, 1f);
            float Mix(float a, float b) => a + (b - a) * t;
            PistolCup s = OfShort, l = OfLong;
            return new PistolCup(Vector3.Lerp(s.Knuckles, l.Knuckles, t), Quaternion.Slerp(s.Turn, l.Turn, t), Vector4.Lerp(s.Near, l.Near, t), Vector4.Lerp(s.Middle, l.Middle, t),
                Vector3.Lerp(s.Thumb, l.Thumb, t), Mix(s.Lean, l.Lean), Vector3.Lerp(s.Shift, l.Shift, t), Mix(s.First, l.First), Mix(s.Second, l.Second),
                Mix(s.Fore, l.Fore), Vector3.Lerp(s.GripThumb, l.GripThumb, t), Mix(s.ThumbEnds, l.ThumbEnds));
        }

        /// <summary>The same hold in a mirrored space (the game's figures stand under a root with the scale -1): there X x Y points the other way.</summary>
        public PistolCup Mirrored()
        {
            Vector3 Place(Vector3 v) => new Vector3(v.X, v.Y, -v.Z);
            Vector3 Turned(Vector3 v) => new Vector3(-v.X, -v.Y, v.Z);
            return new PistolCup(Place(Knuckles), new Quaternion(-Turn.X, -Turn.Y, Turn.Z, Turn.W), -Near, -Middle, Turned(Thumb), Lean, Place(Shift), -First, -Second, Fore, Turned(GripThumb), -ThumbEnds);
        }

        /// <summary>1 while 0.70's figure has both hands at the pistol, 0 once its wrists are apart (metres): in a shot, in cocking, on the way to the belt.</summary>
        public static float Share(float wrists)
        {
            float t = Math.Clamp((.28f - wrists) / .08f, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
