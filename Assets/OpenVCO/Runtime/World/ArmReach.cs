using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The hand finds the grip of a weapon that hangs at the hip or on the back. One movement cannot follow a chest that leans against the
    /// hip and fits every outfit, so around the moment the weapon changes hands the elbow opens or closes until the grip is as far from
    /// the shoulder as the hand, and the upper arm turns there about the shoulder. The hand keeps its turn against the forearm. An arm never
    /// goes past what an elbow can do: out of its reach a small gap is left. Only for movements with a "reachGrip" (the grip in the
    /// hand bone's space); it moves the arm alone, never the time of anything.
    /// </summary>
    internal sealed class ArmReach
    {
        const float Straightest = 3f, Closest = 140f; // degrees of the elbow
        const float Farthest = .32f; // metres the hand is moved at most (28 cm measured, a running woman)
        const float Widest = 50f; // degrees the upper arm is turned at most
        const float LetGo = .1f; // seconds a broken off movement takes to give the arm back

        float _share;

        public void Reset() => _share = 0f;

        /// <summary>How much of the way to the grip the hand is moved at this frame: all of it when the weapon changes hands.</summary>
        public static float Share(OffhandArm.Clip clip, float frame, bool draws)
        {
            if (clip == null || clip.Grip < 0) return 0f;
            float full = draws ? clip.Grip - 1 : clip.Grip, from = draws ? 0f : full - 4f, to = draws ? full + 5f : clip.Frames.Length - 1;
            return Mathf.SmoothStep(0f, 1f, Mathf.Min(Mathf.InverseLerp(from, full, frame), Mathf.InverseLerp(to, full + 1f, frame)));
        }

        /// <summary>After the arm has its pose of this frame.</summary>
        /// <param name="first">the upper arm's bone; forearm and hand follow it</param>
        /// <param name="grip">the hanging weapon's grip in the figure's own space</param>
        public void Move(ActorAnimator animator, int first, OffhandArm.Clip clip, float frame, bool draws, Vector3 grip, float lay, Vector3? point = null)
        {
            if (clip?.Reach != null) { _share = Share(clip, frame, draws); _point = point ?? clip.Reach.Value; }
            else _share = Mathf.MoveTowards(_share, 0f, Time.deltaTime / LetGo);
            float share = _share * lay;
            if (share > .001f) { float gap = To(animator.transform, animator.Bones[first], animator.Bones[first + 1], animator.Bones[first + 2], _point, grip, share); if (_share >= .999f) Gap = gap; }
        }

        /// <summary>QA: metres between hand and grip at the last change of hands.</summary>
        public float Gap { get; private set; } = -1f;

        Vector3 _point;

        /// <summary>Moves the hand's point this share of the way to the goal; returns the gap to where it should be then, in metres.</summary>
        public static float To(Transform root, Transform upper, Transform fore, Transform hand, Vector3 point, Vector3 goal, float share, Transform collar = null)
        {
            Vector3 At(Transform bone) => root.InverseTransformPoint(bone.position);
            var shoulder = At(upper);
            var elbow = At(fore);
            var from = At(hand) + WornPlace.Turned(hand, root) * point;
            var to = from + Vector3.ClampMagnitude(goal - from, Farthest) * share;

            // the elbow: A cos d + B sin d = C gives both turns d about the forearm's own y that bring the hand to the goal's distance
            var turned = WornPlace.Turned(fore, root);
            var s = Quaternion.Inverse(turned) * (shoulder - elbow);
            var h = Quaternion.Inverse(turned) * (from - elbow);
            float a = s.x * h.x + s.z * h.z, b = s.x * h.z - s.z * h.x, r = Mathf.Sqrt(a * a + b * b);
            if (collar && r > 1e-6f)
            {
                // A short hilt can place the pommel beyond a straight arm.
                // Advance the collar only by the missing reach, up to 22 degrees.
                float reach = Mathf.Sqrt(s.sqrMagnitude + h.sqrMagnitude - 2f * (s.y * h.y - r)) - .008f;
                float distance = Vector3.Distance(to, shoulder);
                if (distance > reach)
                {
                    var origin = At(collar);
                    var arc = Quaternion.RotateTowards(Quaternion.identity,
                        Quaternion.FromToRotation(shoulder - origin, to - origin), 22f);
                    float gain = distance - Vector3.Distance(to, origin + arc * (shoulder - origin));
                    if (gain > .001f)
                    {
                        var advance = Quaternion.Slerp(Quaternion.identity, arc, Mathf.Min(share, (distance - reach) / gain));
                        var parent = WornPlace.Turned(collar.parent, root);
                        collar.localRotation = Quaternion.Inverse(parent) * advance * parent * collar.localRotation;
                        shoulder = At(upper);
                        elbow = At(fore);
                    }
                }
            }
            if (r > 1e-6f)
            {
                float c = (h.sqrMagnitude + s.sqrMagnitude - (to - shoulder).sqrMagnitude) * .5f - s.y * h.y;
                float middle = Mathf.Atan2(b, a) * Mathf.Rad2Deg, off = Mathf.Acos(Mathf.Clamp(c / r, -1f, 1f)) * Mathf.Rad2Deg;
                float one = Mathf.DeltaAngle(0f, middle + off), two = Mathf.DeltaAngle(0f, middle - off);
                float turn = Mathf.Abs(one) < Mathf.Abs(two) ? one : two;
                float bend = Bend(fore.localRotation);
                // an arm the body clip has bent farther already is not forced back
                turn = bend - Mathf.Clamp(bend - turn, Mathf.Min(bend, Straightest), Mathf.Max(bend, Closest));
                fore.localRotation *= Quaternion.AngleAxis(turn, Vector3.up);
            }

            // the upper arm
            from = At(hand) + WornPlace.Turned(hand, root) * point;
            var by = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(from - shoulder, to - shoulder), Widest);
            var chest = WornPlace.Turned(upper.parent, root);
            upper.localRotation = Quaternion.Inverse(chest) * by * chest * upper.localRotation;
            return Vector3.Distance(At(hand) + WornPlace.Turned(hand, root) * point, to);
        }

        /// <summary>Degrees the elbow is bent: the forearm's turn about its own y, 0 a straight arm.</summary>
        public static float Bend(Quaternion forearm) => -Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(forearm.y, forearm.w) * Mathf.Rad2Deg);
    }

    /// <summary>
    /// The weapon goes over from its worn place to the hand and back: at the change it lies in the hand as it hung, then it turns into the
    /// normal hold ("turnFromBelt" of the movement) and what is left of a gap closes within three frames. Putting away is the same backwards.
    /// </summary>
    internal sealed class Handover
    {
        const float Closes = 3f; // frames
        bool _taken;
        Vector3 _gap, _lastGap;
        Quaternion _turn, _lastTurn;

        /// <summary>Puts the weapon, given as it hangs, where it is now.</summary>
        /// <param name="hand">the weapon as the hand holds it</param>
        /// <param name="drawn">0 hanging, 1 in the hand, for a change without a movement</param>
        public void Carry(Matrix4x4 hand, OffhandArm.Clip clip, float frame, bool draws, bool inHand, float drawn, ref Vector3 at, ref Quaternion turn, bool pulling = false)
        {
            if (!inHand && drawn <= 0f) { _taken = false; return; }
            // During the straight pull the holder follows the axis exactly. Keep the
            // last offset for the turn to the hand, even if a blow interrupts the pull.
            if (pulling && clip != null && Mathf.Abs(frame - clip.Grip) < .001f)
            {
                Note(hand, at, turn);
                _gap = _lastGap; _turn = _lastTurn;
                return;
            }
            var back = Quaternion.Inverse(hand.rotation);
            Vector3 palm = hand.GetColumn(3);
            float turns = drawn, closes = Mathf.Min(1f, 3f * drawn);
            if (clip != null && clip.BeltFrom >= 0)
            {
                turns = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clip.BeltFrom, clip.BeltTo, frame));
                closes = Mathf.Clamp01((draws ? frame - clip.Grip : clip.Grip - frame) / Closes);
            }
            else if (clip != null) turns = closes = 1f;
            if (!_taken || (clip != null ? !draws : !inHand)) { _gap = back * (at - palm); _turn = back * turn; } // on the way back it goes to where it hangs now
            _taken = true;
            at = palm + hand.rotation * (_gap * (1f - closes));
            turn = hand.rotation * Quaternion.Slerp(_turn, Quaternion.identity, turns);
            Note(hand, at, turn);
        }

        /// <summary>Where the weapon is now, as the hand has it.</summary>
        public void Note(Matrix4x4 hand, Vector3 at, Quaternion turn)
        {
            var back = Quaternion.Inverse(hand.rotation);
            _lastGap = back * (at - (Vector3)hand.GetColumn(3));
            _lastTurn = back * turn;
            _taken = true;
        }

        /// <summary>The movement is broken off by a blow: the weapon goes on into the hand from where it is, without a jump.</summary>
        public bool Break()
        {
            if (!_taken) return false;
            _gap = _lastGap; _turn = _lastTurn;
            return true;
        }

        public void Reset() => _taken = false;
    }

    /// <summary>
    /// A two-handed weapon's way from the back into both hands ("turn" of wear_draw_back.*.json). It lies in the left hand's bone, so the
    /// right hand only leads it: it goes with that palm, turns over a middle turn of its own beside the shoulder, and slides into
    /// the normal hold. Putting away is the same backwards.
    /// </summary>
    internal sealed class ShoulderWay
    {
        const float Closes = 3f, Lets = 4f; // frames: a gap at the grab closes; from here the palm lets go

        /// <summary>Metres from the weapon's origin along its shaft to where the hand takes it.</summary>
        public float Grab { get; private set; }
        int _bone;
        Quaternion _via;
        float _frames;
        bool _roll;
        bool _gently; // a long shaft starts slowly

        /// <summary>Null when the file has none for such a weapon.</summary>
        public static ShoulderWay Of(ItemModels.JsonValue file, string kind, float reach, bool mirrored)
        {
            var turn = file["turn"];
            var own = turn[kind];
            if (!own.IsObject || own["via"].Count != 4) return null;
            var q = own["via"];
            float grab = own["grab"].Float();
            return new ShoulderWay
            {
                // the file's weapon is mirrored in x, the hanging one in y: half a turn about its length lies between
                _via = new Quaternion(q[0].Float(), q[1].Float(), q[2].Float(), q[3].Float()).normalized * Quaternion.Euler(0f, 0f, 180f),
                _bone = turn["bone"].Int(), _frames = Mathf.Max(1f, own["frames"].Float()),
                Grab = kind == "gun" ? DrawStroke.GunGrab(reach, grab) : grab,
                _gently = kind != "gun", _roll = !mirrored,
            };
        }

        /// <param name="palm">the leading hand's grip in the figure's space</param>
        /// <param name="hold">the weapon as it is held</param>
        /// <param name="shaft">the shaft's direction in the hanging weapon's own space</param>
        public void Carry(Transform root, System.Collections.Generic.IReadOnlyList<Transform> bones, Vector3 palm, Matrix4x4 hold, Vector3 shaft, OffhandArm.Clip clip, float frame, ref Vector3 at, ref Quaternion turn)
        {
            float way = Mathf.Max(_frames + 1f, Mathf.Abs(clip.BeltTo - clip.BeltFrom)), x = Mathf.Clamp(Mathf.Abs(frame - clip.Grip), 0f, way);
            var grab = at + turn * (shaft * Grab);
            var via = WornPlace.Turned(bones[_bone], root) * _via;
            if (x < _frames)
                turn = Quaternion.Slerp(turn, via, _gently ? Gently(x / _frames) : Softly(x / _frames));
            else
            {
                float t = Softly((x - _frames) / (way - _frames));
                var end = _roll ? hold.rotation * Quaternion.AngleAxis(180f, shaft) : hold.rotation;
                turn = Quaternion.Slerp(via, end, t);
                if (_roll) turn *= Quaternion.AngleAxis(180f * t, shaft);
            }
            at = palm - turn * (shaft * Grab);
            if (x < Closes) at += (grab - palm) * (1f - x / Closes);
            at = Vector3.Lerp(at, hold.GetColumn(3), Mathf.SmoothStep(0f, 1f, (x - Lets) / (way - Lets)));
        }

        static float Softly(float z) => z * (1f + z - z * z);
        static float Gently(float z) => z * z * (2f - z);
    }
}
