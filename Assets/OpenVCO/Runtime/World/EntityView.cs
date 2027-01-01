using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>Visual for a server entity: the original model (ini/objects recipe, skinned + animated) built by
    /// ActorFactory, or an assembled ship (ShipFactory + ShipView) for sea objects. Nothing is drawn while the model
    /// loads or when it cannot be resolved (the 0.70 client shows nothing until the model is ready); the pick collider is there
    /// from the start. Position follows the client's extrapolated movement snapped to the walk surface (ships ride
    /// the waves); facing follows motion (or the server heading when standing); standing / walking / running clips follow
    /// the movement state, server actions (0x11/0x12, ActGroup.ini) play one-shot clips, wounds and deaths play theirs.</summary>
    public sealed class EntityView : MonoBehaviour
    {
        public Entity Entity;
        internal Entity Listener { get; set; }
        internal ActorFactory.ActorData BodyData { get; private set; }
        internal bool FinishingIdle { get; set; }
        bool InConversation => !FinishingIdle && Listener != null && _anim != null && !_corpse && !_dying;
        int _talkIndex;
        // Start with talking0_2's visible hand gesture before the quieter takes.
        static readonly string[] TalkCodes = { "253", "254", "255", "256", "257", "113", "252" };
        /// <summary>The player's own talk take: talking&lt;set&gt; (ActGroup 113) of mainman.ani / mainwoman.ani, which the 0.70 rigs
        /// carry for every action set (talking0..talking12), not the townspeople's talkingN_1..6 variations (Soldier96 ANIM-01).</summary>
        static readonly string[] SelfTalkCodes = { "113" };
        float _y;
        GameObject _model;
        ActorAnimator _anim;
        /// <summary>The skinned model's clip player (null while loading / for ships); QA.</summary>
        public ActorAnimator Animator => _anim;
        bool _strikeToggle;
        CapsuleCollider _collider;
        BoxCollider _shipCollider;
        ShipView _ship;
        string _appearance;
        int _buildVersion;
        float _nextAppearanceCheck;
        float _labelHeight = 2.2f;
        float _yaw;
        int _lastMoveCount = -1;
        /// <summary>A pet's way behind its owner as it is drawn (World/PetGlide); null for everybody else.</summary>
        PetGlide _glide;
        CreatureIdle _idle;
        float _petStruckAt = -99f;
        bool _petFights;

        bool IsPet => Entity.Properties.ContainsKey("PetLevel");
        /// <summary>A creature one fights, not a person, a pet or a guard.</summary>
        internal bool IsPrey => Entity != null && Entity.Category == EntityCategory.Monster && !IsPet;
        bool IsCreature => !IsSelf && !IsShip && !Entity.IsCityGuard && (Entity.Category == EntityCategory.Monster || IsPet);
        bool OnTheWay(double now) => _glide != null ? _glide.Moving : Entity.IsMoving(now);
        float DrawnSpeed => _glide != null ? _glide.Speed : Entity.Speed;

        /// <summary>The place a pet is drawn at: evenly along the server's legs. For an enemy it sets off at the server's own speed.</summary>
        void Glide(ref float x, ref float z, bool snap)
        {
            _glide ??= new PetGlide();
            if (snap) { _glide.Snap(x, z, Entity.MoveCount); return; }
            if (Entity.MoveCount != _lastMoveCount)
            {
                // a leg that does not lead to its owner leads to an enemy
                _petFights = Time.time - _petStruckAt < 4f;
                var world = OpenVCO.Net.NetSession.Instance?.Client?.World;
                var owner = world?.Find(Entity.Id - PetIdOffset) ?? world?.Self; // one's own figure has another id here
                if (owner != null && Entity.Speed > 0f)
                {
                    var (ox, oz) = owner.PositionAt(GameClient.Now + 1d); // the server leads it to where he will be
                    float from = Vector2.Distance(new Vector2(Entity.X, Entity.Z), new Vector2(ox, oz)), to = Vector2.Distance(new Vector2(Entity.DestX, Entity.DestZ), new Vector2(ox, oz));
                    float leg = Vector2.Distance(new Vector2(Entity.X, Entity.Z), new Vector2(Entity.DestX, Entity.DestZ));
                    if (from - to < 0.3f * leg) _petFights = true;
                }
            }
            _glide.Step(Entity.MoveCount, Entity.X, Entity.Z, Entity.DestX, Entity.DestZ, Entity.Speed, _petFights, Time.deltaTime);
            x = _glide.X;
            z = _glide.Z;
        }

        /// <summary>A pet's object id is its owner's and this much (server ClientSession.Pets PetObjectOffset).</summary>
        const int PetIdOffset = 100_000;
        float _actionUntil;
        bool _dying;
        float _spawnedAt;
        int _offHandBlow;
        public string State { get; private set; } = "";
        public string LastAction { get; private set; } = "";
        public bool HasModel => _model != null;
        /// <summary>The first appearance build has finished (model drawn, an invisible marker, or unresolved): name plates wait for it.</summary>
        public bool Loaded { get; private set; }
        /// <summary>Only its character pack is still being read: it may appear after the loading picture has gone.</summary>
        public bool AwaitsPack { get; private set; }
        public float LabelHeight => _labelHeight;
        public float LastWound { get; private set; } = -100f;
        public ShipView Ship => _ship;

        static readonly HashSet<int> Warned = new HashSet<int>();
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>Sea objects: own/other/NPC ships (object kinds 4-6, 0x68-0x6a) or a ship model id (20xxxxx). A sea NPC with
        /// an object model (4xxxxxx: the drifters' cargo wreck 4000198 / 4000276, vco-server-emulator SeaWorld.Drifters) is no
        /// ship: it is built as an object that floats (see <see cref="Floats"/>).</summary>
        public bool IsShip
        {
            get
            {
                var k = Entity.Kind;
                if (k == ObjectKind.SeaSelf || k == ObjectKind.SeaPlayer || k == ObjectKind.OceanSelf || k == ObjectKind.OceanPlayer) return true;
                if (k == ObjectKind.SeaNpc || k == ObjectKind.OceanNpc) return !IsObjectModel(ModelOf(Entity));
                return ShipFactory.IsShipModel(ModelOf(Entity));
            }
        }

        /// <summary>A sea NPC drawn as an object (floating wreckage), not a ship: it lies on the water, not on the sea bed.</summary>
        public bool Floats => (Entity.Kind == ObjectKind.SeaNpc || Entity.Kind == ObjectKind.OceanNpc) && IsObjectModel(ModelOf(Entity));

        static bool IsObjectModel(int model) => model / 1000000 == 4;

        const int WorldMapCityBeacon = 4000284;
        const int GatherMarker = 4000065;
        bool IsTrunkMarker => ModelOf(Entity) == GatherMarker && Entity.Int("SelectState") == 9;

        // SeaWorld.MarkId reserves 939000 + battlefield * 10 + entrance. RC5 sends
        // the same anchor model as a port. Keep the door ID and cursor for the server.
        bool BattlefieldDoor(int model) => Entity.Kind == ObjectKind.Door &&
            (model == 6011999 || (model == 4000256 && Entity.Id >= 939000 && Entity.Id < 940000));

        public static EntityView Create(Entity e)
        {
            var go = new GameObject($"{e.Category} #{e.Id} {e.Name}");
            var v = go.AddComponent<EntityView>();
            v.Entity = e;
            v._y = e.Y;
            v._spawnedAt = Time.time;
            v._offHandBlow = e.Int(OffhandArm.Blow); // what it was before we came does not count
            v._collider = go.AddComponent<CapsuleCollider>();
            v._collider.center = new Vector3(0, 0.9f, 0);
            v._collider.height = 1.8f;
            v._collider.radius = 0.4f;
            v._yaw = HeadingToYaw(e.Heading);
            v.transform.rotation = Quaternion.Euler(0, v._yaw, 0);
            v.Place(true);
            v.CheckAppearance(true);
            return v;
        }

        static float HeadingToYaw(int heading) => ((heading % 3600) + 3600) % 3600 / 10f; // tenths of a degree, 0 = +Z, clockwise

        public static int ModelOf(Entity e) => e.Model != 0 ? e.Model : e.Int("Model");

        /// <summary>World-map ship for an entity on the open ocean (ObjectKind Ocean*): hull 20110nn -> object 60110nn
        /// when the install has ini/objects/60110nn.ini; 0 elsewhere.</summary>
        public static int OceanModel(Entity e)
        {
            if (e == null) return 0;
            var k = e.Kind;
            if (k != ObjectKind.OceanSelf && k != ObjectKind.OceanPlayer && k != ObjectKind.OceanNpc) return 0;
            int model = ModelOf(e);
            // our own hulls have no small world-map ship: the one of the 0.70 hull they stand in for
            if (ItemModels.ItemModelIds.IsOurs(model)) model = ItemModels.CompanyShips.WorldMapHull(model) is int hull && hull != 0 ? hull : ItemModels.ItemModelLibrary.Fallback(model);
            int ocean = model >= 2011000 && model < 2012000 ? 6011000 + (model - 2011000)
                      : model >= 6011000 && model < 6012000 ? model : 0;
            if (ocean == 0) return 0;
            if (!OceanModels.TryGetValue(ocean, out bool exists))
                OceanModels[ocean] = exists = Rendering.VcoAssets.Instance.Locator.Find("ini/objects/" + ocean + ".ini") != null;
            return exists ? ocean : 0;
        }

        static readonly Dictionary<int, bool> OceanModels = new Dictionary<int, bool>();
        int _mapCloth; // the company whose cloth the small world-map ship wears; 0 a 0.70 cloth
        static readonly string[] OceanShipProperties = { "S/Flag", "S/SailTex" };

        void Update()
        {
            if (_dying) { FadeTick(); return; }
            if (_appearStart >= 0f) AppearTick();
            Place(false);
            if (Time.unscaledTime >= _nextAppearanceCheck) { CheckAppearance(false); Cull(); }
            if (ChangingWeapons && (!_sheathed || _sheathed.Stowed || Time.time >= _swapUntil || Entity.Int("Dead") != 0))
                FinishSwap();
            if (_ship != null && Entity.Int("Dead") != 0) _ship.StartSinking();
            CorpseTick(false);
            Animate();
            if (Entity.Kind == ObjectKind.Door) ShrinkNearLens();
        }

        /// <summary>World map at the player's own angle: a port's anchor or beacon nearer to the camera than this grows no larger
        /// on the screen, and dwindles to nothing right in front of the lens [estimate: by eye].</summary>
        public static float MarkerFullAt = 22f, MarkerGoneAt = 3f;
        float _markerSize = 1f;

        /// <summary>A low view brings the glowing markers of the ports behind the ship right before the lens, where one filled a
        /// third of the picture. Only the drawing shrinks: the pick volume (this object's collider) stays as it is. The
        /// default view keeps every marker's own size.</summary>
        void ShrinkNearLens()
        {
            // a battlefield's two fighting ships keep their size in the world like the ships beside them, and so grow on the
            // screen as the camera comes nearer (Soldier96 ARENA-03, 2026-12-26: "the arenas shrink" when zooming in)
            if (BattlefieldDoor(ModelOf(Entity))) return;
            float size = 1f;
            if (CameraRig.OrbitCamera.MapTilted && Camera.main is Camera cam)
            {
                float d = Vector3.Dot(transform.position - cam.transform.position, cam.transform.forward);
                size = d >= MarkerFullAt ? 1f : Mathf.Clamp01(d / MarkerFullAt) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MarkerGoneAt, MarkerFullAt * 0.6f, d));
            }
            if (Mathf.Approximately(size, _markerSize)) return;
            _markerSize = Mathf.MoveTowards(_markerSize, size, 2.5f * Time.unscaledDeltaTime);
            var scale = Vector3.one * Mathf.Max(0.001f, _markerSize);
            if (_fx) _fx.transform.localScale = scale;
            if (_model) _model.transform.localScale = scale;
        }

        /// <summary>"Environment model display distance": other characters beyond it are not drawn (ships x4).</summary>
        void Cull()
        {
            if (_model == null || IsSelf) return;
            var cam = Camera.main;
            if (cam == null) return;
            float range = DisplayOptions.ActorRange * (_ship != null ? 4f : 1f);
            bool visible = (cam.transform.position - transform.position).sqrMagnitude < range * range;
            if (_model.activeSelf != visible) _model.SetActive(visible);
        }

        static Mesh _ore;
        static Material _rock;

        // A shared, faceted outcrop. Per-face vertex colours use the scene's day/night lighting.
        static GameObject Deposit(Transform parent, int id)
        {
            if (_ore == null)
            {
                var vertices = new List<Vector3>();
                var colors = new List<Color>();
                var second = new List<Vector4>();
                var uv = new List<Vector2>();
                var triangles = new List<int>();
                var random = new System.Random(17);
                float Roll() => (float)random.NextDouble();
                void Face(Vector3 a, Vector3 b, Vector3 c, Color tint)
                {
                    float light = .64f + .32f * Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, new Vector3(.3f,.9f,.2f));
                    Color tone = tint * (light + Roll() * .1f);
                    tone.a = 1;
                    foreach (var vertex in new[] { a, b, c })
                    {
                        triangles.Add(vertices.Count);
                        vertices.Add(vertex);
                        colors.Add(tone);
                        second.Add(tone);
                        uv.Add(new Vector2(vertex.x + vertex.z * .37f, vertex.y + vertex.z * .59f));
                    }
                }
                void Stone(Vector3 at, float radius, float height, Color tint)
                {
                    var foot = new Vector3[7];
                    var rim = new Vector3[7];
                    for (int i = 0; i < 7; i++)
                    {
                        float angle = 2 * Mathf.PI * (i + Roll() * .33f) / 7;
                        Vector3 edge = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (radius * (.8f + Roll() * .35f));
                        foot[i] = at + edge - Vector3.up * .19f;
                        rim[i] = at + edge * (.6f + Roll() * .22f) + Vector3.up * (height * (.51f + Roll() * .36f));
                    }
                    for (int i = 0; i < 7; i++)
                    {
                        int j = (i + 1) % 7;
                        Face(foot[i], rim[i], foot[j], tint);
                        Face(foot[j], rim[i], rim[j], tint);
                        Face(rim[i], at + Vector3.up * height, rim[j], tint);
                    }
                }
                var slate = new Color(.43f,.44f,.38f);
                var mineral = new Color(.86f,.67f,.39f);
                Stone(Vector3.zero, .7f, 1.15f, slate);
                for (int i = 0; i < 8; i++)
                {
                    var dir = new Vector3(Mathf.Cos(i * .7854f), 0, Mathf.Sin(i * .7854f));
                    Stone(dir * .61f, .29f + Roll() * .19f, .32f + Roll() * .36f, slate);
                    Stone(dir * .43f + Vector3.up * .56f, .11f + Roll() * .11f, .14f + Roll() * .28f, mineral);
                }
                _ore = new Mesh { name = "Ore outcrop" };
                _ore.SetVertices(vertices);
                _ore.SetColors(colors);
                _ore.SetUVs(0, uv);
                _ore.SetUVs(2, second);
                _ore.SetTriangles(triangles, 0);
                _ore.RecalculateNormals();
                _rock = new Material(Shader.Find("OpenVCO/SceneUnlit")) { name = "Ore" };
                var grain = new Texture2D(128, 128, TextureFormat.RGB24, true) { name = "Ore grain" };
                for (int y = 0; y < 128; y++)
                    for (int x = 0; x < 128; x++)
                    {
                        float veins = Mathf.PerlinNoise(.09f * x, .14f * y);
                        float fleck = .31f + .47f * veins + .4f * Roll();
                        grain.SetPixel(x, y, new Color(fleck, fleck, fleck, 1));
                    }
                grain.Apply(true, true);
                _rock.SetTexture("_BaseMap", grain);
            }
            var go = new GameObject("Ore outcrop");
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(0, id * 73 % 360, 0);
            go.transform.localScale = new Vector3(.94f + id % 4 * .04f, .78f + id % 3 * .13f, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = _ore;
            go.AddComponent<MeshRenderer>().sharedMaterial = _rock;
            return go;
        }

        int? Prop(string name)
        {
            if (!Entity.Properties.TryGetValue(name, out object value) || value == null) return null;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); } catch (Exception) { return null; }
        }

        int _pairedAttacks;

        // AgentBridge only. Substitute models in the recipe, leaving the replicated
        // entity and inventory alone. Keep the equipped stance and its action table.
        int _previewSword, _previewPrimary, _previewStance, _previewRight;
        bool _previewAxe;
        /// <summary>The action set of the weapon in the main hand; that of a previewed axe before the equipped one's.</summary>
        internal int PreviewSet => _previewAxe && _previewRight > 0 ? HandAxe.Set : Entity.Int("ActionSet");
        internal int CarrySet
        {
            get
            {
                int school = PreviewSet;
                int set = DrawStroke.CarrySet(school, (Entity.Int(WeaponsAway.Property) & 2) != 0);
                return set != school && _anim && _anim.HasClip("standing" + set) ? set : school;
            }
        }
        internal int RightModel => _previewRight > 0 ? _previewRight : Entity.Int("RightHand");

        // Glazed Superior entries and OVR802, OVR811..816 from item-looks.json.
        // The short blade's own move determines its off-hand clip family.
        static (int Model, int Stance) PreviewModel(string choice) => choice switch
        {
            _ when choice.StartsWith("axe", StringComparison.Ordinal) && int.TryParse(choice.Substring(3), out int axe) => (axe, HandAxe.Set),
            "bronze" => (4003054, 8),
            "fighter" => (4001300, 8),
            "falchion" => (4003020, 2),
            "sword" => (4003040, 4),
            "pistol" => (4900031, 5),
            "dirk" => (4900035, 0),
            "hanger" => (4900036, 0),
            "dagger" => (4900037, 0),
            "sabre" => (4900038, 0),
            "gauche" => (4900039, 0),
            "duellist" => (4900040, 0),
            _ => (0, 0)
        };

        internal string PreviewSwords(string choice)
        {
            if (!IsSelf) return "self only";
            bool on = choice != "off";
            int set = Entity.Int("ActionSet"), equipped = Entity.Int("RightHand");
            var parts = choice.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var (left, stance) = choice == "on" ? (equipped, set) : PreviewModel(parts.Length > 0 ? parts[^1] : "");
            int right = 0;
            bool rightAxe = false, alone = parts.Length == 2 && parts[1] == "alone"; // one axe, nothing in the other hand
            if (alone) left = -1;
            if (parts.Length == 2)
            {
                var model = PreviewModel(parts[0]);
                if (model.Stance is 0 or 8) right = model.Model;
                rightAxe = model.Stance == HandAxe.Set;
            }
            if (parts.Length > 2 || parts.Length == 2 && right == 0 || on && left == 0)
                return "twoswords [short blade or axe] axe<model>|alone|bronze|fighter|sword|falchion|pistol|dirk|hanger|dagger|sabre|gauche|duellist or on|off|series|both|normal|wound|trace|quiet";
            if (on && (set is not (2 or 4 or 5) || equipped <= 0 || (Entity.Int(WeaponsAway.Property) & 2) != 0))
                return "equip a one-handed sword, falchion or pistol first";
            if (alone && !rightAxe) return "alone is for an axe";
            if (right != 0 && !rightAxe && set != (parts[0] is "hanger" or "sabre" ? 2 : 4))
                return "equip the matching weapon school first";
            _previewPrimary = equipped;
            _previewRight = right;
            _previewAxe = rightAxe;
            _previewSword = left;
            _previewStance = stance;
            CheckAppearance(true);
            return on ? "preview swords " + left + " right " + RightModel : "preview off";
        }

        void CheckAppearance(bool force)
        {
            _nextAppearanceCheck = Time.unscaledTime + 0.5f;
            int model = ModelOf(Entity);
            if (BattlefieldDoor(model))
            {
                if (!force && _appearance == "battlefield") return;
                _appearance = "battlefield";
                ++_buildVersion;
                if (_model) Destroy(_model);
                if (_fx) Destroy(_fx);
                _anim = null;
                _model = ObjectEffects.BattlefieldMarker(transform);
                if (!_model)
                {
                    // Incomplete installs retain the previous clickable anchor.
                    Rebuild(4000256, new Dictionary<string, int>());
                    return;
                }
                _collider.radius = 1.24f;
                _collider.height = 2.48f;
                _collider.center = new Vector3(0f, 0.72f, 0.27f);
                _labelHeight = 2.15f;
                Loaded = true;
                return;
            }
            int ocean = IsShip ? OceanModel(Entity) : 0;
            if (ocean != 0)
            {
                // the world map (open ocean 1000xxx) draws the small 60110nn ship actor, not the 20110nn hull (scene
                // 1000001 premodels object\60110nn, vidicon [60110nn], ini/objects/60110nn.ini: skeleton 6011000)
                // the hull part takes S/Flag and S/SailTex (TEX2 object\flags\%d\, TEX3 object\sails[\reflection]\%d\):
                // without them the sails fall back to the plain white sails\0 texture
                var oceanProps = new Dictionary<string, int>();
                foreach (string n in OceanShipProperties) { int? v = Prop(n); if (v.HasValue) oceanProps[n] = v.Value; }
                if (oceanProps.TryGetValue("S/SailTex", out int cloth) && ItemModels.ItemModelIds.IsOurs(cloth)) oceanProps["S/SailTex"] = ItemModels.ItemModelLibrary.Fallback(cloth);
                // Sail folder 1 has the black versions of both ship.bmp and fan.tga, including their reflections.
                if (Entity.Kind == ObjectKind.OceanNpc && Prop("S/SailTex") == ShipFactory.PirateBlackSailCloth)
                    oceanProps["S/SailTex"] = 1;
                _mapCloth = ItemModels.CompanyShips.ClothOf(Prop("S/SailTex") ?? 0);
                string oceanKey = "ocean|" + ocean + "|" + _mapCloth + "|" + ActorFactory.AppearanceKey(oceanProps);
                if (!force && oceanKey == _appearance) return;
                _appearance = oceanKey;
                if (_ship)
                {
                    if (_ship.Motion) Destroy(_ship.Motion.gameObject);
                    var wake = _ship.GetComponentInChildren<TrailRenderer>();
                    if (wake) Destroy(wake.gameObject);
                    Destroy(_ship);
                    _ship = null;
                }
                if (_shipCollider) _shipCollider.enabled = false;
                if (_collider) _collider.enabled = true;
                Rebuild(ocean, oceanProps);
                return;
            }
            if (IsShip)
            {
                bool npc = Entity.Kind == ObjectKind.SeaNpc || Entity.Kind == ObjectKind.OceanNpc;
                string shipKey = "ship|" + ShipFactory.Key(model, Prop, npc);
                if (!force && shipKey == _appearance) return;
                _appearance = shipKey;
                RebuildShip(model, npc);
                return;
            }
            var props = new Dictionary<string, int>();
            foreach (string n in ActorFactory.AppearanceProperties)
                if (Entity.Properties.TryGetValue(n, out object value))
                {
                    try { props[n] = Convert.ToInt32(value, CultureInfo.InvariantCulture); } catch (Exception) { }
                }
            if (_previewSword != 0)
            {
                if (Entity.Int("RightHand") != _previewPrimary || Entity.Int("ActionSet") is not (2 or 4 or 5) || (Entity.Int(WeaponsAway.Property) & 2) != 0)
                    _previewRight = _previewSword = 0;
                else
                {
                    props["RightHand"] = RightModel;
                    props["ActionSet"] = PreviewSet;
                    props["LeftHand"] = Math.Max(0, _previewSword);
                    props["OffHandActionSet"] = _previewStance;
                }
            }
            // a character pack model (server property CharModel) when the pack is installed here, else the native look
            string pack = PackAvatar.PackIdOf(Entity.Properties);
            if (pack != null && CharacterPacks.Find(pack) == null) pack = null;
            bool selling = (Entity.Kind == ObjectKind.Self || Entity.Kind == ObjectKind.Player)
                && Entity.Int("SelectState") == 21 && Entity.Text("StallInfo").Length > 0;
            if (selling) props["LeftHand"] = props["RightHand"] = 0;
            string key = model + "|" + ActorFactory.AppearanceKey(props) + "|" + pack + "|w" + ActorFactory.WeaponTurn
                + (selling ? "|stall" : "");
            if (!force && key == _appearance) return;
            _appearance = key;
            if (model == 0) { Loaded = true; return; }
            Rebuild(model, props, pack, selling);
        }

        async void RebuildShip(int model, bool npc)
        {
            int version = ++_buildVersion;
            // one of our own ships: read its files first, with nothing (or the old look) shown meanwhile
            if (!ShipFactory.Ready(model, Prop))
            {
                try { await ShipFactory.PrepareAsync(model, Prop); }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] ship {model}: {e.Message}"); }
                if (this == null || version != _buildVersion) return;
            }
            bool sinking = _ship != null && _ship.Sinking;
            var ship = model != 0 ? ShipFactory.Instantiate(model, Prop, null, npc) : null;
            if (ship == null)
            {
                if (Warned.Add(model)) Debug.Log($"[OpenVCO] ship model {model} ('{Entity.Name}') unresolved, drawing nothing");
                Loaded = true;
                return;
            }
            if (_model) Destroy(_model);
            if (_ship)
            {
                if (_ship.Motion) Destroy(_ship.Motion.gameObject);
                var oldWake = _ship.GetComponentInChildren<TrailRenderer>();
                if (oldWake) Destroy(oldWake.gameObject);
                Destroy(_ship);
            }
            _anim = null;
            _ship = ShipView.Attach(transform, ship);
            _model = _ship.Motion.gameObject;
            Audio.ShipSounds.Attach(this);
            if (sinking) _ship.StartSinking();
            Loaded = true;
            var info = _ship.Model;
            if (_collider) _collider.enabled = false;
            if (_shipCollider == null) _shipCollider = gameObject.AddComponent<BoxCollider>();
            if (info != null)
            {
                _shipCollider.center = new Vector3(info.Bounds.center.x, info.Height * 0.4f, info.Bounds.center.z);
                _shipCollider.size = new Vector3(info.Beam, info.Height * 0.8f, info.Length);
                _labelHeight = info.Height + 1.5f;
            }
        }

        /// <summary>The top of an effect's drawn parts above the entity (m, at most 6.5), or 0 when it draws nothing.</summary>
        float EffectTop(Transform fx)
        {
            float top = 0f;
            foreach (var r in fx.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y - transform.position.y);
            return Mathf.Min(top, 6.5f);
        }

        async void Rebuild(int model, Dictionary<string, int> props, string packId = null, bool selling = false)
        {
            _installSwap = null;
            int version = ++_buildVersion;
            if (model == StormCloud.Model)
            {
                // a storm on the world map is seen, not clicked: ships and water behind it stay in reach of the cursor
                if (_fx) Destroy(_fx);
                _fx = new GameObject("effects");
                _fx.transform.SetParent(transform, false);
                StormCloud.Attach(_fx.transform);
                _collider.enabled = false;
                _labelHeight = 3f;
                Loaded = true;
                return;
            }
            ActorFactory.ActorData data = null;
            CharacterPack pack = null;
            string error = null;
            try
            {
                data = await ActorFactory.Instance.GetAsync(model, props);
                if (packId != null && this != null && version == _buildVersion)
                {
                    AwaitsPack = true;
                    pack = await CharacterPacks.LoadAsync(packId, IsSelf ? null : () => FarFromPlayer(version));
                    if (pack != null)
                    {
                        await PackAvatar.Prepare(data, pack, props);
                        await CharacterPacks.DressTurn();
                    }
                }
            }
            catch (Exception ex) { error = ex.Message; }
            if (this == null || version != _buildVersion) return;
            bool late = AwaitsPack && !Loaded && !SceneReveal.Covered && !(Game.WorldController.Instance && Game.WorldController.Instance.Loading);
            AwaitsPack = false;
            if (_fx) Destroy(_fx);
            _fx = null;
            if (data != null && (data.Drawable || AllHidden(data.Recipe)))
            {
                // effect sections the recipe skips (instance doors 4000190: the blue anchor and light column)
                var fx = new GameObject("effects");
                fx.transform.SetParent(transform, false);
                int scene = OpenVCO.Net.NetSession.Instance?.Client?.World.SceneId ?? 0;
                if (Entity.Kind == ObjectKind.Door && Rooms.RoomSill.For(scene)) { Rooms.RoomSill.Attach(fx.transform); _fx = fx; }
                else if (ObjectEffects.Attach(model, fx.transform) > 0) _fx = fx; else Destroy(fx);
            }
            if (data != null && !data.Drawable && AllHidden(data.Recipe))
            {
                // The original marker 4000065 supplies only a pick volume. Baked trees
                // already have scenery. Mining deposits need a visible surface.
                if (_model) Destroy(_model);
                _model = Entity.Int("SelectState") == 8 ? Deposit(transform, Entity.Id) : null;
                _anim = null;
                Loaded = true;
                float cr = 1f;
                if (Entity.Properties.TryGetValue("CollideRadius", out object crv) && crv != null)
                    try { cr = Mathf.Clamp(Convert.ToSingle(crv, CultureInfo.InvariantCulture), 0.4f, 3f); } catch (Exception) { }
                _collider.radius = cr;
                _collider.height = Mathf.Max(1.8f, 2 * cr);
                // Let the player pick along the trunk without covering neighbouring props.
                if (IsTrunkMarker) { _collider.radius = Mathf.Min(cr, 0.65f); _collider.height = 6f; }
                // a door drawn by its effect alone (the instance gate 7000001: effect\fuben's 5 m light cone; the gate
                // 4000190: the light column) picks over the effect's height, so the door cursor shows on the whole cone and
                // not only at its foot (rc10 owner request: hovering the portal keeps the door cursor)
                if (_fx != null && Entity.Kind == ObjectKind.Door) _collider.height = Mathf.Max(_collider.height, EffectTop(_fx.transform));
                _collider.center = new Vector3(0, _collider.height / 2, 0);
                // an offshore pier (SelectState 6, the anchor cursor; vco-server-emulator ClientSession.OffshoreDock): the
                // harbour mouth in front of the port's gate is picked, a ball of CollideRadius (up to 12) lying on the water
                if (model == WorldMapCityBeacon) _collider.center = new Vector3(0, 0.65f, 0);
                else if (Entity.Int("SelectState") == 6 && Entity.Properties.TryGetValue("CollideRadius", out object dr) && dr != null)
                {
                    try { _collider.radius = Mathf.Clamp(Convert.ToSingle(dr, CultureInfo.InvariantCulture), 1f, 12f); } catch (Exception) { }
                    _collider.height = 2 * _collider.radius;
                    _collider.center = new Vector3(0, 2f, 0);
                }
                _labelHeight = 1.2f;
                return;
            }
            if (data == null || !data.Drawable)
            {
                if (Warned.Add(model))
                    Debug.Log($"[OpenVCO] model {model} ({Entity.Category} '{Entity.Name}') unresolved, drawing nothing: " +
                              (error ?? (data == null ? "no ini/objects/" + model + ".ini" : "no drawable parts; " + string.Join("; ", data.Recipe.Notes))));
                if (_model) Destroy(_model);
                _model = null; _anim = null;
                Loaded = true;
                return;
            }
            // Keep the old renderers alive through the release markers. Only defer
            // the visual replacement, and only after the new recipe has loaded.
            if (_sheathed && _sheathed.Has && BodyData?.Second != null && data.Second == null &&
                (Entity.Int(WeaponsAway.Property) & 2) != 0 && !WeaponsAway.Of(Entity) &&
                !selling && !_dying && !_corpse && !InAction && !StartingBlow && _anim && _anim.isActiveAndEnabled &&
                TryGetComponent<OffhandArm>(out var left) && left.Ready && !left.Strikes)
            {
                _swapVersion = version;
                _swapUntil = Time.time + 1.5f;
                _installSwap = () => Install(model, props, selling, data, pack, true);
                return;
            }
            Install(model, props, selling, data, pack, false);
            if (late && _model) Appear();
        }

        /// <summary>Metres to the player for the order in which packs are read; infinite once this figure wants none any more.</summary>
        float FarFromPlayer(int version)
        {
            if (!this || version != _buildVersion) return float.PositiveInfinity;
            var me = Game.WorldController.Instance ? Game.WorldController.Instance.SelfTransform : null;
            return me ? (transform.position - me.position).magnitude : 0f;
        }

        const float AppearSeconds = 0.6f; // [estimate]
        float _appearStart = -1f;
        Renderer[] _appearing;
        bool[] _ownBlock;

        /// <summary>Somebody whose pack came after the loading picture had gone comes in softly, dressed and whole.</summary>
        void Appear()
        {
            _appearing = _model.GetComponentsInChildren<Renderer>(true);
            _ownBlock = Array.ConvertAll(_appearing, r => r.HasPropertyBlock());
            _appearStart = Time.time;
            AppearTick();
        }

        void AppearTick()
        {
            float k = Mathf.Clamp01((Time.time - _appearStart) / AppearSeconds);
            for (int i = 0; i < _appearing.Length; i++)
            {
                var r = _appearing[i];
                if (!r) continue;
                Dissolve(r, 1f - k);
                if (k >= 1f && !_ownBlock[i]) r.SetPropertyBlock(null); // as it was, drawn together with its like again
            }
            if (k < 1f) return;
            _appearStart = -1f;
            _appearing = null;
        }

        /// <summary>A pack's garments carry values of their own per material, which stand before those of the whole mesh.</summary>
        static void Dissolve(Renderer r, float k)
        {
            if (r is ParticleSystemRenderer or TrailRenderer or LineRenderer) return;
            s_dissolve ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(s_dissolve);
            s_dissolve.SetFloat(DissolveId, k);
            r.SetPropertyBlock(s_dissolve);
            for (int m = r.sharedMaterials.Length - 1; m >= 0; m--)
            {
                r.GetPropertyBlock(s_dissolve, m);
                if (s_dissolve.isEmpty) continue;
                s_dissolve.SetFloat(DissolveId, k);
                r.SetPropertyBlock(s_dissolve, m);
            }
        }
        static MaterialPropertyBlock s_dissolve;

        Action _installSwap;
        int _swapVersion;
        float _swapUntil;
        internal bool ChangingWeapons => _installSwap != null && _swapVersion == _buildVersion;

        void FinishSwap()
        {
            if (!ChangingWeapons) return;
            var install = _installSwap;
            _installSwap = null;
            install();
        }

        void Install(int model, Dictionary<string, int> props, bool selling, ActorFactory.ActorData data, CharacterPack pack, bool drawFromBack)
        {
            if (_model) Destroy(_model);
            _model = ActorFactory.Instance.Instantiate(data, transform);
            // a world-map ship above the size of 0.70's biggest launch-block ship (the Destroyer 6011029) is drawn smaller by
            // one even factor (owner 2026-12-24, Sea.OceanShipSize); its shadow, click volume and name tag follow below
            float shrink = 1f;
            if (Sea.OceanShipSize.IsWorldMapShip(model))
            {
                var hull = data.Recipe.Parts.Find(p => p.Visible && !string.IsNullOrEmpty(p.ModelPath)
                    && System.IO.Path.GetFileNameWithoutExtension(p.ModelPath) == model.ToString(CultureInfo.InvariantCulture));
                if (_mapCloth > 0) ShipFactory.DressMapShip(_model, _mapCloth);
                shrink = Sea.OceanShipSize.Factor(model, hull?.ModelPath);
                if (shrink < 1f) _model.transform.localScale = Vector3.one * shrink;
            }
            if (ItemModels.ItemModelIds.Kind(model) == ItemModels.ItemModelKind.Prop) BakedPropLight.Apply(_model);
            if (data.Fit != null) PackAnimalView.Seat(_model, data.Fit); // a horse, mule or donkey of our own, with nobody it belongs to
            var previous = _anim;
            _anim = _model.GetComponent<ActorAnimator>();
            if (drawFromBack && _anim) _anim.ContinueLoop(previous);
            _idle = null;
            BodyData = data;
            FinishingIdle = false;
            // motive sections (port beacon, anchor ring, cargo wreck) are drawn blended by ObjectEffects, not by the recipe
            if (_fx != null && ObjectEffects.MotiveSections(model) is HashSet<string> blended)
                foreach (var rr in _model.GetComponentsInChildren<Renderer>(true))
                    if (blended.Contains(rr.name)) rr.enabled = false;
            if (pack != null)
            {
                float from = Time.realtimeSinceStartup;
                PackAvatar.Attach(_model, data, pack, props);
                CharacterPacks.Slow("dressing somebody in " + pack.Id, from);
            }
            OffhandArm.Follow(this, _anim, Time.time - _spawnedAt > 3f);
            SheathedWeapon.Follow(this, _anim);
            TryGetComponent(out _sheathed);
            if (drawFromBack && _sheathed && _sheathed.Has) _sheathed.StartOnBack();
            if (selling) ActorFactory.Instance.AttachStall(_model.transform);
            // label positions (hit effects at s_body) and SaberArc weapon trails during attack clips (World/BladeTrails)
            var points = ActorPoints.Attach(_model, data);
            if (_anim != null && (IsCreature || data.Fit != null))
            {
                _anim.Curve = true;
                _idle = data.Fit != null ? PackAnimalView.Idle(_anim, points, Entity.Id, data.Fit) : new CreatureIdle(_anim, points, Entity.Id);
            }
            BladeTrails.Attach(_model, data, () => Entity.Int("WeaponEffect"),
                // 0.70's guns have no blade points; ours do, as the muzzle (stances 5 pistol, 6 long gun)
                () => ItemModels.ItemModelIds.IsOurs(Entity.Int("RightHand")) && Entity.Int("ActionSet") is 5 or 6);
            // a new model of a corpse (look change, late load) lies at once
            if (_corpse) { _corpsePose = 0; _corpseFresh = false; }
            Audio.ActorSounds.Attach(this, _anim);
            if (Entity.Kind == ObjectKind.Goods)
            {
                // an article on the ground: a small thing to click, nothing the camera or people have to mind
                var size = GroundItemLook.Settle(_model, transform, model);
                State = "";
                Loaded = true;
                _collider.isTrigger = true;
                _collider.radius = Mathf.Clamp(Mathf.Max(size.x, size.z) / 2f, 0.25f, 0.6f);
                _collider.height = Mathf.Max(2f * _collider.radius, size.y);
                _collider.center = new Vector3(0, size.y / 2f, 0);
                _labelHeight = size.y + 0.2f;
                return;
            }
            BlobShadow.Attach(transform, (data.Recipe.Radius > 0.1f ? data.Recipe.Radius : 0.45f) * shrink, IsSelf);
            State = "";
            Loaded = true;
            float h = (data.Recipe.Height > 0.2f ? data.Recipe.Height : 1.8f) * shrink;
            float r = Mathf.Clamp(data.Recipe.Radius * shrink, 0.2f, 1.5f);
            _collider.height = Mathf.Max(h * 0.9f, 2 * r);
            _collider.radius = r;
            _collider.center = new Vector3(0, _collider.height / 2, 0);
            // small creatures (pheasant: RADIUS 0.2, HEIGHT 0.5) were hard to hit: the pick volume also covers the drawn model
            var rs = _model.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                _model.AddComponent<CameraRig.ModelOccluder>().Bind(rs, h, IsSelf, Entity != null ? Entity.Id : 0);
                var b = rs[0].bounds;
                foreach (var rr in rs) b.Encapsulate(rr.bounds);
                float top = b.max.y - transform.position.y;
                float reach = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) * 0.35f, 0.3f, 1.5f);
                if (top > _collider.height && top < 12f) { _collider.height = top; _collider.center = new Vector3(0, top / 2, 0); }
                if (reach > _collider.radius) { _collider.radius = reach; _collider.height = Mathf.Max(_collider.height, 2 * reach); _collider.center = new Vector3(0, _collider.height / 2, 0); }
            }
            _labelHeight = h + 0.15f;
        }

        GameObject _fx;

        static bool AllHidden(Formats.Actors.ActorRecipe recipe)
        {
            if (recipe == null || recipe.Parts.Count == 0) return false;
            foreach (var p in recipe.Parts) if (p.Visible) return false;
            return true;
        }

        // ---- actions ------------------------------------------------------------------------------------------------

        int _woundedOnce = -1, _attackFrame = -1;
        ActorAnimator _woundedAnim;
        internal bool Reacting => InAction && _anim.Once == _woundedOnce && _anim == _woundedAnim;
        internal bool StartingBlow => Time.frameCount == _attackFrame;

        /// <summary>Seconds after the last blow, given or taken, until he stands at ease again (ours).</summary>
        const float AtEase = 6f;
        float _lastBlow = -100f;
        /// <summary>He is in a fight: two pistols are then held in the guard, else at rest.</summary>
        internal bool Fights => Time.time - Mathf.Max(_lastBlow, LastWound) < AtEase || IsSelf && Game.WorldController.AttackTarget != 0;
        bool _atEase, _ready;

        /// <summary>The set of a blow. A blade for two hands strikes with the clips it is carried with (0.70's sets 9 and 11): with those
        /// of its school (2, 4) he struck with one hand and stood with both at the hilt. What that set has no clip for stays the school's.</summary>
        int BlowSet(string code)
        {
            int school = PreviewSet, set = CarrySet;
            if (set == school) return school;
            string clip = ActGroup.ClipForCode(code, set);
            return clip != null && _anim.HasClip(clip) ? set : school;
        }

        /// <summary>0.70's fighting stance (ActGroup 103, attackingN) of this set, between the blows and until he is at ease; null when he
        /// has none. Two weapons have their own guard, and the pistol is held up in both hands.</summary>
        string ReadyClip(int set)
        {
            if (set == 5 || BodyData?.Second != null || Entity.IsCityGuard || BareHands("stand")) return null;
            bool person = IsSelf || Entity.Category == EntityCategory.Player;
            if (!person && (set == 0 || Entity.Category != EntityCategory.Monster)) return null;
            string clip = ActGroup.ClipForCode("103", set);
            return clip != null && clip.StartsWith("attacking", System.StringComparison.OrdinalIgnoreCase) && _anim.HasClip(clip) ? clip : null;
        }
        internal void Alert() => _lastBlow = Time.time;

        void BeginBlow()
        {
            _attackFrame = Time.frameCount;
            _lastBlow = Time.time;
            if (IsSelf) WeaponsAway.Attack();
        }

        /// <summary>A blow, a wound or a gesture is still running.</summary>
        internal bool InAction => State == "action" && Time.time < _actionUntil && _anim != null && !_anim.CurrentStopped;

        static bool IsLocomotion(string code) => code == null || code == "001" || code == "002" || code == "003" || code == "104"
            || code == "108" || code == "109" || code == "110" || code == "111";

        /// <summary>Server action (0x11 PlayAction / 0x12 AttackAction): clip from ActGroup.ini by the entity's ActionSet.</summary>
        public bool IsSelf => Entity != null && Entity.Category == EntityCategory.Self;

        public void PlayAction(int action, bool attack)
        {
            if (attack) FinishSwap();
            if (_swiftGait) EndSwiftGait(); // an action plays at its own rate (its strike times divide by Speed)
            if (attack && IsSelf) Audio.VcoAudio.Ensure().NoteCombat();
            // the blows of the next swing are not the running skill's any more
            var skillHits = attack && CombatFx.Instance != null ? CombatFx.Instance.SkillHits : null;
            skillHits?.Close(this);
            if (_anim == null || _dying) return;
            // a corpse: the server's death (101) and lying (403) actions, or anything else, only start / keep the corpse pose
            if (!IsShip && Entity.Int("Dead") != 0) { CorpseTick(true); return; }
            string code = ActGroup.Code(action);
            // A stationary left blow can borrow the whole body. Locomotion keeps the legs.
            int offHand = Entity.Int(OffhandArm.Blow);
            bool other = offHand != _offHandBlow;
            _offHandBlow = offHand;
            TryGetComponent<OffhandArm>(out var arm);
            if (other && arm && arm.Ready)
            {
                string skill = ActGroup.ClipForCode(code, arm.Stance);
                if (skill != null && !skill.StartsWith("skill", System.StringComparison.OrdinalIgnoreCase)) skill = null;
                BeginBlow();
                float[] strikes = arm.Strike(skill);
                _petStruckAt = Time.time;
                if (skill != null) skillHits?.Begin(this, arm.Known(skill), strikes);
                else skillHits?.Begin(this, arm.Asked, strikes, plain: true);
                return;
            }
            if (IsLocomotion(code) && !attack) return;
            if (!attack && (code == "401" || code == "402") && Town.TownLife.Instance != null &&
                Town.TownLife.Instance.ChairAction(this, code == "401")) return;
            // ActGroup.ini 201..251 are body language (including bots' salute 210).
            // Talking starts at 252. Use the same empty-handed clip as the local preview.
            if (!attack && int.TryParse(code, out int id) && id >= 201 && id <= 251)
            {
                string gesture = ActGroup.ClipForCode(code, 0);
                if (gesture != null && !(State == "action" && LastAction == gesture && Time.time < _actionUntil))
                    PlayGesture(gesture);
                return;
            }
            int set = attack ? BlowSet(code) : PreviewSet;
            string clip = ActGroup.ClipForCode(code, set);
            if (!attack && clip != null && clip == LastAction && State == "action" && Time.time < _actionUntil) return;
            // A special skill's clip (skill<set>_<n>) plays out: the server's next plain swing (every 0.75 s while the fight
            // goes on) does not cut it short. Its effect event comes part way through (skill4_2 Critical Stab: zskill4_2 17 of
            // 38 frames in, in the OldAction set) and was never reached when the next swing replaced the clip.
            if (attack && clip != null && !clip.StartsWith("skill", System.StringComparison.OrdinalIgnoreCase)
                && LastAction != null && LastAction.StartsWith("skill", System.StringComparison.OrdinalIgnoreCase)
                && State == "action" && Time.time < _actionUntil) return;
            // The server swings with code 103, the "attacking" stance (no .ani events); each blow of the original plays a
            // strike clip, 307 / 308 (attack0_1 / attack0_2 in set 0) by turns, which carry the swing / roar sounds
            // ("t, 363, s_head" on the 0.70 T-Rex) and hit events. Models without strike clips keep the stance.
            string strike = null;
            if (attack && clip != null && clip.StartsWith("attacking", System.StringComparison.OrdinalIgnoreCase))
            {
                _strikeToggle = !_strikeToggle;
                string a = ActGroup.ClipForCode(_strikeToggle ? "307" : "308", set), b = ActGroup.ClipForCode(_strikeToggle ? "308" : "307", set);
                strike = a != null && _anim.HasClip(a) ? a : b != null && _anim.HasClip(b) ? b : null;
            }
            var played = attack
                ? _anim.PlayOnce(strike, clip, "attack0_1", "attacking0", "attack0_2")
                : _anim.PlayOnce(clip, set != 0 ? ActGroup.ClipForCode(code, 0) : null);
            if (played.Name == null) return;
            if (attack) BeginBlow();
            // Every third primary automatic swing is a joint attack. One action and one damage event.
            // Not a pistol's shot from afar: the blade in the other hand would strike the air.
            if (strike != null && arm && arm.Ready)
            {
                var (distance, captain) = set == OffhandArm.PistolStance && arm.Stance != set ? Opponent() : (-1f, false);
                if (OtherSide.Joint(ref _pairedAttacks, set, arm.Stance, distance, captain)) arm.JoinHands(set);
            }
            LastAction = played.Name;
            _actionUntil = Time.time + Mathf.Clamp(played.Length, 0.2f, 6f);
            State = "action";
            if (attack) _petStruckAt = Time.time;
            if (skillHits != null && played.Name.StartsWith("skill", System.StringComparison.OrdinalIgnoreCase))
                skillHits.Begin(this, played.Name, _anim.StrikeTimes(played.Name));
            else if (skillHits != null && BodyData?.Fit is { Own: true } && !IsSelf)
                skillHits.Begin(this, played.Name, _anim.StrikeTimes(played.Name), creature: true);
            else if (skillHits != null && attack && (IsSelf || Entity.Category == EntityCategory.Player))
                skillHits.Begin(this, played.Name, _anim.StrikeTimes(played.Name), plain: true);
        }

        /// <summary>How far away the one is whom he strikes, -1 when that is not known. The server names only our own captain's target;
        /// of all others we know the way they were turned for the blow.</summary>
        (float Distance, bool Captain) Opponent()
        {
            var world = Game.WorldController.Instance;
            if (world == null) return (-1f, false);
            double now = GameClient.Now;
            var (x, z) = Entity.PositionAt(now);
            var target = IsSelf && Game.WorldController.AttackTarget != 0 ? world.ViewOf(Game.WorldController.AttackTarget) : null;
            if (target != null && target.Entity != null)
            {
                var (tx, tz) = target.Entity.PositionAt(now);
                return (Mathf.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z)), target.Entity.Category == EntityCategory.Player);
            }
            var others = new List<(float, float, bool)>();
            foreach (var view in world.Views.Values)
            {
                if (!view || view == this || view.Fallen) continue;
                bool captain = view.IsSelf || view.Entity.Category == EntityCategory.Player;
                // whoever may be fought: many monsters wear people's models, the server's sign tells (SelectState 1)
                if (!captain && view.Entity.Category != EntityCategory.Monster && view.Entity.Int("SelectState") != 1 && !view.Entity.IsCityGuard) continue;
                var (ox, oz) = view.Entity.PositionAt(now);
                others.Add((ox - x, oz - z, captain));
            }
            return OtherSide.Faced(others, HeadingToYaw(Entity.Heading));
        }

        /// <summary>That clip is still on (not broken off by a step, another action or a fall).</summary>
        internal bool Performs(string clip) => TryGetComponent<OffhandArm>(out var arm) && arm.Performs(clip) || _anim != null && !_dying && !_corpse && string.Equals(_anim.CurrentClip, clip, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Dead or on the way down.</summary>
        internal bool Down => _dying || _corpse || Entity == null;
        internal bool Fallen => _dying || _corpse || Entity == null || Entity.Int("Dead") != 0;

        /// <summary>Body-language emote by its Action.ini name (wave_1, salute ...): the action set 0 animation is the name
        /// with "0" before the variant (wave0_1, salute0).</summary>
        public bool PlayEmote(string name)
        {
            if (_anim == null || _dying || _corpse || string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            int split = lower.IndexOf('_');
            string anim0 = split < 0 ? lower + "0" : lower.Substring(0, split) + "0" + lower.Substring(split);
            return PlayGesture(anim0, lower);
        }

        bool PlayGesture(string clip, string fallback = null)
        {
            var played = _anim.PlayOnce(true, clip, fallback);
            if (played.Name == null) return false;
            LastAction = played.Name;
            _actionUntil = Time.time + Mathf.Clamp(played.Length, 0.2f, 8f);
            State = "action";
            return true;
        }

        /// <summary>Hit reaction (3DA weff wound).</summary>
        public void PlayWound()
        {
            LastWound = Time.time;
            if (IsSelf) Audio.VcoAudio.Ensure().NoteCombat();
            TryGetComponent<OffhandArm>(out var arm);
            if (_anim == null || _dying || _corpse || Time.time < _actionUntil || arm && arm.Strikes || OnTheWay(GameClient.Now)) return;
            // ActGroup 304 "wound" of the entity's action set (wound1 with an axe, wound5 with a pistol ...), then the plain one
            if (arm) arm.Flinch();
            var played = _anim.PlayOnce(ActGroup.ClipForCode("304", BareHands(State) ? 0 : CarrySet), "wound0", "injured0");
            if (played.Name == null) return;
            LastAction = played.Name;
            _woundedOnce = _anim.Once;
            _woundedAnim = _anim; // a figure rebuilt with other weapons counts from the start: its first blow is no wound
            _actionUntil = Time.time + Mathf.Clamp(played.Length, 0.2f, 2f);
            State = "action";
        }

        /// <summary>The server removed this entity. Returns true when it stays a while (the caller should then not destroy it):
        /// a corpse keeps its lying pose and dissolves (<see cref="CorpseFadeSeconds"/>); a recently wounded creature or player
        /// removed without a corpse plays its fall first; a ship that is going down sinks.</summary>
        public bool Despawn()
        {
            if (_dying) return true;
            if (_ship != null)
            {
                if (!_ship.Sinking) return false;
                _dying = true;
                Destroy(gameObject, 6f);
                return true;
            }
            if (_anim == null) return false;
            if (CombatFx.Instance != null) CombatFx.Instance.SkillHits.Release(this);
            float delay = 0f;
            if (!_corpse)
            {
                if (Time.time - LastWound > 3f) return false;
                int set = PreviewSet;
                var played = _anim.PlayOnce(ActGroup.ClipForCode("403", set), "die0", ActGroup.ClipForCode("101", set), "death0");
                if (played.Name == null) return false;
                LastAction = played.Name;
                delay = Mathf.Clamp(played.Length, 0.5f, 4f) + 1f;
            }
            else if (_corpsePose == 1) delay = Mathf.Max(0f, _corpseLieAt - Time.time) + 0.5f;
            _dying = true;
            State = "fading";
            if (_collider) _collider.enabled = false;
            _fadeStart = Time.time + delay;
            _fadeRenderers = GetComponentsInChildren<Renderer>(true);
            _fadeShadow = GetComponentInChildren<BlobShadow>(true);
            Destroy(gameObject, delay + CorpseFadeSeconds + 0.1f);
            return true;
        }

        // ---- corpses ---------------------------------------------------------------------------------------------------
        // A land monster the server keeps as a corpse (Dead = 1, HP 0, for its corpse time; vco-server-emulator
        // World.ShowCorpse): it falls once (ActGroup code 403: die0 - in every .ani of the install die0 is the fall, e.g.
        // crab.ani 105-209 with the death cry "t, 139, s_head", goat.ani 265-332) and then holds the lying frame (code 101:
        // death0, a one-frame clip at the fall's last frame: crab 209, goat 332). The server's 0x11 action 4 (101) and
        // its later 0x2a placement action 91 (403) only start / keep that pose. A corpse is not picked (no attack cursor, no
        // hover name plate, clicks reach the ground below); one already lying when it came into view (a player arriving after
        // the kill) lies at once. Its removal dissolves it instead of popping it out (corpse "fade", stopwatch research).

        /// <summary>Seconds a removed corpse takes to dissolve [estimate: the research videos show the corpse fading out].</summary>
        public const float CorpseFadeSeconds = 1.5f;
        static readonly int DissolveId = Shader.PropertyToID("_VcoDissolve");
        bool _corpse, _corpseFresh;
        int _corpsePose; // 0 not posed yet, 1 falling, 2 lying
        float _corpseLieAt;
        float _fadeStart = -1f;
        Renderer[] _fadeRenderers;
        BlobShadow _fadeShadow;

        /// <summary>A land entity with Dead set: drawn lying, not pickable.</summary>
        public bool IsCorpse => _corpse;

        void CorpseTick(bool deathNow)
        {
            bool dead = Entity != null && !IsShip && Entity.Int("Dead") != 0;
            // he falls when the blow that felled him arrives, not when it is begun
            if (dead && !_corpse && CombatFx.Instance != null && CombatFx.Instance.SkillHits.Awaits(this)) return;
            if (dead != _corpse)
            {
                _corpse = dead;
                _corpsePose = 0;
                if (_collider && _ship == null) _collider.enabled = !dead;
                // a death seen live falls first; an entity that was already dead when it spawned lies at once
                _corpseFresh = dead && (deathNow || Time.time - _spawnedAt > 0.5f);
                if (!dead) { State = ""; _actionUntil = 0f; }
            }
            if (!_corpse || _anim == null) return;
            int set = PreviewSet;
            if (_corpsePose == 0)
            {
                if (_corpseFresh)
                {
                    _corpseFresh = false;
                    var played = _anim.PlayOnce(ActGroup.ClipForCode("403", set), "die0", ActGroup.ClipForCode("101", set), "death0");
                    if (played.Name != null)
                    {
                        _corpsePose = 1;
                        LastAction = played.Name;
                        State = "dying";
                        _corpseLieAt = Time.time + Mathf.Clamp(played.Length, 0.2f, 6f);
                        return;
                    }
                }
                Lie(set);
            }
            else if (_corpsePose == 1 && Time.time >= _corpseLieAt) Lie(set);
        }

        void Lie(int set)
        {
            string held = _anim.Hold(ActGroup.ClipForCode("101", set), "death0") ?? _anim.Hold(ActGroup.ClipForCode("403", set), "die0");
            _corpsePose = 2;
            State = "corpse";
            if (held != null) LastAction = held;
        }

        void FadeTick()
        {
            if (_fadeStart < 0f || _fadeRenderers == null) return;
            float k = Mathf.Clamp01((Time.time - _fadeStart) / CorpseFadeSeconds);
            if (_corpsePose == 1 && _anim != null && Time.time >= _corpseLieAt) Lie(PreviewSet);
            if (k <= 0f) return;
            var shadow = _fadeShadow != null ? _fadeShadow.GetComponent<Renderer>() : null;
            foreach (var r in _fadeRenderers)
            {
                if (r != null && r != shadow) Dissolve(r, k);
            }
            if (_fadeShadow != null) _fadeShadow.Fade = 1f - k;
        }

        void Animate()
        {
            if (_anim == null || _corpse) return;
            double now = GameClient.Now;
            bool moving = OnTheWay(now);
            if (_idle != null && State != "stand") _idle.Stop();
            // a pet strikes where it is, even when it is drawn half a step behind
            if (_glide != null && State == "action" && Time.time < _actionUntil) return;
            // a routed walk arrives leg by leg (the server sends the next leg as one ends): keep the run / walk clip over the
            // few milliseconds between two legs instead of blending into the standing clip and out again at every corner
            // (Soldier96 rc8 MOVE-01); a real stop shows LegGapGrace later
            // Swift Stride's faster, longer run (SwiftGait) holds only while he runs: anything else (a stop, an action, a wound,
            // a fall, swimming) plays at its own rate, also where this returns early below (StrikeTimes divides by Speed)
            if (_swiftGait && !(State == "run" && (moving || now - _movingAt < LegGapGrace))) EndSwiftGait();
            if (moving) _movingAt = now;
            else if ((State == "run" || State == "walk") && now - _movingAt < (_idle != null ? ChaseGapGrace : LegGapGrace)) return;
            if (State == "action" && Time.time < _actionUntil && !moving) return;
            string state;
            // a held state of the placement (0x2a action): 105 "sitting" after the 401 sitdown of AskSit (the server holds
            // the seated pose that way; without it the player stood up again once sitdown had played)
            if (!moving && !IsShip && ActGroup.Code(Entity.Action) == "105") state = "sit";
            else if (!moving && InConversation) state = "talk";
            else if (!moving) state = "stand";
            else if (_glide != null) state = _glide.Running ? "run" : "walk";
            else if (Entity.Action == 12) state = "walk";
            else if (Entity.Action == 14 || Entity.Speed > 3f) state = "run";
            else state = "walk";
            float hop = 0f;
            // a walking town guard (patrol): the walk clip at his real pace, as the townsfolk's (TownLife.Gait), so the stride
            // matches the ground instead of the clip's own quicker march (owner rc10: patrols looked to walk at ~2 m/s)
            if (Entity.IsCityGuard)
                _anim.Speed = state == "walk" ? Mathf.Clamp(Entity.Speed / Town.TownLife.WalkClipSpeed, 0.6f, 1.3f) : 1f;
            else if (Entity.Category == EntityCategory.Self || Entity.Category == EntityCategory.Player)
            {
                // Swift Stride (Game/SwiftStride.cs), also as others see it: past the base run the run clip plays faster and
                // steps further (SwiftGait); back to the clip as drawn otherwise
                var (rate, reach) = SwiftGait(state, Entity.Speed);
                if (rate != 1f || reach != 1f || _swiftGait)
                {
                    _anim.Speed = rate;
                    _anim.Reach = reach;
                    _swiftGait = rate != 1f || reach != 1f;
                }
            }
            else if (moving && state == State && _idle != null)
            {
                // the paws stay on the ground: a creature's walk and run go as fast as it does
                _anim.Stride(DrawnSpeed);
                if (_glide != null || (state == "walk" && StrollsInSuburb)) hop = _anim.HopLead(DrawnSpeed);
            }
            // a hopping frog sits still on the ground and covers its way in the air; the place the server knows stays the even one
            if (_hop != hop)
            {
                _hop = Mathf.MoveTowards(_hop, hop, 3f * Time.deltaTime);
                if (_model) _model.transform.localPosition = new Vector3(0f, 0f, _hop);
            }
            // 0.70 drives standing / walking / running through ActGroup.ini like every other action: the code (104 / 109 /
            // 111) names a clip in the section of the ActionSet the server sends for the weapon in hand ([5] standing5 /
            // walking5 / running5 with a pistol, [6] ... with a long gun, [4] with a sword); set 0 keeps the plain clips.
            // a smoker has no weapon in his hands and stands without its stance
            bool smokes = PlayerSmoke.Wanted(Entity) && (state == "stand" || state == "sit");
            if (smokes) PlayerSmoke.Ensure(this);
            // The new school may arrive before its replacement model. Keep
            // the old pair in its own stance until it starts to go away.
            bool awaitingBack = BodyData?.Second != null && (Entity.Int(WeaponsAway.Property) & 2) != 0;
            int set = IsShip || smokes || BareHands(state) ? 0 : awaitingBack ? _locomotionSet : CarrySet;
            bool atEase = set == 5 && BodyData?.Second is { Blade: false } && !Fights;
            string ready = state == "stand" && !smokes && Fights ? ReadyClip(set) : null;
            if (state == State && set == _locomotionSet && (state != "stand" || atEase == _atEase && ready != null == _ready))
            {
                if (state == "talk" && _talkIndex >= 0 && _anim.CurrentStopped) NextTalkClip(set);
                else if (state == "stand") _idle?.Stand(set, LastWound);
                return;
            }
            bool sameStep = state == State && (state == "run" || state == "walk") &&
                _sheathed && _sheathed.Has;
            bool changeGuard = state == "stand" && State == state && BodyData?.Second != null &&
                ((_locomotionSet == 5 && set == 0) || (_locomotionSet == 0 && set == 5) || atEase != _atEase);
            State = state;
            _locomotionSet = set;
            _atEase = atEase;
            _ready = ready != null;
            switch (state)
            {
                // sea creatures (0.70 turtle 3300006, plesiosaur 3300007, whale 3300010, fish 3300013 / 3300014, 3300065)
                // have no running0 / walking0: they move with swimming0, which they stood still in before
                case "run": _anim.Play(true, Locomotion("111", set, "running0", "walking0", "swimming0", "standing0")); break;
                case "walk": _anim.Play(true, Locomotion("109", set, "walking0", "running0", "swimming0", "standing0")); break;
                case "sit": _anim.Play(true, Locomotion("105", set, "sitting0", "standing0")); break;
                case "talk": _talkIndex = 0; NextTalkClip(set); break;
                default:
                    if (set == HandAxe.Set && BodyData?.Second != null) _anim.Play(true, OtherSide.GuardClip(8));
                    else if (ready != null) _anim.Play(true, ready);
                    else if (atEase) PlayStanding(_anim, 0);
                    else if (set == 5 && BodyData?.Second != null) _anim.Play(true, OtherSide.GuardClip(set));
                    else PlayStanding(_anim, set);
                    break;
            }
            if (sameStep) _anim.MatchStep();
            if (changeGuard) _anim.StepToGuard();
        }

        bool _swiftGait;

        SheathedWeapon _sheathed;
        /// <summary>His weapons are put away (WeaponsAway), or for the time he sits or talks: the clips of set 0, not the weapon's stance.</summary>
        bool BareHands(string state) => _sheathed && _sheathed.Has && (_sheathed.Away || state is "sit" or "talk");

        void EndSwiftGait()
        {
            _anim.Speed = 1f;
            _anim.Reach = 1f;
            _swiftGait = false;
        }

        /// <summary>The base run the 0.70 run clips are played at as drawn (server WorldSettings.RunSpeed).</summary>
        const float BaseRun = 4f;

        /// <summary>
        /// Run clip rate and stride reach for a player running at this speed. Measured with StrideSpeed.Measure on the 0.70
        /// mainman / mainwoman rigs: the run clips keep their feet at 2.8 m/s (man) and 3.5 m/s (woman), 4.2 m/s with the long
        /// gun sets 9 and 11, so at the base 4 m/s the feet already cover only 71 % / 89 % of the ground. At 8 m/s the clip plays
        /// at most 1.5 times as fast (faster looks hurried) and the stride makes up the rest of the doubling (x 1.33): the feet
        /// cover the same share as in the normal run, with no new animation.
        /// </summary>
        public static (float Rate, float Reach) SwiftGait(string state, float speed)
        {
            if (state != "run" || speed <= BaseRun * 1.05f) return (1f, 1f);
            float f = speed / BaseRun;
            float rate = Mathf.Min(1.5f, f);
            return (rate, Mathf.Min(1.35f, f / rate));
        }

        // Most 0.70 townspeople have talking0 and six variations. Children and
        // some specialist rigs only have the base take. Never borrow another rig's clips.
        void NextTalkClip(int set)
        {
            string[] codes = IsSelf ? SelfTalkCodes : TalkCodes;
            for (int i = 0; i < codes.Length; i++)
            {
                string code = codes[_talkIndex % codes.Length];
                _talkIndex = (_talkIndex + 1) % codes.Length;
                string clip = ActGroup.ClipForCode(code, set);
                if (set != 0 && (clip == null || !_anim.HasClip(clip))) clip = ActGroup.ClipForCode(code, 0);
                if (clip == null || !_anim.HasClip(clip)) continue;
                _anim.PlayOnce(clip);
                return;
            }
            _talkIndex = -1;
            PlayStanding(_anim, set);
        }

        int _locomotionSet;
        /// <summary>Clock time the entity was last moving (MOVE-01).</summary>
        double _movingAt = double.MinValue;
        /// <summary>Seconds a stopped walker keeps its locomotion clip, waiting for a route's next leg.</summary>
        const double LegGapGrace = 0.12;
        /// <summary>The same for a creature in pursuit: the server sends its legs of 0.95 s once a second, some a little late.</summary>
        const double ChaseGapGrace = 0.3;

        // Both views use the original ActGroup idle for the current weapon or gathering tool.
        internal static void PlayStanding(ActorAnimator animator, int set)
            => animator.Play(true, set != 0
                // the NPC rigs (man.ani / woman.ani) have no standingN: their weapon stance is waitN (wait6 the long gun of the
                // city guards, server CityGuards), next to their attackN_1-6
                ? Locomotion("104", set, "wait" + set, "standing0", "wait0", "stand0")
                : Locomotion("104", set, "standing0", "wait0", "stand0"));

        /// <summary>The ActGroup clip of a locomotion code in this action set first (when the set is not 0), then the set 0
        /// names, so models without the set's clips (creatures, NPC rigs) keep their plain ones.</summary>
        static string[] Locomotion(string code, int set, params string[] plain)
        {
            string clip = set != 0 ? ActGroup.ClipForCode(code, set) : null;
            if (clip == null) return plain;
            var names = new string[plain.Length + 1];
            names[0] = clip;
            plain.CopyTo(names, 1);
            return names;
        }

        /// <summary>A suburb monster on an idle leg (server World.Wander): its stride follows the ground and it turns at a walk.</summary>
        bool StrollsInSuburb
        {
            get
            {
                if (IsSelf || IsShip || Entity.Action != 12 || Entity.IsCityGuard) return false;
                if (Entity.Category != EntityCategory.Monster && (Entity.Id < 100_000 || Entity.Id >= 890_000)) return false;
                int scene = OpenVCO.Net.NetSession.Instance?.Client?.World.SceneId ?? 0;
                return scene % 1000 == 999 && scene < 1_500_000; // as CombatRuleSet.SuburbWalker
            }
        }

        float _hop;

        /// <summary>Degrees per second a strolling suburb monster turns: about half a second for a turn back.</summary>
        const float StrollTurn = 360f;

        /// <summary>Normal of the walk surface under the entity.</summary>
        Vector3 _slope = Vector3.up;

        void Place(bool snap)
        {
            double now = GameClient.Now;
            var (x, z) = Entity.PositionAt(now);
            if (IsPet) Glide(ref x, ref z, snap);
            var target = new Vector3(x, _y, z);
            bool ship = IsShip;
            if (BattlefieldDoor(ModelOf(Entity))) target.y = OceanWaves.Height(x, z);
            else if (ship || Floats) target.y = OceanWaves.SeaLevel;
            // A baked trunk can stand outside the walk patch. Trust its model-space
            // foot even if the departing scene's ground is still present this frame.
            else if (IsTrunkMarker || (Entity.Kind == ObjectKind.Door && ModelOf(Entity) == WorldMapCityBeacon) || ItemModels.ItemModelLibrary.OnWall(ModelOf(Entity))) target.y = Entity.Y;
            else
            {
                // Ground the entity on the walk patch below (the original client does this client-side).
                int n = Physics.RaycastNonAlloc(new Vector3(x, _y + 50f, z), Vector3.down, Hits, 200f);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                    if (Hits[i].distance < best && Hits[i].collider.GetComponent<WalkSurface>() != null) { best = Hits[i].distance; target.y = Hits[i].point.y; _slope = Hits[i].normal; }
                if (best == float.MaxValue)
                {
                    // nothing within 50 m above the server height (monsters in the suburbs come with Y 3.4 on ground 60+ m
                    // up and were drawn underground, out of reach of the cursor): take the top walk surface instead
                    n = Physics.RaycastNonAlloc(new Vector3(x, 2000f, z), Vector3.down, Hits, 4000f);
                    for (int i = 0; i < n; i++)
                        if (Hits[i].distance < best && Hits[i].collider.GetComponent<WalkSurface>() != null) { best = Hits[i].distance; target.y = Hits[i].point.y; _slope = Hits[i].normal; }
                }
            }
            _y = target.y;
            if (ship && SmoothShip(ref target, snap, now)) { transform.position = target + Separation(target); return; }
            transform.position = target;

            // Facing: towards the destination while moving; the server heading when a new standing placement arrives.
            if (_glide != null && _glide.Moving) _yaw = Mathf.Atan2(_glide.DirX, _glide.DirZ) * Mathf.Rad2Deg;
            else if (Entity.IsMoving(now))
            {
                float dx = Entity.DestX - x, dz = Entity.DestZ - z;
                if (dx * dx + dz * dz > 1e-4f) _yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            }
            else if (Entity.MoveCount != _lastMoveCount && Entity.MoveCount > 0 && Entity.Speed <= 0)
                _yaw = HeadingToYaw(Entity.Heading);
            _lastMoveCount = Entity.MoveCount;
            // Keep the placement heading intact so closing the menu turns the speaker back.
            float facing = _yaw;
            if (InConversation && !OnTheWay(now))
            {
                var (lx, lz) = Listener.PositionAt(now);
                float dx = lx - x, dz = lz - z;
                if (dx * dx + dz * dz > 1e-4f) facing = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            }
            var want = Quaternion.Euler(0, facing, 0);
            // an article lies along the slope; level, one side of a chest would hang in the air
            if (Entity.Kind == ObjectKind.Goods) want = GroundItemLook.Tilt(_slope) * want;
            float turn = ship ? 40f : InConversation && !IsSelf ? 210f : _glide != null || (Entity.IsMoving(now) && StrollsInSuburb) ? StrollTurn : 720f;
            transform.rotation = snap ? want : Quaternion.RotateTowards(transform.rotation, want, turn * Time.deltaTime);
        }

        // ---- ship motion ---------------------------------------------------------------------------------------------
        // Guns, rams and collisions count from the server's place; the drawn ship follows it (ShipMotion), at most
        // MaxTrackDeviation off. World-map ships stand on the server's place and only their bow comes round softly.
        readonly ShipMotion _motion = new ShipMotion();
        Vector3 _lastServer;
        /// <summary>Largest distance the drawn hull may run off the server track (m), below the server's sea clearance.</summary>
        public const float MaxTrackDeviation = OpenVCO.Client.World.ShipHelm.MaxDeviation;
        /// <summary>Drawn heel (degrees, Unity roll) of the ship (QA).</summary>
        public float ShipHeel => _motion.Heel;
        public ShipMotion ShipMotionState => _motion;

        readonly SailRoll _sails = new SailRoll();

        bool SmoothShip(ref Vector3 target, bool snap, double now)
        {
            const float snapDistance = 70f; // a jump (teleport, scene placement) is not sailed
            var server = target;
            var jump = server - _lastServer; jump.y = 0;
            _lastServer = server;
            snap |= jump.magnitude > snapDistance;
            bool worldMap = Entity.Kind == ObjectKind.OceanSelf || Entity.Kind == ObjectKind.OceanPlayer || Entity.Kind == ObjectKind.OceanNpc;
            if (worldMap || Entity.Track == null)
            {
                bool moving = Entity.IsMoving(now);
                float yaw = HeadingToYaw(Entity.Heading);
                float dx = Entity.DestX - server.x, dz = Entity.DestZ - server.z;
                if (moving && dx * dx + dz * dz > 1e-8f) yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                _motion.Chart(server, yaw, moving ? Entity.Speed : 0f, snap, now);
            }
            else
            {
                if (_ship != null && _ship.Model != null) _motion.SetLength(_ship.Model.Length);
                _motion.Sail(Entity.Track, server.y, snap, now);
            }
            _lastMoveCount = Entity.MoveCount;
            _yaw = _motion.Yaw;
            target = _motion.Position;
            transform.rotation = Quaternion.Euler(0, _motion.Yaw, 0);
            if (_ship != null)
            {
                _ship.HeelDegrees = _motion.Heel;
                // sails set under way or with orders to sail, furled at rest; a sinking ship's stay as they are
                if (!_ship.Sinking) _ship.Furl = _sails.Step(Entity.Int("AutoDrive") > 0 || Entity.IsMoving(now), Time.deltaTime);
            }
            return true;
        }

        // ---- hull separation -------------------------------------------------------------------------------------------
        // The server treats ships as points: a boarding or ramming NPC sails onto the captain's own position and the two
        // hulls were drawn through each other. Other ships are drawn pushed out of the own hull (visual only, eased), so they
        // lie alongside: the push is at most the overlap and fades out once the server positions part.
        Vector3 _sep;
        public static EntityView SelfShip;

        /// <summary>Ships on screen (own and others) for the pairwise hull separation.</summary>
        static readonly List<EntityView> Ships = new List<EntityView>();

        Vector3 Separation(Vector3 at)
        {
            if (!Ships.Contains(this)) Ships.Add(this);
            if (IsSelf) { SelfShip = this; return Vector3.zero; }
            var want = Vector3.zero;
            if (_ship != null && OceanModel(Entity) == 0)
            {
                // NPC ships that the server parks on the same spot (patrols, a pirate group spawned together; audit 74.8)
                // are pushed apart too: each of a pair moves half the overlap, the own ship never moves and pushes fully
                for (int i = Ships.Count - 1; i >= 0; i--)
                {
                    var o = Ships[i];
                    if (o == null || !o.isActiveAndEnabled) { Ships.RemoveAt(i); continue; }
                    if (o == this || o._ship == null || OceanModel(o.Entity) != 0) continue;
                    var d = at - o.transform.position; d.y = 0;
                    if (d.sqrMagnitude > 900f) continue;
                    float beams = ((o._ship.Model != null ? o._ship.Model.Beam : 4f) + (_ship.Model != null ? _ship.Model.Beam : 4f)) * 0.6f;
                    float lengths = ((o._ship.Model != null ? o._ship.Model.Length : 10f) + (_ship.Model != null ? _ship.Model.Length : 10f)) * 0.45f;
                    // keep them a beam apart abeam, half the lengths apart ahead/astern
                    var local = o.transform.InverseTransformDirection(d);
                    float across = Mathf.Abs(local.x), along = Mathf.Abs(local.z);
                    if (across >= beams || along >= lengths) continue;
                    float side = local.x >= 0 ? 1f : -1f;
                    if (across < 0.01f) side = Entity.Id > o.Entity.Id ? 1f : -1f;
                    float share = o.IsSelf ? 1f : 0.5f;
                    want += o.transform.right * (side * (beams - across) * share);
                }
            }
            _sep = Vector3.Lerp(_sep, want, 1f - Mathf.Exp(-Time.deltaTime * 3f));
            return _sep;
        }

        /// <summary>Names are drawn by the UI layer (OpenVCO.UI.WorldLabels); this IMGUI fallback only runs with the F12 dev GUI.</summary>
        void OnGUI()
        {
            if (!Game.GameFlow.DevGui) return;
            var cam = Camera.main;
            if (cam == null || string.IsNullOrEmpty(Entity.Name)) return;
            var sp = cam.WorldToScreenPoint(transform.position + Vector3.up * _labelHeight);
            if (sp.z < 0 || sp.z > (_ship != null ? 400 : 60)) return;
            var size = GUI.skin.label.CalcSize(new GUIContent(Entity.Name));
            GUI.Label(new Rect(sp.x - size.x / 2, Screen.height - sp.y - size.y, size.x, size.y), Entity.Name);
        }
    }
}
