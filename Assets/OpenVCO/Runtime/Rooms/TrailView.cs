using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.Formats;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// A small outdoor map of our own: land, bodies, 0.70 things out of the player's install, grass, flames and smoke, built from a .trail
    /// file beside SceneBuilder. Its light is in the corners' colours for the one hour that rules there (SceneEnvironment holds the
    /// clock); sun, shadows, sky, haze and wind are the game's own.
    /// </summary>
    public sealed class TrailView : MonoBehaviour
    {
        /// <summary>Everything that shares a picture, in one mesh.</summary>
        sealed class Heap
        {
            public string Name, Path, When = "";
            public bool Cutout, TwoSided;
            public int Layer; // of the ground: 0 = lowest or no ground
            public float Side; // a cliff: metres its picture is wide
            public readonly List<Vector3> Pos = new List<Vector3>(), Nrm = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<Color32> Rgba = new List<Color32>();
            public readonly List<int> Index = new List<int>();

            public void Add(TrailMesh m, Func<System.Numerics.Vector3, System.Numerics.Vector3> at, Func<System.Numerics.Vector3, System.Numerics.Vector3> turn, Func<int, uint> light)
            {
                int first = Pos.Count;
                for (int i = 0; i < m.Pos.Count; i++)
                {
                    Pos.Add(To(at(m.Pos[i]))); Nrm.Add(To(turn(m.Nrm[i]))); Uv.Add(new Vector2(m.Uv[i].X, 1f - m.Uv[i].Y));
                    uint c = light(i); Rgba.Add(new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24)));
                }
                foreach (int i in m.Index) Index.Add(first + i);
            }
        }

        public static TrailView Current { get; private set; }
        public TrailFile Trail { get; private set; }
        /// <summary>The light people stand in, as SceneEnvironment.SetActorLight wants it.</summary>
        public Vector3 People => To(Trail.People);

        // ---- what is there only in some states of the map (the server's table Room_States, as in a room)

        RoomFile Room;
        readonly Dictionary<string, string> _states = new Dictionary<string, string>();
        readonly List<(MeshRenderer Drawn, RoomWhen When)> _sometimes = new List<(MeshRenderer, RoomWhen)>();
        readonly List<(Transform Thing, string When)> _falls = new List<(Transform, string)>();
        OpenVCO.Client.GameClient _client;

        string State(string name) => _states.TryGetValue(name, out string v) ? v : Room?.Start(name);
        Func<bool> On(string when) { var w = RoomWhen.Parse(when); return () => w.Holds(State); }

        static bool IsWeather(TrailLamp l) => l.Kind == "rain" || l.Kind == "mist";

        List<OpenVCO.Protocol.WeatherSpell> _weather;

        /// <summary>The map's own weather as the sky, the rain and the sounds take it, without beginning or end; empty while its state does not hold, null on a map without any.</summary>
        public IReadOnlyList<OpenVCO.Protocol.WeatherSpell> Weather
        {
            get
            {
                if (_weather == null && !Trail.Lamps.Any(IsWeather)) return null;
                if (_weather == null) FindWeather();
                return _weather;
            }
        }

        void FindWeather() => _weather = Trail.Lamps.Where(l => IsWeather(l) && RoomWhen.Parse(l.When).Holds(State)).Select(l => new OpenVCO.Protocol.WeatherSpell(
            l.Kind == "mist" ? OpenVCO.Protocol.WeatherKind.Mist : l.Strength >= OpenVCO.Protocol.WeatherSpells.HeavyFrom ? OpenVCO.Protocol.WeatherKind.HeavyRain : l.Strength < .3f ? OpenVCO.Protocol.WeatherKind.Drizzle : OpenVCO.Protocol.WeatherKind.Rain,
            l.Strength, -1e6, 1e9, Trail.Scene)).ToList();

        void OnEnable()
        {
            _client = Net.NetSession.Instance?.Client;
            if (_client != null) _client.TableChanged += OnTable;
        }

        void OnDisable()
        {
            if (_client != null) _client.TableChanged -= OnTable;
            _client = null;
        }

        void OnTable(OpenVCO.Client.World.ClientTable table)
        {
            // cleared before it is sent whole: an empty one says nothing yet
            if (table.Name != RoomView.StatesTable || Room == null || table.Rows.Count == 0) return;
            ReadStates();
            Show();
        }

        void ReadStates()
        {
            var table = Net.NetSession.Instance?.Client?.World.Table(RoomView.StatesTable);
            if (table == null) return;
            foreach (var row in table.Rows)
                if (row.Length >= 2 && row[0] != null && row[1] != null && Room.State(row[0].ToString()) != null) _states[row[0].ToString()] = row[1].ToString();
        }

        void Show()
        {
            _weather = null;
            foreach (var (drawn, when) in _sometimes) drawn.enabled = when.Holds(State);
            foreach (var c in GetComponentsInChildren<RoomClick>(true)) c.Refresh();
        }

        readonly List<Mesh> _meshes = new List<Mesh>();
        static int _builds;

        static Vector3 To(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        public static async Task<GameObject> BuildAsync(TrailFile trail, Action<float> progress)
        {
            int build = ++_builds; // a newer entry overtakes this one
            CameraRig.CameraPatches.Clear();
            ExitDoors.Set(trail.Scene, null);
            var game = VcoAssets.Instance.Locator;
            RoomFile room = null; byte[] plan = null; List<Heap> heaps = null; List<Vector3> solid = null, land = null, floor = null; var missing = new List<string>();
            await Task.Run(() =>
            {
                room = trail.ReadRoom();
                plan = TrailPlan.Draw(trail);
                (heaps, solid) = Pile(trail, game, missing);
                land = new List<Vector3>(); floor = new List<Vector3>();
                var l = trail.Land;
                // planks, rafts, hulls and heaps carry people: the room knows how high (tools/OpenVCO.Trails, Maker.Floor)
                Vector3 Walked(Vector3 v) => room.Ground?.LandAt(v.x, v.z) is float y ? new Vector3(v.x, y, v.z) : v;
                for (int r = 0; r < l.Rows - 1; r++)
                    for (int c = 0; c < l.Columns - 1; c++)
                    {
                        Vector3 a = To(l.At(c, r)), b = To(l.At(c + 1, r)), d = To(l.At(c, r + 1)), e = To(l.At(c + 1, r + 1));
                        land.Add(a); land.Add(e); land.Add(b); land.Add(a); land.Add(d); land.Add(e);
                        a = Walked(a); b = Walked(b); d = Walked(d); e = Walked(e);
                        floor.Add(a); floor.Add(e); floor.Add(b); floor.Add(a); floor.Add(d); floor.Add(e);
                    }
            });
            foreach (string m in missing) Debug.LogWarning($"[OpenVCO] trail {trail.Name}: {m}");
            progress(0.4f);
            if (build != _builds) return new GameObject($"Scene {trail.Scene} (missing)");

            var root = new GameObject($"Scene {trail.Scene}");
            var view = root.AddComponent<TrailView>();
            view.Trail = trail;
            TrailLibrary.Enter(trail, plan);

            // camera: hills, walls and big things stop it, as in the towns
            solid.AddRange(land);
            var front = view.Solid(solid, "trail camera", false); var back = view.Solid(solid, "trail camera (back faces)", true);
            var idFront = front.GetEntityId(); var idBack = back.GetEntityId();
            await Task.Run(() => { Physics.BakeMesh(idFront, false); Physics.BakeMesh(idBack, false); });
            if (!root || build != _builds) return Dropped(root, trail.Scene);
            CameraRig.CameraPatches.Radius = 0.35f;
            CameraRig.CameraPatches.LandScene = true;
            CameraRig.CameraPatches.SetSolid(front, back);
            progress(0.5f);

            // all the ground, also where nobody walks: heights are asked at its edges too; the server says how far one gets
            var ground = new GameObject("walk");
            ground.transform.SetParent(root.transform, false);
            ground.AddComponent<MeshCollider>().sharedMesh = view.Solid(floor, "walk", false);
            ground.AddComponent<WalkSurface>();

            var clicked = new Dictionary<string, MeshRenderer>();
            for (int i = 0; i < heaps.Count; i++)
            {
                var r = view.Draw(heaps[i]);
                if (heaps[i].When.Length > 0) { view._sometimes.Add((r, RoomWhen.Parse(heaps[i].When))); view._falls.Add((r.transform, heaps[i].When)); }
                if (heaps[i].Name.StartsWith("thing ", StringComparison.Ordinal) && !clicked.ContainsKey(heaps[i].Name)) clicked[heaps[i].Name] = r;
                progress(0.5f + 0.4f * (i + 1) / heaps.Count);
                if (i % 4 == 3) { await Task.Yield(); if (!root || build != _builds) return Dropped(root, trail.Scene); }
            }
            RoomView.Clickable(root.transform, room.Triggers, trail.Clicked.ToDictionary(c => c.Key, c => "thing " + c.Value), id => clicked.TryGetValue(id, out var r) ? r : null, w => w.Holds(view.State), "", 2f);
            view.Room = room;
            view.ReadStates();
            view.Show();
            await GrassField.AttachAsync(root, trail, game);
            if (!root || build != _builds) return Dropped(root, trail.Scene);
            // fire = its light and glow; flames and smoke are seen only, their range is their size
            SceneLights.Attach(root, trail.Lamps.Where(l => l.Kind != "smoke" && l.Kind != "flames" && !IsWeather(l) && !FallingThings.Is(l.Kind)).Select(l => (To(l.At), RoomView.Flame(new RoomLight { Kind = l.Kind, Range = l.Range, Strength = l.Strength }), view.On(l.When))), room: false);
            foreach (var l in trail.Lamps.Where(l => l.Kind == "smoke" || l.Kind == "flames")) CampFire.Attach(root.transform, To(l.At), l.Range, view.On(l.When), l.Kind == "flames", l.Kind == "smoke" ? l.Strength : 0f);
            // everything written with a falling lamp's own condition comes down with it (the ring has another one)
            foreach (var l in trail.Lamps.Where(l => FallingThings.Is(l.Kind))) FallingThings.Attach(root.transform, To(l.At), l.Kind, l.Range, view.On(l.When), view._falls.Where(f => f.When == l.When).Select(f => f.Thing).ToList());
            Current = view;
            progress(1f);
            Debug.Log($"[OpenVCO] trail {trail.Scene} {trail.Name}: {heaps.Count} meshes, {heaps.Sum(h => h.Index.Count) / 3} triangles, {trail.Props.Count} things, {trail.Grass.Sum(g => g.Tufts.Count)} tufts");
            return root;
        }

        static GameObject Dropped(GameObject root, int scene) => root ? root : new GameObject($"Scene {scene} (missing)");

        /// <summary>Puts what shares a picture together; what one clicks stays by itself. Also what the camera stops at.</summary>
        static (List<Heap>, List<Vector3>) Pile(TrailFile t, ResourceLocator game, List<string> missing)
        {
            var heaps = new List<Heap>(); var by = new Dictionary<string, Heap>(); var solid = new List<Vector3>(); var paths = new Dictionary<string, string>();
            string Path(TrailMesh m)
            {
                if (m.Texture.Length == 0) return null;
                string key = m.Folders + "|" + m.Texture;
                if (!paths.TryGetValue(key, out string p) && (paths[key] = p = game.FindTexture(m.Texture, m.Folders.Split(';'))) == null) missing.Add("no picture " + m.Texture + " in " + m.Folders);
                return p;
            }
            Heap Of(TrailMesh m, string alone, int layer = 0, string when = "")
            {
                string path = Path(m), key = alone + "|" + path + "|" + m.Cutout + m.TwoSided + "|" + layer + "|" + m.Side + "|" + when;
                if (!by.TryGetValue(key, out var h)) { by[key] = h = new Heap { Name = alone, Path = path, Cutout = m.Cutout, TwoSided = m.TwoSided, Layer = layer, Side = m.Side, When = when }; heaps.Add(h); }
                return h;
            }
            System.Numerics.Vector3 Same(System.Numerics.Vector3 v) => v;
            foreach (var (land, name) in new[] { (t.Around, "around"), (t.Land, "land") })
            {
                int layer = 0;
                foreach (var m in land.Meshes()) Of(m, name, layer++).Add(m, Same, Same, i => m.Rgba[i]);
            }
            foreach (var m in t.Bodies)
            {
                Of(m, "bodies", 0, m.When).Add(m, Same, Same, i => m.Rgba[i]);
                if (m.Camera) foreach (int i in m.Index) solid.Add(To(m.Pos[i]));
            }
            var things = new Dictionary<string, List<TrailMesh>>();
            for (int n = 0; n < t.Props.Count; n++)
            {
                var p = t.Props[n];
                if (!things.TryGetValue(p.Thing.Key, out var meshes))
                {
                    try { meshes = p.Thing.Load(game); } catch (FormatException e) { missing.Add(e.Message); meshes = new List<TrailMesh>(); }
                    things[p.Thing.Key] = meshes;
                }
                int corner = 0; string alone = t.Clicked.ContainsValue(n) ? "thing " + n : "things";
                foreach (var m in meshes)
                {
                    int first = corner; corner += m.Pos.Count;
                    Of(m, alone, 0, p.When).Add(m, p.Place, p.Direction, i => p.LightOf(first + i));
                    if (p.Camera) foreach (int i in m.Index) solid.Add(To(p.Place(m.Pos[i])));
                }
            }
            return (heaps, solid);
        }

        MeshRenderer Draw(Heap h)
        {
            var go = new GameObject(h.Name);
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = "trail " + h.Name, indexFormat = h.Pos.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            _meshes.Add(mesh);
            mesh.SetVertices(h.Pos); mesh.SetNormals(h.Nrm); mesh.SetUVs(0, h.Uv); mesh.SetColors(h.Rgba);
            mesh.SetUVs(2, h.Rgba.ConvertAll(c => (Vector4)(Color)c)); // the shader fades from here (_VcoColFrom)
            mesh.SetTriangles(h.Index, 0, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = h.Layer > 0 ? VcoAssets.Instance.GroundLayer(h.Path, h.Layer, h.Side) : VcoAssets.Instance.RoomMaterial(h.Path, h.Cutout, h.TwoSided);
            LitShadows.Register(r);
            return r;
        }

        Mesh Solid(List<Vector3> corners, string name, bool turned)
        {
            var index = new int[corners.Count];
            for (int i = 0; i < index.Length; i += 3) { index[i] = i; index[i + 1] = turned ? i + 2 : i + 1; index[i + 2] = turned ? i + 1 : i + 2; }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(corners);
            mesh.SetTriangles(index, 0, true);
            _meshes.Add(mesh);
            return mesh;
        }

        public IEnumerable<(string Sound, Vector3 At, float Radius)> Sounds() => Trail.Sounds.Select(s => (s.Sound, To(s.At), s.Radius));

        void OnDestroy()
        {
            foreach (var m in _meshes) if (m) Destroy(m);
            if (Current == this) Current = null;
            TrailLibrary.Leave(Trail);
        }
    }
}
