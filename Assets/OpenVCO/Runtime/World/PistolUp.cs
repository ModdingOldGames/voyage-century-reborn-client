using System;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>
    /// One pistol, drawn, standing outside a fight: upright beside the face in both hands. The arms are 0.70's own, from the fighting
    /// stance of its newer movement set ("attacking5" of animation_new); that they are held so outside a fight, in both sets, on
    /// the legs of the standing clip and while he walks and runs, is ours (owner, 2027-01-01). 0.70 itself lets the pistol hang there (standing5).
    /// Rotations are the skeleton's own, as in <see cref="OtherSide"/>.
    /// </summary>
    public sealed class PistolUp
    {
        public const string Clip = "attacking5";
        const int Chest = 14, Head = 15, First = 16, Bones = 26;
        /// <summary>The stance of the newer set is turned far aside over spread legs. Over quiet legs the waist goes along only so far (degrees).</summary>
        public const float MostTurn = 25f, MostBow = 14f;

        readonly Skeleton _skeleton;
        readonly Quaternion[] _arms = new Quaternion[Bones - First];
        readonly Quaternion _rest;
        readonly float _turn, _bow;

        /// <summary><paramref name="newer"/> and <paramref name="frame"/>: the newer set's turns and the first frame of its stance. All sets
        /// of a captain have the same bones.</summary>
        public PistolUp(Skeleton skeleton, AnFile newer, int frame)
        {
            _skeleton = skeleton;
            _rest = Quaternion.Inverse(Quaternion.CreateFromRotationMatrix(skeleton.BindWorld[Chest]));
            var pose = new Quaternion[Bones];
            for (int b = 0; b < Bones; b++) pose[b] = Quaternion.Normalize(newer.Rotations[b][frame]);
            Array.Copy(pose, First, _arms, 0, _arms.Length);
            (_turn, _bow) = Faces(pose);
        }

        /// <summary>Whether a clip has the pistol upright by itself: the newer male run has, the other walks and runs let it hang.</summary>
        public static bool Upright(Skeleton skeleton, AnimationClip clip, Vector3 gun)
        {
            foreach (int f in new[] { clip.StartFrame, (clip.StartFrame + clip.EndFrame) / 2 })
            {
                var q = Quaternion.Identity;
                for (int i = 19; i >= 0; i = skeleton.Parents[i]) { q = Quaternion.Normalize(skeleton.Animation.Rotations[i][f]) * q; if (i == 0) break; }
                if (Vector3.Transform(Vector3.Normalize(gun), q).Y < .7f) return false;
            }
            return true;
        }

        /// <summary><paramref name="moving"/>: how far he is on his way; the chest then keeps half of its own swing and the arms give a
        /// little with the step.</summary>
        public void Lay(Quaternion[] pose, float weight, float moving = 0f)
        {
            if (weight <= 0f) return;
            float w = Even(weight);
            var (turn, bow) = Faces(pose);
            moving = Math.Clamp(moving, 0f, 1f);
            turn = Near(_turn - turn * (1f - .5f * moving), MostTurn) * w; bow = Near(_bow - bow, MostBow) * w;
            for (int b = 12; b <= Chest; b++) { Turn(pose, b, Vector3.UnitY, turn / 3f); Turn(pose, b, Vector3.UnitX, bow / 3f); }
            // the eyes stay where they were
            Turn(pose, Head, Vector3.UnitX, -bow); Turn(pose, Head, Vector3.UnitY, -turn);
            for (int b = First; b < Bones; b++) pose[b] = Quaternion.Slerp(pose[b], _arms[b - First], w);
            if (moving <= 0f) return;
            float Ahead(int thigh) => Vector3.Normalize(Vector3.Transform(_skeleton.Offsets[thigh + 1], World(pose, thigh))).Z;
            float stride = Math.Clamp(Ahead(4) - Ahead(8), -1.2f, 1.2f);
            // both arms alike, so the hands stay together
            float give = (.06f * stride * stride - .02f) * moving * w;
            Turn(pose, 17, Vector3.UnitX, give); Turn(pose, 22, Vector3.UnitX, give);
        }

        static float Near(float angle, float degrees) => Math.Clamp(angle, -degrees * MathF.PI / 180f, degrees * MathF.PI / 180f);

        (float turn, float bow) Faces(Quaternion[] pose)
        {
            var fore = Vector3.Transform(Vector3.UnitZ, World(pose, Chest) * _rest);
            return (MathF.Atan2(fore.X, fore.Z), MathF.Asin(Math.Clamp(-fore.Y, -1f, 1f)));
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
}
