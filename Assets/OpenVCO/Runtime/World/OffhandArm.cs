using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Audio;
using OpenVCO.ItemModels;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The off hand (server cell OffHandSlot) borrows the body for stationary strikes and skills.
    /// Otherwise the main weapon controls the stance and the left arm (bones 22-25) is laid over it with the
    /// pistol in the fist: low while he stands, runs and strikes, the shot, cocking it again, a flinch, drawing and putting away.
    /// Its movements are our own (StreamingAssets/OpenVCO/offhand_pistol.man.json and .woman.json, one for each of the two player
    /// skeletons); of the Shooting skills it does the arm of 0.70's own clip (skill5_n), mirrored from the player's files.
    /// The pistol hangs on s_weapon2 as it is (ActorFactory, section "OffHand"). A server blow with the off hand is told by
    /// the property <see cref="Blow"/>, a counter that changes right before the action (EntityView.PlayAction).
    /// Rotations are those of the bones as the .an files have them: the figure's root is drawn mirrored.
    /// A second blade (offhand_blade.*.json) works the same way with a cut or a thrust. With offhand_belt.*.json the weapon hangs
    /// at the belt, a blade in its sheath, while his weapons are put away (the Z key, WeaponsAway).
    /// Without that file it stays in the fist. What a movement file lacks (walk, run, reload) is simply not shown.
    /// </summary>
    [DefaultExecutionOrder(160)] // after the clips (ActorAnimator), the seats (TownLifeLate) and the pipe (PlayerSmoke), before a character pack copies the pose
    public sealed class OffhandArm : MonoBehaviour
    {
        /// <summary>The section of the weapon's part, and the look property <see cref="Paired"/> gives it.</summary>
        public const string Slot = "OffHand";
        /// <summary>Server property: one more with every blow or skill of the off hand, sent before its action.</summary>
        public const string Blow = "OffHandBlow";
        /// <summary>The section of the empty sheath, and the bone the belt goes with.</summary>
        public const string Sheath = "OffHandSheath";
        public const int BeltBone = 3, PistolStance = 5;
        const int Chest = 14, RightThigh = 4, LeftThigh = 8;

        /// <summary>What the off hand holds: which movements it takes and where it hangs.</summary>
        public sealed class Weapon
        {
            /// <summary>5 a pistol, 4 a sword's blade, 2 a falchion's, 8 an axe.</summary>
            public int Stance = PistolStance;
            /// <summary>A blade that cuts (hanger, sabre); the others thrust.</summary>
            public bool Cuts;
            public bool PairedBlades;
            /// <summary>The wearer's outfit: how far its cloth stands off the belt.</summary>
            public int Outfit;
            /// <summary>Degrees blade and sheath are turned about their own length at the belt, so that a broad guard lies on the
            /// cloth and not in it ("beltTurn" of the blade's own file; most have none).</summary>
            public float BeltTurn;
            public bool Blade => Stance != PistolStance;

            public static Weapon Of(JsonValue json)
            {
                string move = json["move"].Text("");
                return new Weapon { Stance = OtherSide.OffhandStance(json["stance"].Int(), move),
                    Cuts = move == "cut", BeltTurn = json["beltTurn"].Float() };
            }
        }

        const int First = 22, Hand = 24, SwordFirst = 17, Bones = 4;
        const float Turn = 75f; // degrees the arm may turn off its movement to point at the target
        const float Patience = .35f; // seconds a shot waits for the end of a sword blow
        const string DrawClip = "draw", AwayClip = "put_away", FlinchClip = "flinch", WalkClip = "walk", RunClip = "run";
        string RestClip => _weapon.Blade ? "guard_low" : "pistol_low";
        /// <summary>The blow of this weapon.</summary>
        string BlowClip => !_weapon.Blade ? "shot" : _weapon.Cuts ? "cut" : "thrust";
        /// <summary>What follows a blow: a pistol is loaded again.</summary>
        string AfterClip => _weapon.Blade ? RestClip : _clips.ContainsKey("reload") ? "reload" : "recock";
        static readonly string[] Needed = { DrawClip, AwayClip, FlinchClip }, NeededBlade = { "guard_low", "cut", "thrust" }, NeededPistol = { "pistol_low", "shot", "recock" };

        /// <summary>The look with the second weapon in its own slot: a player's figure (the two player models) in a one-handed
        /// stance (2 falchion, 4 sword, 5 pistol, 8 axe) with something in both hands. Tools and two-handed weapons have other stances.</summary>
        public static IReadOnlyDictionary<string, int> Paired(int modelId, IReadOnlyDictionary<string, int> look)
        {
            if (modelId != 3001001 && modelId != 3001002) return look;
            if (!look.TryGetValue("LeftHand", out int left) || left <= 0 || !look.TryGetValue("RightHand", out int right) || right <= 0
                || !look.TryGetValue("ActionSet", out int set) || set is not (2 or 4 or 5 or HandAxe.Set)) return look;
            var own = new Dictionary<string, int>();
            foreach (var p in look) own[p.Key] = p.Value;
            own["LeftHand"] = 0;
            own[Slot] = left;
            return own;
        }

        internal sealed class Clip
        {
            public string Name;
            public Quaternion[][] Frames; // frame, then bones 22-25
            public Quaternion[] Collar; // the collar bone's, only where it moves: drawing and putting away
            public Vector3? Reach; // the grip in the hand bone's space, for ArmReach
            public float Fps, FadeIn, FadeOut;
            public bool Loop, Hold;
            public bool Stride; // one loop is one stride: in step with the body's own walk or run
            public int BeltFrom = -1, BeltTo = -1; // turns between lying at the belt and lying in the hand
            public int Hit = -1; // a blade strikes
            public int Shot = -1, AimFrom = -1, AimTo = -1;
            public int Cock = -1; // the hammer is drawn
            public VolleyAim Volley;
            public int Grip = -1; // draw: in the fist from here; put_away: out of it
            public List<(float At, Formats.Animation.AnimationEvent Event)> Events; // of a 0.70 clip, seconds
            public OtherSide Body; // the whole figure strikes, not the arm alone
            public float[] Contacts;
            public float SkillLength;
            public float Length => Contacts != null ? SkillLength : Body != null ? LeftBlow.Length(Body) - LeftBlow.Out : Frames.Length / Fps; // arm and body let go together
            public bool Fires => Shot >= 0 || Hit >= 0 || Events != null;

            /// <summary>The same movement of the other arm: the skeleton's arms are mirror images, bone by bone.</summary>
            public Clip OtherArm()
            {
                var other = (Clip)MemberwiseClone();
                Quaternion Mirrored(Quaternion q) => new Quaternion(-q.x, q.y, -q.z, q.w);
                other.Frames = Array.ConvertAll(Frames, f => Array.ConvertAll(f, Mirrored));
                if (Collar != null) other.Collar = Array.ConvertAll(Collar, Mirrored);
                if (Reach is Vector3 p) other.Reach = new Vector3(p.x, -p.y, p.z);
                return other;
            }
        }

        EntityView _view;
        ActorAnimator _doll; // a preview without an entity
        ActorFactory.ActorData _data;
        float _leftReach, _rightReach;
        float _drawElapsed, _pull;
        bool _movingDraw, _standingDraw;
        float _beltStride, _settlingFrame;
        readonly SwordGuard _guard = new SwordGuard();
        readonly System.Numerics.Vector3[] _points = new System.Numerics.Vector3[OtherSide.Bones];
        ActorFactory.PartData _primary, _secondary;
        bool _woman, _modern;
        ActorAnimator _for;
        Dictionary<string, Clip> _clips;
        Vector3 _barrel;
        Weapon _weapon = new Weapon();
        Place _belt; // the first test place, as long as the wear_left file has none for this weapon
        WornPlace _worn; // the right hip, blade and pistol alike
        bool Hangs => _belt != null || _worn != null; // else it is never put away
        SkinnedMeshRenderer _item, _sheath;
        Transform[] _handBones;
        Transform _itemHolder, _sheathHolder;
        bool _held = true;
        Clip _now;
        string _asked;
        float _time, _weight, _mix, _mixTime, _askedAt, _turned;
        int _fired;
        bool _inHand;
        readonly Quaternion[] _pose = new Quaternion[Bones], _from = new Quaternion[Bones];

        /// <summary>After every new model of an entity: gives it the arm when it has a second weapon, else takes the arm away.
        /// Put on in front of our eyes (<paramref name="live"/>), the weapon is drawn; whoever comes into view holds it already.</summary>
        public static void Follow(EntityView view, ActorAnimator animator, bool live)
        {
            view.TryGetComponent<OffhandArm>(out var arm);
            if (!animator || !animator.OffHandItem) { if (arm) { arm._inHand = false; arm.enabled = false; } return; }
            if (!arm) { arm = view.gameObject.AddComponent<OffhandArm>(); arm._inHand = !live; }
            else if (!arm.enabled) arm._inHand = !live;
            arm._view = view; arm._data = view.BodyData; arm._for = null;
            arm.enabled = true;
        }

        /// <summary>The same arm at rest for a preview (paper doll).</summary>
        public static void Rest(GameObject model, ActorFactory.ActorData data)
        {
            if (!model.TryGetComponent<ActorAnimator>(out var animator) || !animator.OffHandItem) return;
            var arm = model.AddComponent<OffhandArm>();
            arm._doll = animator; arm._data = data; arm._inHand = true; arm._weight = 1f;
        }

        /// <summary>The arm is there and has its movements.</summary>
        public bool Ready => enabled && _clips != null && _for;

        /// <summary>The action set whose clips a skill of this weapon has.</summary>
        public int Stance => _weapon.Stance;

        /// <summary>A blow (null) or the arm of a 0.70 clip of the weapon's stance (skill5_1 ...). Returns when it strikes, in seconds.</summary>
        public float[] Strike(string clip)
        {
            string name = string.IsNullOrEmpty(clip) ? Whole() ?? Known(null) : Known(clip);
            _asked = name; _askedAt = Time.time;
            if (_clips[name].Contacts != null) return _clips[name].Contacts;
            var times = new List<float>();
            if (_clips[name].Events != null) { foreach (var e in _clips[name].Events) if (Gunfire(e.Event)) times.Add(e.At); }
            else if (_clips[name].Shot >= 0) times.Add(_clips[name].Shot / _clips[name].Fps);
            var strikes = _clips[name].Body != null ? _clips[name] : _clips[BlowClip];
            if (_weapon.Blade) { times.Clear(); times.Add(strikes.Hit / strikes.Fps); }
            // An attack takes the weapon immediately, even halfway through a belt stroke.
            return times.ToArray();
        }

        /// <summary>The movement of the last <see cref="Strike"/>, as <see cref="Performs"/> knows it.</summary>
        internal string Asked => _asked;

        /// <summary>QA: only the arm strikes, as before, to compare.</summary>
        public static bool ArmOnly;
        readonly LeftBlow _body = new LeftBlow();
        int _blow;

        /// <summary>The body strikes with the left hand now: a scratch does not break it off, as with a blow of the right.</summary>
        internal bool Strikes => enabled && _body.On;
        internal bool Stowed => !Ready || !_inHand && Changing == null && _weight <= 0f;

        /// <summary>A blow of this blade is on: only then does it draw a trail (BladeTrails), as the right one does in its own blows. It
        /// ends when the body lets go or the next clip starts, though the arm is still on its way back.</summary>
        internal bool Swings => enabled && _inHand && _weapon.Blade && _weight > 0f && _for &&
            (_for.Together || _now != null && _now.Fires && _for.Once == _onceThen && (_now.Body == null && _skillMotion == null || _body.On));

        int _form = -1;
        List<(float At, Formats.Animation.AnimationEvent Event)> _joint; // the second blade's sounds in a joint strike, clip frames
        int _jointFired;
        bool _sameSchool;
        /// <summary>The joint strike that was struck last (OtherSide.JointForms).</summary>
        internal int JointForm => _form;

        /// <summary>Both weapons in this blow. Without a <paramref name="form"/> another one than the last time.</summary>
        internal bool JoinHands(int main, int form = -1)
        {
            if (!Ready || _primary == null || _secondary == null || main is not (2 or 4 or 5 or 8)) return false;
            var axis = _barrel;
            if (main == 5 && _weapon.Blade)
            {
                var a = Load("offhand_pistol." + Sex(_for, _data) + ".json", Modern(_data))["aim"]["axis"];
                axis = new Vector3(a[0].Float(), a[1].Float(), a[2].Float()).normalized;
            }
            if (form < 0) form = PairGuard.Next(_form, OtherSide.JointForms, UnityEngine.Random.value);
            if (!_for.JoinHands(main, Stance, LeftBlow.N(axis), form)) return false;
            _form = form;
            _sameSchool = main == Stance;
            _joint = _weapon.Blade ? OtherSide.SecondSounds(_for.EventsOf("attack" + Stance + "_1"), _for.EventsOf(_for.CurrentClip), _for.SecondContact) : null;
            _jointFired = 0;
            _asked = null;
            _body.Stop();
            Begin(RestClip);
            return true;
        }
        int _onceThen; // ActorAnimator.Once as the movement began

        /// <summary>The next plain blow with the whole body, from the player's own clips: at least two by turns. Null when the legs
        /// have something else to do or the figure lacks the clips; then the arm strikes alone.</summary>
        string Whole()
        {
            if (ArmOnly || _clips == null || !LeftBlow.Free(_for)) return null;
            var blows = OtherSide.Blows(Sex(_for, _data) == "man", !_weapon.Blade, _weapon.Cuts, Modern(_data), _weapon.PairedBlades);
            return Whole(blows[_blow++ % blows.Length]);
        }

        string Whole(string clip)
        {
            string name = "left " + clip;
            if (_clips.TryGetValue(name, out var known)) return known?.Body != null ? name : null;
            // The newer guards face opposite ways. Use the main weapon's footing even with a different offhand blade.
            int main = _view && _view.Entity != null ? _view.PreviewSet : 4;
            if (main is not (2 or 5 or 8)) main = 4;
            string stance = OtherSide.GuardClip(main);
            var body = _for.Other(clip, stance, Modern(_data), main == 5 ? 0f : _rightReach, _leftReach, out int strikes, _weapon.Cuts, _view && _view.Entity != null ? _view.PreviewSet : 0);
            if (body == null) { _clips[name] = _clips[BlowClip]; return null; }
            var made = new Clip { Name = name, Fps = 15f, FadeIn = LeftBlow.In, FadeOut = LeftBlow.Out, Body = body, Frames = Array.ConvertAll(body.Turns, turns =>
            {
                var arm = new Quaternion[Bones];
                for (int b = 0; b < Bones; b++) arm[b] = LeftBlow.Q(turns[First + b]);
                return arm;
            }) };
            if (_weapon.Blade) { made.Hit = strikes; made.Events = _for.EventsOf(clip); }
            else { made.Shot = made.AimTo = strikes; made.AimFrom = strikes - 1; }
            _clips[name] = made;
            return name;
        }

        /// <summary>That movement is asked for or on.</summary>
        internal bool Performs(string clip) => Ready && (_asked != null && _asked == clip || _now != null && _now.Name == clip);
        /// <summary>The name <see cref="Performs"/> knows a movement by.</summary>
        internal string Known(string clip)
        {
            if (_clips == null) return BlowClip;
            // a blade's blow has the sounds of 0.70's plain blow
            if (string.IsNullOrEmpty(clip)) clip = _weapon.Blade ? ActGroup.ClipForCode("307", Stance) : null;
            if (string.IsNullOrEmpty(clip)) return BlowClip;
            if (_clips.ContainsKey(clip)) return clip;
            var made = _weapon.Blade ? Struck(_for, clip) : Mirror(_for, clip);
            if (made == null) return BlowClip;
            _clips[clip] = made;
            return clip;
        }

        /// <summary>He is hit: a short flinch, unless the arm is firing.</summary>
        public void Flinch() { if (Ready && _inHand && _asked == null && _now != null && !_now.Fires && _now.Name != DrawClip && _now.Name != AwayClip) Begin(FlinchClip); }

        /// <summary>QA: shows one of the movements, null for the weapon held low.</summary>
        public bool Show(string clip)
        {
            if (clip != null && clip.StartsWith("skill", StringComparison.OrdinalIgnoreCase) && (!Ready || Known(clip) != clip)) return false;
            if (_clips == null || clip != null && clip.StartsWith("left ", StringComparison.Ordinal) && Whole(clip.Substring(5)) == null || !_clips.ContainsKey(clip ?? RestClip)) return false;
            Begin(clip ?? RestClip);
            return true;
        }

        public string Describe() => "offhand clip " + (_now?.Name ?? "-") + " at " + (_now != null ? _time * _now.Fps : 0f).ToString("0.0")
            + " weight " + _weight.ToString("0.00") + " in hand " + _inHand + " turned " + _turned.ToString("0") + " gap " + (_reach.Gap * 100f).ToString("0.0") + " cm"
            + (_clips == null ? " (no movements for this figure, see the log)" : "") + (_view != null ? " state " + _view.State + " " + _view.LastAction : "");

        void OnDisable() { _weight = 0f; _asked = null; _body.Stop(); }

        void Bind(ActorAnimator animator)
        {
            _body.Stop();
            _for = animator; _clips = null; _now = null; _asked = null; _belt = null; _worn = null; _bones = null;
            _weapon = _data?.Second ?? new Weapon();
            _guard.Reset();
            _ready = null; _readyWeight = 0f; _readyTo = -1; _ownBarrel = Vector3.zero;
            _reach.Reset();
            _over.Reset();
            _pull = 0f;
            _primary = _secondary = null;
            _rightReach = .95f;
            _leftReach = .65f;
            if (_data != null)
                foreach (var part in _data.Parts)
                {
                    if (part.Part.Section == Slot && part.Bone == Hand) _secondary = part;
                    else if (part.Part.Section == "Weapon" && part.Bone == 19 && part.IsHandItem) _primary = part;
                }
            if (_primary != null && _secondary != null)
            {
                _leftReach = Mathf.Max(.65f, _secondary.Reach);
                _rightReach = Mathf.Max(.65f, _primary.Reach);
            }
            if (!animator || animator.Bones == null) return;
            string sex = Sex(animator, _data), kind = _weapon.Blade ? "offhand_blade." : "offhand_pistol.";
            bool modern = Modern(_data);
            _settlingFrame = _beltStride = 0f;
            _woman = sex == "woman";
            _modern = modern;
            Hang(animator);
            try
            {
                if (sex != "man" && sex != "woman") throw new FormatException("only the two player skeletons have such an arm, this is " + (sex.Length > 0 ? sex : "another"));
                var file = Load(kind + sex + ".json", modern);
                if (!file.Exists) throw new FormatException(kind + sex + ".json is missing");
                var axis = file["aim"]["axis"];
                _barrel = new Vector3(axis[0].Float(), axis[1].Float(), axis[2].Float()).normalized;
                string key = kind + sex + modern;
                if (!Read_.TryGetValue(key, out var own)) Read_[key] = own = Read(file, animator, _weapon.Blade);
                _clips = new Dictionary<string, Clip>(own);
                _now = null;
                _worn = Worn(sex, modern, _weapon);
                if (_weapon.Stance == HandAxe.Set && Part(Slot) is { } axe) _worn?.Add(axe.Axe, false);
                _belt = _worn == null ? Belt(sex, _weapon) : null;
                _sliding.Reset();
                if (Hangs && _view != null && WeaponsAway.Of(_view.Entity)) _inHand = false;
                if (_inHand) Begin(RestClip);
            }
            catch (Exception e)
            {
                _clips = null;
                if (Told.Add(kind + sex)) Debug.LogWarning("[OpenVCO] second weapon's arm: " + e.Message);
            }
        }

        static readonly Dictionary<string, JsonValue> Files = new Dictionary<string, JsonValue>();
        static readonly Dictionary<string, Dictionary<string, Clip>> Read_ = new Dictionary<string, Dictionary<string, Clip>>();
        static readonly HashSet<string> Told = new HashSet<string>();

        /// <summary>The movements of a file, null when it is not there.</summary>
        internal static IReadOnlyDictionary<string, Clip> Movements(ActorAnimator animator, string sex, bool modern, string kind)
        {
            string key = kind + sex + modern;
            if (Read_.TryGetValue(key, out var own)) return own;
            var file = Load(kind + sex + ".json", modern);
            return file.Exists ? Read_[key] = Read(file, animator, kind == "offhand_blade.") : null;
        }

        internal static string Sex(ActorAnimator animator, ActorFactory.ActorData data)
            => animator.Bones.Count == 26 ? Path.GetFileNameWithoutExtension(data?.Recipe?.AnPath ?? "").ToLowerInvariant() : "";

        /// <summary>Does this figure move by the Control Panel's newer set (0.70's animation_new)? Asked of the figure itself: a change of the
        /// setting reaches only figures made after it.</summary>
        internal static bool Modern(ActorFactory.ActorData data)
            => (data?.Recipe?.AnPath ?? "").IndexOf("animation_new", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>One of our files beside the game; it does not Exist when it is not there. For the newer movements "wear.man.new.json" comes
        /// before "wear.man.json", and so with every other name; without a file of its own that set takes the common one.</summary>
        internal static JsonValue Load(string name, bool modern = false)
        {
            if (modern && Load(Path.ChangeExtension(name, ".new.json")) is { Exists: true } own) return own;
            if (Files.TryGetValue(name, out var file)) return file;
            string path = Path.Combine(Application.streamingAssetsPath, "OpenVCO", name);
            return Files[name] = File.Exists(path) ? JsonValue.Parse(File.ReadAllText(path)) : default;
        }

        // ---- at the belt -----------------------------------------------------------------------------------------------

        /// <summary>Where the weapon's own origin lies on the belt's bone, a blade and its sheath alike.</summary>
        sealed class Place
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public WornPlace.Lie[] Lies; // how it lies on this outfit's cloth: as he stands, stands ready to fight, walks, runs
            public float RightRest, LeftRest; // the thighs' angles as he stands
            public float Share; // of the thigh's swing the weapon makes
        }

        readonly WornPlace.Sliding _sliding = new WornPlace.Sliding();

        internal const string ChairFile = "wear_sidepistol_push_pose.json";

        static WornPlace Worn(string sex, bool modern, Weapon weapon)
        {
            string kind = !weapon.Blade ? "Lpistol" : weapon.Cuts || weapon.PairedBlades ? "Lsabre" : "Ldagger";
            try { return WornPlace.Of(Load("wear_left." + sex + ".json", modern), Load("wear_left_push_pose.json", modern), Load(ChairFile, modern), kind, weapon.Outfit); }
            catch (Exception e) { if (Told.Add("worn " + sex)) Debug.LogWarning("[OpenVCO] weapon at the hip: " + e.Message); return null; }
        }

        static Place Belt(string sex, Weapon weapon)
        {
            try
            {
                var file = Load("offhand_belt." + sex + ".json");
                if (!file.Exists || file["version"].Int() != 2 || file["bone"].Int() != BeltBone) return null;
                var place = file["places"][weapon.Blade ? "blade" : "pistol"];
                var at = place["position"];
                if (at.Count != 3) return null;
                var push = Load("offhand_belt_push.json");
                return new Place
                {
                    Position = new Vector3(at[0].Float(), at[1].Float(), at[2].Float()), // about the weapon's own Z: the mirroring between the model kit and here turns Z round and leaves such a turn as it is
                    Rotation = Rotation(place["rotation"], "belt") * Quaternion.AngleAxis(weapon.BeltTurn, Vector3.forward),
                    Lies = WornPlace.Lies(push[!weapon.Blade ? "pistol" : weapon.Cuts ? "sabre" : "dagger"][weapon.Outfit.ToString(System.Globalization.CultureInfo.InvariantCulture)]),
                    RightRest = sex == "man" ? .029f : -.092f, LeftRest = sex == "man" ? .070f : -.092f, Share = weapon.Blade ? 1.3f : .7f,
                };
            }
            catch (Exception e) { if (Told.Add("belt " + sex)) Debug.LogWarning("[OpenVCO] weapon at the belt: " + e.Message); return null; }
        }

        /// <summary>Gives weapon and sheath a bone of their own each, to be where the hand or the belt has them.</summary>
        void Hang(ActorAnimator animator)
        {
            foreach (var old in new[] { _itemHolder, _sheathHolder }) if (old) Destroy(old.gameObject);
            _itemHolder = _sheathHolder = null;
            _item = animator.OffHandItem ? animator.OffHandItem.GetComponent<SkinnedMeshRenderer>() : null;
            _sheath = animator.OffHandSheath ? animator.OffHandSheath.GetComponent<SkinnedMeshRenderer>() : null;
            _handBones = _item ? _item.bones : null;
            if (_item && LentBones<SkinnedMeshRenderer, Transform>.Heal(_handBones, animator.Bones, b => b)) _item.bones = _handBones;
            _held = true;
            Transform Holder(string name) { var t = new GameObject(name).transform; t.SetParent(animator.transform, false); return t; }
            if (_item) _itemHolder = Holder("second weapon");
            if (!_sheath) return;
            _sheathHolder = Holder("second weapon's sheath");
            var bones = _sheath.bones;
            bones[BeltBone] = _sheathHolder;
            _sheath.bones = bones;
        }

        static float Angle(Transform[] bones, int thigh, Transform root, Vector3 forward)
        {
            var way = root.InverseTransformPoint(bones[thigh + 1].position) - root.InverseTransformPoint(bones[thigh].position);
            return Mathf.Atan2(Vector3.Dot(way, forward), -way.y);
        }

        /// <summary>Turns the weapon about a point 10 cm along it, its lower end forward by so many degrees.</summary>
        static void Tip(ref Vector3 at, ref Quaternion turn, Vector3 forward, float degrees)
        {
            var about = at + turn * new Vector3(0f, 0f, .10f);
            var side = Vector3.Cross(forward, Vector3.up);
            if (Vector3.Dot(Vector3.Cross(side, Vector3.down), forward) < 0f) side = -side;
            var by = Quaternion.AngleAxis(degrees, side);
            at = about + by * (at - about);
            turn = by * turn;
        }

        /// <summary>Puts weapon and sheath where they belong this frame, in the figure's own space (before its root is mirrored).</summary>
        void Lay(ActorAnimator animator)
        {
            bool sheath = Hangs && !_ground && !(_view && _view.State == "fading");
            if (_sheath && _sheath.gameObject.activeSelf != sheath) _sheath.gameObject.SetActive(sheath);
            float drawn = 1f; // 0 as at the belt, 1 as in the fist
            if (Hangs)
            {
                drawn = _inHand ? 1f : 0f;
                if (_inHand && _now != null && _now.BeltFrom >= 0) drawn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_now.BeltFrom, _now.BeltTo, _time * _now.Fps));
            }
            if (_item && _itemHolder)
            {
                bool held = drawn >= 1f;
                if (held != _held)
                {
                    var own = (Transform[])_handBones.Clone();
                    if (!held) own[Hand] = _itemHolder;
                    _item.bones = own;
                    _held = held;
                }
            }
            if (!Hangs) return;
            var root = animator.transform;
            Transform[] bones = _bones ??= System.Linq.Enumerable.ToArray(animator.Bones);
            var skeleton = _data.Skeleton;
            var forward = WornPlace.Forward(bones[Chest], root, skeleton.Bindposes[Chest]);
            var lie = _sliding.On(_worn != null ? _worn.OfOutfit : _belt.Lies, animator.CurrentClip);
            Vector3 at;
            Quaternion turn;
            if (_worn != null) _worn.Lay(root, bones, Turned(bones[_worn.Bone]), forward, lie, animator.CurrentClip, out at, out turn);
            else AtTheBelt(root, bones, forward, lie, out at, out turn);
            if (_sheathHolder) _sheathHolder.SetLocalPositionAndRotation(at, turn);
            if (_pull > 0 && _worn != null) at -= turn * _worn.Shaft * _pull;
            _reach.Move(animator, First, Changing, _time * (_now?.Fps ?? 0f), Draws, at, 1f);
            if (!_itemHolder) return;
            if (_held)
            {
                // A reversed draw still needs its original palm-to-belt offset.
                if (!Draws || Changing == null) _over.Reset();
                return;
            }
            var mount = skeleton.Bindposes[Hand] * ActorFactory.ToUnity(Part(Slot).Mount);
            _over.Carry(root.worldToLocalMatrix * _handBones[Hand].localToWorldMatrix * mount, Changing, _time * (_now?.Fps ?? 0f), Draws, _inHand, drawn, ref at, ref turn, _worn != null);
            if (_weapon.Blade && !Draws && _inHand && Changing != null && _now.BeltTo >= 0)
            {
                float phase = Mathf.InverseLerp(_now.BeltTo, _now.Grip, _time * _now.Fps);
                turn = Quaternion.AngleAxis(-DrawStroke.ReturnAngle(phase), Vector3.forward) * turn;
            }
            var place = Matrix4x4.TRS(at, turn, Vector3.one) * mount.inverse;
            _itemHolder.SetLocalPositionAndRotation(place.GetColumn(3), place.rotation);
        }

        void AtTheBelt(Transform root, Transform[] bones, Vector3 forward, WornPlace.Lie lie, out Vector3 at, out Quaternion turn)
        {
            var belt = Turned(bones[BeltBone]);
            at = root.InverseTransformPoint(bones[BeltBone].position) + belt * _belt.Position + forward * lie.Push;
            turn = belt * _belt.Rotation;
            if (lie.Pitch != 0f) Tip(ref at, ref turn, forward, lie.Pitch);
            float swing = Angle(bones, RightThigh, root, forward) - _belt.RightRest;
            if (!_weapon.Blade) swing = Mathf.Max(swing, Angle(bones, LeftThigh, root, forward) - _belt.LeftRest); // it sits before the belly
            swing = Mathf.Clamp(swing, 0f, 1.25f) * _belt.Share;
            if (swing > .01f)
            {
                Tip(ref at, ref turn, forward, swing * Mathf.Rad2Deg);
                at += forward * (.04f * Mathf.Min(1f, swing));
            }
        }

        /// <summary>Sitting on the ground: a blade at the hip would go into it. On a bench or chair another pose lies over the same clip.</summary>
        bool _ground;

        Transform[] _bones;
        ActorFactory.PartData Part(string section) => _data.Parts.Find(p => p.Part.Section == section);

        // ---- movements -------------------------------------------------------------------------------------------------

        static Dictionary<string, Clip> Read(JsonValue file, ActorAnimator animator, bool blade)
        {
            var clips = ReadArm(file, animator, First);
            foreach (var names in new[] { Needed, blade ? NeededBlade : NeededPistol })
                foreach (string name in names)
                    if (!clips.ContainsKey(name)) throw new FormatException(name + " is missing");
            return clips;
        }

        /// <summary>The movements of one arm: its four bones from <paramref name="first"/> on, and the collar bone before them.</summary>
        internal static Dictionary<string, Clip> ReadArm(JsonValue file, ActorAnimator animator, int first)
        {
            // version 1 had other axes: never turn a file here, take only what is already in the skeleton's
            if (file["version"].Int() != 2 || file["space"].Text() != "parent") throw new FormatException("unknown version of the movements");
            var place = new int[Bones];
            int collar = -1;
            for (int b = 0; b < Bones; b++) place[b] = -1;
            for (int i = 0; i < file["bones"].Count; i++)
            {
                int bone = file["bones"][i].Int();
                if (bone == first - 1) collar = i;
                else if (bone >= first && bone < first + Bones) place[bone - first] = i;
            }
            if (Array.IndexOf(place, -1) >= 0) throw new FormatException("the movements lack a bone of the arm");
            var clips = new Dictionary<string, Clip>();
            foreach (string name in file["clips"].Names)
            {
                var c = file["clips"][name];
                var clip = new Clip
                {
                    Name = name, Fps = Mathf.Max(1f, file["fps"].Float(30f)), FadeIn = c["fadeIn"].Float(.2f), FadeOut = c["fadeOut"].Float(.2f),
                    Loop = c["loop"].Bool(), Hold = c["hold"].Bool(), Frames = new Quaternion[c["frames"].Count][],
                };
                if (clip.Frames.Length == 0) throw new FormatException(name + " has no frames");
                for (int f = 0; f < clip.Frames.Length; f++)
                {
                    var frame = c["frames"][f];
                    var pose = clip.Frames[f] = new Quaternion[Bones];
                    for (int b = 0; b < Bones; b++) pose[b] = Rotation(frame[place[b]], name);
                }
                // The collar bone keeps its rest turn in the other movements, so it tells whether the file's axes are the skeleton's.
                bool reaches = name.StartsWith(DrawClip, StringComparison.Ordinal) || name.StartsWith(AwayClip, StringComparison.Ordinal);
                if (collar >= 0 && reaches)
                {
                    clip.Collar = new Quaternion[clip.Frames.Length];
                    for (int f = 0; f < clip.Collar.Length; f++) clip.Collar[f] = Rotation(c["frames"][f][collar], name);
                }
                var point = file["reachGrip"]["point"];
                if (reaches && point.Count == 3 && file["reachGrip"]["bone"].Int() == first + 2) clip.Reach = new Vector3(point[0].Float(), point[1].Float(), point[2].Float());
                if (collar >= 0 && !reaches && Quaternion.Angle(Rotation(c["frames"][0][collar], name), animator.Rest(first - 1)) > OtherSide.SameAxes)
                    throw new FormatException(name + ": the collar bone is not at rest, the file has other axes than the skeleton");
                foreach (var e in c["events"].Items())
                {
                    if (e["name"].Text() == "shot") clip.Shot = e["frame"].Int();
                    else if (e["name"].Text() == "cock") clip.Cock = e["frame"].Int();
                    else if (e["name"].Text() == "hit") clip.Hit = e["frame"].Int();
                    else if (e["name"].Text() == "grip" || e["name"].Text() == "release") clip.Grip = e["frame"].Int();
                }
                if (c["aimed"].Count == 2) { clip.AimFrom = c["aimed"][0].Int(); clip.AimTo = c["aimed"][1].Int(); }
                if (c["turnFromBelt"].Count == 2) { clip.BeltFrom = c["turnFromBelt"][0].Int(); clip.BeltTo = c["turnFromBelt"][1].Int(); }
                clip.Stride = c["stride"].Bool();
                clips[name] = clip;
            }
            return clips;
        }

        static Quaternion Rotation(JsonValue q, string clip)
        {
            var r = new Quaternion(q[0].Float(), q[1].Float(), q[2].Float(), q[3].Float());
            float length = Mathf.Sqrt(Quaternion.Dot(r, r));
            if (q.Count != 4 || Mathf.Abs(length - 1f) > .01f) throw new FormatException(clip + " has a rotation that is none");
            return r;
        }

        /// <summary>A marked skill keeps every contact on its original clock. A plain blow uses
        /// the short cut or thrust timing, with the original sounds fitted to the arm.</summary>
        Clip Struck(ActorAnimator animator, string name)
        {
            var own = _clips[BlowClip];
            var events = animator.EventsOf(name);
            if (events.Count == 0) return null;
            if (name.StartsWith("skill", StringComparison.OrdinalIgnoreCase))
            {
                var contacts = new List<float>();
                foreach (var e in events)
                {
                    string call = e.Event.Name?.Trim() ?? "";
                    if (call.StartsWith("asub", StringComparison.OrdinalIgnoreCase) ||
                        call.StartsWith("pat", StringComparison.OrdinalIgnoreCase)) contacts.Add(e.At);
                }
                float length = animator.Length(name);
                if (contacts.Count > 0 && length > 0f)
                    return new Clip { Name = name, Fps = own.Fps, FadeIn = own.FadeIn, FadeOut = own.FadeOut,
                        Frames = own.Frames, Hit = own.Hit, Events = events, Contacts = contacts.ToArray(), SkillLength = length };
            }
            var calls = OtherSide.Fitted(events, own.Hit / own.Fps, own.Length);
            return new Clip { Name = name, Fps = own.Fps, FadeIn = own.FadeIn, FadeOut = own.FadeOut, Frames = own.Frames, Hit = own.Hit, Events = calls };
        }

        /// <summary>The arm of a 0.70 clip of the pistol's stance (bones 17-20) on the other side. The two arms of the skeleton are
        /// mirror images, bone by bone: a turn (x, y, z, w) of one is (-x, y, -z, w) of the other. skill5_1 is 0.70's plain shot with a
        /// call and a glow, so our own shot takes its place.</summary>
        Clip Mirror(ActorAnimator animator, string name)
        {
            const float fps = 30f;
            float length = animator.Length(name);
            if (length <= 0f) return null;
            var events = animator.EventsOf(name);
            if (name.Equals("skill5_1", StringComparison.OrdinalIgnoreCase))
            {
                var own = _clips["shot"];
                var calls = new List<(float, Formats.Animation.AnimationEvent)>();
                foreach (var e in events) if (!Gunfire(e.Event) && !Report(e.Event)) calls.Add((Mathf.Min(e.At, own.Shot / own.Fps), e.Event));
                foreach (var e in events) if (Gunfire(e.Event)) { calls.Add((own.Shot / own.Fps, e.Event)); break; }
                return new Clip { Name = name, Fps = own.Fps, FadeIn = own.FadeIn, FadeOut = own.FadeOut, Frames = own.Frames, AimFrom = own.AimFrom, AimTo = own.AimTo, Events = calls };
            }
            int n = Mathf.Max(2, Mathf.RoundToInt(length * fps));
            var clip = new Clip { Name = name, Fps = fps, FadeIn = .2f, FadeOut = .2f, Frames = new Quaternion[n][], Events = new List<(float, Formats.Animation.AnimationEvent)>() };
            for (int f = 0; f < n; f++)
            {
                clip.Frames[f] = new Quaternion[Bones];
                for (int b = 0; b < Bones; b++)
                {
                    if (!animator.ClipRotation(name, f / (fps * length), SwordFirst + b, out var q)) return null;
                    clip.Frames[f][b] = new Quaternion(-q.x, q.y, -q.z, q.w);
                }
            }
            var shots = new List<float>();
            foreach (var e in events)
            {
                if (Report(e.Event)) continue; // our muzzle makes its own
                clip.Events.Add(e);
                if (Gunfire(e.Event)) shots.Add(Mathf.Clamp(e.At * fps, 0, n - 1));
            }
            if (shots.Count > 0)
            {
                clip.AimTo = Mathf.Max(1, Mathf.RoundToInt(shots[^1]));
                clip.AimFrom = Mathf.Max(1, Mathf.RoundToInt(shots[0]) - 4);
            }
            if (shots.Count > 1)
            {
                var arm = new Quaternion[Bones];
                var collar = Quaternion.identity;
                clip.Volley = new VolleyAim(shots.ToArray(), frame =>
                {
                    Sample(clip, frame, arm, ref collar);
                    return LeftBlow.N(arm[0] * arm[1] * arm[2] * _barrel);
                });
            }
            return clip;
        }

        /// <summary>The flash and the bang of 0.70's gun clips ("pat39" and "t, 19, s_weapon"): both sit on the other hand's gun.</summary>
        static bool Gunfire(Formats.Animation.AnimationEvent e) => (e.Name ?? "").Trim().Equals("pat39", StringComparison.OrdinalIgnoreCase);
        static bool Report(Formats.Animation.AnimationEvent e) => (e.Name ?? "").Replace(" ", "").StartsWith("t,19,", StringComparison.OrdinalIgnoreCase);

        void Begin(string name)
        {
            var clip = _clips[name];
            _mixTime = Mathf.Max(.01f, _now != null && _now.Fires ? _now.FadeOut : clip.FadeIn);
            for (int b = 0; b < Bones; b++) _from[b] = _pose[b];
            _from[0] = _aimed * _from[0]; // the arm leaves from where it was seen
            _aimed = Quaternion.identity;
            _mix = _now != null ? 0f : 1f;
            _drawElapsed = _pull = 0f;
            _now = clip; _time = 0f; _fired = 0; _cocked = false; _onceThen = _for ? _for.Once : 0;
            _skillMotion = SkillMotion(clip);
            var motion = _skillMotion ?? clip;
            if (motion.Body != null) _body.Begin(motion.Body, _for);
        }

        Clip _skillMotion;
        float _skillHit;

        // Borrow a stationary blow for the weight transfer. Keep the skill's own clock,
        // sounds and damage events. A volley also keeps the original arm for every shot.
        Clip SkillMotion(Clip skill)
        {
            if (ArmOnly || !skill.Name.StartsWith("skill", StringComparison.OrdinalIgnoreCase) || !LeftBlow.Free(_for)) return null;
            _skillHit = skill.Hit / skill.Fps;
            if (!_weapon.Blade && skill.Events != null)
                foreach (var e in skill.Events)
                    if (Gunfire(e.Event)) { _skillHit = e.At; break; }
            if (skill.Contacts == null && (_skillHit <= 0f || _skillHit >= skill.Length)) return null;
            var pair = OtherSide.Blows(Sex(_for, _data) == "man", !_weapon.Blade, _weapon.Cuts, Modern(_data), _weapon.PairedBlades);
            var name = Whole(pair[1]);
            return name == null ? null : _clips[name];
        }

        float ContactTime()
        {
            // A tick can jump over a contact. Display the exact contact pose on
            // that tick, then continue on the source clock without accumulating lag.
            foreach (float at in _now.Contacts)
                if (at <= _time && at > _time - Time.deltaTime) return at;
            return _time;
        }

        float SkillTime()
        {
            float hit = (_weapon.Blade ? _skillMotion.Hit : _skillMotion.Shot) / _skillMotion.Fps;
            if (_now.Contacts != null)
                return OtherSide.BladeTime(ContactTime(), _now.Length, _now.Contacts, hit, _skillMotion.Length);
            if (_time <= _skillHit) return hit * _time / _skillHit;
            return Mathf.Lerp(hit, _skillMotion.Length, Mathf.InverseLerp(_skillHit, _now.Length, _time));
        }

        /// <summary>Has he a hand for the weapon now? Not while they are put away, nor while he sits, talks, smokes or makes a gesture.</summary>
        bool Wanted(ActorAnimator animator) => _view == null || !_view.ChangingWeapons && (!Hangs || _asked != null || !WeaponsAway.Of(_view.Entity)) && !WeaponsAway.HandsTaken(_view, animator);

        SheathedWeapon _right;

        /// <summary>The arm between the blows: low, or in step with the legs.</summary>
        string Between(ActorAnimator animator)
        {
            string body = animator.CurrentClip ?? "";
            string own = body.StartsWith("walk", StringComparison.OrdinalIgnoreCase) ? WalkClip : body.StartsWith("run", StringComparison.OrdinalIgnoreCase) ? RunClip : null;
            return own != null && _clips.ContainsKey(own) ? own : RestClip;
        }

        bool Low => _now.Name == RestClip || _now.Stride;

        void LateUpdate()
        {
            var animator = _view ? _view.Animator : _doll;
            if (!animator || (_view && _view.Entity == null)) { enabled = false; return; }
            if (animator != _for) Bind(animator);
            if (!animator.isActiveAndEnabled) return;
            var item = animator.OffHandItem;
            if (_clips == null) { if (item && !animator.HandsFree && !item.activeSelf) item.SetActive(true); return; }
            if (_item && (!_handBones[Hand] || !_itemHolder)) Hang(animator); // the hand it hung on is gone
            Move(animator, item);
            if (animator.OnChair && _weapon.Blade && _inHand && _worn != null && !animator.HandsFree)
            {
                // A seated thigh lies across the old low guard. Open the arm
                // as the point turns forward, before laying the weapon.
                float amount = Changing == null ? 1f : Draws
                    ? Mathf.InverseLerp(_now.Grip + 3f, _now.Grip + 7f, _time * _now.Fps)
                    : 1f - Mathf.InverseLerp(0f, 4f, _time * _now.Fps);
                TurnBone(animator.Bones[First], Quaternion.AngleAxis(Mathf.SmoothStep(0f, 25f, amount), Vector3.up));
            }
            Lay(animator);
            if (_primary != null && _secondary != null)
            {
                if (!_right && _view) _view.TryGetComponent(out _right);
                StandReady(animator);
                ClearFace(animator);
                KeepShoulder(animator);
                ClearBody(animator);
                GuardSwords(animator);
                if (!_inHand && _worn != null && _right && _view && !animator.HandsFree &&
                    !_view.InAction && !_view.Reacting && !animator.OnChair &&
                    (_view.State is WalkClip or RunClip or "stand"))
                {
                    _beltStride = Mathf.MoveTowards(_beltStride, _view.State == "stand" ? 0f : 1f, Time.deltaTime * 8f);
                    if (_beltStride > 0f && _weight < 1f)
                    {
                        SwingFree(animator, SwordFirst, -1f);
                        SwingFree(animator, First, 1f);
                    }
                }
                else _beltStride = 0f;
                // Pistols also use the opposite hip. Both elbows must pass
                // one another whichever of the two grips is a pistol.
                if (_worn != null && _right &&
                    _now?.Reach != null && _weight > 0f && !animator.HandsFree && (_now.Name == AwayClip || Draws))
                    PassHands(animator);
                if (animator.OnChair && !animator.HandsFree && !_weapon.Blade && _woman && !_modern &&
                    _inHand && _worn != null && _now != null && (Changing != null || Low))
                {
                    float amount = Changing == null ? 1f : Draws
                        ? Mathf.InverseLerp(9f, 12.75f, _time * _now.Fps)
                        : 1f - Mathf.InverseLerp(0f, 3.75f, _time * _now.Fps);
                    TurnBone(animator.Bones[First], Quaternion.AngleAxis(Mathf.SmoothStep(0f, 16f, amount), Vector3.forward));
                }
                if (!animator.HandsFree && _inHand && _worn != null &&
                    Changing != null && _now.Reach.HasValue)
                {
                    float frame = _time * _now.Fps;
                    if (animator.OnChair && _weapon.Blade)
                        TurnPoint(animator, DrawStroke.ChairTurn(_woman, _modern, Draws, frame, _now.Grip));
                    if (_woman && !_modern && (animator.OnChair || _movingDraw))
                    {
                        if (_weapon.Blade && _primary.Axis == Vector3.forward)
                            TurnPoint(animator, DrawStroke.BladePass(animator.OnChair, Draws, frame));
                        else
                        {
                            var pass = DrawStroke.PistolPass(!_weapon.Blade, animator.OnChair, Draws, frame);
                            TurnPoint(animator, pass.Arm, First);
                            TurnPoint(animator, pass.Wrist);
                        }
                    }
                }
                GuidePair(animator);
            }
            if (_view && _view.State is "dying" or "corpse" or "fading") return;
            if (animator.Together)
            {
                float loud = OtherSide.SecondLoudness(_sameSchool, animator.BothHit);
                if (animator.BothHit && !_weapon.Blade && _inHand) Bang(loud);
                while (!animator.Silent && OtherSide.Due(_joint, ref _jointFired, animator.JointFrame, out var e))
                    if (_inHand)
                    {
                        EventFired?.Invoke(e);
                        if (_for.TryGetComponent<ActorSounds>(out var sounds)) sounds.Play(e, loud);
                    }
            }
            else if (_weight > 0f) Fire(); // now that the arm is where it is seen: before, the smoke rose from the hip
        }

        void GuidePair(ActorAnimator animator)
        {
            if (!_right || _worn == null || _now == null || animator.HandsFree || animator.Together ||
                _view && (_view.StartingBlow || _view.InAction || _view.Reacting || _view.State is "dying" or "corpse" or "fading"))
            {
                _settlingFrame = 0f;
                return;
            }
            // The final few ticks blend from the draw to the original guard.
            // Keep the arc until that blend finishes, even if the stride loops.
            bool draw = Draws;
            float frame;
            if (Changing != null && _now.Reach.HasValue)
            {
                frame = _time * _now.Fps;
                _settlingFrame = draw && _inHand ? frame : 0f;
            }
            else if (_settlingFrame > 0f && Low && _inHand)
            {
                draw = true;
                frame = _settlingFrame += Time.deltaTime * DrawStroke.Rate * 30f;
                if (frame >= 19.5f) _settlingFrame = 0f;
            }
            else
            {
                _settlingFrame = 0f;
                return;
            }
            if (!animator.OnChair && !_movingDraw && !_standingDraw) return;
            bool shortMain = _primary.Axis == Vector3.forward && _primary.Reach <= .65f;
            var path = DrawStroke.PairArc(_woman, _modern, animator.OnChair, !_weapon.Blade,
                draw, frame, shortMain, _standingDraw && !animator.OnChair);
            if (path.Right.LengthSquared() > .000001f)
                _right.FollowArm(animator, Quaternion.AngleAxis(path.Right.Length(), LeftBlow.V(path.Right)));
            TurnPoint(animator, path.Left, First);
            TurnPoint(animator, path.Wrist);
            if (animator.OnChair && shortMain)
            {
                var seat = DrawStroke.ShortSeat(_woman, _modern, draw, frame);
                if (seat.Right.LengthSquared() > .000001f)
                    _right.FollowArm(animator, Quaternion.AngleAxis(seat.Right.Length(), LeftBlow.V(seat.Right)));
                TurnPoint(animator, seat.Left, First);
            }
            if (!draw && _movingDraw && !animator.OnChair && _weapon.Blade)
                TurnPoint(animator, DrawStroke.ReturnFan(_woman, _modern, _primary.Axis == Vector3.right, frame));
        }

        void SwingFree(ActorAnimator animator, int joint, float side)
        {
            var elbow = animator.transform.InverseTransformPoint(animator.Bones[joint + 1].position);
            float degrees = DrawStroke.BeltSwing(elbow.x * side, _beltStride, _weight);
            TurnBone(animator.Bones[joint], Quaternion.AngleAxis(side * degrees, Vector3.forward));
        }

        void TurnPoint(ActorAnimator animator, System.Numerics.Vector3 degrees, int joint = Hand)
        {
            float angle = degrees.Length();
            if (angle <= .001f) return;
            var turn = Quaternion.AngleAxis(angle, new Vector3(degrees.X, degrees.Y, degrees.Z));
            var bone = animator.Bones[joint];
            TurnBone(bone, turn);
            // The independent holder must follow the same pivot as the arm.
            if (!_inHand || _held || !_itemHolder) return;
            var pivot = animator.transform.InverseTransformPoint(bone.position);
            _itemHolder.SetLocalPositionAndRotation(pivot + turn * (_itemHolder.localPosition - pivot),
                turn * _itemHolder.localRotation);
        }

        void TurnBone(Transform bone, Quaternion turn)
        {
            var parent = Turned(bone.parent);
            bone.localRotation = Quaternion.Inverse(parent) * turn * parent * bone.localRotation;
        }

        // Both holders have been placed for this tick. While the palms
        // cross the belt, each arm can pivot without changing the blades.
        void PassHands(ActorAnimator animator)
        {
            var cross = new DrawStroke.Crossing(Draws, _time * _now.Fps, _now.Grip, _weight);
            if (cross.Hang == 0f) return;
            var root = animator.transform;
            // Both upper arms hang and the forearms do the reaching, the left one in front of the right one. With the elbows raised
            // to pass each other the upper arms were pressed flat across the chest. The palms stay on their grips.
            void Hang(int index, ActorFactory.PartData part, float to)
            {
                var shoulder = animator.Bones[index];
                var wrist = animator.Bones[index + 2];
                Vector3 palm = (_data.Skeleton.Bindposes[part.Bone] * ActorFactory.ToUnity(part.Mount)).GetColumn(3);
                var axis = root.InverseTransformVector(wrist.position - shoulder.position) + Turned(wrist) * palm;
                var elbow = root.InverseTransformVector(animator.Bones[index + 1].position - shoulder.position);
                // turning a nearly straight arm would only wring the sleeve
                float bent = Vector3.ProjectOnPlane(elbow, axis.normalized).magnitude;
                float turn = cross.Hang * Mathf.SmoothStep(0f, 1f, (bent - .05f) / .09f) * DrawStroke.Hanging(LeftBlow.N(axis), LeftBlow.N(elbow), to);
                if (turn != 0f) TurnBone(shoulder, Quaternion.AngleAxis(turn, axis));
            }
            Hang(SwordFirst, _primary, -20f);
            Hang(First, _secondary, 62f);
        }

        // Whichever layer has the left arm in the fight (the guard, cocking the pistol, a flinch), its shoulder stays in range
        // against the chest, which the right hand's blow turns and bows. Not while he walks: there the arms swing as in 0.70.
        void KeepShoulder(ActorAnimator animator)
        {
            string state = _view ? _view.State : "stand";
            bool on = _held && _inHand && Changing == null && !animator.HandsFree && !animator.OnChair && state is ("stand" or "action");
            _keeps = Mathf.MoveTowards(_keeps, on ? 1f : 0f, Time.deltaTime / .2f);
            if (_keeps <= 0f) return;
            var bones = animator.Bones;
            for (int b = 0; b < OtherSide.Bones; b++) _keptPose[b] = LeftBlow.N(bones[b].localRotation);
            ShoulderRange.Keep(_data.Skeleton.Skeleton, _keptPose, true, Mathf.SmoothStep(0f, 1f, _keeps) * Mathf.SmoothStep(0f, 1f, _weight), 60f);
            for (int b = First; b < First + Bones; b++) bones[b].localRotation = LeftBlow.Q(_keptPose[b]);
        }
        float _keeps;
        readonly System.Numerics.Quaternion[] _keptPose = new System.Numerics.Quaternion[OtherSide.Bones];

        // The pistol has fired and no longer points: from here on the clip only lowers it.
        bool Aimed => _now != null && _now.AimFrom >= 0 && _time * _now.Fps >= Mathf.Lerp(_now.Volley?.End ?? _now.AimTo, _now.Frames.Length - 1f, .5f);

        PairGuard _ready;
        float _calm = 1f, _readyWeight, _readyArm, _readyLeft = 1f, _readyMix = 1f, _readyUntil, _readySince;
        int _readyFrom, _readyTo = -1;
        readonly System.Numerics.Quaternion[] _readyPose = new System.Numerics.Quaternion[OtherSide.Bones];

        // Nothing of its own to do: low, cocking after a shot, or flinching with the body.
        bool Idle => _now != null && (_now.Name == RestClip || _now.Name == AfterClip || _now.Name == FlinchClip);

        // Seconds to leave the guard: a pistol beside the face has a long way down to the walk's swing.
        float Lowers => _view && _view.State is WalkClip or RunClip && (!_weapon.Blade || _view.PreviewSet == 5) ? .4f : .2f;

        // The guard between the blows (PairGuard). It fades over whatever he does next.
        void StandReady(ActorAnimator animator)
        {
            int main = _view && _view.Entity != null ? _view.PreviewSet : 0;
            string clip = animator.CurrentClip ?? "";
            bool stands = main is (2 or 4 or 5 or 8) && _held && _inHand && _weight >= .99f && Changing == null && Idle &&
                !(_right && _right.Moves) && !animator.HandsFree && !animator.OnChair && !animator.Overlaid && !animator.Together && !_body.On &&
                PairGuard.Stands(_view.State, _view.Reacting) && (clip.StartsWith("attacking", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("standing", StringComparison.OrdinalIgnoreCase));
            // a joint strike leaves this guard and comes back to it
            bool strikes = animator.Together && _held && _inHand && main is (2 or 4 or 5 or 8);
            // a blow of the left hand takes the body out of the guard and gives it back; the clip's own low guard never shows in between
            bool lent = _body.On && (!_body.Full || _body.Ends(_bodyTime, .25f));
            _readyWeight = Mathf.MoveTowards(_readyWeight, stands || strikes || lent ? 1f : 0f, Time.deltaTime / (_body.On && !lent ? .13f : stands || strikes || lent ? .4f : Lowers));
            // a blow of the right hand ends in the guard as well, and the left arm does not leave it
            float back = !stands && !strikes && main is (2 or 4 or 5 or 8) && _held && _inHand && _weight >= .99f && Changing == null && Idle &&
                !(_right && _right.Moves) && !animator.HandsFree && !animator.OnChair && !_body.On && PairGuard.Stands(_view.State, _view.Reacting) ? animator.ComingBack : -1f;
            _readyWeight = Mathf.Max(_readyWeight, back);
            _readyArm = back >= 0f ? Mathf.MoveTowards(_readyArm, 1f, Time.deltaTime / .4f) :
                stands ? Mathf.MoveTowards(_readyArm, _readyWeight, Time.deltaTime / .25f) :
                // the shots of 0.70 end with the hand low at the hip, which on a turned chest is behind the back: the guard takes the arm before that
                main is (2 or 4 or 5 or 8) && _inHand && _body.On && Aimed ? Mathf.MoveTowards(_readyArm, 1f, Time.deltaTime / .15f) : strikes ? _readyWeight : // after its own blow the arm comes back, it does not jump
                _view && _view.Reacting && _held && _inHand && Idle ? _readyArm : // hit: the body flinches, the weapon stays up
                Mathf.MoveTowards(_readyArm, 0f, Time.deltaTime / Lowers);
            // after a shot the left hand cocks the pistol while the rest of him already stands in the guard, but not under a blow of the right hand
            // ... and what a blow has covered is not taken up again: the pistol stays level until the next strike
            bool pistol = !_weapon.Blade;
            if (pistol && back >= 0f) { _cocked = true; _levelUntil = Time.time + 3f; }
            _level = Mathf.MoveTowards(_level, pistol && !strikes && !_body.On && Time.time < _levelUntil ? 1f : 0f, Time.deltaTime / .4f);
            _readyLeft = Mathf.MoveTowards(_readyLeft, back < 0f && !_cocked && _now != null && _now.Name != RestClip && _now.Name == AfterClip ? 0f : 1f, Time.deltaTime / .3f);
            _calm = Mathf.MoveTowards(_calm, main == 5 && pistol && !_view.Fights ? 1f : 0f, Time.deltaTime / (_view.Fights ? .3f : .6f));
            float share = _readyWeight * animator.GuardShare;
            float arm = strikes ? share : _readyArm;
            // two pistols stay upright while he walks and runs; the arms go over to the guard only once that has them
            bool strides = main == 5 && pistol && _held && _inHand && _weight >= .99f && Changing == null && (Idle || _now != null && _now.Stride) &&
                !(_right && _right.Moves) && !animator.HandsFree && !animator.OnChair && !animator.Overlaid && !animator.Together && !_body.On && !_view.Reacting && _view.State is WalkClip or RunClip &&
                (clip.StartsWith("walking", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("running", StringComparison.OrdinalIgnoreCase));
            _carry = Mathf.MoveTowards(_carry, strides || stands && _readyWeight < 1f && _carry > 0f ? 1f : 0f, Time.deltaTime / (strides && _calm <= 0f ? .2f : .3f));
            if (share <= 0f && arm <= 0f && _carry <= 0f) return;
            if (_ready == null)
            {
                _ready = new PairGuard(_data.Skeleton.Skeleton, _data.Skeleton.Clips.Find(OtherSide.JointGuard(main)));
                _readySince = Time.time - (GetInstanceID() & 63) * .31f; // no two figures breathe together
            }
            if (_readyTo < 0 || stands && _readyMix >= 1f && Time.time >= _readyUntil)
            {
                bool first = _readyTo < 0;
                int next = PairGuard.Next(_readyTo, PairGuard.Forms, UnityEngine.Random.value);
                _readyFrom = first ? next : _readyTo; _readyTo = next; _readyMix = first ? 1f : 0f;
                _readyUntil = Time.time + PairGuard.Change + UnityEngine.Random.Range(PairGuard.Shortest, PairGuard.Longest);
            }
            _readyMix = Mathf.MoveTowards(_readyMix, 1f, Time.deltaTime / PairGuard.Change);
            var bones = animator.Bones;
            for (int b = 0; b < OtherSide.Bones; b++) _readyPose[b] = LeftBlow.N(bones[b].localRotation);
            var root = LeftBlow.N(bones[0].localPosition);
            var gun = OtherSide.Blade;
            if (main == 5)
            {
                // the left pistol's barrel, mirrored
                if (_ownBarrel == Vector3.zero) _ownBarrel = RightBarrel(Sex(_for, _data), Modern(_data));
                gun = LeftBlow.N(_ownBarrel);
            }
            var second = _weapon.Blade ? new System.Numerics.Vector3(OtherSide.Blade.X, -OtherSide.Blade.Y, OtherSide.Blade.Z) : LeftBlow.N(_barrel);
            _ready.Hat = main == 5 || pistol ? _hatWorn.Of(animator.gameObject, _data, bones[HeadBone]) : null;
            _ready.Lay(_readyPose, ref root, Time.time - _readySince, share, _readyFrom, _readyTo, _readyMix, main, Stance, gun, second, arm, _level, _calm);
            if (_carry > 0f) _ready.Carry(_readyPose, Time.time - _readySince, _carry, 1f, _readyFrom, _readyTo, _readyMix, gun, second);
            float leftToo = strikes ? 1f : Mathf.SmoothStep(0f, 1f, _readyLeft);
            for (int b = 0; b < OtherSide.Bones; b++) bones[b].localRotation = b < First || leftToo >= 1f ? LeftBlow.Q(_readyPose[b]) : Quaternion.Slerp(bones[b].localRotation, LeftBlow.Q(_readyPose[b]), leftToo);
            bones[0].localPosition = LeftBlow.V(root);
        }
        // No forearm, hand or pistol in the body that is drawn, a pack's or 0.70's (BodyRoom). Not where a hand has to be at a belt,
        // a chair's arm or a mouth.
        void ClearBody(ActorAnimator animator)
        {
            int main = _view && _view.Entity != null ? _view.PreviewSet : 0;
            bool on = _held && _inHand && Changing == null && !animator.HandsFree && !animator.OnChair && !(_right && _right.Moves);
            _clears = Mathf.MoveTowards(_clears, on && (main == 5 || !_weapon.Blade) ? 1f : 0f, Time.deltaTime / .2f);
            if (_clears <= 0f) return;
            var room = _drawn.Of(animator.gameObject, _data);
            if (room == null) return;
            var bones = animator.Bones;
            for (int b = 0; b < OtherSide.Bones; b++) _keptPose[b] = LeftBlow.N(bones[b].localRotation);
            float share = Mathf.SmoothStep(0f, 1f, _clears);
            // a blow keeps its way; it gives only where a little is enough
            _roomy = Mathf.MoveTowards(_roomy, _body.On || animator.Together || _view && _view.InAction ? 12f : BodyRoom.Most, Time.deltaTime * 120f);
            if (main == 5)
            {
                if (_ownBarrel == Vector3.zero) _ownBarrel = RightBarrel(Sex(_for, _data), Modern(_data));
                if (room.Clear(_data.Skeleton.Skeleton, _keptPose, false, LeftBlow.N(_ownBarrel), share, Time.time, _roomy) != System.Numerics.Vector3.Zero)
                    for (int b = SwordFirst; b < SwordFirst + 3; b++) bones[b].localRotation = LeftBlow.Q(_keptPose[b]);
            }
            if (!_weapon.Blade && room.Clear(_data.Skeleton.Skeleton, _keptPose, true, LeftBlow.N(_barrel), share * Mathf.SmoothStep(0f, 1f, _weight), Time.time, _roomy) != System.Numerics.Vector3.Zero)
                for (int b = First; b < First + 3; b++) bones[b].localRotation = LeftBlow.Q(_keptPose[b]);
        }
        float _clears, _carry, _roomy = BodyRoom.Most;
        readonly DrawnBody _drawn = new DrawnBody();

        /// <summary>A pistol's barrel in the right hand.</summary>
        internal static Vector3 RightBarrel(string sex, bool modern)
        {
            var a = Load("offhand_pistol." + sex + ".json", modern)["aim"]["axis"];
            return a.Count == 3 ? new Vector3(a[0].Float(), -a[1].Float(), a[2].Float()).normalized : Vector3.zero;
        }

        Vector3 _ownBarrel;
        readonly WornHat _hatWorn = new WornHat();
        const int HeadBone = 15;
        bool _cocked;
        float _level, _levelUntil, _aside;

        // The cocking clip was made for a chest turned aside. In a stance that faces the enemy it brought the barrel in front of the face.
        void ClearFace(ActorAnimator animator)
        {
            float need = 0f;
            if (!_weapon.Blade && _held && _inHand && _now != null && _now.Name == AfterClip && (!_cocked || _readyLeft < 1f) && !animator.HandsFree && !animator.OnChair)
            {
                var root = animator.transform;
                var bones = animator.Bones;
                var shoulder = root.InverseTransformPoint(bones[First].position);
                need = PairGuard.Aside(LeftBlow.N(root.InverseTransformPoint(bones[HeadBone].position)), LeftBlow.N(shoulder),
                    LeftBlow.N(root.InverseTransformPoint(bones[Hand].position) - shoulder), LeftBlow.N(Turned(bones[Hand]) * _barrel)) * _weight;
            }
            _aside = Mathf.MoveTowards(_aside, need, Time.deltaTime * PairGuard.AsideSpeed);
            if (_aside <= 0f) return;
            var arm = animator.Bones;
            TurnBone(arm[First], LeftBlow.Q(PairGuard.Out(_aside)));
            System.Numerics.Vector3 At(int bone) => LeftBlow.N(animator.transform.InverseTransformPoint(arm[bone].position));
            TurnBone(arm[First + 1], LeftBlow.Q(PairGuard.Down(_aside, At(First + 1) - At(First), At(Hand) - At(First + 1))));
        }

        // Both wrist mounts are taken from the mesh actually on screen. Run after
        // the arm blend so this also protects the long blade on the way back to guard.
        void GuardSwords(ActorAnimator animator)
        {
            if (!_held || !_inHand || _weight < .99f || Changing != null || _right && _right.Moves ||
                animator.HandsFree || _primary == null || _secondary == null ||
                _view && _view.State is "dying" or "corpse" or "fading")
            {
                _guard.Reset();
                return;
            }
            var root = animator.transform;
            var bones = animator.Bones;
            var inverse = root.worldToLocalMatrix;
            for (int i = 3; i <= Hand; i++) _points[i] = LeftBlow.N(inverse.MultiplyPoint3x4(bones[i].position));
            SwordGuard.Sword Edge(ActorFactory.PartData part)
            {
                var socket = inverse * bones[part.Bone].localToWorldMatrix * _data.Skeleton.Bindposes[part.Bone] * ActorFactory.ToUnity(part.Mount);
                return new SwordGuard.Sword(LeftBlow.N(socket.MultiplyPoint3x4(Vector3.zero)),
                    LeftBlow.N(socket.MultiplyPoint3x4(part.Axis * part.Reach)),
                    Mathf.Max(0f, part.Length - part.Reach));
            }
            var right = Edge(_primary);
            var left = Edge(_secondary);
            bool firing = !_weapon.Blade && (animator.Together || _now != null && _now.Fires);
            bool strikes = Swings || firing;
            int hand = strikes ? 19 : Hand;
            _guard.Fit(_points, hand, strikes ? right : left, strikes ? left : right, Time.deltaTime, strikes ? firing : _primary.Axis == Vector3.right);
            void Adjust(int index, System.Numerics.Quaternion by)
            {
                var parent = WornPlace.Turned(bones[index].parent, root);
                bones[index].localRotation = Quaternion.Inverse(parent) * LeftBlow.Q(by) * parent * bones[index].localRotation;
            }
            Adjust((strikes ? Hand : 19) - 2, _guard.LeadShoulder);
            Adjust(strikes ? Hand : 19, _guard.LeadWrist);
            Adjust(hand - 2, _guard.Shoulder);
            Adjust(hand, _guard.Wrist);
        }

        void Move(ActorAnimator animator, GameObject item)
        {

            // whoever falls keeps it in the fist and the arm falls with him
            bool down = _view && _view.State is "dying" or "corpse" or "fading";
            bool attack = _view && _view.StartingBlow;
            if (attack) _reach.Reset();
            bool hurry = attack || _asked != null || animator.HandsFree || _view && _view.InAction ||
                         DrawStroke.Travelling(animator.CurrentClip);
            var plan = new DrawStroke.Plan(_inHand, Changing == null ? null : Draws,
                attack || Wanted(animator), hurry, down || !attack && _view && _view.Reacting,
                _view && _worn != null && _now?.Reach != null && !_view.ChangingWeapons && !WeaponsAway.HandsTaken(_view, animator));
            bool wanted = plan.Target;
            if (down) _asked = null;
            if (plan.Cancel || down && _now != null && _now.Fires)
            {
                _inHand = wanted;
                _over.Reset();
                if (!wanted) { _asked = null; _weight = 0f; }
                Begin(RestClip);
            }
            else if (plan.Start)
            {
                if (!wanted) _asked = null;
                if (_weight <= 0f) _now = null;
                Begin(wanted ? DrawClip : AwayClip);
                _movingDraw = _view && (_view.State is WalkClip or RunClip);
                _standingDraw = _view && _view.State == "stand" && !animator.OnChair;
            }
            float armStep = Time.deltaTime;
            if (_worn != null && _now != null && _now.Grip >= 0 && _now.Reach.HasValue)
            {
                // SheathedWeapon runs first. Match its lift and fade, including
                // the first frame after a change of equipment.
                if (!Draws && _view)
                {
                    if (!_right) _view.TryGetComponent(out _right);
                    if (_right && _right.isActiveAndEnabled && _right.Moves) armStep = _right.ReturnStep;
                }
                _drawElapsed = plan.Advance(_drawElapsed, armStep * DrawStroke.Rate);
                var stroke = new DrawStroke(_drawElapsed, _now.Fps, _now.Grip, Draws, _weapon.Blade ? DrawStroke.Blade : DrawStroke.Pistol);
                _time = stroke.Frame / _now.Fps;
                _inHand = stroke.Held;
                _pull = stroke.Pull;
                if (plan.Rewind && _drawElapsed == 0f)
                {
                    if (Draws) _weight = 0f;
                    Begin(RestClip);
                }
            }
            else
            {
                _time += Time.deltaTime;
                if (_now != null && _now.Grip >= 0 && _time * _now.Fps >= _now.Grip) _inHand = Draws;
            }
            if (_now == null) Begin(RestClip);
            if (Low && _inHand && Between(animator) is string low && low != _now.Name) Begin(low);
            if (_now.Stride) _time = Mathf.Repeat(animator.Phase, 1f) * _now.Length;
            _ground = _worn != null && GroundSeat.Hides(_worn.Hip, animator.CurrentClip, animator.Phase, animator.Overlaid || animator.OnChair);
            bool show = _inHand ? down || !animator.HandsFree : Hangs && !_ground;
            if (item && item.activeSelf != show) item.SetActive(show);

            bool busy = !_now.Loop && !_now.Hold && _time < _now.Length;
            _weight = Mathf.MoveTowards(_weight, !down && (_inHand || wanted || busy && _now.Name == AwayClip) ? 1f : 0f, Time.deltaTime / (_now.Name == AwayClip && !busy ? .25f : _now.Grip >= 0 ? .15f : .2f));
            if (plan.Rewind && Draws) _weight = Mathf.Min(_weight, _drawElapsed / (DrawStroke.Rate * .15f));
            if (_weight <= 0f) { _asked = null; if (_now.Name != AwayClip) _now = null; return; }

            if (animator.Together && !down && _inHand)
            {
                // Both arms are already posed. Resume the arm overlay from the last displayed wrist.
                for (int b = 0; b < Bones; b++) _from[b] = _pose[b] = animator.Bones[First + b].localRotation;
                _mix = _collarLay = 0;
                _mixTime = .16f;
                return;
            }
            if (_asked != null && Time.time - _askedAt > 2f) _asked = null;
            if (_asked != null && _inHand && (_now.Name != DrawClip || _time >= Drawn(_now)) && (_view == null || !_view.InAction || Time.time - _askedAt >= Patience))
            {
                Begin(_asked);
                _asked = null;
            }
            else if (!_now.Loop && !_now.Hold && _time >= _now.Length &&
                     !(_now.Contacts != null && _fired < _now.Events.Count && _time >= _now.Events[_fired].At))
            {
                if (_now.Name == AwayClip) _time = _now.Length; // stays down until he has a hand again
                else Begin(_now.Fires ? AfterClip : RestClip);
            }

            // the clip's time runs on while the body lets go of it
            _bodyTime = _skillMotion != null ? SkillTime() : _now.Body != null ? _time : _bodyTime + Time.deltaTime;
            _body.Lay(animator, _bodyTime, down || !_inHand);
            // Fire() consumes events after the pose is laid down. If this tick
            // crossed a marker, show that instant of the arm before its kick.
            float armFrame = _time * _now.Fps;
            if (_now.Contacts != null)
                armFrame = OtherSide.BladeTime(ContactTime(), _now.Length, _now.Contacts, _now.Hit / _now.Fps, (_now.Frames.Length - 1f) / _now.Fps) * _now.Fps;
            if (_now.Volley != null)
                for (int i = _fired; i < _now.Events.Count && _now.Events[i].At <= _time; i++)
                    if (Gunfire(_now.Events[i].Event)) armFrame = _now.Events[i].At * _now.Fps;
            if (_skillMotion != null && _weapon.Blade) Sample(_skillMotion, _bodyTime * _skillMotion.Fps, _pose, ref _collar);
            else Sample(_now, armFrame, _pose, ref _collar);
            _collarLay = Mathf.MoveTowards(_collarLay, _now.Collar != null ? 1f : 0f, Time.deltaTime / CollarTime);
            _mix = Mathf.MoveTowards(_mix, 1f, armStep / _mixTime);
            if (plan.Rewind && !Draws && Changing != null)
                _mix = Mathf.Min(_mix, _drawElapsed / (DrawStroke.Rate * _mixTime));
            var bones = animator.Bones;
            float part = Mathf.SmoothStep(0f, 1f, _mix), lay = Mathf.SmoothStep(0f, 1f, _weight);
            for (int b = 0; b < Bones; b++)
            {
                if (part < 1f) _pose[b] = Quaternion.Slerp(_from[b], _pose[b], part);
                bones[First + b].localRotation = Quaternion.Slerp(bones[First + b].localRotation, _pose[b], lay);
            }
            if (_collarLay > 0f) bones[First - 1].localRotation = Quaternion.Slerp(bones[First - 1].localRotation, _collar, Mathf.SmoothStep(0f, 1f, _collarLay) * lay);
            Aim(animator, lay, armFrame);
        }

        /// <summary>Seconds until a drawn weapon lies in the fist as it should: a blow need not wait for the rest of the movement.</summary>
        static float Drawn(Clip draw) => draw.BeltTo > 0 ? Mathf.Min(draw.Length, draw.BeltTo / draw.Fps) : draw.Length;

        float _bodyTime;
        const float CollarTime = .15f;
        Quaternion _collar = Quaternion.identity;
        float _collarLay;
        readonly ArmReach _reach = new ArmReach();
        readonly Handover _over = new Handover();
        bool Draws => _now != null && _now.Name == DrawClip;
        Clip Changing => _now != null && _now.Grip >= 0 && _time < _now.Length ? _now : null;

        internal event Action<Formats.Animation.AnimationEvent> EventFired;

        void Fire()
        {
            if (_now.Events != null)
            {
                while (OtherSide.Due(_now.Events, ref _fired, _time, out var e))
                {
                    EventFired?.Invoke(e);
                    if (Gunfire(e)) Bang();
                    else if (_for.TryGetComponent<ActorSounds>(out var sounds)) sounds.Play(e);
                }
            }
            else if (_now.Shot >= 0 && _fired == 0 && _time * _now.Fps >= _now.Shot) { _fired = 1; Bang(); }
            else if (_now.Cock >= 0 && _fired == 0 && _time * _now.Fps >= _now.Cock)
            {
                _fired = 1;
                // not where a blow of the right hand has covered the movement
                if (_inHand && !_cocked && _readyLeft < .5f && _for.TryGetComponent<ActorSounds>(out var sounds)) sounds.Cock();
            }
        }

        internal static void Sample(Clip clip, float frame, Quaternion[] pose, ref Quaternion collar)
        {
            int n = clip.Frames.Length;
            frame = clip.Loop ? Mathf.Repeat(frame, n) : Mathf.Clamp(frame, 0f, n - 1);
            if (clip.Collar != null) collar = Quaternion.Slerp(clip.Collar[(int)frame], clip.Collar[Mathf.Min((int)frame + 1, n - 1)], frame - (int)frame);
            int a = Mathf.Min((int)frame, n - 1), b = clip.Loop ? (a + 1) % n : Mathf.Min(a + 1, n - 1);
            for (int i = 0; i < Bones; i++) pose[i] = Quaternion.Slerp(clip.Frames[a][i], clip.Frames[b][i], frame - a);
        }

        /// <summary>The arm goes with the chest, which the sword stance turns away from the target: while the pistol is meant to
        /// point, the whole arm turns at the shoulder by what the barrel is off. Measured on the aimed frame, so the kick stays.</summary>
        void Aim(ActorAnimator animator, float lay, float frame)
        {
            _turned = 0f;
            _aimed = Quaternion.identity;
            if (_now.AimFrom < 0) return;
            float start = _now.Volley?.Start ?? _now.AimFrom;
            // The turn stays while the arm comes down: let go earlier, the hand followed the turned chest behind the back.
            float w = Mathf.InverseLerp(start * .25f, start, frame);
            w = Mathf.SmoothStep(0f, 1f, w) * lay;
            if (w <= 0f) return;
            var bones = animator.Bones;
            var root = animator.transform;
            var aimed = _now.Frames[_now.AimTo];
            var chest = Turned(bones[First].parent);
            var barrel = _now.Volley != null ? chest * LeftBlow.V(_now.Volley.At(frame))
                : chest * aimed[0] * aimed[1] * aimed[2] * _barrel;
            var to = Vector3.forward; // the way the figure faces, or the target's chest
            var world = Game.WorldController.Instance;
            var target = _view != null && _view.IsSelf && world != null && Game.WorldController.AttackTarget != 0 ? world.ViewOf(Game.WorldController.AttackTarget) : null;
            if (target && target != _view)
            {
                var way = root.InverseTransformPoint(target.transform.position + Vector3.up * Mathf.Min(1.2f, target.LabelHeight * .6f)) - root.InverseTransformPoint(bones[First].position);
                if (way.sqrMagnitude > .25f) to = way.normalized;
            }
            _turned = Mathf.Min(Turn, Vector3.Angle(barrel, to));
            var turn = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(barrel, to), Turn), w);
            _aimed = Quaternion.Inverse(chest) * turn * chest;
            bones[First].localRotation = _aimed * bones[First].localRotation;
        }
        Quaternion _aimed = Quaternion.identity;

        Quaternion Turned(Transform bone) => WornPlace.Turned(bone, _for.transform);

        internal event Action ShotFired;

        void Bang(float loud = 1f)
        {
            ShotFired?.Invoke();
            VcoAudio.Ensure().Play(SoundBank.EffectId(19), null, transform, loud); // the sound of 0.70's pistol shot ("t, 19, s_weapon")
            var points = _for.GetComponent<ActorPoints>();
            // the muzzle is gun1 on 0.70's guns and blade1_e on ours (docs/item-models.md)
            if (points == null || !points.TryWorld(Slot + "gun1", out var muzzle) && !points.TryWorld(Slot + "blade1_e", out muzzle)) muzzle = _for.Bones[Hand].position;
            foreach (string fire in new[] { "gunfire", "gunfire2" }) if (ParticleFx.Exists(fire)) ParticleFx.Spawn(fire, muzzle, transform.rotation, 1f, null);
        }
    }
}
