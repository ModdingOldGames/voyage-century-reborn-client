using System;
using System.Collections.Generic;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>The hat a figure wears, as <see cref="HatRoom"/> needs it: read once from the drawn mesh, 0.70's or ours, where a character pack
    /// or the head bone carries it. Looked at again every second: a pack comes later than the figure.</summary>
    sealed class WornHat
    {
        SkinnedMeshRenderer _hat;
        Transform _holder;
        HatRoom _room;
        float _next;

        public HatRoom Of(GameObject model, ActorFactory.ActorData data, Transform head)
        {
            if (Time.unscaledTime < _next) return _hat ? _room : null;
            _next = Time.unscaledTime + 1f;
            if (_hat && _hat.transform.IsChildOf(model.transform) && _holder && _holder == Holder(_hat)) return _room;
            _hat = null; _room = null;
            var part = data.Parts.Find(p => p.Mesh && !p.IsHandItem && (p.Part.Source ?? "").Replace('\\', '/').IndexOf("/hat/", StringComparison.OrdinalIgnoreCase) >= 0);
            if (part == null || !part.Mesh.isReadable) return null;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh == part.Mesh) _hat = r;
            if (!_hat) return null;
            _holder = Holder(_hat);
            int bone = Bone(part.Mesh);
            var binds = part.Mesh.bindposes;
            if (!_holder || bone >= binds.Length) return null;
            var place = head.worldToLocalMatrix * _holder.localToWorldMatrix * binds[bone];
            var points = part.Mesh.vertices;
            var corners = new List<System.Numerics.Vector3>();
            foreach (int i in part.Mesh.triangles) corners.Add(LeftBlow.N(place.MultiplyPoint3x4(points[i])));
            return _room = new HatRoom(corners);
        }

        static int Bone(Mesh mesh) { var w = mesh.boneWeights; return w.Length > 0 ? w[0].boneIndex0 : 0; }
        static Transform Holder(SkinnedMeshRenderer hat) { int b = Bone(hat.sharedMesh); var bones = hat.bones; return b < bones.Length ? bones[b] : null; }
    }
}
