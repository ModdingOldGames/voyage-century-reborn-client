using System;
using UnityEngine;
using SN = System.Numerics;

namespace OpenVCO.World
{
    /// <summary>The body in a blow of the left hand (OtherSide), laid over what the clips do: all but the left arm, which
    /// OffhandArm moves in the same clip. It lets go when the body has something else to do: the next blow of the right hand, a step,
    /// a fall. The feet stay on the ground while the two poses blend.</summary>
    sealed class LeftBlow
    {
        /// <summary>Seconds in and out.</summary>
        public const float In = OtherSide.FadeIn, Out = OtherSide.FadeOut;
        const int Arm = 22;

        OtherSide _moves;
        float _weight;
        int _once;
        bool _lets;

        public bool On => _moves != null && !_lets;
        /// <summary>He is all in the movement; and it ends within so many seconds.</summary>
        public bool Full => _weight >= 1f;
        public bool Ends(float time, float within) => _moves != null && time >= Length(_moves) - Out - within;

        /// <summary>Seconds of the whole movement.</summary>
        public static float Length(OtherSide moves) => moves.Duration;

        public void Begin(OtherSide moves, ActorAnimator animator) { _moves = moves; _once = animator.Once; _lets = false; }
        public void Stop() { _moves = null; _weight = 0f; }

        /// <summary>Is the body free for it? Not while he walks, runs, swims or sits.</summary>
        public static bool Free(ActorAnimator animator)
        {
            string clip = animator.CurrentClip ?? "";
            return !animator.Overlaid && (clip.StartsWith("attack", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("stand", StringComparison.OrdinalIgnoreCase)
                || clip.StartsWith("skill", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("wound", StringComparison.OrdinalIgnoreCase));
        }

        public void Lay(ActorAnimator animator, float time, bool down)
        {
            if (_moves == null) return;
            if (down || animator.Once != _once || !Free(animator) || time >= Length(_moves) - Out) _lets = true;
            _weight = Mathf.MoveTowards(_weight, _lets ? 0f : 1f, Time.deltaTime / (_lets ? Out : In));
            if (_weight <= 0f) { if (_lets) _moves = null; return; }
            var bones = animator.Bones;
            var root = N(bones[0].localPosition);
            for (int i = 0; i < _pose.Length; i++) _pose[i] = N(bones[i].localRotation);
            _moves.Blend(_pose, ref root, time, _weight);
            for (int i = 0; i < Arm; i++) bones[i].localRotation = Q(_pose[i]);
            bones[0].localPosition = V(root);
        }

        readonly SN.Quaternion[] _pose = new SN.Quaternion[OtherSide.Bones];

        /// <summary>A bone in the figure's space, from the local turns alone: the figure's root is drawn mirrored.</summary>
        internal static (Vector3 At, Quaternion Turn) Of(System.Collections.Generic.IReadOnlyList<Transform> bones, int bone)
        {
            Vector3 at = Vector3.zero;
            var turn = Quaternion.identity;
            var top = bones[0].parent;
            for (var t = bones[bone]; t && t != top; t = t.parent) { at = t.localPosition + t.localRotation * at; turn = t.localRotation * turn; }
            return (at, turn);
        }

        internal static Quaternion Q(SN.Quaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        internal static Vector3 V(SN.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
        internal static SN.Quaternion N(Quaternion q) => new SN.Quaternion(q.x, q.y, q.z, q.w);
        internal static SN.Vector3 N(Vector3 v) => new SN.Vector3(v.x, v.y, v.z);
    }
}
