using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>The captain of the inventory window holds a pistol upright as in the world: one in both hands (<see cref="PistolUp"/>), two in the calm hold, or one
    /// beside another weapon in the first hold, of <see cref="PairGuard"/> (ours; owner, 2027-01-01). Only the arms and a quiet breath move.</summary>
    [DefaultExecutionOrder(165)] // after the clips and the second weapon's arm, before a character pack copies the pose
    public sealed class PistolRest : MonoBehaviour
    {
        ActorAnimator _animator;
        ActorFactory.ActorData _data;
        PistolUp _one;
        PairGuard _pair;
        readonly WornHat _hat = new WornHat();
        readonly DrawnBody _body = new DrawnBody();
        int _stance;
        System.Numerics.Vector3 _right, _left;
        readonly System.Numerics.Quaternion[] _pose = new System.Numerics.Quaternion[OtherSide.Bones];

        /// <summary><paramref name="stance"/>: the ActionSet of the main weapon.</summary>
        public static void Hold(GameObject model, ActorFactory.ActorData data, int stance)
        {
            if (!model.TryGetComponent<ActorAnimator>(out var animator)) return;
            string sex = OffhandArm.Sex(animator, data);
            if (sex != "man" && sex != "woman") return;
            if (!model.TryGetComponent<PistolRest>(out var rest)) rest = model.AddComponent<PistolRest>();
            rest._animator = animator; rest._data = data; rest._stance = stance;
            rest._one = null; rest._pair = null;
            bool modern = OffhandArm.Modern(data);
            if (data.Second == null) { if (stance == 5) { rest._one = SheathedWeapon.UpOf(data, sex, modern); rest._right = LeftBlow.N(OffhandArm.RightBarrel(sex, modern)); } }
            else if (stance == 5 || stance is 2 or 4 or 8 && !data.Second.Blade)
            {
                var axis = OffhandArm.Load("offhand_pistol." + sex + ".json", modern)["aim"]["axis"];
                if (axis.Count != 3) return;
                var gun = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(axis[0].Float(), axis[1].Float(), axis[2].Float()));
                var blade = OtherSide.Blade;
                rest._right = stance == 5 ? new System.Numerics.Vector3(gun.X, -gun.Y, gun.Z) : blade;
                rest._left = data.Second.Blade ? new System.Numerics.Vector3(blade.X, -blade.Y, blade.Z) : gun;
                rest._pair = new PairGuard(data.Skeleton.Skeleton, null);
            }
        }

        void LateUpdate()
        {
            if (_one == null && _pair == null || !_animator || !_animator.isActiveAndEnabled) return;
            var bones = _animator.Bones;
            for (int b = 0; b < _pose.Length; b++) _pose[b] = LeftBlow.N(bones[b].localRotation);
            var hat = _hat.Of(gameObject, _data, bones[15]);
            if (_one != null)
            {
                _one.Lay(_pose, 1f);
                hat?.Clear(_data.Skeleton.Skeleton, _pose, false, _right, 1f, Time.unscaledTime);
                if (_body.Of(gameObject, _data) is { } alone)
                    BodyRoom.Follow(_data.Skeleton.Skeleton, _pose, true, alone.Clear(_data.Skeleton.Skeleton, _pose, false, _right, 1f, Time.unscaledTime));
            }
            else
            {
                _pair.Hat = hat;
                var root = LeftBlow.N(bones[0].localPosition);
                _pair.Lay(_pose, ref root, Time.unscaledTime, 1f, 0, 0, 1f, _stance, _data.Second.Stance, _right, _left, calm: 1f);
                bones[0].localPosition = LeftBlow.V(root);
                var room = _body.Of(gameObject, _data);
                if (_stance == 5) room?.Clear(_data.Skeleton.Skeleton, _pose, false, _right, 1f, Time.unscaledTime);
                if (!_data.Second.Blade) room?.Clear(_data.Skeleton.Skeleton, _pose, true, _left, 1f, Time.unscaledTime);
            }
            for (int b = 0; b < _pose.Length; b++) bones[b].localRotation = LeftBlow.Q(_pose[b]);
        }
    }
}
