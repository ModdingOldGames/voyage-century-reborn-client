using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;
using OpenVCO.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// The oar banks of the 0.70 galleys: a ship ini section with MODELTYPE 1, ANIMATION and BONE ([S/oar] in 2011023,
    /// 2011024, 2011039, 2011042, 2011046, 2011048, 2011065) puts a skinned GM (object\ship\&lt;id&gt;\&lt;id&gt;m, one bone per oar
    /// and loom) on the hull's "oar" label (at the hull origin in every one of them) and plays its animation/&lt;ANIMATION&gt;.ani:
    /// standing0 (frame 0, oars level) at rest, walking0 / running0 (the same 0..30 stroke) under way, turning0_r /
    /// turning0_l (only the +X / -X bank pulls) while the ship turns. These are the only moving parts on a 0.70 hull: the
    /// ship models carry no crew (no human mesh, texture or label; the hull labels jiaban / kongzhong / weigan are hit
    /// points for deck, air and mast impacts, hook / armor are boarding and armour mounts).
    /// </summary>
    public sealed class ShipOars : MonoBehaviour
    {
        static readonly Dictionary<string, ActorFactory.SkeletonData> Skeletons = new Dictionary<string, ActorFactory.SkeletonData>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Key of the skeleton and clips in the static cache (prototype clones carry it over).</summary>
        public string SkeletonKey;
        public SkinnedMeshRenderer Renderer;

        /// <summary>Speed (m/s, ShipView.Speed) above which the oars row; yaw rate (deg/s) above which one bank pulls alone.
        /// [OpenVCO thresholds: the engine's own switch is not decoded]</summary>
        public static float RowSpeed = 0.5f, TurnRate = 3f;

        ActorAnimator _animator;
        ShipView _view;
        float _lastYaw, _yawRate;
        public string Clip => _animator != null ? _animator.CurrentClip : null;

        /// <summary>Builds the oar bank of a ship ini section under the hull, or returns null when the section is not one.</summary>
        public static GameObject Build(IniSection s, GmModel hullModel, Transform hull, List<string> textureFolders)
        {
            if (VcoIni.I(s, "MODELTYPE", 8) != 1) return null;
            string animName = s.Get("ANIMATION")?.Trim(), modelPath = s.Get("MODEL")?.Trim(), point = s.Get("POINT")?.Trim();
            if (string.IsNullOrEmpty(animName) || string.IsNullOrEmpty(modelPath)) return null;
            string boneName = s.Get("BONE")?.Trim();
            if (string.IsNullOrEmpty(boneName)) boneName = animName;
            var loc = VcoAssets.Instance.Locator;
            string gmPath = loc.FindModel(modelPath + ".GM");
            string aniPath = loc.FindAnimation(animName + ".ani");
            if (gmPath == null || aniPath == null) return null;
            var data = LoadSkeleton(aniPath, boneName, loc);
            if (data == null) return null;
            var gm = GmModel.Load(gmPath);
            string folder = Path.GetDirectoryName(gmPath);
            return Build(s.Name, Path.GetFileNameWithoutExtension(gmPath), gm, data, point, hullModel, hull, t =>
            {
                string tex = loc.FindTexture(t, textureFolders);
                string near = Path.Combine(folder, t + ".tx");
                return tex == null && File.Exists(near) ? near : tex;
            });
        }

        /// <summary>The oar bank of one of our own galleys (&lt;id&gt;m.glb), whose bones and strokes come from the .glb.</summary>
        public static GameObject BuildOurs(ItemModels.ItemModel m, Transform hull)
        {
            string key = ItemModels.ItemModelIds.Prefix + m.Id + "/oars";
            var sk = m.OarSkeleton;
            var data = new ActorFactory.SkeletonData { Key = key, Skeleton = sk, Clips = m.OarClips, Bindposes = new Matrix4x4[sk.BoneCount] };
            for (int i = 0; i < sk.BoneCount; i++) data.Bindposes[i] = ActorFactory.ToUnity(sk.InverseBind[i]);
            Skeletons[key] = data;
            return Build("oars", m.Id + "m", m.Oars, data, "oar", m.Main, hull, t => t);
        }

        static GameObject Build(string name, string meshName, GmModel gm, ActorFactory.SkeletonData data, string point, GmModel hullModel, Transform hull, Func<string, string> texture)
        {
            var mesh = SkinnedMesh(gm, data, meshName, out var objMats);
            if (mesh == null) return null;

            var root = new GameObject(name + ":" + meshName);
            root.transform.SetParent(hull, false);
            GmLabel label = null;
            if (!string.IsNullOrEmpty(point))
                foreach (var l in hullModel.Labels)
                    if (string.Equals(l.Name, point, StringComparison.OrdinalIgnoreCase)) { label = l; break; }
            if (label != null)
            {
                var m = ActorFactory.ToUnity(label.Matrix);
                root.transform.localPosition = m.GetColumn(3);
            }
            var sk = data.Skeleton;
            var bones = new Transform[sk.BoneCount];
            for (int i = 0; i < bones.Length; i++) bones[i] = new GameObject("bone" + i).transform;
            for (int i = 0; i < bones.Length; i++)
            {
                int p = sk.Parents[i];
                bones[i].SetParent(p >= 0 && p < bones.Length && p != i ? bones[p] : root.transform, false);
                bones[i].localPosition = new Vector3(sk.Offsets[i].X, sk.Offsets[i].Y, sk.Offsets[i].Z);
                var q = sk.Animation.Rotations[i][0];
                bones[i].localRotation = new Quaternion(q.X, q.Y, q.Z, q.W);
            }
            var go = new GameObject("oars");
            go.transform.SetParent(root.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = root.transform;
            var b = mesh.bounds;
            b.Expand(2f);
            smr.localBounds = b;
            smr.quality = SkinQuality.Bone2;
            var mats = new Material[objMats.Length];
            for (int i = 0; i < objMats.Length; i++)
            {
                string tex = null;
                bool oneSided = false;
                int mi = objMats[i];
                if (mi >= 0 && mi < gm.Materials.Length)
                {
                    int ti = gm.Materials[mi].DiffuseTexture;
                    if (ti >= 0 && ti < gm.Textures.Length) tex = texture(gm.Textures[ti]);
                    oneSided = ItemModelLibrary.IsKey(tex) && GlbModels.OneSided(gm.Materials[mi]);
                }
                mats[i] = VcoAssets.Instance.ActorMaterial(tex, oneSided: oneSided);
            }
            smr.sharedMaterials = mats;
            LitShadows.Register(smr);
            var oars = root.AddComponent<ShipOars>();
            oars.SkeletonKey = data.Key;
            oars.Renderer = smr;
            return root;
        }

        static ActorFactory.SkeletonData LoadSkeleton(string aniPath, string boneName, OpenVCO.Formats.ResourceLocator loc)
        {
            if (Skeletons.TryGetValue(aniPath, out var cached)) return cached;
            ActorFactory.SkeletonData data = null;
            try
            {
                var clips = AniFile.Load(aniPath);
                string anName = string.IsNullOrWhiteSpace(clips.AnimationFile) ? Path.GetFileNameWithoutExtension(aniPath) + ".an" : clips.AnimationFile.Trim();
                string anPath = loc.FindAnimation(anName);
                if (anPath != null)
                {
                    var an = AnFile.Load(anPath);
                    string bonPath = loc.FindAnimation(boneName + ".bon");
                    var bon = bonPath != null ? BonFile.Load(bonPath) : null;
                    if (bon != null && bon.BoneCount != an.BoneCount) bon = null;
                    var sk = new Skeleton(an, bon);
                    data = new ActorFactory.SkeletonData { Key = aniPath, Skeleton = sk, Clips = clips, Bindposes = new Matrix4x4[sk.BoneCount] };
                    for (int i = 0; i < sk.BoneCount; i++) data.Bindposes[i] = ActorFactory.ToUnity(sk.InverseBind[i]);
                }
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] oars {aniPath}: {e.Message}"); }
            Skeletons[aniPath] = data;
            return data;
        }

        /// <summary>The GM's skinned buffers with their two bones per vertex (as ActorFactory builds actors), bind poses set.</summary>
        static Mesh SkinnedMesh(GmModel model, ActorFactory.SkeletonData data, string name, out int[] objectMaterials)
        {
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var weights = new List<BoneWeight>();
            var subs = new List<int[]>(); var mats = new List<int>();
            int boneCount = data.Skeleton.BoneCount;
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var b = model.Buffers[obj.BufferIndex];
                int baseIndex = pos.Count;
                bool skinned = b.IsSkinned && b.BoneIndices != null && b.BlendWeights != null;
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    var p = b.Positions[v];
                    var n = b.Normals.Length > v ? b.Normals[v] : System.Numerics.Vector3.UnitY;
                    pos.Add(new Vector3(p.X, p.Y, p.Z));
                    nrm.Add(new Vector3(n.X, n.Y, n.Z));
                    if (b.UVs.Length > 0 && b.UVs[0].Length > v) { var t = b.UVs[0][v]; uv.Add(float.IsFinite(t.X) && float.IsFinite(t.Y) ? new Vector2(t.X, 1f - t.Y) : Vector2.zero); }
                    else uv.Add(Vector2.zero);
                    var bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                    if (skinned)
                    {
                        int a = b.BoneIndices[v * 4], c = b.BoneIndices[v * 4 + 1];
                        float w = Mathf.Clamp01(b.BlendWeights[v]);
                        if (a >= boneCount) a = 0;
                        if (c >= boneCount) c = 0;
                        if (a == c) { bw.boneIndex0 = a; bw.weight0 = 1f; }
                        else if (w >= 0.5f) { bw.boneIndex0 = a; bw.weight0 = w; bw.boneIndex1 = c; bw.weight1 = 1f - w; }
                        else { bw.boneIndex0 = c; bw.weight0 = 1f - w; bw.boneIndex1 = a; bw.weight1 = w; }
                    }
                    weights.Add(bw);
                }
                var tris = new int[obj.TriangleCount * 3];
                for (int t = 0, i = 0; t < obj.TriangleCount; t++)
                {
                    int at = (obj.FirstTriangle + t) * 3;
                    tris[i++] = baseIndex + model.Indices[at];
                    tris[i++] = baseIndex + model.Indices[at + 1];
                    tris[i++] = baseIndex + model.Indices[at + 2];
                }
                subs.Add(tris);
                mats.Add(obj.MaterialIndex);
            }
            objectMaterials = mats.ToArray();
            if (pos.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = data.Bindposes;
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        void Start()
        {
            if (Renderer == null || SkeletonKey == null || !Skeletons.TryGetValue(SkeletonKey, out var data) || data == null) { enabled = false; return; }
            _animator = gameObject.AddComponent<ActorAnimator>();
            _animator.Init(data, Renderer.bones);
            _animator.Play(true, "standing0");
            _view = GetComponentInParent<ShipView>();
            if (_view != null) _lastYaw = _view.transform.eulerAngles.y;
        }

        int _viewTries;
        void Update()
        {
            if (_animator == null) return;
            // the ship is put under its entity's ShipView after it is built: look again until it is there
            if (_view == null && _viewTries < 120) { _viewTries++; _view = GetComponentInParent<ShipView>(); if (_view != null) _lastYaw = _view.transform.eulerAngles.y; }
            float speed = 0f;
            if (_view != null)
            {
                float dt = Mathf.Max(Time.deltaTime, 1e-4f);
                float yaw = _view.transform.eulerAngles.y;
                _yawRate = Mathf.Lerp(_yawRate, Mathf.DeltaAngle(_lastYaw, yaw) / dt, 1 - Mathf.Exp(-dt * 4f));
                _lastYaw = yaw;
                speed = _view.Sinking ? 0f : _view.Speed;
                if (_view.Sinking) _yawRate = 0f;
            }
            // yaw growing = turning to starboard (+X): turning0_r pulls the +X bank, turning0_l the -X bank
            if (Mathf.Abs(_yawRate) > TurnRate) _animator.Play(true, _yawRate > 0 ? "turning0_r" : "turning0_l");
            else if (speed > RowSpeed) _animator.Play(true, "running0", "walking0");
            else _animator.Play(true, "standing0");
        }
    }
}