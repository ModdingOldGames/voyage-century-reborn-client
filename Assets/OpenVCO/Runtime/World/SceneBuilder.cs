using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>Builds a playable Unity scene from resource/ini/scenes/&lt;id&gt;.ini: every visible model, baked COL lighting,
    /// and a MeshCollider on the walk patch (layer "Walkable") for click-to-move.</summary>
    public static class SceneBuilder
    {
        /// <summary>Island / coast models of a sea scene: "island*" techniques, not the seabed, trees or decals.</summary>
        static bool IsLandModel(SceneModelEntry e)
        {
            string f = e.FileName ?? "";
            if (f.IndexOf("seabed", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            string t = e.Technique ?? "";
            return t.StartsWith("island", StringComparison.OrdinalIgnoreCase) && t.IndexOf("qing", StringComparison.OrdinalIgnoreCase) < 0;
        }

        public const string WalkTag = "VcoWalk";

        /// <summary>The scene being built is a room (a tavern, church, bank ...): the follow camera stays close to the player.</summary>
        public static bool Interior { get; private set; }

        /// <summary>A map from this width on (m, window/map/&lt;scene&gt;.ini) is no room. The rooms with an indoor light are 42 to
        /// 91 m wide; the Crete maze, the Pyramid Passage and Jejudo, which have that light too, 160 to 394 m.</summary>
        const float RoomWidth = 120f;

        internal static bool WiderThanARoom(int sceneId)
        {
            var loc = VcoAssets.Instance.Locator;
            string path = loc.Find("ini/window/map/" + sceneId + ".ini") ?? loc.Find("ini/window/map/" + SceneStandIns.FilesOf(sceneId) + ".ini");
            return path != null && IniFile.Load(path).Global.GetFloat("width", 0f) >= RoomWidth;
        }

        sealed class Loaded
        {
            public SceneModelEntry Entry;
            public GmModel Model;
            public string ModelFolderAbs;
            public bool Colored;
            public string LightFolder;
            /// <summary>0 = always, 1 = day variant only, 2 = night variant only (MODELPATH/day|night/&lt;n&gt;/).</summary>
            public int TimeOfDay;
            /// <summary>An invisible model kept only for its lights.ini lamp labels (group_lamp ...).</summary>
            public bool LightsOnly;
        }

        /// <summary>The COL file of a model for a light phase (falls back to _0; day/night variants take any phase).</summary>
        static string FindCol(OpenVCO.Formats.ResourceLocator loc, string lightFolder, string fileName, int phase, int tod)
        {
            string col = loc.Find(ScenePaths.Combine("MODELS", lightFolder, $"{fileName}_{phase}.COL"))
                         ?? loc.Find(ScenePaths.Combine("MODELS", lightFolder, $"{fileName}_0.COL"));
            if (col == null && tod != 0)
                for (int k = 0; k < 5 && col == null; k++) col = loc.Find(ScenePaths.Combine("MODELS", lightFolder, $"{fileName}_{k}.COL"));
            return col;
        }

        /// <summary>
        /// Swaps every baked model of a built scene to another COL set (Core.INI [colmap] phase of the new hour), as the
        /// original does while the player stays in a scene (audit: amber, day grey, red sunset and deep-blue night in one
        /// session). The old colours go to UV2 and the shader cross-fades from them (_VcoColFrom 1 -> 0).
        /// </summary>
        public static async Task<int> SwitchColAsync(GameObject root, int phase)
        {
            if (root == null) return 0;
            var baked = root.GetComponentsInChildren<BakedLight>(true);
            var loc = VcoAssets.Instance.Locator;
            var colours = await Task.Run(() =>
            {
                var result = new Color32[baked.Length][];
                for (int i = 0; i < baked.Length; i++)
                {
                    var b = baked[i];
                    if (b.Phase == phase) continue;
                    try
                    {
                        string path = FindCol(loc, b.LightFolder, b.FileName, phase, b.TimeOfDay);
                        if (path == null) continue;
                        var c = ColFile.Load(path);
                        if (c.Length != b.Model.VertexCount) continue;
                        b.Model.ApplyVertexColors(c);
                        result[i] = VcoAssets.MeshColors(b.Model);
                    }
                    catch (Exception) { }
                }
                return result;
            });
            if (root == null) return 0;
            int n = 0;
            var old = new List<Color32>();
            var uv = new List<Vector4>();
            for (int i = 0; i < baked.Length; i++)
            {
                var b = baked[i];
                if (b == null || b.Mesh == null) continue;
                bool change = colours[i] != null && colours[i].Length == b.Mesh.vertexCount;
                // every baked mesh needs UV2 = its colours before a fade (unchanged ones fade from themselves)
                if (!change && b.FromIsCurrent) continue;
                b.Mesh.GetColors(old);
                uv.Clear();
                foreach (var c in old) uv.Add(new Vector4(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
                b.Mesh.SetUVs(2, uv);
                b.FromIsCurrent = !change;
                if (!change) continue;
                b.Mesh.SetColors(colours[i]);
                b.Phase = phase;
                n++;
            }
            return n;
        }

        /// <summary>Mean baked colour (gamma, 0..1) of the scene's always-shown models for a COL phase: the light the actors
        /// standing in it should get relative to noon (night sets are deep blue, sunset ones red).</summary>
        public static async Task<Color?> MeanColAsync(GameObject root, int phase)
        {
            if (root == null) return null;
            var baked = root.GetComponentsInChildren<BakedLight>(true);
            var loc = VcoAssets.Instance.Locator;
            var jobs = new List<(string Folder, string File, int Count)>();
            foreach (var b in baked) if (b.TimeOfDay == 0) jobs.Add((b.LightFolder, b.FileName, b.Model.VertexCount));
            return await Task.Run(() =>
            {
                double r = 0, g = 0, bl = 0; long n = 0;
                foreach (var j in jobs)
                {
                    try
                    {
                        string path = FindCol(loc, j.Folder, j.File, phase, 0);
                        if (path == null) continue;
                        var c = ColFile.Load(path);
                        if (c.Length != j.Count) continue;
                        foreach (uint v in c) { r += (v >> 16) & 0xFF; g += (v >> 8) & 0xFF; bl += v & 0xFF; }
                        n += c.Length;
                    }
                    catch (Exception) { }
                }
                return n == 0 ? (Color?)null : new Color((float)(r / n / 255), (float)(g / n / 255), (float)(bl / n / 255), 1f);
            });
        }

        /// <summary>Progress of the latest BuildAsync, 0..1 (the loading picture's bar).</summary>
        public static float BuildProgress { get; private set; }

        public static async Task<GameObject> BuildAsync(int sceneId, int colPhase = 0)
        {
            BuildProgress = 0f;
            if (RoomFile.IsRoom(sceneId))
            {
                var trail = Rooms.TrailLibrary.Of(sceneId);
                Interior = trail == null;
                if (trail != null) return await Rooms.TrailView.BuildAsync(trail, p => BuildProgress = p);
                return await Rooms.RoomView.BuildAsync(sceneId, p => BuildProgress = p);
            }
            var assets = VcoAssets.Instance;
            var loc = assets.Locator;
            string iniPath = loc.FindScene(sceneId);
            if (iniPath == null) { Debug.LogWarning($"[OpenVCO] scene {sceneId} not found"); return new GameObject($"Scene {sceneId} (missing)"); }

            var scene = SceneDefinition.Load(iniPath);
            // Parse files off the main thread.
            var loaded = await Task.Run(() =>
            {
                var list = new List<Loaded>();
                foreach (var entry in scene.Models)
                {
                    bool isWalk = scene.WalkPatch == entry;
                    // invisible IsCamPatch models (the church's MODEL1 "UnVisible IsCamPatch = 1") are loaded for the camera
                    // collision only (not drawn)
                    // other invisible models are read only for their lights.ini lamp labels (Storm location lights)
                    bool lightsOnly = !entry.Visible && !isWalk && !entry.IsCameraPatch;
                    var day = loc.FindSceneModel(entry);
                    var night = loc.FindSceneModel(entry, "night");
                    bool variants = night != null && (day == null || day.Value.Path != night.Value.Path);
                    if (day == null && night == null) continue;
                    // time-of-day models (lit windows "light", night props) exist per day / night folder: load both, the
                    // environment shows the one matching the hour
                    var pick = new List<((string Path, string Folder) Res, int Tod)>();
                    if (day != null) pick.Add((day.Value, variants ? 1 : 0));
                    if (variants) pick.Add((night.Value, 2));
                    foreach (var (res, tod) in pick)
                    {
                    var resolved = (Nullable<(string Path, string Folder)>)res;
                    GmModel model;
                    try { model = GmModel.Load(resolved.Value.Path); }
                    catch (Exception) { continue; }
                    if (lightsOnly)
                    {
                        bool lamps = false;
                        foreach (var lb in model.Labels) if (lb.NodeName != null && lb.NodeName.StartsWith("group_", StringComparison.OrdinalIgnoreCase)) { lamps = true; break; }
                        if (lamps) list.Add(new Loaded { Entry = entry, Model = model, TimeOfDay = tod, LightsOnly = true });
                        continue;
                    }
                    bool colored = false;
                    // baked light: LIGHTPATH, else the model's own folder (the audit-3 trace of scene 1000001 shows the client
                    // reading models\scene\000\001\seabed_N.col, wave_N.col and 1000001_a1_N.col for sections without LIGHTPATH)
                    string lightFolder = entry.LightPath != null && resolved.Value.Folder == entry.ModelPath ? entry.LightPath : resolved.Value.Folder;
                    {
                        string col = FindCol(loc, lightFolder, entry.FileName, colPhase, tod);
                        if (col != null)
                        {
                            var colors = ColFile.Load(col);
                            if (colors.Length == model.VertexCount) { model.ApplyVertexColors(colors); colored = true; }
                        }
                    }
                    list.Add(new Loaded { Entry = entry, Model = model, ModelFolderAbs = Path.GetDirectoryName(resolved.Value.Path), Colored = colored, TimeOfDay = tod, LightFolder = lightFolder });
                    }
                }
                return list;
            });
            BuildProgress = 0.4f; // the files are read and parsed
            var lampModels = loaded.FindAll(x => x.LightsOnly);
            loaded.RemoveAll(x => x.LightsOnly);
            // a town's street lamps follow the clock (Town/TownLampLights); interiors and instances keep the lights.ini lamps
            bool townLamps = TownLamps.IsTown(sceneId);
            List<TownLamp> streetLamps = null;
            if (townLamps)
            {
                var sources = new List<(string, GmModel, bool)>();
                foreach (var l in loaded) sources.Add((l.Entry.FileName, l.Model, l.Entry.Visible));
                foreach (var l in lampModels) sources.Add((l.Entry.FileName, l.Model, false));
                streetLamps = await Task.Run(() => TownLamps.Find(sceneId, sources));
            }
            // door / gate pieces of the drawn models: the pick volumes of the scene's exits (ExitDoors)
            var doorModels = new List<GmModel>();
            foreach (var l in loaded) if (l.Entry.Visible && l.TimeOfDay != 2) doorModels.Add(l.Model);
            var doorPieces = await Task.Run(() => ExitDoors.Collect(doorModels));
            ExitDoors.Set(sceneId, doorPieces);

            var root = new GameObject($"Scene {sceneId}");
            bool worldMap = sceneId / 1000 == 1000;
            CameraRig.CameraPatches.Clear();
            // towns keep the original's free camera (it passes through houses); island beaches and landings flagged CITY
            // (Sicily / Mallorca / Faial / Santa Maria beaches, Corsica / Crete docks, Hurricane Island beach: ids
            // 1500000..1602999 except Tortue City) are rock and cliff, where the camera would bury itself in the rock
            bool islandLanding = sceneId >= 1500000 && sceneId < 1603000 && sceneId != 1521001;
            // (those beaches are flagged SEA as well: a walkable shore with the sea in the same scene)
            // interiors (LOCATION with an indoor AMBIENT light: churches, taverns, banks ... flagged CITY too) keep the camera
            // inside the walls: the original's church camera sits at about half the land distance with the wall behind
            // (audit 81, 93-v070-partB/10-church), which is the wall stopping the follow camera
            bool interior = scene.IsLocation && !string.IsNullOrEmpty(scene.Header.Get("AMBIENT"));
            // the big ones among them (Crete maze, Pyramid Passage) keep the walls, but zoom out as far as the wild
            bool room = interior && !WiderThanARoom(sceneId);
            Interior = room;
            CameraRig.CameraPatches.Radius = room ? CameraRig.CameraPatches.InteriorRadius : 0.35f;
            // guild colonies (1701xxx-1704xxx, flagged SEA: a walkable island with the sea around) are wild island ground as
            // well; their arrival used to put the follow camera inside a hut roof (audit 107/108; the original's stood in a wall)
            bool colony = sceneId >= 1701000 && sceneId < 1705000;
            bool camPatches = !worldMap && (islandLanding || interior || colony || (!scene.IsSea && !scene.IsCity));
            // OpenVCO camera collision (Control Panel OPERATION "Camera collision", default Yes): every land scene - towns and
            // ports too - gets the solid set; only the open sea and the world map keep a free camera
            bool landScene = !worldMap && (islandLanding || colony || interior || !(scene.IsSea && !scene.IsCity));
            CameraRig.CameraPatches.LandScene = landScene;
            CameraRig.CameraPatches.Interior = room;
            // (Jejudo has the light of a room as well, but is an open village)
            CameraRig.CameraPatches.Passages = interior && !room && sceneId / 1000 != 1059;
            // offshore / sea scenes: their islands and coast rock stop the (free) camera too, nothing else does
            bool seaIslands = !worldMap && !landScene;
            if (landScene || seaIslands) await BuildCameraSolidsAsync(sceneId, loaded, loc, seaIslands);
            int builtCount = 0;
            foreach (var l in loaded)
            {
                BuildProgress = 0.45f + 0.5f * builtCount++ / Mathf.Max(1, loaded.Count);
                bool isWalk = scene.WalkPatch == l.Entry;
                var mesh = VcoAssets.BuildMesh(l.Model, l.Entry.FileName, out var objMats, l.Colored);
                var go = new GameObject(l.Entry.SectionName + ":" + l.Entry.FileName + (l.TimeOfDay == 2 ? " (night)" : l.TimeOfDay == 1 ? " (day)" : ""));
                go.transform.SetParent(root.transform, false);
                if (l.Colored && l.Entry.Visible)
                {
                    var bl = go.AddComponent<BakedLight>();
                    bl.Model = l.Model; bl.Mesh = mesh; bl.LightFolder = l.LightFolder; bl.FileName = l.Entry.FileName; bl.TimeOfDay = l.TimeOfDay; bl.Phase = colPhase;
                }
                if (l.TimeOfDay != 0) go.AddComponent<TimeOfDayModel>().Night = l.TimeOfDay == 2;
                // lights.ini lamps on group_<type> labels: flicker and coronas (Storm location lights)
                if (!townLamps) SceneLights.Attach(go, l.Model);
                if (camPatches && l.Entry.IsCameraPatch && l.TimeOfDay != 2) CameraRig.CameraPatches.Add(mesh, l.Entry.FileName);
                if (l.Entry.Visible)
                {
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    var mats = new Material[objMats.Length];
                    for (int i = 0; i < objMats.Length; i++)
                    {
                        string texPath = null;
                        int mi = objMats[i];
                        if (mi >= 0 && mi < l.Model.Materials.Length)
                        {
                            int ti = l.Model.Materials[mi].DiffuseTexture;
                            if (ti >= 0 && ti < l.Model.Textures.Length)
                            {
                                string t = l.Model.Textures[ti];
                                texPath = loc.FindTexture(t, l.Entry.TexturePaths, l.Entry.ModelPath);
                                if (texPath == null)
                                {
                                    string near = Path.Combine(l.ModelFolderAbs, t + ".tx");
                                    if (File.Exists(near)) texPath = near;
                                }
                            }
                        }
                        // GM layer 2 (terrain detail map on UV set 1), drawn by Geometry.dll's material setup
                        string detailPath = assets.DetailTexturePath(l.Model, mi, l.Entry.TexturePaths, l.Entry.ModelPath, l.ModelFolderAbs);
                        mats[i] = SeaMap.IsSeaMap(l.Entry) ? SeaMap.MaterialFor(l.Entry, texPath, sceneId)
                            : ShaMaterials.ForTechnic(assets.SceneMaterial(texPath, l.Colored, worldMap, detailPath), l.Entry.Technique);
                    }
                    mr.sharedMaterials = mats;
                    // the world map's water sheet stays out of the enhanced water's planar reflection
                    if (SeaMap.IsSeaMap(l.Entry)) go.layer = WaterQuality.WaterLayer;
                    // the world map's sheet never casts; scenery casts the sun's shadow while dynamic lighting is on
                    if (SeaMap.IsSeaMap(l.Entry) || worldMap) { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; }
                    else LitShadows.Register(mr);
                }
                // Sea scenes sail on the sea plane (WorldController); their walk patch is a few huge triangles at y 0.
                if (isWalk && !(scene.IsSea && !scene.IsCity))
                {
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mesh;
                    go.tag = "Untagged";
                    go.AddComponent<WalkSurface>().Model = l.Model;
                }
                // Sea scenes: islands get a collider so click-to-sail can refuse land (WorldController.SailTarget)
                bool seaScene = scene.IsSea || sceneId / 1000 == 1000;
                if (seaScene && l.Entry.Visible && !isWalk && IsLandModel(l.Entry))
                {
                    var land = go.AddComponent<MeshCollider>();
                    land.sharedMesh = mesh;
                    go.AddComponent<LandSurface>();
                }
                await Task.Yield(); // spread uploads over frames
            }
            // lights.ini lamps of invisible helper models (group_lamp labels; Storm location lights)
            if (streetLamps != null) Town.TownLampLights.Attach(root, streetLamps);
            else foreach (var l in lampModels)
            {
                var lgo = new GameObject(l.Entry.SectionName + ":" + l.Entry.FileName + " (lamps)" + (l.TimeOfDay == 2 ? " (night)" : l.TimeOfDay == 1 ? " (day)" : ""));
                lgo.transform.SetParent(root.transform, false);
                if (l.TimeOfDay != 0) lgo.AddComponent<TimeOfDayModel>().Night = l.TimeOfDay == 2;
                if (!SceneLights.Attach(lgo, l.Model)) UnityEngine.Object.Destroy(lgo);
            }
            // grass tufts of the hidden grass models (MODELS/grass/*.grs)
            await GrassField.AttachAsync(root, scene, loc);
            // tents, fires and what else of ours stands on this map
            await Rooms.CampView.BuildAsync(root, sceneId);
            BuildProgress = 1f;
            Debug.Log($"[OpenVCO] scene {sceneId}: {loaded.Count} models, COL {colPhase}, sea={scene.IsSea} city={scene.IsCity}, missing textures so far {assets.MissingTextures}");
            return root;
        }

        /// <summary>The camera's solid collision set of a land scene (CameraRig.CameraSolids): triangles picked and the
        /// texture alpha read on a worker thread, the two meshes (front / reversed) cooked by PhysX on a worker thread too
        /// (Physics.BakeMesh), so the main thread only creates the meshes and the colliders. Cached per scene.</summary>
        static async Task BuildCameraSolidsAsync(int sceneId, List<Loaded> loaded, OpenVCO.Formats.ResourceLocator loc, bool islandsOnly)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (CameraRig.CameraPatches.TryCached(sceneId, out var cf, out var cb, out var cinfo))
            {
                CameraRig.CameraPatches.SetSolid(cf, cb);
                CameraRig.CameraPatches.BuildInfo = cinfo + " | cached, " + sw.Elapsed.TotalMilliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms";
                Debug.Log($"[OpenVCO] camera collision {sceneId}: {CameraRig.CameraPatches.BuildInfo}");
                return;
            }
            var inputs = new List<CameraRig.CameraSolidInput>();
            // a scene with invisible IsCamPatch models (the church's MODEL1) has its camera geometry made by the designers:
            // that alone is the solid set (its drawn models carry light shafts and glass the camera must not stop at)
            bool designed = !islandsOnly && loaded.Exists(x => x.Entry != null && !x.Entry.Visible && x.Entry.IsCameraPatch);
            foreach (var l in loaded)
                if (designed && (l.Entry == null || l.Entry.Visible || !l.Entry.IsCameraPatch)) continue;
                else
                if (l.TimeOfDay != 2 && l.Entry != null && (!islandsOnly || (l.Entry.Visible && IsLandModel(l.Entry))))
                    inputs.Add(new CameraRig.CameraSolidInput
                    {
                        Model = l.Model, FileName = l.Entry.FileName, Technique = l.Entry.Technique, Visible = l.Entry.Visible, CamPatch = l.Entry.IsCameraPatch,
                    });
            CameraRig.CameraSolidResult result;
            try
            {
                result = await Task.Run(() =>
                {
                    // diffuse texture per GM object, for the alpha-tested test (only for models that can be solid)
                    for (int i = 0; i < inputs.Count; i++)
                    {
                        var input = inputs[i];
                        var l = loaded.Find(x => x.Model == input.Model);
                        if (!input.Visible || !CameraRig.CameraSolids.SolidModel(input.FileName, input.Technique, input.Visible, input.CamPatch)) continue;
                        var paths = new string[input.Model.Objects.Length];
                        for (int o = 0; o < paths.Length; o++)
                        {
                            int mi = input.Model.Objects[o].MaterialIndex;
                            if (mi < 0 || mi >= input.Model.Materials.Length) continue;
                            int ti = input.Model.Materials[mi].DiffuseTexture;
                            if (ti < 0 || ti >= input.Model.Textures.Length) continue;
                            string t = input.Model.Textures[ti];
                            string p = loc.FindTexture(t, l.Entry.TexturePaths, l.Entry.ModelPath);
                            if (p == null && l.ModelFolderAbs != null)
                            {
                                string near = Path.Combine(l.ModelFolderAbs, t + ".tx");
                                if (File.Exists(near)) p = near;
                            }
                            paths[o] = p;
                        }
                        input.ObjectTextures = paths;
                    }
                    return CameraRig.CameraSolids.Extract(inputs);
                });
            }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] camera collision {sceneId}: {e.Message}"); return; }
            double extractMs = sw.Elapsed.TotalMilliseconds;
            if (result.Triangles.Count == 0) { CameraRig.CameraPatches.BuildInfo = result + " | no solid triangles"; return; }
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            var front = new Mesh { name = $"camera solid {sceneId}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            front.SetVertices(result.Vertices);
            front.SetTriangles(result.Triangles, 0, true);
            var rev = new List<int>(result.Triangles.Count);
            for (int i = 0; i < result.Triangles.Count; i += 3) { rev.Add(result.Triangles[i]); rev.Add(result.Triangles[i + 2]); rev.Add(result.Triangles[i + 1]); }
            var back = new Mesh { name = $"camera solid {sceneId} (back faces)", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            back.SetVertices(result.Vertices);
            back.SetTriangles(rev, 0, true);
            var idFront = front.GetEntityId(); var idBack = back.GetEntityId();
            double meshMs = t0.Elapsed.TotalMilliseconds;
            var t1 = System.Diagnostics.Stopwatch.StartNew();
            await Task.Run(() => { Physics.BakeMesh(idFront, false); Physics.BakeMesh(idBack, false); });
            double bakeMs = t1.Elapsed.TotalMilliseconds;
            var t2 = System.Diagnostics.Stopwatch.StartNew();
            CameraRig.CameraPatches.SetSolid(front, back);
            double colliderMs = t2.Elapsed.TotalMilliseconds;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string info = result + " | cook " + bakeMs.ToString("0.0", inv) + " ms (worker), main thread " + (meshMs + colliderMs).ToString("0.0", inv) + " ms, total " + sw.Elapsed.TotalMilliseconds.ToString("0.0", inv) + " ms";
            CameraRig.CameraPatches.Store(sceneId, front, back, result.ToString());
            CameraRig.CameraPatches.BuildInfo = info;
            Debug.Log($"[OpenVCO] camera collision {sceneId}: {info}");
        }
    }

    /// <summary>A day- or night-only scene model (the night "light" models carry the lit windows and lanterns); shown when
    /// the environment's darkness says so, and only with Dynamic light effects on for the night glows.</summary>
    public sealed class TimeOfDayModel : MonoBehaviour
    {
        public bool Night;
        Renderer _r;
        float _next;

        void Awake() => _r = GetComponent<Renderer>();

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            if (_r == null) _r = GetComponent<Renderer>();
            if (_r == null) return;
            float dark = SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : 0f;
            bool night = dark > 0.5f;
            _r.enabled = Night ? night && DisplayOptions.Glows : !night;
        }
    }

    /// <summary>A baked-light scene model: what SceneBuilder.SwitchColAsync needs to load another COL set.</summary>
    public sealed class BakedLight : MonoBehaviour
    {
        public GmModel Model;
        public Mesh Mesh;
        public string LightFolder, FileName;
        public int TimeOfDay, Phase;
        /// <summary>UV2 holds the current colours (an unchanged mesh fades from itself).</summary>
        public bool FromIsCurrent;
    }

    /// <summary>Marks island / coast geometry of a sea scene (not sailable).</summary>
    public sealed class LandSurface : MonoBehaviour { }

    /// <summary>Marks the walk-patch collider used for click-to-move.</summary>
    public sealed class WalkSurface : MonoBehaviour { public GmModel Model; }
}
