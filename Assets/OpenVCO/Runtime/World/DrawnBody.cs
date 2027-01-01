using System;
using System.Collections.Generic;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>The body a figure shows, as <see cref="BodyRoom"/> needs it: 0.70's garment, one of ours, or a character pack with its
    /// fitted garment. Looked at again every second: a pack comes later than the figure.</summary>
    sealed class DrawnBody
    {
        static readonly Dictionary<string, BodyRoom.Map> Maps = new Dictionary<string, BodyRoom.Map>();
        PackAvatar _pack;
        ActorFactory.ActorData _of;
        BodyRoom _room;
        float _next;

        public BodyRoom Of(GameObject model, ActorFactory.ActorData data)
        {
            if (Time.unscaledTime < _next && _of == data) return _room;
            _next = Time.unscaledTime + 1f;
            model.TryGetComponent<PackAvatar>(out var pack);
            if (_of == data && _pack == pack) return _room;
            _of = data; _pack = pack; _room = null;
            try { _room = Make(data, pack); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] the room before the body: " + e.Message); }
            return _room;
        }

        static int Strongest(BoneWeight w)
        {
            int bone = w.boneIndex0; float most = w.weight0;
            if (w.weight1 > most) { bone = w.boneIndex1; most = w.weight1; }
            if (w.weight2 > most) { bone = w.boneIndex2; most = w.weight2; }
            return w.weight3 > most ? w.boneIndex3 : bone;
        }

        static BodyRoom Make(ActorFactory.ActorData data, PackAvatar pack)
        {
            var skeleton = data.Skeleton.Skeleton;
            if (skeleton.BoneCount != OtherSide.Bones) return null;
            // 0.70's collar bones hang on one bone of the back, a pack's on its third (PlayerRigRetarget)
            int chest = pack ? 13 : skeleton.Parents[16];
            var arms = pack ? pack.RestArms : BodyRoom.Rest(skeleton);
            var meshes = new List<(Mesh mesh, Func<int, int> slot, float scale)>();
            if (pack)
                foreach (var (mesh, bones) in pack.Torso())
                {
                    var slots = Array.ConvertAll(bones, b => b ? pack.SlotOf(b) : 0);
                    meshes.Add((mesh, b => slots[b], pack.Pack.Manifest.scale));
                }
            else
                foreach (var p in data.Parts)
                    if (p.Mesh && p.Skinned && !p.IsHandItem && !p.UsesAttachmentSocket && p.Part.Section != OffhandArm.Sheath && (p.Part.Source ?? "").Replace('\\', '/').IndexOf("/hat/", StringComparison.OrdinalIgnoreCase) < 0)
                        meshes.Add((p.Mesh, b => b, 1f));
            string key = chest.ToString();
            foreach (var m in meshes) key += "|" + m.mesh.GetInstanceID();
            if (!Maps.TryGetValue(key, out var map))
            {
                var corners = new List<System.Numerics.Vector3>();
                foreach (var (mesh, slot, scale) in meshes)
                {
                    if (!mesh.isReadable) { Debug.LogWarning("[OpenVCO] the room before the body: " + mesh.name + " cannot be read, arms may reach into it"); continue; }
                    var weights = mesh.boneWeights;
                    var points = mesh.vertices;
                    if (weights.Length != points.Length) continue;
                    var torso = Array.ConvertAll(weights, w => BodyRoom.Torso(slot(Strongest(w))));
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                        var all = mesh.GetTriangles(s);
                        for (int t = 0; t + 2 < all.Length; t += 3)
                            if (torso[all[t]] && torso[all[t + 1]] && torso[all[t + 2]])
                                for (int c = 0; c < 3; c++) corners.Add(LeftBlow.N(points[all[t + c]] * scale));
                    }
                }
                if (Maps.Count > 64) Maps.Clear();
                Maps[key] = map = corners.Count > 0 ? new BodyRoom.Map(corners, arms) : null;
            }
            return map == null ? null : new BodyRoom(skeleton, chest, map, arms);
        }
    }
}
