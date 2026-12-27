using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.Client.World;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;
using OpenVCO.Net;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// A camp of ours on a 0.70 map: its pieces with the light of their place (BakedPropLight), fires, lamps, sounds and what one can
    /// click. Built with the scene and before it is shown. It appears only when the server names it in its table Room_States
    /// (row "name"), and changes with the rows "name/state", which are each player's own where the camp says so. People in it are
    /// ordinary NPCs. What cannot be loaded is left out; the map is then as 0.70 made it.
    /// </summary>
    public sealed class CampView : MonoBehaviour
    {
        const string StatesTable = "Room_States";
        static readonly List<CampView> All = new List<CampView>();

        public RoomModel Model { get; private set; }
        /// <summary>The server knows this camp too.</summary>
        public bool Here { get; private set; }

        readonly List<(RoomPart Part, MeshRenderer Renderer)> _drawn = new List<(RoomPart, MeshRenderer)>();
        readonly List<Mesh> _meshes = new List<Mesh>();
        readonly Dictionary<string, string> _states = new Dictionary<string, string>();
        OpenVCO.Client.GameClient _client;

        string State(string name) => _states.TryGetValue(name, out string v) ? v : Model.Room.Start(name);
        bool Holds(RoomWhen when) => Here && when.Holds(State);

        internal static async Task BuildAsync(GameObject scene, int map)
        {
            bool missing = false;
            foreach (var info in RoomLibrary.CampsOn(map))
            {
                RoomModel model;
                try
                {
                    var file = await Task.Run(() => PlacesFile.Parse(System.IO.File.ReadAllText(RoomModel.PlacesPath(info.Folder))));
                    var items = new Dictionary<int, ItemModel>();
                    foreach (int id in file.Pieces.Where(p => p.Item > 0).Select(p => p.Item).Distinct()) items[id] = await ItemModelLibrary.LoadAsync(id);
                    var game = VcoAssets.Instance.Locator;
                    ItemModelLibrary.Settings();
                    int most = Core.ClientConfig.Current.HdTextures ? int.MaxValue : ItemModelLibrary.SmallTexture;
                    model = await Task.Run(() => RoomModel.Load(info.Folder, game, id => items.TryGetValue(id, out var m) ? m : null, most));
                }
                // whatever is wrong with a file someone delivered, the map itself is there
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] camp {info.Name} is left out: {(e is FormatException ? e.Message : e.GetType().Name + ": " + e.Message)}"); missing = true; continue; }
                if (!scene) return; // left while it was read
                foreach (string n in model.Notes) Debug.LogWarning($"[OpenVCO] camp {model.File.Name}: {n}");
                var go = new GameObject("camp " + model.File.Name);
                go.transform.SetParent(scene.transform, false);
                var view = go.AddComponent<CampView>();
                view.Set(model);
                for (int i = 0; i < model.Parts.Count; i++)
                {
                    view.Draw(model.Parts[i]);
                    if (i % 4 == 3) { await Task.Yield(); if (!scene) return; }
                }
                view.Finish();
            }
            // what cannot be seen must not stand in the way either
            if (missing) NetSession.Instance?.Client?.Say("/room nocamps");
        }

        void Set(RoomModel model)
        {
            Model = model;
            RoomLibrary.EnterCamp(model);
            All.Add(this);
        }

        void Draw(RoomPart part)
        {
            if (part.Pos.Count == 0) return;
            // dim until BakedPropLight has read the place's own light, right after the scene is built
            var (mesh, renderer) = RoomView.Draw(transform, part, Enumerable.Repeat(new Color32(80, 80, 80, 255), part.Pos.Count).ToArray());
            renderer.enabled = false;
            _meshes.Add(mesh);
            _drawn.Add((part, renderer));
            BakedPropLight.Apply(renderer.gameObject, 0.6f);
        }

        void Finish()
        {
            var f = Model.File;
            RoomView.Clickable(transform, f, id => _drawn.Find(d => d.Part.Id == id).Renderer, Holds, f.Name + "/");
            SceneLights.Attach(gameObject, f.Lights.Select(l => (At(l.At), RoomView.Flame(l), (Func<bool>)(() => Holds(l.When)))), room: false);
            foreach (var l in f.Lights.Where(l => l.Kind == "fire")) CampFire.Attach(transform, At(l.At), l.Strength, () => Holds(l.When));
            Read();
            Debug.Log($"[OpenVCO] camp {f.Name}: {Model.Parts.Count} parts, {Model.Parts.Sum(p => p.Triangles)} triangles, {(Here ? "shown" : "not named by the server yet")}");
        }

        static Vector3 At(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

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
            if (table.Name == StatesTable && Model != null && table.Rows.Count > 0) Read();
        }

        void Read()
        {
            var table = NetSession.Instance?.Client?.World.Table(StatesTable);
            string own = Model.File.Name;
            if (table != null)
                foreach (var row in table.Rows)
                {
                    if (row.Length < 2 || row[0] == null || row[1] == null) continue;
                    string key = row[0].ToString();
                    if (key == own)
                    {
                        // the town's own people walk round it too
                        if (!Here)
                        {
                            Camps.Add(Model.Room);
                            // no tufts through chests and tables, nor where something will stand later
                            var under = _drawn.Select(d => d.Renderer.bounds).ToList();
                            Func<Vector3, bool> Covered(float round) => p => under.Exists(u => Mathf.Abs(p.x - u.center.x) < u.extents.x + round && Mathf.Abs(p.z - u.center.z) < u.extents.z + round);
                            GrassField.Clear(transform.parent.gameObject, Covered(.4f));
                            ClearBushes(transform.parent.gameObject, Covered(4f), under.Count > 0 ? under.Min(u => u.min.y) : 0); // people trod the ground round a camp bare
                        }
                        Here = true;
                    }
                    else if (key.StartsWith(own + "/", StringComparison.Ordinal)) _states[key.Substring(own.Length + 1)] = row[1].ToString();
                }
            foreach (var (part, renderer) in _drawn) renderer.enabled = Holds(part.When);
            foreach (var c in GetComponentsInChildren<RoomClick>(true)) c.Refresh();
        }

        /// <summary>Bushes that are part of the scenery: small upright faces round our things go, if they hang
        /// together with only a few others and stand low. The ground, houses, rocks and trees stay.</summary>
        void ClearBushes(GameObject scene, Func<Vector3, bool> covered, float ground)
        {
            var near = new Bounds(new Vector3(Model.File.MapX, 0, Model.File.MapZ), new Vector3(2 * Model.File.Radius, 1000, 2 * Model.File.Radius));
            int gone = 0;
            foreach (var baked in scene.GetComponentsInChildren<BakedLight>(true))
            {
                if (!baked.TryGetComponent<MeshFilter>(out var filter) || !baked.TryGetComponent<MeshRenderer>(out var renderer)) continue;
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable || !renderer.bounds.Intersects(near)) continue;
                var at = mesh.vertices;
                var place = baked.transform.localToWorldMatrix;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var index = mesh.GetTriangles(s);
                    // the pieces the mesh falls into: how many faces, from where to where in height
                    var root = new int[at.Length];
                    for (int v = 0; v < root.Length; v++) root[v] = v;
                    int Root(int v) { while (root[v] != v) v = root[v] = root[root[v]]; return v; }
                    for (int i = 0; i + 2 < index.Length; i += 3) { root[Root(index[i + 1])] = Root(index[i]); root[Root(index[i + 2])] = Root(index[i]); }
                    var faces = new Dictionary<int, (int Count, float Low, float High)>();
                    for (int i = 0; i < index.Length; i++)
                    {
                        int r = Root(index[i]); float y = place.MultiplyPoint3x4(at[index[i]]).y;
                        faces[r] = faces.TryGetValue(r, out var f) ? (f.Count + 1, Mathf.Min(f.Low, y), Mathf.Max(f.High, y)) : (1, y, y);
                    }
                    var keep = new List<int>(index.Length);
                    for (int i = 0; i + 2 < index.Length; i += 3)
                    {
                        Vector3 a = place.MultiplyPoint3x4(at[index[i]]), b = place.MultiplyPoint3x4(at[index[i + 1]]), c = place.MultiplyPoint3x4(at[index[i + 2]]);
                        var n = Vector3.Cross(b - a, c - a).normalized;
                        // the middle of the quad the triangle is half of: its longest edge
                        float ab = (a - b).sqrMagnitude, bc = (b - c).sqrMagnitude, ca = (c - a).sqrMagnitude, most = Mathf.Max(ab, Mathf.Max(bc, ca));
                        var mid = (most == ab ? a + b : most == bc ? b + c : c + a) / 2;
                        var whole = faces[Root(index[i])];
                        bool bush = whole.Count <= 16 * 3 && Mathf.Abs(whole.Low - ground) < 2f && whole.High < ground + 4f;
                        if (bush && Mathf.Abs(n.y) < .5f && most < 16f && near.Contains(mid) && covered(mid)) gone++;
                        else { keep.Add(index[i]); keep.Add(index[i + 1]); keep.Add(index[i + 2]); }
                    }
                    if (keep.Count < index.Length) mesh.SetTriangles(keep, s, false);
                }
            }
            if (gone > 0) Debug.Log($"[OpenVCO] camp {Model.File.Name}: {gone} faces of bushes cleared");
        }

        /// <summary>What the camps on this map sound like.</summary>
        public static IEnumerable<(string Sound, Vector3 At, float Radius, Func<bool> On)> Sounds(int map) =>
            All.Where(c => c && c.Model.File.Map == map).SelectMany(c => c.Model.File.Sounds.Select(s => (s.Sound, At(s.At), s.Radius, (Func<bool>)(() => c && c.Holds(s.When)))));

        void OnDestroy()
        {
            All.Remove(this);
            foreach (var m in _meshes) if (m) Destroy(m);
            RoomLibrary.LeaveCamp(Model);
        }
    }
}
