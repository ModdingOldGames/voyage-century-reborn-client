using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.Audio;
using OpenVCO.Client.World;
using OpenVCO.Formats.Effects;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;
using OpenVCO.Net;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// A room of our own standing in the scene: builds it beside SceneBuilder (parts, ground, camera walls, lamps, sounds, what one
    /// can click), then shows and hides its pieces as the server's table Room_States says and lights it anew when a lamp's state or
    /// the daylight in its windows changes. The room is hidden behind the loading picture until it is complete, as every scene.
    /// </summary>
    public sealed class RoomView : MonoBehaviour
    {
        internal const string StatesTable = "Room_States";

        sealed class Drawn { public Mesh Mesh; public MeshRenderer Renderer; public RoomPart Part; public Color32[] Colors; }

        public static RoomView Current { get; private set; }

        public RoomModel Model { get; private set; }
        /// <summary>The light people stand in, as SceneEnvironment.SetActorLight wants it.</summary>
        public Vector3 People { get; private set; } = Vector3.one;

        readonly List<Drawn> _drawn = new List<Drawn>();
        readonly Dictionary<string, string> _states = new Dictionary<string, string>();
        Net.NetSession _session;
        OpenVCO.Client.GameClient _client;
        float _litHour = -100, _nextLook;
        bool _lighting, _lightAgain, _windows, _fade;
        string _litBy = "";

        string State(string name) => _states.TryGetValue(name, out string v) ? v : Model.Room.Start(name);

        // ---- building ----------------------------------------------------------------------------------------------

        /// <summary>The finished room, or an empty root named "(missing)" when this client cannot show it.</summary>
        public static async Task<GameObject> BuildAsync(int scene, Action<float> progress)
        {
            int build = ++_builds; // a newer entry overtakes this one
            CameraRig.CameraPatches.Clear();
            ExitDoors.Set(scene, null);
            var info = RoomLibrary.Of(scene);
            RoomModel model = null;
            string why = info == null ? "no folder with this number in " + string.Join(" or ", RoomLibrary.Roots()) : null;
            if (info != null)
                try
                {
                    // models of the item library first (they are shared with the rest of the scene)
                    var items = new Dictionary<int, ItemModel>();
                    var file = await Task.Run(() => PlacesFile.Parse(System.IO.File.ReadAllText(RoomModel.PlacesPath(info.Folder))));
                    foreach (int id in file.Pieces.Where(p => p.Item > 0).Select(p => p.Item).Distinct()) items[id] = await ItemModelLibrary.LoadAsync(id);
                    progress(0.1f);
                    var game = VcoAssets.Instance.Locator;
                    ItemModelLibrary.Settings();
                    int most = Core.ClientConfig.Current.HdTextures ? int.MaxValue : ItemModelLibrary.SmallTexture;
                    model = await Task.Run(() => RoomModel.Load(info.Folder, game, id => items.TryGetValue(id, out var m) ? m : null, most));
                }
                // whatever is wrong with a file someone delivered, the player gets out again
                catch (Exception e) { why = e is FormatException ? e.Message : e.GetType().Name + ": " + e.Message; }
            if (model == null)
            {
                if (build != _builds) return Dropped(null, scene);
                Debug.LogWarning($"[OpenVCO] room {scene} cannot be shown: {why}; asking the server to put us outside");
                (UI.GameUi.Instance?.Screen as UI.HudScreen)?.ShowPrompt("This room could not be loaded. Repair the game in the launcher.");
                NetSession.Instance?.Client?.Say("/room out");
                return new GameObject($"Scene {scene} (missing)");
            }
            foreach (string n in model.Notes) Debug.LogWarning($"[OpenVCO] room {model.File.Name}: {n}");
            progress(0.4f);

            var root = new GameObject($"Scene {scene}");
            var view = root.AddComponent<RoomView>();
            view.Model = model;
            view._windows = model.File.Lights.Exists(l => l.Kind == "window");
            view.ReadStates();
            float hour = Hour();
            var plan = await Task.Run(() => RoomPlan.Draw(model.Room));
            var light = await Task.Run(() => RoomLighting.Bake(model, hour, view.State));
            view.People = ToUnity(await Task.Run(() => RoomLighting.People(model, hour, view.State)));
            view._litHour = hour; view._litBy = view.Lamps();
            if (!root || build != _builds) return Dropped(root, scene);
            RoomLibrary.Enter(model, plan);
            progress(0.6f);

            // the camera: always inside the walls, whatever the option says about towns
            CameraRig.CameraPatches.Radius = CameraRig.CameraPatches.InteriorRadius;
            CameraRig.CameraPatches.LandScene = CameraRig.CameraPatches.Interior = true;
            var front = Solid(model.Camera, "room camera", false); var back = Solid(model.Camera, "room camera (back faces)", true);
            CameraRig.CameraPatches.SetSolid(front, back);
            CameraRig.CameraPatches.Add(front, front.name); CameraRig.CameraPatches.Add(back, back.name);

            var ground = new GameObject("walk");
            ground.transform.SetParent(root.transform, false);
            // turned: the triangles come mirrored from the file, and the ground is looked for from above
            ground.AddComponent<MeshCollider>().sharedMesh = Solid(model.Walk, "walk", true);
            ground.AddComponent<WalkSurface>();

            for (int i = 0; i < model.Parts.Count; i++)
            {
                view.Draw(model.Parts[i], light[i]);
                progress(0.6f + 0.35f * (i + 1) / model.Parts.Count);
                if (i % 4 == 3) { await Task.Yield(); if (!root || build != _builds) return Dropped(root, scene); }
            }
            Clickable(root.transform, model.File, id => view._drawn.Find(d => d.Part.Id == id)?.Renderer, view.Holds, "");
            SceneLights.Attach(root, model.File.Lights.Where(l => l.Kind != "window").Select(l => (new Vector3(l.At.X, l.At.Y, l.At.Z), Flame(l), (Func<bool>)(() => l.When.Holds(view.State)))));
            view.Show();
            Current = view;
            progress(1f);
            Debug.Log($"[OpenVCO] room {scene} {model.File.Name}: {model.Parts.Count} parts, {model.Parts.Sum(p => p.Triangles)} triangles, {model.Images.Count} pictures, {model.File.Lights.Count} lights, states {string.Join(" ", model.File.States.Select(s => s.Name + "=" + view.State(s.Name)))}");
            return root;
        }

        static int _builds;
        static GameObject Dropped(GameObject root, int scene) => root ? root : new GameObject($"Scene {scene} (missing)");

        void Draw(RoomPart part, System.Numerics.Vector3[] light)
        {
            if (part.Pos.Count == 0) return;
            var d = new Drawn { Part = part, Colors = Colours(light) };
            (d.Mesh, d.Renderer) = Draw(transform, part, d.Colors);
            _drawn.Add(d);
        }

        internal static (Mesh Mesh, MeshRenderer Renderer) Draw(Transform under, RoomPart part, Color32[] colours)
        {
            var go = new GameObject(part.Id);
            go.transform.SetParent(under, false);
            var mesh = new Mesh { name = "room " + part.Id, indexFormat = part.Pos.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(part.Pos.ConvertAll(ToUnity));
            mesh.SetNormals(part.Nrm.ConvertAll(ToUnity));
            mesh.SetUVs(0, part.Uv.ConvertAll(v => new Vector2(v.X, v.Y)));
            mesh.SetColors(colours);
            Before(mesh, colours);
            mesh.subMeshCount = part.Surfaces.Count;
            for (int i = 0; i < part.Surfaces.Count; i++) mesh.SetTriangles(part.Surfaces[i].Index, i, false);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = part.Surfaces.Select(s => VcoAssets.Instance.RoomMaterial(s.Texture, s.Cutout, s.TwoSided, s.Soft)).ToArray();
            LitShadows.Register(renderer);
            return (mesh, renderer);
        }

        /// <summary>The shader fades from the colours in the third texture coordinate (_VcoColFrom).</summary>
        static void Before(Mesh mesh, Color32[] c) => mesh.SetUVs(2, Array.ConvertAll(c, x => (Vector4)(Color)x));

        static Color32[] Colours(System.Numerics.Vector3[] light) => Array.ConvertAll(light, c => new Color32((byte)(c.X * 255f + 0.5f), (byte)(c.Y * 255f + 0.5f), (byte)(c.Z * 255f + 0.5f), 255));

        static Vector3 ToUnity(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        static Mesh Solid(List<(System.Numerics.Vector3 A, System.Numerics.Vector3 B, System.Numerics.Vector3 C)> triangles, string name, bool turned)
        {
            var at = new List<Vector3>(triangles.Count * 3); var index = new List<int>(triangles.Count * 3);
            foreach (var t in triangles)
            {
                int i = at.Count;
                at.Add(ToUnity(t.A)); at.Add(ToUnity(t.B)); at.Add(ToUnity(t.C));
                index.Add(i); index.Add(turned ? i + 2 : i + 1); index.Add(turned ? i + 1 : i + 2);
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(at);
            mesh.SetTriangles(index, 0, true);
            return mesh;
        }

        /// <summary>The glow of a flame. What it gives to the walls is in their colours already; the moving share comes on top with
        /// "Dynamic light effects".</summary>
        internal static LampType Flame(RoomLight l)
        {
            var c = RoomLighting.ColorOf(l) * l.Strength;
            bool fire = l.Kind == "fire", candle = l.Kind == "candle";
            return new LampType
            {
                Name = l.Kind, Color = c * 1.3f, Range = l.Range, CoronaSize = fire ? 0.9f : candle ? 0.35f : 0.5f, CoronaRange = 40,
                Flicker = fire ? 0.18f : candle ? 0.08f : 0.03f, Frequency = fire ? 9 : 7, FlickerSlow = fire ? 0.15f : 0.06f, FrequencySlow = 1.5f,
            };
        }

        /// <summary>What one can click: the pieces of the "use" triggers, and a ring on the ground where a trigger has no piece.</summary>
        /// <param name="prefix">What the server calls this place: "" in a room, "digcamp/" for a camp on a map.</param>
        internal static void Clickable(Transform under, PlacesFile file, Func<string, MeshRenderer> piece, Func<RoomWhen, bool> holds, string prefix) => Clickable(under, file.Triggers, file.Clicked, piece, holds, prefix);

        internal static void Clickable(Transform under, List<RoomTrigger> triggers, Dictionary<string, string> clicked, Func<string, MeshRenderer> piece, Func<RoomWhen, bool> holds, string prefix, float tall = 0)
        {
            foreach (var g in triggers.Where(t => t.On == "use").GroupBy(t => clicked.TryGetValue(t.Id, out string p) ? p : "\n" + t.Id))
            {
                var part = piece(g.Key);
                var go = part != null ? part.gameObject : new GameObject("use " + g.First().Id);
                if (part == null)
                {
                    go.transform.SetParent(under, false);
                    go.transform.localPosition = new Vector3(g.First().X, g.First().Y + 0.05f, g.First().Z);
                    go.AddComponent<MeshFilter>().sharedMesh = DestinationRing.RingMesh(0.38f, 0.5f, 40);
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = DestinationRing.Glow();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                var box = go.AddComponent<BoxCollider>(); // round the mesh of the piece or ring
                box.isTrigger = true; // neither the camera nor the ground probes meet it
                box.size = Vector3.Max(box.size, part == null ? new Vector3(1f, 0.5f, 1f) : Vector3.one * 0.3f);
                var click = go.AddComponent<RoomClick>();
                click.Holds = holds;
                click.Prefix = prefix;
                click.Triggers = g.ToList();
                click.Ring = part == null ? go.GetComponent<MeshRenderer>() : null;
                if (part != null || tall <= 0) continue;
                // outdoors the ring lies at the foot of the thing it belongs to: the thing itself is clicked as well
                var above = new GameObject("above");
                above.transform.SetParent(go.transform, false);
                var reach = above.AddComponent<BoxCollider>();
                reach.isTrigger = true;
                float wide = Mathf.Clamp(g.First().Radius * 1.3f, 1f, 2f);
                reach.center = new Vector3(0, tall * 0.5f, 0);
                reach.size = new Vector3(wide, tall, wide);
                var over = above.AddComponent<RoomClick>();
                over.Holds = holds; over.Prefix = prefix; over.Triggers = click.Triggers; over.Above = true;
            }
        }

        // ---- states ------------------------------------------------------------------------------------------------

        void OnEnable()
        {
            _client = NetSession.Instance?.Client;
            if (_client != null) _client.TableChanged += OnTable;
        }

        void OnDisable()
        {
            if (_client != null) _client.TableChanged -= OnTable;
            _client = null;
        }

        void OnTable(ClientTable table)
        {
            // cleared before it is sent whole: an empty one says nothing yet
            if (table.Name != StatesTable || Model == null || table.Rows.Count == 0) return;
            ReadStates();
            Show();
        }

        void ReadStates()
        {
            var table = NetSession.Instance?.Client?.World.Table(StatesTable);
            if (table == null) return;
            foreach (var row in table.Rows)
                if (row.Length >= 2 && row[0] != null && row[1] != null && Model.Room.State(row[0].ToString()) != null) _states[row[0].ToString()] = row[1].ToString();
        }

        void Show()
        {
            foreach (var d in _drawn) if (!d.Part.When.IsAlways) d.Renderer.enabled = d.Part.When.Holds(State);
            foreach (var c in GetComponentsInChildren<RoomClick>(true)) c.Refresh();
            if (_litBy != Lamps()) Light();
        }

        internal bool Holds(RoomWhen when) => when.Holds(State);

        /// <summary>Which lamps burn and which looks hold.</summary>
        string Lamps() => string.Concat(Model.File.Lights.Select(l => l.When.Holds(State) ? '1' : '0')) + string.Concat(Model.File.Looks.Select(l => l.When.Holds(State) ? '1' : '0'));

        public IEnumerable<(string Sound, Vector3 At, float Radius, Func<bool> On)> Sounds() =>
            Model.File.Sounds.Select(s => (s.Sound, new Vector3(s.At.X, s.At.Y, s.At.Z), s.Radius, (Func<bool>)(() => s.When.Holds(State))));

        // ---- light -------------------------------------------------------------------------------------------------

        static float Hour() => SceneEnvironment.Instance != null ? SceneEnvironment.Instance.HourF : 12f;

        /// <summary>The hour that rules in here, or null: the sky over it follows (SceneEnvironment).</summary>
        public int? FixedHour { get { float h = Model.File.LookNow(State, -1).Hour; return h < 0 ? (int?)null : (int)h % 24; } }

        /// <summary>Whether the hour shows in the light at all.</summary>
        bool ByHour => (_windows || Model.File.Sky) && FixedHour == null;

        void Update()
        {
            if (!ByHour || Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 2f;
            if (Mathf.Abs(RoomLighting.Daylight(Hour()) - RoomLighting.Daylight(_litHour)) > 0.06f) Light();
        }

        /// <summary>New colours, worked out beside the game; they fade in.</summary>
        async void Light()
        {
            if (_lighting) { _lightAgain = true; return; }
            _lighting = true;
            try
            {
                do
                {
                    _lightAgain = false;
                    float hour = Hour();
                    string by = Lamps();
                    var now = new Dictionary<string, string>(_states);
                    string Then(string s) => now.TryGetValue(s, out string v) ? v : Model.Room.Start(s);
                    var light = await Task.Run(() => RoomLighting.Bake(Model, hour, Then));
                    var people = await Task.Run(() => RoomLighting.People(Model, hour, Then));
                    if (!this) return;
                    foreach (var d in _drawn)
                    {
                        if (!d.Mesh) continue;
                        Before(d.Mesh, d.Colors);
                        d.Colors = Colours(light[Model.Parts.IndexOf(d.Part)]);
                        d.Mesh.SetColors(d.Colors);
                    }
                    _litHour = hour; _litBy = by;
                    People = ToUnity(people);
                    SceneEnvironment.Instance?.SetActorLight(People);
                    _fade = true;
                } while (_lightAgain);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] room light: " + e.Message); }
            finally { _lighting = false; }
        }

        /// <summary>The colours have just changed (once): WorldController fades them in.</summary>
        internal bool TakeFade() { bool f = _fade; _fade = false; return f; }

        void OnDestroy()
        {
            foreach (var d in _drawn) if (d.Mesh) Destroy(d.Mesh);
            if (Current == this) Current = null;
            RoomLibrary.Leave(Model);
        }
    }

    /// <summary>Something in a room of ours one can click; WorldController.Pick finds it.</summary>
    public sealed class RoomClick : MonoBehaviour
    {
        internal Func<RoomWhen, bool> Holds;
        internal string Prefix = "";
        internal List<RoomTrigger> Triggers;
        internal MeshRenderer Ring;
        /// <summary>The space over a ring: whoever stands in or behind it is clicked first.</summary>
        internal bool Above;

        /// <summary>What a click does now, or null.</summary>
        public RoomTrigger Now => Triggers.Find(t => Holds(t.When));

        internal void Refresh()
        {
            if (Above) return;
            if (Ring) Ring.enabled = Now != null;
            // a piece that is not there is not clicked either
            else if (TryGetComponent<BoxCollider>(out var box)) box.enabled = GetComponent<MeshRenderer>().enabled;
        }

        /// <summary>That trigger's name for the server.</summary>
        public string Name => Now is RoomTrigger t ? Prefix + t.Id : "";

        /// <summary>SelectState whose cursor fits (MouseShape.ini): the door for ways, the talk cursor for a look, else the hand.</summary>
        public static int Select(RoomTrigger t) => t.Kind == "climb" || t.Kind == "door" ? 5 : t.Kind == "look" ? 23 : 12;
    }
}
