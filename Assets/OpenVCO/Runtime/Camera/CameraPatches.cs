using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenVCO.CameraRig
{
    /// <summary>
    /// Camera collision, one place for every scene kind. Colliders live in a physics scene of their own (layer
    /// "CameraBlock"), so no other raycast (click-to-move, ground height, picking) ever sees them. Two sets:
    /// <list type="bullet">
    /// <item><b>Original</b>: scene INI models flagged <c>IsCamPatch = 1</c> in the scenes where the 0.70 client stops its
    /// camera (caves, interiors, the wild, island landings, guild colonies). Used when Control Panel OPERATION "Camera
    /// collision" is No - the faithful behaviour (towns and the sea: no collision).</item>
    /// <item><b>Solid</b> (option Yes, the default): every solid model of a land scene - towns and ports included - per
    /// <see cref="CameraSolids"/> (no foliage, alpha-tested parts, water, sky, small posts), double-sided so thin walls stop
    /// the camera from both sides; built once per scene (mesh extraction and PhysX cooking off the main thread) and cached
    /// for the last few scenes.</item>
    /// </list>
    /// The follow camera casts a sphere from its focus to its wanted place and stops in front of the first hit
    /// (<see cref="Clamp"/>), never goes below the ground or the water (<see cref="Floor"/>), and small occluders between it
    /// and the player are dithered by the scene shader (<see cref="SetFade"/>).
    /// </summary>
    public static class CameraPatches
    {
        static Scene _scene;
        static GameObject _root, _original, _solid;
        static PhysicsScene _physics;
        static int _originalCount, _solidCount, _layer = -2;
        static readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>Sphere radius of the camera cast. Interiors use a wider one: the church door opening behind the arrival
        /// point let a 0.35 m sphere through to the outside, where the original stops the camera at the frame (~3.5 m, capture
        /// 95-v070-final/church-arrival) [fit]. The solid set uses <see cref="SolidRadius"/> outdoors.</summary>
        public static float Radius = 0.35f, InteriorRadius = 0.5f, SolidRadius = 0.3f;
        /// <summary>Closest the camera comes to its focus when a wall is right behind the player.</summary>
        public static float MinClear = 0.45f;
        /// <summary>Extra radius of the look-ahead cast the camera glides in towards (the hard limit uses the real radius).</summary>
        public static float SoftMargin = 0.4f;
        /// <summary>Height kept above the ground / the sea under the camera.</summary>
        public static float GroundClearance = 0.45f, WaterClearance = 0.8f;
        /// <summary>Scene is land (the solid set and the occluder fade apply), set by SceneBuilder.</summary>
        public static bool LandScene;
        public static bool Interior;
        /// <summary>The scene is a maze or a passage (walls close by, but no room): the camera rises where a wall is behind it
        /// (<see cref="OrbitCamera.RiseAtWalls"/>), set by SceneBuilder.</summary>
        public static bool Passages;
        /// <summary>Built-scene statistics for the agent bridge (collider build time, triangles).</summary>
        public static string BuildInfo = "-";
        /// <summary>Last frame (agent bridge): wanted length focus -> camera, clear length, how far the floor lifted it.</summary>
        public static float LastLength, LastClear, LastFloorLift;

        static bool Option => Core.ClientConfig.Current.CameraCollision;
        /// <summary>The solid set is in use.</summary>
        public static bool UsingSolid => Option && _solidCount > 0;
        /// <summary>Colliders the camera currently tests against (0 = free camera, as the original in towns / at sea).</summary>
        public static int Count => UsingSolid ? _solidCount : _originalCount;
        /// <summary>Small occluders between the camera and the player are dithered (option "Fade objects in the way").</summary>
        public static bool FadeActive => LandScene && Core.ClientConfig.Current.CameraFade;
        public static float CurrentRadius => UsingSolid ? (Interior ? InteriorRadius : SolidRadius) : Radius;

        public static int Layer
        {
            get
            {
                if (_layer == -2) { _layer = LayerMask.NameToLayer("CameraBlock"); if (_layer < 0) _layer = 0; }
                return _layer;
            }
        }

        static void Ensure()
        {
            if (!_scene.IsValid())
            {
                _scene = SceneManager.CreateScene("OpenVCO camera patches", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                _physics = _scene.GetPhysicsScene();
            }
            if (_root == null)
            {
                _root = new GameObject("camera collision") { layer = Layer };
                SceneManager.MoveGameObjectToScene(_root, _scene);
                _original = new GameObject("original IsCamPatch") { layer = Layer };
                _original.transform.SetParent(_root.transform, false);
                _solid = new GameObject("solid") { layer = Layer };
                _solid.transform.SetParent(_root.transform, false);
            }
        }

        public static void Clear()
        {
            if (_root != null) Object.Destroy(_root);
            _root = _original = _solid = null;
            _originalCount = _solidCount = 0;
            LandScene = Interior = Passages = false;
            SetFade(false, default, default, default);
            BuildInfo = "-";
        }

        /// <summary>An original camera patch (IsCamPatch model of a scene where the 0.70 client has collision).</summary>
        public static void Add(Mesh mesh, string name)
        {
            if (mesh == null) return;
            Ensure();
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(_original.transform, false);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            _originalCount++;
            Refresh();
        }

        /// <summary>The scene's solid set: front-facing and reversed meshes (two meshes, so PhysX mesh cleaning cannot fold
        /// the reversed triangles into the front ones), both already cooked.</summary>
        public static void SetSolid(Mesh front, Mesh back)
        {
            if (front == null) return;
            Ensure();
            foreach (var m in new[] { front, back })
            {
                if (m == null) continue;
                var go = new GameObject(m.name) { layer = Layer };
                go.transform.SetParent(_solid.transform, false);
                go.AddComponent<MeshCollider>().sharedMesh = m;
                _solidCount++;
            }
            Refresh();
        }

        /// <summary>Applies the option (only one set is live in the physics scene).</summary>
        public static void Refresh()
        {
            if (_root == null) return;
            bool solid = UsingSolid;
            _solid.SetActive(solid);
            _original.SetActive(!solid);
        }

        /// <summary>Distance from <paramref name="focus"/> towards <paramref name="wanted"/> that stays clear of walls.</summary>
        /// <summary>The first surface of the scene along a ray (roofs and posts the gulls sit on).</summary>
        public static bool Hit(Vector3 origin, Vector3 direction, float distance, out RaycastHit hit)
        {
            hit = default;
            return Count > 0 && _physics.IsValid() && _physics.Raycast(origin, direction, out hit, distance, ~0, QueryTriggerInteraction.Ignore);
        }

        /// <summary>A ray against the camera's collision set (town walls and roofs, offshore islands): the sun glow's
        /// sun_trace occlusion test. False when no set is built.</summary>
        public static bool Blocks(Vector3 origin, Vector3 direction, float distance)
        {
            if (Count == 0 || !_physics.IsValid()) return false;
            return _physics.Raycast(origin, direction, out _, distance, ~0, QueryTriggerInteraction.Ignore);
        }

        static readonly FreeFocus.Hit _face = Face;
        static bool Face(System.Numerics.Vector3 from, System.Numerics.Vector3 to, out System.Numerics.Vector3 point, out System.Numerics.Vector3 normal)
        {
            var o = new Vector3(from.X, from.Y, from.Z);
            var d = new Vector3(to.X, to.Y, to.Z) - o;
            float len = d.magnitude;
            bool any = _physics.Raycast(o, d / Mathf.Max(len, 1e-4f), out RaycastHit hit, len, ~0, QueryTriggerInteraction.Ignore);
            point = new System.Numerics.Vector3(hit.point.x, hit.point.y, hit.point.z);
            normal = new System.Numerics.Vector3(hit.normal.x, hit.normal.y, hit.normal.z);
            return any;
        }

        /// <summary>Caves: how far the point the camera turns about has to move out of rock that leans over the captain (<see cref="FreeFocus"/>).</summary>
        public static Vector3 FocusShift(Vector3 feet, Vector3 focus, Vector3 start, float room)
        {
            if (!Passages || Count == 0 || !_physics.IsValid()) return Vector3.zero;
            var s = FreeFocus.Shift(_face, new System.Numerics.Vector3(feet.x, feet.y + FreeFocus.Knee, feet.z), new System.Numerics.Vector3(focus.x, focus.y, focus.z),
                new System.Numerics.Vector3(start.x, start.y, start.z), room);
            return new Vector3(s.X, s.Y, s.Z);
        }

        public static float Clamp(Vector3 focus, Vector3 wanted, float radius = -1f)
        {
            if (radius < 0f) radius = CurrentRadius;
            Vector3 d = wanted - focus;
            float len = d.magnitude;
            if (Count == 0 || len < 0.01f || !_physics.IsValid()) return len;
            float clear = len;
            if (_physics.SphereCast(focus, radius, d / len, out RaycastHit hit, len, ~0, QueryTriggerInteraction.Ignore))
                clear = Mathf.Max(UsingSolid ? MinClear : 0.6f, hit.distance);
            // the sphere does not see a wall it touches from the start (the player stands at it, in a corner): its middle does
            if (_physics.Raycast(focus, d / len, out hit, len, ~0, QueryTriggerInteraction.Ignore))
                clear = Mathf.Min(clear, Mathf.Max(0.1f, hit.distance - 0.15f));
            return clear;
        }

        /// <summary>Lowest height the camera may take at <paramref name="pos"/>: the ground under it (highest upward-facing
        /// surface below the focus) and the sea surface, plus a clearance; -infinity when nothing is known.</summary>
        public static float Floor(Vector3 pos, Vector3 focus)
        {
            float floor = float.NegativeInfinity;
            if (World.Ocean.Instance != null) floor = World.OceanWaves.SeaLevel + WaterClearance;
            float top = Mathf.Max(pos.y, focus.y) + 0.5f;
            var from = new Vector3(pos.x, top, pos.z);
            float limit = focus.y - 0.2f;
            int n;
            if (Count > 0 && _physics.IsValid()) n = _physics.Raycast(from, Vector3.down, _hits, top - pos.y + 80f, ~0, QueryTriggerInteraction.Ignore);
            else n = Physics.RaycastNonAlloc(from, Vector3.down, _hits, top - pos.y + 80f, ~0, QueryTriggerInteraction.Ignore);
            float ground = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var h = _hits[i];
                if (h.normal.y < 0.3f || h.point.y > limit) continue;
                if (Count == 0 && (h.collider == null || h.collider.GetComponent<World.WalkSurface>() == null)) continue;
                if (h.point.y > ground) ground = h.point.y;
            }
            if (!float.IsNegativeInfinity(ground)) floor = Mathf.Max(floor, ground + GroundClearance);
            return floor;
        }

        static readonly RaycastHit[] _mapHits = new RaycastHit[16];

        /// <summary>World map: how far the camera can stand back from the ship before a coast is in between (SceneBuilder's land
        /// colliders; the map has no camera set of its own).</summary>
        public static float MapClear(Vector3 focus, Vector3 wanted)
        {
            Vector3 d = wanted - focus;
            float len = d.magnitude, clear = len;
            if (len < 0.01f) return len;
            int n = Physics.SphereCastNonAlloc(focus, 0.3f, d / len, _mapHits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (_mapHits[i].distance > 0f && _mapHits[i].distance < clear && _mapHits[i].collider.GetComponent<World.LandSurface>() != null) clear = _mapHits[i].distance;
            return Mathf.Max(3f, clear);
        }

        /// <summary>World map: how much of the picture a near coast or rock covers from here (0..1): 5 x 4 rays through the view,
        /// counted when they meet land before half the way to the ship. The rows round the horizon and below, not the sky above.</summary>
        public static float MapCover(Vector3 pos, Quaternion view, float distance, float fov, float aspect)
        {
            float half = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), reach = Mathf.Max(3f, distance * 0.5f);
            int covered = 0;
            for (int x = 0; x < 5; x++)
                for (int y = 0; y < 4; y++)
                {
                    var dir = view * new Vector3((x - 2f) * 0.45f * half * aspect, (y - 2f) * 0.4f * half, 1f).normalized;
                    int n = Physics.RaycastNonAlloc(pos, dir, _mapHits, reach, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                        if (_mapHits[i].collider.GetComponent<World.LandSurface>() != null) { covered++; break; }
                }
            return covered / 20f;
        }

        /// <summary>World map: lowest height of the camera over the sea and the land under it.</summary>
        public static float MapFloor(Vector3 pos)
        {
            float floor = World.OceanWaves.SeaLevel + WaterClearance;
            int n = Physics.RaycastNonAlloc(new Vector3(pos.x, 200f, pos.z), Vector3.down, _mapHits, 220f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (_mapHits[i].collider.GetComponent<World.LandSurface>() != null) floor = Mathf.Max(floor, _mapHits[i].point.y + GroundClearance);
            return floor;
        }

        static readonly int FadeA = Shader.PropertyToID("_VcoFadeA"), FadeB = Shader.PropertyToID("_VcoFadeB"), FadeC = Shader.PropertyToID("_VcoFadeC");
        /// <summary>Width of the dithered tube at the player's end (m).</summary>
        public static float FadeRadius = 0.9f, PlayerRadius = 0.7f;

        /// <summary>World actors fade as a unit via ModelOccluder. For scenery, fragments inside a tube to the player's chest (widening
        /// from 0.6 m to <see cref="FadeRadius"/>, not the last 0.6 m) and whatever is within 1 m of the lens are dithered out;
        /// the player (a <see cref="PlayerRadius"/> cylinder over <paramref name="feet"/>) never is (Shaders/VcoFade.hlsl).</summary>
        public static void SetFade(bool on, Vector3 camera, Vector3 target, Vector3 feet)
        {
            ModelOccluder.UpdateAll(on, camera, target);
            Shader.SetGlobalVector(FadeA, new Vector4(camera.x, camera.y, camera.z, on ? 1f : 0f));
            Shader.SetGlobalVector(FadeB, new Vector4(target.x, target.y, target.z, FadeRadius));
            Shader.SetGlobalVector(FadeC, new Vector4(feet.x, feet.y, feet.z, PlayerRadius));
        }

        // ---- per-scene cache of cooked solid meshes ---------------------------------------------------------------
        sealed class Cached { public Mesh Front, Back; public string Info; }
        static readonly Dictionary<int, Cached> _cache = new Dictionary<int, Cached>();
        static readonly List<int> _order = new List<int>();
        public static int CacheSize = 6;

        public static bool TryCached(int sceneId, out Mesh front, out Mesh back, out string info)
        {
            front = back = null; info = null;
            if (!_cache.TryGetValue(sceneId, out var c) || c.Front == null) return false;
            _order.Remove(sceneId); _order.Add(sceneId);
            front = c.Front; back = c.Back; info = c.Info;
            return true;
        }

        public static void Store(int sceneId, Mesh front, Mesh back, string info)
        {
            _cache[sceneId] = new Cached { Front = front, Back = back, Info = info };
            _order.Remove(sceneId); _order.Add(sceneId);
            while (_order.Count > CacheSize)
            {
                int old = _order[0];
                _order.RemoveAt(0);
                if (_cache.TryGetValue(old, out var c)) { if (c.Front != null) Object.Destroy(c.Front); if (c.Back != null) Object.Destroy(c.Back); }
                _cache.Remove(old);
            }
        }

        // ---- per-frame trace (agent bridge "camtrace"): wanted length, hard clear, eased clear, actual distance ------
        static readonly Vector4[] _trace = new Vector4[1200];
        static int _traceHead, _traceCount;
        static float _traceNext;
        /// <summary>Records at 60 Hz (20 s), whatever the frame rate.</summary>
        public static void Trace(float wanted, float clear, float eased, float actual)
        {
            if (Time.unscaledTime < _traceNext) return;
            _traceNext = Mathf.Max(_traceNext + 1f / 60f, Time.unscaledTime - 0.1f);
            _trace[_traceHead] = new Vector4(wanted, clear, eased, actual);
            _traceHead = (_traceHead + 1) % _trace.Length;
            if (_traceCount < _trace.Length) _traceCount++;
        }
        /// <summary>The last n samples (60 Hz, oldest first) and smoothness figures: frames pulled in (snap), the largest outward
        /// step of the actual distance in one frame, and how often it changed direction (jitter).</summary>
        public static string TraceReport(int n, bool lines)
        {
            n = Mathf.Min(n, _traceCount);
            var sb = new System.Text.StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float prev = float.NaN, maxOut = 0f, maxIn = 0f; int snaps = 0, flips = 0, lastSign = 0;
            for (int k = n - 1; k >= 0; k--)
            {
                var v = _trace[(_traceHead - 1 - k + _trace.Length * 2) % _trace.Length];
                if (lines) sb.Append(v.x.ToString("0.00", inv)).Append(' ').Append(v.y.ToString("0.00", inv)).Append(' ').Append(v.z.ToString("0.00", inv)).Append(' ').Append(v.w.ToString("0.00", inv)).Append('\n');
                if (!float.IsNaN(prev))
                {
                    float d = v.w - prev;
                    if (d > maxOut) maxOut = d;
                    if (-d > maxIn) maxIn = -d;
                    if (d < -0.5f) snaps++;
                    int sign = d > 0.005f ? 1 : d < -0.005f ? -1 : 0;
                    if (sign != 0 && lastSign != 0 && sign != lastSign) flips++;
                    if (sign != 0) lastSign = sign;
                }
                prev = v.w;
            }
            sb.Append("samples (60 Hz) ").Append(n).Append(" steps in > 0.5 m ").Append(snaps).Append(" largest in-step ").Append(maxIn.ToString("0.00", inv))
              .Append(" m, largest out-step ").Append(maxOut.ToString("0.000", inv)).Append(" m, direction changes ").Append(flips);
            return sb.ToString();
        }

        // ---- per-frame cost (agent bridge "camcol") ---------------------------------------------------------------
        static long _ticks; static int _frames; static double _maxMs;
        public static void Account(long ticks)
        {
            _ticks += ticks; _frames++;
            double ms = ticks * 1000.0 / Stopwatch.Frequency;
            if (ms > _maxMs) _maxMs = ms;
        }
        public static string Stats(bool reset)
        {
            string s = "per-frame camera collision " + (_frames > 0 ? (_ticks * 1000.0 / Stopwatch.Frequency / _frames).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "-")
                + " ms mean, max " + _maxMs.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " ms over " + _frames + " frames";
            if (reset) { _ticks = 0; _frames = 0; _maxMs = 0; }
            return s;
        }
    }
}
