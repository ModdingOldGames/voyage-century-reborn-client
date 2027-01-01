using System;
using System.Collections.Generic;
using OpenVCO.Audio;
using OpenVCO.Client.World;
using OpenVCO.Formats.Animation;
using OpenVCO.ItemModels;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The Z key: weapons put away or in hand (ours, not 0.70; docs of the server: design/sheathing.md, ClientSession.WeaponsAway.cs). The
    /// server keeps the state and tells everybody by the property <see cref="Property"/>; the own figure follows the key at once.
    /// </summary>
    public static class WeaponsAway
    {
        /// <summary>1 put away, + 2 the main weapon needs both hands. The command has the same name.</summary>
        public const string Property = "WeaponsAway";
        const float Patience = 2f; // seconds the own key counts before the server has answered

        static bool _want;
        static float _until = -1f;

        // The server accepted a blow. An older local put-away prediction must
        // no longer mask its equipment update.
        internal static void Attack() => _until = -1f;

        /// <summary>Has this one put his weapons away?</summary>
        public static bool Of(Entity e)
        {
            if (e == null) return false;
            bool told = (e.Int(Property) & 1) != 0;
            if (e.Category != EntityCategory.Self || Time.time > _until) return told;
            if (told == _want) _until = -1f;
            return _want;
        }

        /// <summary>He has no hand for a weapon now: he sits, talks, smokes or makes a gesture. Afterwards it is as it was before.</summary>
        internal static bool HandsTaken(EntityView view, ActorAnimator animator)
            => animator.HandsFree || DrawStroke.Travelling(animator.CurrentClip) || view.State == "talk" ||
               view.State == "sit" && !animator.OnChair || PlayerSmoke.Wanted(view.Entity);

        static bool? s_places;
        /// <summary>The files with the places at the hip and on the back are there; without them Z does nothing at all.</summary>
        internal static bool Places => s_places ??= System.IO.File.Exists(System.IO.Path.Combine(Application.streamingAssetsPath, "OpenVCO", "wear.man.json"))
            && System.IO.File.Exists(System.IO.Path.Combine(Application.streamingAssetsPath, "OpenVCO", "wear.woman.json"));

        public static void Toggle()
        {
            var client = Net.NetSession.Instance != null ? Net.NetSession.Instance.Client : null;
            var self = client?.World.Self;
            if (!Places || self == null || UI.UiData.AtSea || self.Int("Dead") != 0) return;
            _want = !Of(self);
            _until = Time.time + Patience;
            client.Command(Property + (_want ? " 1" : " 0"));
        }
    }

    /// <summary>
    /// The main weapon of a player's figure when it is put away: a one-handed one at the left hip, a two-handed one on the back
    /// (<see cref="WornPlace"/>, StreamingAssets/OpenVCO/wear.*.json). It hangs on a bone of its own, as the second weapon does
    /// (<see cref="OffhandArm"/>), so a character pack's wrist does not matter. At the hip the right arm draws it with movements
    /// of its own, or with the left arm's mirrored as long as that file is missing; to the back it has a movement of its own, and changes place without the arm as long as that file is missing. The legs go on. A blow
    /// has it in the fist within a tenth of a second. Without the files it stays in the hand and nothing changes.
    /// </summary>
    [DefaultExecutionOrder(159)] // after the clips, before the second weapon's arm and before a character pack copies the pose
    public sealed class SheathedWeapon : MonoBehaviour
    {
        const int First = 17, Bones = 4, Chest = 14;
        const float Quick = .1f, Fade = .15f, Lowers = .25f; // empty hands come down in no hurry
        const string DrawClip = "draw", AwayClip = "put_away";

        EntityView _view;
        ActorFactory.ActorData _data;
        ActorAnimator _for;
        WornPlace _place;
        readonly WornPlace.Sliding _sliding = new WornPlace.Sliding();
        readonly List<(SkinnedMeshRenderer Item, Transform[] Bones, Transform[] Hung)> _items = new List<(SkinnedMeshRenderer, Transform[], Transform[])>();
        Transform _holder, _hand;
        Transform[] _bones;
        Matrix4x4 _grip; // the weapon's own space to its hand's bone
        Dictionary<string, OffhandArm.Clip> _clips;
        OffhandArm.Clip _now;
        float _time, _weight, _chairWeight, _drawn = 1f;
        float _pullDistance, _chairPull, _elapsed, _pull;
        bool _wideGuard, _soloReach;
        float _strideWeight;
        Vector3 _strideArm, _strideRest;
        float _lapLift;
        Vector3 _lapSwing, _freeArm;
        float _liftTime;
        internal float ReturnStep { get; private set; }
        bool _inHand = true, _held = true, _fresh, _strideDraw;
        readonly Quaternion[] _pose = new Quaternion[Bones];
        string _sound;
        bool _away;
        Quaternion _collar;
        ShoulderWay _way;
        float _handle;
        bool _edgeTurn;
        Vector3 _support;
        bool _mirrored;
        bool _collarMoves;
        readonly ArmReach _reach = new ArmReach();
        readonly Handover _over = new Handover();

        /// <summary>It has a place to go to; else the weapon is never put away.</summary>
        internal bool Has => enabled && _place != null;

        /// <summary>The right arm is drawing it or putting it away.</summary>
        internal bool Moves => enabled && _now != null;
        internal bool Drawn => _inHand;
        // The last key still has the hands at the belt. Let the empty arms
        // finish lowering before replacing the skeleton.
        internal bool Stowed => !Moves && !_inHand && _drawn <= 0f && _weight <= 0f &&
            (!_view.TryGetComponent<OffhandArm>(out var arm) || arm.Stowed);

        internal void StartOnBack()
        {
            _fresh = _inHand = false;
            _drawn = _pull = 0f;
            _for.ShaftGone = true;
        }

        /// <summary>He moves and stands as with bare hands.</summary>
        /// A weapon from the back changes the whole stance, so that waits until it changes hands.
        internal bool Away => Has && (_view.ChangingWeapons || (_fresh || _place.Hip || _clips == null ? WeaponsAway.Of(_view.Entity) : !_inHand));

        /// <summary>After every new model of an entity: hangs its main weapon where the state has it, without a movement.</summary>
        public static void Follow(EntityView view, ActorAnimator animator)
        {
            view.TryGetComponent<SheathedWeapon>(out var s);
            bool player = view.IsSelf || view.Entity != null && view.Entity.Category == EntityCategory.Player;
            if (!animator || !player || view.Entity.Int("RightHand") <= 0 && view.Entity.Int("LeftHand") <= 0) { if (s) s.Drop(); return; }
            if (!s) s = view.gameObject.AddComponent<SheathedWeapon>();
            s.enabled = true;
            s._view = view; s._data = view.BodyData;
            s.Bind(animator);
        }

        void Drop()
        {
            if (_holder) Destroy(_holder.gameObject);
            _holder = null; _place = null; _now = null; _items.Clear();
            if (_for) _for.ShaftGone = false;
            _strideWeight = _chairWeight = _weight = 0f;
            enabled = false;
        }

        /// <summary>Which place a weapon takes: by its stance, whether it needs both hands, and its length in metres.</summary>
        internal static string KindOf(int set, bool both, float length)
        {
            switch (set)
            {
                case 6: return "gun";
                case 5: return length > .45f ? "longpistol" : "pistol";
                case HandAxe.Set: return "handaxe";
                case 1: return !both && length <= .9f ? "axe1" : length > 1.9f ? "polearm" : "axe";
                case 3: return length > .9f ? "axe" : "tool";
                case 2: case 9: return both ? "greatsword" : "sabre";
                case 4: case 10: case 11: return both ? "greatsword" : "sword";
                default: return null;
            }
        }

        /// <summary>0.70's sounds of putting on such an article, from the player's own files; that they are heard at drawing is ours.</summary>
        static string SoundOf(string kind) => kind switch { "sabre" => "SE3026", "sword" or "greatsword" => "SE3013", "gun" or "pistol" or "longpistol" => "SE3015", _ => "SE3025" };

        /// <summary>Others drawing are heard from near by (estimate): as loud as one's own to 3 m, a quarter at 12 m, nothing from 20 m on.</summary>
        internal static readonly SoundConfig Near = new SoundConfig { Name = "draw near by", Is3D = true, MinDistance = 3f, MaxDistance = 20f, MaxPlay = 2 };
        /// <summary>Seconds between two others that are heard, whatever they draw: a crowd drawing together makes no rattle.</summary>
        const float Apart = .4f;
        static float s_other = -1f;

        /// <summary>Quietly, when Z or an attack draws: not after sitting or a gesture, nor for a tool.
        /// The second weapon of a pair adds none.</summary>
        void Heard(ActorAnimator animator)
        {
            bool away = WeaponsAway.Of(_view.Entity), drawn = _away && !away;
            _away = away;
            if (!drawn || _view.PreviewSet == 3 || WeaponsAway.HandsTaken(_view, animator)) return;
            if (_view.IsSelf) VcoAudio.Ensure().Play(_sound, null, transform, .5f);
            else if (Time.unscaledTime - s_other >= Apart || Time.unscaledTime < s_other)
            {
                if (VcoAudio.Ensure().Play(_sound, null, transform, .5f, Near)) s_other = Time.unscaledTime;
            }
        }

        void Bind(ActorAnimator animator)
        {
            Drop();
            enabled = true;
            _for = animator;
            _handle = 0f;
            _edgeTurn = false;
            _held = true; _bones = null; _clips = null; _way = null; _sliding.Reset(); _reach.Reset(); _over.Reset(); _fresh = true;
            string sex = OffhandArm.Sex(animator, _data);
            if (sex != "man" && sex != "woman") return;
            bool modern = OffhandArm.Modern(_data);
            ActorFactory.PartData main = null, blade = null;
            int joint = -1;
            foreach (var r in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var part = _data.Parts.Find(p => p.Mesh == r.sharedMesh);
                if (part == null || !part.IsHandItem || part.Bone < 0 || part.Part.Section == OffhandArm.Slot) continue;
                if (joint >= 0 && part.Bone != joint) continue;
                joint = part.Bone;
                if (main == null || part.Length > main.Length) main = part;
                if (string.Equals(part.Part.Section, "Weapon", StringComparison.OrdinalIgnoreCase)) blade = part;
                var own = r.bones;
                LentBones<SkinnedMeshRenderer, Transform>.Heal(own, animator.Bones, b => b);
                _items.Add((r, own, null));
            }
            if (main == null) return;
            string kind = KindOf(_view.PreviewSet, (_view.Entity.Int(WeaponsAway.Property) & 2) != 0, main.Length);
            if ((kind is "greatsword" or "gun") && blade != null) main = blade; // exclude glow geometry from the handle
            string files = kind is "axe" or "polearm" && NewSeat(_view.Entity.Int("RightHand"), _view.Entity.Int("LeftHand")) ? "wear_newaxes" : "wear";
            try { _place = kind != null ? WornPlace.Of(OffhandArm.Load(files + "." + sex + ".json", modern), OffhandArm.Load(files + "_push_pose.json", modern), OffhandArm.Load(OffhandArm.ChairFile, modern), kind == "handaxe" ? "sabre" : kind, _view.Entity.Int("BodyType")) : null; }
            catch (Exception e) { if (Told.Add(sex)) Debug.LogWarning("[OpenVCO] weapons put away: " + e.Message); }
            if (_place == null) return;
            int hand = _view.RightModel;
            _place.Add(OffhandArm.Load("wear_model_push.json", modern), ItemModelIds.Model(hand > 0 ? hand : _view.Entity.Int("LeftHand"), out _));
            if (kind == "handaxe") _place.Add((blade ?? main).Axe, true); // it hangs as a sabre does, by the grip
            _up = _view.PreviewSet == 5 && _data.Second == null ? UpOf(_data, sex, modern) : null;
            _upGun = _up != null ? OffhandArm.RightBarrel(sex, modern) : Vector3.zero;
            _sound = SoundOf(kind);
            // [estimate] Straight travel before the blade or axe can turn clear.
            _pullDistance = DrawStroke.Travel(kind);
            _wideGuard = sex == "man" && modern && _place.Hip;
            _strideWeight = 0f;
            _soloReach = sex == "woman" && _place.Hip && _data.Second == null;
            // [estimate] Shoulder angles in actor space for the four gait sets.
            (_strideRest, _strideArm) = (sex == "woman", modern) switch
            {
                (false, false) => (new Vector3(-10, 8, 19), new Vector3(6, 28, 35)),
                (false, true) => (new Vector3(0, 3, 12), new Vector3(12, 21, 14)),
                (true, false) => (new Vector3(3, 20, 34), new Vector3(44, 0, 19)),
                (true, true) => (new Vector3(-2, 11, 34), new Vector3(-12, 9, 48)),
            };
            _chairPull = DrawStroke.ChairPull(_pullDistance, sex == "woman", modern);
            (_lapLift, _lapSwing, _freeArm) = SeatedPath(sex == "woman", modern, _place.Hip, kind);
            _away = WeaponsAway.Of(_view.Entity);
            _holder = new GameObject("put away weapon").transform;
            _holder.SetParent(animator.transform, false);
            for (int i = 0; i < _items.Count; i++)
            {
                var (item, own, _) = _items[i];
                var hung = (Transform[])own.Clone();
                hung[joint] = _holder;
                _items[i] = (item, own, hung);
            }
            _hand = _items[0].Bones[joint];
            var mount = ActorFactory.ToUnity(main.Mount);
            // an axe or a long gun is mirrored into the left hand: a bone cannot mirror, so it hangs turned over, which looks the same
            _mirrored = mount.determinant < 0f;
            if (_mirrored) mount *= Matrix4x4.Scale(new Vector3(1f, -1f, 1f));
            _grip = _data.Skeleton.Bindposes[joint] * mount;
            if (kind == "greatsword" && joint == 19 && _data.Second == null)
            {
                _edgeTurn = main.EdgeTurn;
                var point = OffhandArm.Load("offhand_blade." + sex + ".json", modern)["reachGrip"]["point"];
                if (point.Count == 3)
                {
                    _support = new Vector3(point[0].Float(), point[1].Float(), point[2].Float());
                    _handle = main.Length - main.Reach;
                }
            }
            if (_place.Hip && joint == First + 2) _clips = OwnArm(animator, sex, modern, "wear_draw_hip.", kind.EndsWith("pistol", StringComparison.Ordinal) ? "_pistol" : "") ?? Mirrored(animator, sex, modern, kind.EndsWith("pistol", StringComparison.Ordinal) ? "offhand_pistol." : "offhand_blade.");
            else if (!_place.Hip)
            {
                _clips = OwnArm(animator, sex, modern, "wear_draw_back.", "");
                // A bare left socket still needs a handover, even without a mirrored mesh.
                _way = _clips != null && joint == ShaftHand.Holding
                    ? ShoulderWay.Of(OffhandArm.Load("wear_draw_back." + sex + ".json", modern), kind, main.Reach, _mirrored)
                    : null;
            }
        }

        /// <summary>Axes whose shaft lies otherwise in the model than 0.70's have places of their own; the file names the models.</summary>
        static bool NewSeat(int right, int left)
        {
            foreach (var model in OffhandArm.Load("wear_newaxes_models.json")["models"].Items())
                if (model.Int() == right || model.Int() == left) return true;
            return false;
        }

        /// <summary>The right arm's own movements to the left hip or the back and from there (wear_draw_hip.*.json, wear_draw_back.*.json: draw
        /// and put_away in the form of the second weapon's movements, bones 16 to 20; draw_pistol and put_away_pistol when a pistol needs others).
        /// Null without the file: then the left arm's are mirrored at the hip, and to the back the weapon changes place without the arm.</summary>
        static Dictionary<string, OffhandArm.Clip> OwnArm(ActorAnimator animator, string sex, bool modern, string files, string special)
        {
            string name = files + sex + ".json", key = name + special + modern;
            if (Made.TryGetValue(key, out var made)) return made;
            try
            {
                var file = OffhandArm.Load(name, modern);
                if (file.Exists)
                {
                    var all = OffhandArm.ReadArm(file, animator, First);
                    var own = new Dictionary<string, OffhandArm.Clip>();
                    foreach (string clip in new[] { DrawClip, AwayClip })
                    {
                        if (!all.TryGetValue(clip + special, out var c) && !all.TryGetValue(clip, out c)) throw new FormatException(clip + " is missing");
                        c.Name = clip; // a pistol's draw is a draw
                        own[clip] = c;
                    }
                    made = own;
                }
            }
            catch (FormatException e) { made = null; Debug.LogWarning("[OpenVCO] " + name + ": " + e.Message); }
            return Made[key] = made;
        }

        static readonly HashSet<string> Told = new HashSet<string>();
        static readonly Dictionary<string, Dictionary<string, OffhandArm.Clip>> Made = new Dictionary<string, Dictionary<string, OffhandArm.Clip>>();

        /// <summary>The left arm's draw and put_away for the right arm: the skeleton's arms are mirror images, a turn (x, y, z, w) of one
        /// is (-x, y, -z, w) of the other. Null when the player's files lack them.</summary>
        static Dictionary<string, OffhandArm.Clip> Mirrored(ActorAnimator animator, string sex, bool modern, string file)
        {
            string key = file + sex + modern;
            if (Made.TryGetValue(key, out var made)) return made;
            try
            {
                var own = OffhandArm.Movements(animator, sex, modern, file);
                if (own != null)
                {
                    made = new Dictionary<string, OffhandArm.Clip>();
                    foreach (string name in new[] { DrawClip, AwayClip })
                        made[name] = own[name].OtherArm();
                }
            }
            catch (FormatException) { made = null; } // the second weapon's arm has told it
            return Made[key] = made;
        }

        bool InHand(ActorAnimator animator) => !_view.ChangingWeapons && !WeaponsAway.Of(_view.Entity) && !WeaponsAway.HandsTaken(_view, animator);

        void LateUpdate()
        {
            ReturnStep = Time.deltaTime;
            var animator = _view ? _view.Animator : null;
            if (!animator || _view.Entity == null) { enabled = false; return; }
            if (animator != _for || _place == null || !animator.isActiveAndEnabled) return;
            if (!_hand || !_holder)
            {
                // the hand it hung on is gone: once more on the figure as it is now, and if that fails it is left alone
                Bind(animator);
                if (_place == null) return;
                if (!_hand || !_holder) { Drop(); return; }
            }
            bool down = _view.State is "dying" or "corpse" or "fading"; // whoever falls keeps it where it is
            if (animator.OnChair)
            {
                _chairWeight = Mathf.MoveTowards(_chairWeight, InHand(animator) ? 1f : 0f, Time.deltaTime / Lowers);
                if (_chairWeight > 0f)
                    animator.SeatedGuard(_view.CarrySet, !_place.Hip, _chairWeight);
            }
            else _chairWeight = 0f;
            bool stride = _view.State is "walk" or "run";
            _strideWeight = Mathf.MoveTowards(_strideWeight, stride ? 1f : 0f, Time.deltaTime / Fade);
            Heard(animator);
            Move(animator, down);
            bool shown = _inHand ? down || !animator.HandsFree : _view.State != "fading" && !GroundSeat.Hides(_place.Hip, animator.CurrentClip, animator.Phase, animator.Overlaid || animator.OnChair);
            bool held = _drawn >= 1f;
            foreach (var (item, own, hung) in _items)
            {
                if (!item) continue;
                if (item.gameObject.activeSelf != shown) item.gameObject.SetActive(shown);
                if (held != _held) item.bones = held ? own : hung;
            }
            _held = held;
            animator.ShaftGone = !held;
            // Keep the offset from the straight pull until this draw finishes.
            // A second Z can retrace the turn after the mesh reached the wrist.
            if (held && _now?.Name != DrawClip) _over.Reset();
            if (!held || _now != null || _weight > 0f) Lay(animator, held);
            if (_strideDraw && _inHand && _now?.Reach != null)
                ClearKnee(animator, held, DrawStroke.StrideTurn(_time * _now.Fps));
            if (_handle > 0f && shown && _drawn > .55f && !down && !_view.InAction && !_view.StartingBlow &&
                (animator.OnChair || DrawStroke.HiltGuard(animator.CurrentClip)))
                SupportBlade(animator, held);
            if (_data.Stock != null && shown && _drawn > .30f && !down && !_view.InAction && !_view.StartingBlow &&
                (animator.OnChair || ShaftHand.CarryingGun(animator.CurrentClip)))
                SupportGun(animator, held);
            if (animator.OnChair && _data.Second == null && (_drawn > 0f || _weight > 0f) &&
                !down && !_view.InAction && !_view.StartingBlow && !_view.Reacting)
                ClearLap(animator, held);
            else if (_place.Hip && _data.Second == null && shown && _strideWeight > 0f &&
                     !animator.OnChair && !animator.HandsFree && !down && !_view.InAction && !_view.StartingBlow && !_view.Reacting)
                ClearBelt(animator);
            HoldUp(animator);
        }

        static readonly Dictionary<string, PistolUp> Ups = new Dictionary<string, PistolUp>();
        readonly System.Numerics.Quaternion[] _upPose = new System.Numerics.Quaternion[26];
        PistolUp _up;
        float _upWeight;
        Vector3 _upGun; // its barrel in the right hand
        readonly WornHat _hat = new WornHat();

        /// <summary>0.70's two-handed hold of a pistol, read once from the player's own files of the newer movement set; null without them.</summary>
        internal static PistolUp UpOf(ActorFactory.ActorData data, string sex, bool modern)
        {
            string key = sex + modern;
            if (Ups.TryGetValue(key, out var up)) return up;
            try
            {
                string an = data.Recipe.AnPath, ani = data.Recipe.AniPath;
                if (!modern)
                {
                    string Newer(string path) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(path)), "animation_new", System.IO.Path.GetFileName(path));
                    an = Newer(an); ani = Newer(ani);
                }
                if (System.IO.File.Exists(an) && System.IO.File.Exists(ani))
                {
                    var turns = modern ? data.Skeleton.Skeleton.Animation : AnFile.Load(an);
                    var clip = (modern ? data.Skeleton.Clips : AniFile.Load(ani)).Find(PistolUp.Clip);
                    if (clip != null && clip.StartFrame >= 0 && clip.StartFrame < turns.FrameCount && turns.BoneCount == data.Skeleton.Skeleton.Animation.BoneCount)
                        up = new PistolUp(data.Skeleton.Skeleton, turns, clip.StartFrame);
                }
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] the upright pistol: " + e.Message); }
            return Ups[key] = up;
        }

        float _upMoves;
        string _upClip;
        bool _upLays;
        readonly DrawnBody _body = new DrawnBody();

        // The walks and runs of 0.70 that let a pistol hang. The newer male run has it upright already and stays as it is.
        bool Carries(string clip)
        {
            if (clip == _upClip) return _upLays;
            _upClip = clip; _upLays = false;
            if (!clip.StartsWith("walking", StringComparison.OrdinalIgnoreCase) && !clip.StartsWith("running", StringComparison.OrdinalIgnoreCase)) return false;
            var found = _data.Skeleton.Clips.Find(clip);
            return _upLays = found != null && _upGun != Vector3.zero && !PistolUp.Upright(_data.Skeleton.Skeleton, found, LeftBlow.N(_upGun));
        }

        // One pistol outside a fight: upright in both hands while he stands, walks and runs.
        void HoldUp(ActorAnimator animator)
        {
            if (_up == null) return;
            bool goes = _view.State is "walk" or "run";
            bool stands = _inHand && _drawn >= 1f && _now == null && (goes || _view.State == "stand") && !animator.HandsFree && !animator.OnChair && !animator.Overlaid &&
                !_view.ChangingWeapons && !_view.StartingBlow && (goes ? Carries(animator.CurrentClip ?? "") : (animator.CurrentClip ?? "").StartsWith("standing", StringComparison.OrdinalIgnoreCase));
            _upMoves = Mathf.MoveTowards(_upMoves, goes ? 1f : 0f, Time.deltaTime / .3f);
            _upWeight = Mathf.MoveTowards(_upWeight, stands ? 1f : 0f, Time.deltaTime / (stands || _view.State is "walk" or "run" ? .4f : .2f));
            if (_upWeight <= 0f) return;
            var bones = animator.Bones;
            for (int b = 0; b < _upPose.Length; b++) _upPose[b] = LeftBlow.N(bones[b].localRotation);
            _up.Lay(_upPose, _upWeight, Mathf.SmoothStep(0f, 1f, _upMoves));
            if (_upGun != Vector3.zero) _hat.Of(animator.gameObject, _data, bones[15])?.Clear(_data.Skeleton.Skeleton, _upPose, false, LeftBlow.N(_upGun), _upWeight, Time.time);
            if (_upGun != Vector3.zero && _body.Of(animator.gameObject, _data) is { } room)
                BodyRoom.Follow(_data.Skeleton.Skeleton, _upPose, true, room.Clear(_data.Skeleton.Skeleton, _upPose, false, LeftBlow.N(_upGun), Mathf.SmoothStep(0f, 1f, _upWeight), Time.time));
            for (int b = 12; b < _upPose.Length; b++) bones[b].localRotation = LeftBlow.Q(_upPose[b]);
        }

        // [estimate] Preserve the free arm's stride, swinging outside the
        // hilt at rest and giving the reaching hand room during the turn.
        void ClearBelt(ActorAnimator animator)
        {
            var swing = Vector3.Lerp(_strideRest * (1f - _drawn), _strideArm, _weight);
            if (swing == Vector3.zero) return;
            var arm = animator.Bones[22];
            var parent = WornPlace.Turned(arm.parent, animator.transform);
            var turn = Quaternion.AngleAxis(swing.magnitude * _strideWeight, swing);
            arm.localRotation = Quaternion.Inverse(parent) * turn * parent * arm.localRotation;
        }

        // [estimate] Degrees around the shoulder line, the outward turn
        // halfway through the lift, and space made by the unarmed hand.
        // The newer seated clips have a different chest lean and arm rest.
        static (float, Vector3, Vector3) SeatedPath(bool woman, bool modern, bool hip, string kind)
        {
            if (!hip)
            {
                float lift = kind == "gun" ? modern ? 50f : woman ? 10f : 70f
                    : modern ? 60f : woman ? 70f : 82f;
                return (lift, Vector3.zero, Vector3.zero);
            }
            return (woman, modern, kind is "pistol" or "longpistol") switch
            {
                (false, false, false) => (60f, new Vector3(0, 12, 16), new Vector3(45, 30, 30)),
                (false, true, false) => (45f, Vector3.zero, new Vector3(-35, 45, 40)),
                (true, false, false) => (55f, Vector3.zero, new Vector3(15, 15, 15)),
                (true, true, false) => (65f, new Vector3(0, 18, 8), new Vector3(-15, -15, 0)),
                (false, false, true) => (45f, new Vector3(0, 14, 16), new Vector3(-15, 15, 30)),
                (false, true, true) => (15f, new Vector3(0, 0, 12), new Vector3(0, 35, 20)),
                (true, false, true) => (10f, new Vector3(0, 4, 8), new Vector3(0, 0, 20)),
                (true, true, true) => (25f, new Vector3(0, 18, 20), new Vector3(0, 20, 30)),
            };
        }

        // The standing guard hangs below a seated thigh. Lift around the line
        // through the shoulders so both palms stay on the same hilt or stock.
        // Follow the turn out of the belt, leaving the straight pull unchanged.
        void ClearLap(ActorAnimator animator, bool held)
        {
            var root = animator.transform;
            var bones = animator.Bones;
            var pivot = root.InverseTransformPoint(bones[First].position);
            var axis = root.InverseTransformPoint(bones[22].position) - pivot;
            var turn = Quaternion.AngleAxis(-_lapLift * _drawn, axis);
            if (_lapSwing != Vector3.zero)
                turn = Quaternion.AngleAxis(_lapSwing.magnitude * 4f * _drawn * (1f - _drawn), _lapSwing) * turn;
            void Lift(Transform shoulder, Quaternion rotation)
            {
                var parent = WornPlace.Turned(shoulder.parent, root);
                shoulder.localRotation = Quaternion.Inverse(parent) * rotation * parent * shoulder.localRotation;
            }
            Lift(bones[First], turn);
            if (!_place.Hip) Lift(bones[22], turn);
            else if (_weight > 0f) Lift(bones[22], Quaternion.AngleAxis(_freeArm.magnitude * _weight, _freeArm));
            if (!held)
                _holder.SetLocalPositionAndRotation(pivot + turn * (_holder.localPosition - pivot),
                    turn * _holder.localRotation);
        }

        void SupportGun(ActorAnimator animator, bool held)
        {
            var root = animator.transform;
            var bones = animator.Bones;
            var carrier = held ? _hand : _holder;
            var stock = _data.Stock;
            var point = LeftBlow.V(stock.Palm);
            var grip = root.InverseTransformPoint(bones[19].position) + WornPlace.Turned(bones[19], root) * point;
            stock.Nearest(LeftBlow.N(grip), LeftBlow.N(root.InverseTransformPoint(carrier.position)),
                LeftBlow.N(WornPlace.Turned(carrier, root)), out var target, out _);
            var aim = LeftBlow.V(target);
            if (!held && _way != null)
            {
                // Keep the right hand in contact as the fore-end passes
                // through the palm. Follow the stock only once it arrives.
                var gun = root.worldToLocalMatrix * carrier.localToWorldMatrix * _grip;
                Vector3 origin = gun.GetColumn(3);
                var axis = gun.MultiplyVector(Vector3.forward).normalized;
                float z = Mathf.Min(_way.Grab, Vector3.Dot(grip - origin, axis));
                aim = Vector3.Lerp(origin + axis * z, aim, DrawStroke.GunStockShare(z));
            }
            float take = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.30f, .45f, _drawn));
            ArmReach.To(root, bones[17], bones[18], bones[19], point, aim, take, bones[16]);
        }

        // The sword stays on its right socket. Follow the actual moving hilt
        // late in the draw and release it early on the reverse stroke.
        void SupportBlade(ActorAnimator animator, bool held)
        {
            var root = animator.transform;
            var bones = animator.Bones;
            var weapon = root.worldToLocalMatrix * (held ? _hand : _holder).localToWorldMatrix * _grip;
            Vector3 at = weapon.GetColumn(3);
            var axis = weapon.MultiplyVector(Vector3.forward).normalized;
            var palm = root.InverseTransformPoint(bones[24].position) + WornPlace.Turned(bones[24], root) * _support;
            float behind = DrawStroke.HiltDistance(_handle, Vector3.Dot(at - palm, axis));
            float take = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, _drawn));
            ArmReach.To(root, bones[22], bones[23], bones[24], _support, at - axis * behind, take, bones[21]);
        }

        void Move(ActorAnimator animator, bool down)
        {
            bool attack = _view.StartingBlow;
            bool want = attack || InHand(animator);
            if (_fresh && !down) { _inHand = want; _drawn = want ? 1f : 0f; _fresh = false; }
            bool hurry = attack || animator.HandsFree || _view.InAction || DrawStroke.Travelling(animator.CurrentClip);
            var plan = new DrawStroke.Plan(_inHand, _now == null ? null : _now.Name == DrawClip,
                want, hurry || _clips == null, down || !attack && _view.Reacting,
                _now?.Reach != null && _pullDistance > 0 && !_view.ChangingWeapons && !WeaponsAway.HandsTaken(_view, animator));
            if (plan.Start)
            {
                _now = _clips[plan.Target ? DrawClip : AwayClip];
                _strideDraw = _place.Hip && plan.Target && (_view.State is "walk" or "run");
                _liftTime = (_soloReach || _wideGuard && !plan.Target) && (_view.State is "walk" or "run") ? 0f : .25f;
                _elapsed = _time = 0f;
            }
            else if (plan.Cancel) BreakOff(plan.Target);
            if (attack && !down)
            {
                _drawn = 1f;
                _weight = 0f;
                _reach.Reset();
            }

            if (_now == null) _drawn = Mathf.MoveTowards(_drawn, _inHand ? 1f : 0f, Time.deltaTime / Quick);
            else
            {
                if (_liftTime < .25f)
                {
                    float start = _liftTime;
                    _liftTime += Time.deltaTime;
                    ReturnStep = DrawStroke.ReturnTime(_liftTime) - DrawStroke.ReturnTime(start);
                }
                _elapsed = plan.Advance(_elapsed, ReturnStep * (_pullDistance > 0 ? DrawStroke.Rate : 1f));
                float travel = animator.OnChair ? _chairPull : _pullDistance;
                var stroke = new DrawStroke(_elapsed, _now.Fps, _now.Grip, _now.Name == DrawClip, _now.Reach.HasValue ? travel : 0f);
                float frame = stroke.Frame;
                _time = frame / _now.Fps;
                _inHand = stroke.Held;
                _pull = stroke.Pull;
                _drawn = !_inHand ? 0f : _now.BeltFrom >= 0 ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_now.BeltFrom, _now.BeltTo, frame)) : 1f;
                OffhandArm.Sample(_now, frame, _pose, ref _collar);
                _collarMoves = _now.Collar != null;
                if (plan.Rewind && _elapsed == 0f) BreakOff(plan.Target);
                else if (_time >= _now.Length) { _inHand = _now.Name == DrawClip; _drawn = _inHand ? 1f : 0f; _now = null; }
            }
            // Use more of the approach to lift the arm to the shoulder.
            // Full weight is reached before the grip at 0.311 s.
            float fade = !_place.Hip && _now?.Name == DrawClip ? .24f : Fade;
            _weight = Mathf.MoveTowards(_weight, _now != null && !down ? 1f : 0f, ReturnStep / (_now == null && !_inHand ? Lowers : fade));
            if (plan.Rewind) _weight = Mathf.Min(_weight, _elapsed / (DrawStroke.Rate * fade));
            if (_weight <= 0f) return;
            float lay = Mathf.SmoothStep(0f, 1f, _weight);
            for (int b = 0; b < Bones; b++) animator.Bones[First + b].localRotation = Quaternion.Slerp(animator.Bones[First + b].localRotation, _pose[b], lay);
            if (_collarMoves) animator.Bones[First - 1].localRotation = Quaternion.Slerp(animator.Bones[First - 1].localRotation, _collar, lay);
        }

        void BreakOff(bool want)
        {
            if (_now != null && want && (_drawn > 0f || _pull > 0f) && _drawn < 1f && _over.Break()) _drawn = 0f;
            _now = null;
            _pull = 0f;
            _inHand = want;
        }

        internal void FollowArm(ActorAnimator animator, Quaternion turn)
        {
            var upper = animator.Bones[First];
            var root = animator.transform;
            var parent = WornPlace.Turned(upper.parent, root);
            upper.localRotation = Quaternion.Inverse(parent) * turn * parent * upper.localRotation;
            if (_held || !_holder || !_inHand) return;
            var pivot = root.InverseTransformPoint(upper.position);
            _holder.SetLocalPositionAndRotation(pivot + turn * (_holder.localPosition - pivot),
                turn * _holder.localRotation);
        }

        void ClearKnee(ActorAnimator animator, bool held, float angle)
        {
            if (angle <= 0f) return;
            var root = animator.transform;
            var rotate = Quaternion.AngleAxis(angle, new Vector3(0f, -.8f, .6f));
            var wrist = _bones[First + 2];
            var parent = WornPlace.Turned(wrist.parent, root);
            wrist.localRotation = Quaternion.Inverse(parent) * rotate * parent * wrist.localRotation;
            if (held) return;
            var pivot = root.InverseTransformPoint(wrist.position);
            _holder.SetLocalPositionAndRotation(pivot + rotate * (_holder.localPosition - pivot),
                rotate * _holder.localRotation);
        }

        // Both hands move on the same tick. Raise the right elbow around the
        // wrist, then lift the hand only during the turn clear of the belt.
        // Keep the wrist orientation so the blade still follows its authored arc.
        void CrossAbove(Transform root, float frame, bool draws)
        {
            float turn = draws ? frame - _now.Grip : _now.Grip - frame;
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, -2f, turn)) *
                           Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(2f, 8f, turn));
            if (amount <= 0f) return;
            var upper = _bones[First];
            var wrist = _bones[First + 2];
            var ray = root.InverseTransformVector(wrist.position - upper.position);
            var parent = WornPlace.Turned(upper.parent, root);
            var palm = WornPlace.Turned(wrist, root);
            float arch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 3f, turn)) *
                         Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(5f, 8f, turn));
            var rotate = Quaternion.FromToRotation(ray, ray + Vector3.up * (.16f * arch)) *
                         Quaternion.AngleAxis(-24f * amount, ray);
            upper.localRotation = Quaternion.Inverse(parent) * rotate * parent * upper.localRotation;
            wrist.localRotation = Quaternion.Inverse(WornPlace.Turned(wrist.parent, root)) * palm;
        }

        void Lay(ActorAnimator animator, bool held)
        {
            var root = animator.transform;
            _bones ??= System.Linq.Enumerable.ToArray(animator.Bones);
            var forward = WornPlace.Forward(_bones[Chest], root, _data.Skeleton.Bindposes[Chest]);
            _place.Lay(root, _bones, WornPlace.Turned(_bones[_place.Bone], root), forward, _sliding.On(_place.OfOutfit, animator.CurrentClip), animator.CurrentClip, out var at, out var turn);
            float frame = _now != null ? _time * _now.Fps : 0f;
            bool draws = _now != null && _now.Name == DrawClip;
            var shaft = _place.Shaft;
            if (_mirrored)
            {
                var lies = turn * shaft;
                shaft.y = -shaft.y; // it hangs turned over, its shaft all the same as measured
                turn = Quaternion.FromToRotation(turn * shaft, lies) * turn;
            }
            Vector3? stockPalm = _data.Stock != null && _way != null ? LeftBlow.V(_data.Stock.Palm) : (Vector3?)null;
            if (_now != null) at += turn * shaft * (stockPalm.HasValue ? _pull : -_pull);
            _reach.Move(animator, First, _now, frame, draws, _way != null ? at + turn * (shaft * _way.Grab) : at, 1f, stockPalm);
            if (_data.Second != null && _now?.Reach != null)
                CrossAbove(root, frame, draws);
            if (held) return;
            var hand = root.worldToLocalMatrix * _hand.localToWorldMatrix * _grip;
            if (_way != null && _now?.Reach != null && _inHand)
            {
                var palm = _bones[First + 2];
                _way.Carry(root, _bones, root.InverseTransformPoint(palm.position) + WornPlace.Turned(palm, root) * (stockPalm ?? _now.Reach.Value), hand, shaft, _now, frame, ref at, ref turn);
                if (stockPalm.HasValue && _strideWeight > 0f && !animator.OnChair)
                {
                    float tilt = _strideWeight * DrawStroke.StockTilt(Mathf.Abs(frame - _now.Grip));
                    var pivot = at + turn * (shaft * _way.Grab);
                    turn = Quaternion.AngleAxis(tilt, Vector3.right) * turn;
                    at = pivot - turn * (shaft * _way.Grab);
                }
                if (_pullDistance > 0)
                {
                    // The axe belongs to the left socket in the final 0.70 stance.
                    // Bring that palm to the moving shaft only after it clears the head.
                    // During the handover the right palm can slide to its stance grip.
                    float phase = Mathf.InverseLerp(_now.BeltFrom, _now.BeltTo, frame);
                    float take = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, .87f, phase));
                    if (take > 0)
                    {
                        Vector3 axis = turn * shaft;
                        var grip = root.InverseTransformPoint(palm.position) + WornPlace.Turned(palm, root) * _now.Reach.Value;
                        var on = at + axis * Vector3.Dot(grip - at, axis);
                        if (_data.Stock == null)
                            ArmReach.To(root, _bones[17], _bones[18], palm, _now.Reach.Value, on, take);
                        ArmReach.To(root, _bones[22], _bones[23], _bones[24], _grip.GetColumn(3), at, take);
                    }
                }
                _over.Note(hand, at, turn);
            }
            else
            {
                // A reversed edge adds half a turn about model Z. Including it
                // in the shoulder arc can flip the shortest rotation mid-return.
                // Follow the straight sword's path and roll around it separately.
                if (_edgeTurn) hand *= Matrix4x4.Rotate(Quaternion.AngleAxis(180f, Vector3.forward));
                _over.Carry(hand, _now, frame, draws, _inHand, _drawn, ref at, ref turn, _pullDistance > 0);
                if (_edgeTurn) turn *= Quaternion.AngleAxis(180f * _drawn, Vector3.forward);
            }
            var place = Matrix4x4.TRS(at, turn, Vector3.one) * _grip.inverse;
            _holder.SetLocalPositionAndRotation(place.GetColumn(3), place.rotation);
        }

        public string Describe() => "main weapon " + (_place == null ? "has no place" : _place.Hip ? "hip" : "back") + ", away " + Away + ", in hand " + _inHand + " " + _drawn.ToString("0.00")
            + (_for && _for.OnChair ? ", chair" : "")
            + (_now != null ? ", " + _now.Name + " at " + (_time * _now.Fps).ToString("0.0") : "") + (_clips == null ? ", no arm movement" : ", gap " + (_reach.Gap * 100f).ToString("0.0") + " cm");
    }
}
