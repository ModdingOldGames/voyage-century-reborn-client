using System;
using System.Collections.Generic;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// World positions of an actor's model labels (ActorFactory.ActorData.Points). A label follows its bone exactly as its
    /// part's vertices do (bone matrix x bindpose x mesh-space position); labels of static models follow the model root.
    /// Used for the SaberArc blade points of weapons (BladeTrails) and the s_body point hit effects start from.
    /// </summary>
    public sealed class ActorPoints : MonoBehaviour
    {
        ActorFactory.ActorData _data;
        IReadOnlyList<Transform> _bones;

        public ActorFactory.ActorData Data => _data;

        public static ActorPoints Attach(GameObject model, ActorFactory.ActorData data)
        {
            if (model == null || data == null) return null;
            var p = model.GetComponent<ActorPoints>();
            if (p == null) p = model.AddComponent<ActorPoints>();
            p._data = data;
            var anim = model.GetComponent<ActorAnimator>();
            p._bones = anim != null ? anim.Bones : null;
            return p;
        }

        public Vector3 World(ActorFactory.ActorPoint p) => World(p.Bone, p.Position);

        public Vector3 World(int bone, Vector3 meshPosition)
        {
            var bind = _data?.Skeleton?.Bindposes;
            if (bone >= 0 && _bones != null && bind != null && bone < _bones.Count && bone < bind.Length && _bones[bone] != null)
                return (_bones[bone].localToWorldMatrix * bind[bone]).MultiplyPoint3x4(meshPosition);
            return transform.TransformPoint(meshPosition);
        }

        /// <summary>World position of the first label with this name (case-insensitive).</summary>
        public bool TryWorld(string name, out Vector3 world)
        {
            world = default;
            if (_data == null || string.IsNullOrEmpty(name)) return false;
            foreach (var p in _data.Points)
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { world = World(p); return true; }
            return false;
        }
    }
}
