using System.Collections.Generic;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        // Some costumes share a skeleton but move the skinned hand away
        // from the original s_weapon socket. Check the distal finger vertices
        // in hand space once when the rig is built. Keep a good authored pivot.
        static void FitGrips(Folk f, CarryRig rig)
        {
            float bestFace = .085f;
            foreach (var renderer in f.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = renderer.sharedMesh;
                if (!m || !m.isReadable) continue;
                var bones = renderer.bones;
                var bind = m.bindposes;
                var weights = m.boneWeights;
                var vertices = m.vertices;
                if (weights.Length != vertices.Length) continue;
                // Estimate the nose from the centre of the face, below any
                // hat brim. Several heads sit significantly below bone 15.
                // Cache the lip point in head space so it follows every nod.
                var chain = f.A.Bones;
                if (chain.Count > 15 && chain[15].parent == rig.Shoulders)
                {
                    var head = chain[15];
                    int ix = System.Array.IndexOf(bones, head);
                    if (ix >= 0 && ix < bind.Length)
                    {
                        var origin = bind[ix].inverse.MultiplyPoint3x4(Vector3.zero);
                        var tip = Vector3.zero;
                        for (int k = 0; k < weights.Length; k++)
                        {
                            if (weights[k].boneIndex0 != ix) continue;
                            var p = vertices[k] - origin;
                            if (Mathf.Abs(p.x) < .036f && p.y > -.114f && p.y < .08f &&
                                p.z - .09f * p.y > tip.z - .09f * tip.y && p.z < .169f) tip = p;
                        }
                        // Some actors have a separate scarf or beard mesh.
                        // A chin on the first submesh must not mask the face.
                        if (tip.z > bestFace)
                        {
                            bestFace = tip.z;
                            rig.MouthLocal = bind[ix].MultiplyVector(new Vector3(0, tip.y - .025f, tip.z - .003f));
                        }
                    }
                }
                for (int i = 0; i < 2; i++)
                {
                    if (!rig.Finger[i]) continue;
                    int hand = System.Array.IndexOf(bones, rig.Hand[i]);
                    int finger = System.Array.IndexOf(bones, rig.Finger[i]);
                    if (hand < 0 || hand >= bind.Length) continue;
                    var knuckles = rig.Finger[i].localPosition.normalized;
                    var inward = rig.PalmAxis[i];
                    float end = 0;
                    var points = new System.Collections.Generic.List<Vector3>(32);
                    for (int k = 0; k < weights.Length; k++)
                    {
                        int b = weights[k].boneIndex0;
                        if ((b != hand && b != finger) || weights[k].weight0 < .5f) continue;
                        var p = bind[hand].MultiplyPoint3x4(vertices[k]);
                        points.Add(p);
                        end = Mathf.Max(end, Vector3.Dot(p, knuckles));
                    }
                    if (points.Count < 8 || end < .08f || end > .31f) continue;
                    int count = 0;
                    var centre = Vector3.zero;
                    foreach (var point in points)
                        if (Vector3.Dot(point, knuckles) >= end - .055f) { centre += point; count++; }
                    if (count < 4) continue;
                    centre /= count;
                    var fitted = centre + knuckles * (end - .044f - Vector3.Dot(centre, knuckles)) + inward * .019f;
                    if ((fitted - rig.GripLocal[i]).sqrMagnitude > .038f * .038f) rig.GripLocal[i] = fitted;
                }
            }
        }

        // Work in the actor's mirrored bone space. Aim first along the
        // knuckles, then twist around them so the palm cups the handle.
        static void OrientHand(CarryRig r, int i, Vector3 along, Vector3 inward, bool alignGrip)
        {
            var h = r.Hand[i];
            if (!r.Finger[i]) return;
            // For a closed fist around a hammer the handle, rather than
            // the finger joint, defines the extension of the wrist.
            Aim(h, alignGrip ? h.TransformVector(r.GripLocal[i]) : r.Finger[i].position - h.position, along);
            Aim(h, Vector3.ProjectOnPlane(h.TransformVector(r.PalmAxis[i]), along),
                Vector3.ProjectOnPlane(inward, along));
        }

        // Solve for a palm contact rather than a wrist. FK after the IK solve
        // also keeps the item attached when an arm cannot quite extend that far.
        static readonly Dictionary<Mesh, Mesh> BareMeshes = new Dictionary<Mesh, Mesh>();

        /// <summary>Takes the stick or sword that is part of the body (TownHandItems) out of a townsman's hand.</summary>
        internal static void BareHands(GameObject body, ActorFactory.ActorData data, int model)
        {
            if (!TownHandItems.Models.Contains(model) || data?.Points == null) return;
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                if (!BareMeshes.TryGetValue(mesh, out var bare) || !bare)
                {
                    var v = mesh.vertices; var w = mesh.boneWeights;
                    if (w.Length != v.Length) continue;
                    var t = mesh.triangles;
                    var drop = new bool[t.Length / 3];
                    foreach (var p in data.Points)
                    {
                        if (!string.Equals(p.Name, "s_weapon", System.StringComparison.OrdinalIgnoreCase) && !string.Equals(p.Name, "s_weapon2", System.StringComparison.OrdinalIgnoreCase)) continue;
                        int bone = p.Bone;
                        var held = TownHandItems.Held(t, v.Length, i => (v[i].x, v[i].y, v[i].z),
                            i => (w[i].boneIndex0 == bone || w[i].boneIndex0 == bone + 1 ? w[i].weight0 : 0f) + (w[i].boneIndex1 == bone || w[i].boneIndex1 == bone + 1 ? w[i].weight1 : 0f),
                            (p.Position.x, p.Position.y, p.Position.z));
                        for (int i = 0; i < drop.Length; i++) drop[i] |= held[i];
                    }
                    bare = Instantiate(mesh);
                    bare.name = mesh.name + " bare hands";
                    for (int s = 0, at = 0; s < mesh.subMeshCount; s++)
                    {
                        var part = mesh.GetTriangles(s);
                        var keep = new List<int>(part.Length);
                        for (int i = 0; i + 2 < part.Length; i += 3, at++) if (!drop[at]) { keep.Add(part[i]); keep.Add(part[i + 1]); keep.Add(part[i + 2]); }
                        bare.SetTriangles(keep, s, false);
                    }
                    BareMeshes[mesh] = bare;
                }
                skin.sharedMesh = bare;
            }
        }

        static Vector3 Hold(CarryRig r, int i, Vector3 contact, Quaternion frame, Vector3 pole, float blend = 1, bool alignGrip = false)
        {
            var upper = r.Upper[i]; var fore = r.Fore[i]; var h = r.Hand[i];
            Quaternion a = upper.localRotation, b = fore.localRotation, c = h.localRotation;
            var forward = frame * Vector3.forward;
            var inward = frame * (i == 0 ? Vector3.left : Vector3.right);
            var grip = r.GripLocal[i];
            OrientHand(r, i, forward, inward, alignGrip);
            Reach(upper, fore, h, contact - h.TransformVector(grip), pole);
            OrientHand(r, i, forward, inward, alignGrip);
            if (blend < 1)
            {
                upper.localRotation = Quaternion.Slerp(a, upper.localRotation, blend);
                fore.localRotation = Quaternion.Slerp(b, fore.localRotation, blend);
                h.localRotation = Quaternion.Slerp(c, h.localRotation, blend);
            }
            return h.TransformPoint(grip);
        }

        static void Posture(Folk f, float lean, float twist, float headPitch)
        {
            var root = f.Root.transform;
            var rig = f.Rig;
            int n = rig.Spine.Count;
            foreach (var bone in rig.Spine)
            {
                Bend(bone, root.right, lean / n, Vector3.up);
                Bend(bone, Vector3.up, twist / n, root.forward);
            }
            var bones = f.A.Bones;
            if (bones.Count > 15 && bones[15].parent == rig.Shoulders)
            {
                Bend(bones[15], root.right, headPitch, root.forward);
                Bend(bones[15], Vector3.up, -twist * .76f, root.forward);
            }
        }
    }
}
