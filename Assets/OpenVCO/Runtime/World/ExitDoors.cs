using System;
using System.Collections.Generic;
using OpenVCO.Client.World;
using OpenVCO.Formats.Models;
using OpenVCO.Protocol;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The door or gate a zone exit stands at, as a pick volume. In the original (seen in BBO, 2026-12) the open/close door
    /// cursor shows over the door or gate model that leads on, and a click there walks to it and goes through; OpenVCO's
    /// exits are server door objects at the exit point (the blue anchor 4000190), which alone showed that cursor.
    /// Each scene's drawn models are scanned once: every connected mesh piece whose diffuse texture is a door texture
    /// (door.bmp, door2.bmp, n02door.bmp, vdoor06.bmp, 1038020door.bmp ...) becomes a box; a door object takes the boxes
    /// within <see cref="Reach"/> m of it (a double door, a gate's two wings). Exits with no door texture near them (open
    /// city gates, port roads, suburb paths) get a gate-sized box over the marker instead. The box is a trigger child of the
    /// door's EntityView, so the world pick sees the door object (SelectState 5: the door cursor; one Interact: the
    /// server walks there and takes the exit), while camera collision and ground probes, which ignore triggers, do not.
    /// </summary>
    public static class ExitDoors
    {
        /// <summary>Horizontal reach from the exit point to a door piece (m).</summary>
        public static float Reach = 5f;
        /// <summary>A piece larger than this (m) is a wall or a whole facade sharing the door texture, not a door.</summary>
        public static float MaxPiece = 9f;
        /// <summary>The fallback box over the marker: width/depth and height (m).</summary>
        public static Vector3 FallbackSize = new Vector3(2.4f, 3.2f, 2.4f);

        static readonly List<Bounds> _pieces = new List<Bounds>();
        /// <summary>Scene the pieces belong to; bumped on every scene, so door views rebuild their box.</summary>
        public static int SceneId { get; private set; }
        public static int Version { get; private set; }
        public static int PieceCount => _pieces.Count;
        /// <summary>Door objects whose pick is live (ExitDoorPick), for the wall / gate test of WorldController.Pick.</summary>
        internal static readonly List<ExitDoorPick> Live = new List<ExitDoorPick>();
        /// <summary>Horizontal reach (m) of a door object over the building around it: a gate's arch and pillars, a
        /// tavern's front.</summary>
        public static float WallReach = 4.5f;

        /// <summary>
        /// The door object whose gate or building a world hit belongs to: the nearest live door within
        /// <see cref="WallReach"/> m (horizontally) of a hit on scenery other than the walk patch, from half a metre below
        /// the exit to seven above it. Most 0.70 towns bake their doors and gates into the building textures (only 30 of
        /// 327 land exits have a "door" texture beside them), so the solid scenery the camera collides with (the
        /// CameraBlock set) stands in for the door model there.
        /// </summary>
        public static EntityView DoorAt(Vector3 hit)
        {
            EntityView best = null;
            float bestD = WallReach * WallReach;
            foreach (var pick in Live)
            {
                if (pick == null || !pick.Active) continue;
                var at = pick.ExitPoint;
                if (hit.y < at.y - 0.5f || hit.y > at.y + 7f) continue;
                float d = (hit.x - at.x) * (hit.x - at.x) + (hit.z - at.z) * (hit.z - at.z);
                if (d < bestD) { bestD = d; best = pick.View; }
            }
            return best;
        }

        static bool DoorTexture(string t) => t != null && t.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Worker thread: the door pieces of a scene's drawn models.</summary>
        public static List<Bounds> Collect(IEnumerable<GmModel> models)
        {
            var result = new List<Bounds>();
            foreach (var m in models)
            {
                if (m == null) continue;
                foreach (var obj in m.Objects)
                {
                    if (obj.TriangleCount <= 0 || obj.VertexCount <= 0 || !obj.IsVisible) continue;
                    if (obj.BufferIndex < 0 || obj.BufferIndex >= m.Buffers.Length) continue;
                    if (obj.MaterialIndex < 0 || obj.MaterialIndex >= m.Materials.Length) continue;
                    int ti = m.Materials[obj.MaterialIndex].DiffuseTexture;
                    if (ti < 0 || ti >= m.Textures.Length || !DoorTexture(m.Textures[ti])) continue;
                    var pos = m.Buffers[obj.BufferIndex].Positions;
                    // connected pieces (shared vertex indices): one door leaf, one gate wing
                    var root = new int[obj.VertexCount];
                    for (int i = 0; i < root.Length; i++) root[i] = i;
                    int Find(int a) { while (root[a] != a) a = root[a] = root[root[a]]; return a; }
                    foreach (var (a, b, c) in m.ObjectTriangles(obj))
                    {
                        int ia = a - obj.FirstVertex, ib = b - obj.FirstVertex, ic = c - obj.FirstVertex;
                        if ((uint)ia >= root.Length || (uint)ib >= root.Length || (uint)ic >= root.Length) continue;
                        int ra = Find(ia), rb = Find(ib), rc = Find(ic);
                        root[ra] = rb; root[Find(rb)] = Find(rc);
                    }
                    var boxes = new Dictionary<int, Bounds>();
                    for (int i = 0; i < root.Length; i++)
                    {
                        int v = obj.FirstVertex + i;
                        if (v >= pos.Length) break;
                        var p = new Vector3(pos[v].X, pos[v].Y, pos[v].Z);
                        int r = Find(i);
                        if (boxes.TryGetValue(r, out var bb)) { bb.Encapsulate(p); boxes[r] = bb; }
                        else boxes[r] = new Bounds(p, Vector3.zero);
                    }
                    foreach (var bb in boxes.Values)
                        if (bb.size.x <= MaxPiece && bb.size.z <= MaxPiece && bb.size.y <= MaxPiece && bb.size.y > 0.5f) result.Add(bb);
                }
            }
            return result;
        }

        public static void Set(int sceneId, List<Bounds> pieces)
        {
            _pieces.Clear();
            if (pieces != null) _pieces.AddRange(pieces);
            SceneId = sceneId;
            Version++;
        }

        /// <summary>The pick box of an exit at <paramref name="at"/> (world): its door pieces, else the marker area.</summary>
        public static Bounds BoxFor(Vector3 at, out bool fromGeometry)
        {
            Bounds box = default;
            bool any = false;
            Bounds nearest = default;
            float best = float.MaxValue;
            foreach (var p in _pieces)
            {
                if (p.max.y < at.y - 1f || p.min.y > at.y + 4f) continue;
                float dx = Mathf.Max(0f, Mathf.Max(p.min.x - at.x, at.x - p.max.x));
                float dz = Mathf.Max(0f, Mathf.Max(p.min.z - at.z, at.z - p.max.z));
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > Reach) continue;
                if (d < best) { best = d; nearest = p; }
                if (!any) { box = p; any = true; } else box.Encapsulate(p);
            }
            if (any)
            {
                // two doors of different buildings: keep the nearer one
                if (box.size.x > MaxPiece * 1.5f || box.size.z > MaxPiece * 1.5f) box = nearest;
                box.Expand(new Vector3(0.3f, 0.2f, 0.3f));
                fromGeometry = true;
                return box;
            }
            fromGeometry = false;
            return new Bounds(at + Vector3.up * (FallbackSize.y * 0.5f), FallbackSize);
        }
    }

    /// <summary>The trigger box of one door object (ExitDoors), rebuilt when the scene's door pieces or the door moves.</summary>
    public sealed class ExitDoorPick : MonoBehaviour
    {
        BoxCollider _box;
        int _version = -1;
        Vector3 _at;
        /// <summary>QA: the box came from door geometry (false: the marker-area fallback).</summary>
        public bool FromGeometry { get; private set; }
        public Bounds WorldBox { get; private set; }
        public bool Active { get; private set; }
        public Vector3 ExitPoint => _at;
        public EntityView View { get; private set; }

        void OnEnable() { if (!ExitDoors.Live.Contains(this)) ExitDoors.Live.Add(this); }
        void OnDisable() => ExitDoors.Live.Remove(this);

        void LateUpdate()
        {
            var view = GetComponentInParent<EntityView>();
            var e = view != null ? view.Entity : null;
            // land exits with the door cursor (SelectState 5); not the battlefield marks (939xxx), the world map's port marks
            // or anything seen from a ship
            bool want = e != null && e.Kind == ObjectKind.Door && e.Int("SelectState", 0) == 5 && !(e.Id >= 939000 && e.Id < 940000)
                        && ExitDoors.SceneId / 1000 != 1000 && !Game.WorldController.SelfAtSea && !view.IsCorpse;
            View = view;
            Active = want;
            if (_box != null && _box.enabled != want) _box.enabled = want;
            if (!want) return;
            var at = transform.parent != null ? transform.parent.position : transform.position;
            if (_box != null && _version == ExitDoors.Version && (at - _at).sqrMagnitude < 0.01f) return;
            // (the box child sits at the box centre; the exit point is the door object's own position)
            _version = ExitDoors.Version;
            _at = at;
            var b = ExitDoors.BoxFor(at, out bool geo);
            FromGeometry = geo;
            WorldBox = b;
            transform.position = b.center;
            transform.rotation = Quaternion.identity;
            if (_box == null) { _box = gameObject.AddComponent<BoxCollider>(); _box.isTrigger = true; }
            var s = transform.lossyScale;
            _box.center = Vector3.zero;
            _box.size = new Vector3(b.size.x / Mathf.Max(1e-3f, s.x), b.size.y / Mathf.Max(1e-3f, s.y), b.size.z / Mathf.Max(1e-3f, s.z));
        }

        /// <summary>Adds the pick box under a door object's view (land exits only: the world map's port marks and sea gates
        /// keep the marker alone).</summary>
        public static void Attach(EntityView view)
        {
            if (view == null || view.GetComponentInChildren<ExitDoorPick>(true) != null) return;
            var go = new GameObject("door pick");
            go.transform.SetParent(view.transform, false);
            go.AddComponent<ExitDoorPick>();
        }
    }
}
