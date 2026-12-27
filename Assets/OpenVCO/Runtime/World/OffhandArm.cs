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
    /// The arm of a weapon in the off hand (server cell OffHandSlot; docs of the server: design/dual-wielding.md): legs, body and
    /// sword arm play the clips of the main weapon's stance, the other arm (bones 22-25, "Bip01 L") is laid over them with the
    /// pistol in the fist: low while he stands, runs and strikes, the shot, cocking it again, a flinch, drawing and putting away.
    /// Its movements are our own (StreamingAssets/OpenVCO/offhand_pistol.man.json and .woman.json, one for each of the two player
    /// skeletons); of the Shooting skills it does the arm of 0.70's own clip (skill5_n), mirrored from the player's files.
    /// The pistol hangs on s_weapon2 as it is (ActorFactory, section "OffHand"). A server blow with the off hand is told by
    /// the property <see cref="Blow"/>, a counter that changes right before the action (EntityView.PlayAction).
    /// Rotations are those of the bones as the .an files have them: the figure's root is drawn mirrored.
    /// </summary>
    [DefaultExecutionOrder(160)] // after the clips (ActorAnimator), the seats (TownLifeLate) and the pipe (PlayerSmoke), before a character pack copies the pose
    public sealed class OffhandArm : MonoBehaviour
    {
        /// <summary>The section of the weapon's part, and the look property <see cref="Paired"/> gives it.</summary>
        public const string Slot = "OffHand";
        /// <summary>Server property: one more with every blow or skill of the off hand, sent before its action.</summary>
        public const string Blow = "OffHandBlow";
        const int Collar = 21, First = 22, Hand = 24, SwordFirst = 17, Bones = 4;
        const float Turn = 75f; // degrees the arm may turn off its movement to point at the target
        const float Patience = .35f; // seconds a shot waits for the end of a sword blow
        const string RestClip = "pistol_low", ShotClip = "shot", DrawClip = "draw", AwayClip = "put_away", CockClip = "recock", FlinchClip = "flinch";

        /// <summary>The look with the second weapon in its own slot: a player's figure (the two player models) in a one-handed blade's
        /// stance (2 falchion, 4 sword) with something in both hands. Tools and two-handed weapons have other stances.</summary>
        public static IReadOnlyDictionary<string, int> Paired(int modelId, IReadOnlyDictionary<string, int> look)
        {
            if (modelId != 3001001 && modelId != 3001002) return look;
            if (!look.TryGetValue("LeftHand", out int left) || left <= 0 || !look.TryGetValue("RightHand", out int right) || right <= 0
                || !look.TryGetValue("ActionSet", out int set) || (set != 2 && set != 4)) return look;
            var own = new Dictionary<string, int>();
            foreach (var p in look) own[p.Key] = p.Value;
            own["LeftHand"] = 0;
            own[Slot] = left;
            return own;
        }

        sealed class Clip
        {
            public string Name;
            public Quaternion[][] Frames; // frame, then bones 22-25
            public float Fps, FadeIn, FadeOut;
            public bool Loop, Hold;
            public int Shot = -1, AimFrom = -1, AimTo = -1;
            public int Grip = -1; // draw: in the fist from here; put_away: out of it
            public List<(float At, Formats.Animation.AnimationEvent Event)> Events; // of a 0.70 clip, seconds
            public float Length => Frames.Length / Fps;
            public bool Fires => Shot >= 0 || Events != null;
        }

        EntityView _view;
        ActorAnimator _doll; // a preview without an entity
        ActorFactory.ActorData _data;
        ActorAnimator _for;
        Dictionary<string, Clip> _clips;
        Vector3 _barrel;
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

        /// <summary>A shot (null) or the arm of a 0.70 clip of the pistol's stance (skill5_1 ...). Returns when it strikes, in seconds.</summary>
        public float[] Shoot(string clip)
        {
            string name = Known(clip);
            _asked = name; _askedAt = Time.time;
            var times = new List<float>();
            if (_clips[name].Events != null) { foreach (var e in _clips[name].Events) if (Gunfire(e.Event)) times.Add(e.At); }
            else if (_clips[name].Shot >= 0) times.Add(_clips[name].Shot / _clips[name].Fps);
            return times.ToArray();
        }

        /// <summary>That movement is asked for or on.</summary>
        internal bool Performs(string clip) => Ready && (_asked != null && _asked == clip || _now != null && _now.Name == clip);
        /// <summary>The name <see cref="Performs"/> knows a movement by.</summary>
        internal string Known(string clip)
        {
            if (string.IsNullOrEmpty(clip) || _clips == null) return ShotClip;
            if (_clips.ContainsKey(clip)) return clip;
            var made = Mirror(_for, clip);
            if (made == null) return ShotClip;
            _clips[clip] = made;
            return clip;
        }

        /// <summary>He is hit: a short flinch, unless the arm is firing.</summary>
        public void Flinch() { if (Ready && _inHand && _asked == null && _now != null && !_now.Fires && _now.Name != DrawClip && _now.Name != AwayClip) Begin(FlinchClip); }

        /// <summary>QA: shows one of the movements, null for the weapon held low.</summary>
        public bool Show(string clip)
        {
            if (_clips == null || !_clips.ContainsKey(clip ?? RestClip)) return false;
            Begin(clip ?? RestClip);
            return true;
        }

        public string Describe() => "offhand clip " + (_now?.Name ?? "-") + " at " + (_now != null ? _time * _now.Fps : 0f).ToString("0.0")
            + " weight " + _weight.ToString("0.00") + " in hand " + _inHand + " turned " + _turned.ToString("0")
            + (_clips == null ? " (no movements for this figure, see the log)" : "") + (_view != null ? " state " + _view.State + " " + _view.LastAction : "");

        void OnDisable() { _weight = 0f; _asked = null; }

        void Bind(ActorAnimator animator)
        {
            _for = animator; _clips = null; _now = null; _asked = null;
            if (!animator || animator.Bones == null) return;
            string sex = animator.Bones.Count == 26 ? Path.GetFileNameWithoutExtension(_data?.Recipe?.AnPath ?? "").ToLowerInvariant() : "";
            try
            {
                if (sex != "man" && sex != "woman") throw new FormatException("only the two player skeletons have such an arm, this is " + (sex.Length > 0 ? sex : "another"));
                if (!Files.TryGetValue(sex, out var file)) Files[sex] = file = JsonValue.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "OpenVCO", "offhand_pistol." + sex + ".json")));
                var axis = file["aim"]["axis"];
                _barrel = new Vector3(axis[0].Float(), axis[1].Float(), axis[2].Float()).normalized;
                if (!Read_.TryGetValue(sex, out var own)) Read_[sex] = own = Read(file, animator);
                _clips = new Dictionary<string, Clip>(own);
                _now = null;
                if (_inHand) Begin(RestClip);
            }
            catch (Exception e)
            {
                _clips = null;
                if (Told.Add(sex)) Debug.LogWarning("[OpenVCO] second weapon's arm: " + e.Message);
            }
        }

        static readonly Dictionary<string, JsonValue> Files = new Dictionary<string, JsonValue>();
        static readonly Dictionary<string, Dictionary<string, Clip>> Read_ = new Dictionary<string, Dictionary<string, Clip>>();
        static readonly HashSet<string> Told = new HashSet<string>();

        static Dictionary<string, Clip> Read(JsonValue file, ActorAnimator animator)
        {
            // version 1 had other axes: never turn a file here, take only what is already in the skeleton's
            if (file["version"].Int() != 2 || file["space"].Text() != "parent") throw new FormatException("unknown version of the movements");
            var place = new int[Bones];
            int collar = -1;
            for (int b = 0; b < Bones; b++) place[b] = -1;
            for (int i = 0; i < file["bones"].Count; i++)
            {
                int bone = file["bones"][i].Int();
                if (bone == Collar) collar = i;
                else if (bone >= First && bone < First + Bones) place[bone - First] = i;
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
                // The collar bone keeps its rest turn in every movement, so it tells whether the file's axes are the skeleton's.
                if (collar >= 0 && Quaternion.Angle(Rotation(c["frames"][0][collar], name), animator.Rest(Collar)) > 3f)
                    throw new FormatException(name + ": the collar bone is not at rest, the file has other axes than the skeleton");
                foreach (var e in c["events"].Items())
                {
                    if (e["name"].Text() == "shot") clip.Shot = e["frame"].Int();
                    else if (e["name"].Text() == "grip" || e["name"].Text() == "release") clip.Grip = e["frame"].Int();
                }
                if (c["aimed"].Count == 2) { clip.AimFrom = c["aimed"][0].Int(); clip.AimTo = c["aimed"][1].Int(); }
                clips[name] = clip;
            }
            foreach (string name in new[] { RestClip, ShotClip, DrawClip, AwayClip, CockClip, FlinchClip })
                if (!clips.ContainsKey(name)) throw new FormatException(name + " is missing");
            return clips;
        }

        static Quaternion Rotation(JsonValue q, string clip)
        {
            var r = new Quaternion(q[0].Float(), q[1].Float(), q[2].Float(), q[3].Float());
            float length = Mathf.Sqrt(Quaternion.Dot(r, r));
            if (q.Count != 4 || Mathf.Abs(length - 1f) > .01f) throw new FormatException(clip + " has a rotation that is none");
            return r;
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
                var own = _clips[ShotClip];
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
                    if (!animator.ClipRotation(name, f / (n - 1f), SwordFirst + b, out var q)) return null;
                    clip.Frames[f][b] = new Quaternion(-q.x, q.y, -q.z, q.w);
                }
            }
            foreach (var e in events)
            {
                if (Report(e.Event)) continue; // our muzzle makes its own
                clip.Events.Add(e);
                if (Gunfire(e.Event)) { clip.AimTo = Mathf.Clamp(Mathf.RoundToInt(e.At * fps), 1, n - 1); clip.AimFrom = Mathf.Max(1, clip.AimTo - 4); }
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
            _mix = _now != null ? 0f : 1f;
            _now = clip; _time = 0f; _fired = 0;
        }

        /// <summary>Has he a hand for the weapon now? Not while he sits, smokes or makes a gesture with empty hands.</summary>
        bool Wanted(ActorAnimator animator) => _view == null || !animator.HandsFree && _view.State != "sit" && !PlayerSmoke.Wanted(_view.Entity);

        void LateUpdate()
        {
            var animator = _view ? _view.Animator : _doll;
            if (!animator || (_view && _view.Entity == null)) { enabled = false; return; }
            if (animator != _for) Bind(animator);
            if (!animator.isActiveAndEnabled) return;
            var item = animator.OffHandItem;
            if (_clips == null) { if (item && !animator.HandsFree && !item.activeSelf) item.SetActive(true); return; }

            // whoever falls keeps it in the fist and the arm falls with him
            bool down = _view && _view.State is "dying" or "corpse" or "fading";
            bool wanted = Wanted(animator);
            if (!down)
            {
                if (wanted && !_inHand && _now?.Name != DrawClip) { _now = _weight > 0f ? _now : null; Begin(DrawClip); }
                else if (!wanted && _inHand && _now?.Name != AwayClip) { _asked = null; Begin(AwayClip); }
            }
            _time += Time.deltaTime;
            if (_now == null) Begin(RestClip);
            if (_now.Grip >= 0 && _time * _now.Fps >= _now.Grip) _inHand = _now.Name == DrawClip;
            bool show = _inHand && (down || !animator.HandsFree);
            if (item && item.activeSelf != show) item.SetActive(show);

            bool busy = !_now.Loop && !_now.Hold && _time < _now.Length;
            _weight = Mathf.MoveTowards(_weight, !down && (_inHand || wanted || busy && _now.Name == AwayClip) ? 1f : 0f, Time.deltaTime / .2f);
            if (_weight <= 0f) { _asked = null; if (_now.Name != AwayClip) _now = null; return; }

            if (_asked != null && Time.time - _askedAt > 2f) _asked = null;
            if (_asked != null && _inHand && (_now.Name != DrawClip || !busy) && (_view == null || !_view.InAction || Time.time - _askedAt >= Patience))
            {
                Begin(_asked);
                _asked = null;
            }
            else if (!_now.Loop && !_now.Hold && _time >= _now.Length)
            {
                if (_now.Name == AwayClip) _time = _now.Length; // stays down until he has a hand again
                else Begin(_now.Fires ? CockClip : RestClip);
            }

            Sample(_now, _time * _now.Fps, _pose);
            _mix = Mathf.MoveTowards(_mix, 1f, Time.deltaTime / _mixTime);
            var bones = animator.Bones;
            float part = Mathf.SmoothStep(0f, 1f, _mix), lay = Mathf.SmoothStep(0f, 1f, _weight);
            for (int b = 0; b < Bones; b++)
            {
                if (part < 1f) _pose[b] = Quaternion.Slerp(_from[b], _pose[b], part);
                bones[First + b].localRotation = Quaternion.Slerp(bones[First + b].localRotation, _pose[b], lay);
            }
            Aim(animator, lay);
            Fire(); // now that the arm is where it is seen: before, the smoke rose from the hip
        }

        void Fire()
        {
            if (_now.Events != null)
            {
                for (; _fired < _now.Events.Count && _time >= _now.Events[_fired].At; _fired++)
                {
                    var e = _now.Events[_fired].Event;
                    if (Gunfire(e)) Bang();
                    else if (_for.TryGetComponent<ActorSounds>(out var sounds)) sounds.Play(e);
                }
            }
            else if (_now.Shot >= 0 && _fired == 0 && _time * _now.Fps >= _now.Shot) { _fired = 1; Bang(); }
        }

        static void Sample(Clip clip, float frame, Quaternion[] pose)
        {
            int n = clip.Frames.Length;
            frame = clip.Loop ? Mathf.Repeat(frame, n) : Mathf.Clamp(frame, 0f, n - 1);
            int a = Mathf.Min((int)frame, n - 1), b = clip.Loop ? (a + 1) % n : Mathf.Min(a + 1, n - 1);
            for (int i = 0; i < Bones; i++) pose[i] = Quaternion.Slerp(clip.Frames[a][i], clip.Frames[b][i], frame - a);
        }

        /// <summary>The arm goes with the chest, which the sword stance turns away from the target: while the pistol is meant to
        /// point, the whole arm turns at the shoulder by what the barrel is off. Measured on the aimed frame, so the kick stays.</summary>
        void Aim(ActorAnimator animator, float lay)
        {
            _turned = 0f;
            if (_now.AimFrom < 0) return;
            float frame = _time * _now.Fps, last = _now.Frames.Length - 1, hold = Mathf.Lerp(_now.AimTo, last, .5f);
            float w = Mathf.Min(Mathf.InverseLerp(_now.AimFrom * .25f, _now.AimFrom, frame), Mathf.InverseLerp(Mathf.Lerp(hold, last, .7f), hold, frame));
            w = Mathf.SmoothStep(0f, 1f, w) * lay;
            if (w <= 0f) return;
            var bones = animator.Bones;
            var root = animator.transform;
            var aimed = _now.Frames[_now.AimTo];
            var chest = Turned(bones[First].parent);
            var barrel = chest * aimed[0] * aimed[1] * aimed[2] * _barrel;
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
            bones[First].localRotation = Quaternion.Inverse(chest) * turn * chest * bones[First].localRotation;
        }

        /// <summary>A bone's turn in the figure's own space, before its root is mirrored (Transform.rotation cannot tell it).</summary>
        Quaternion Turned(Transform bone)
        {
            var q = Quaternion.identity;
            for (var t = bone; t && t != _for.transform; t = t.parent) q = t.localRotation * q;
            return q;
        }

        void Bang()
        {
            VcoAudio.Effect(19, null, transform); // the sound of 0.70's pistol shot ("t, 19, s_weapon")
            var points = _for.GetComponent<ActorPoints>();
            // the muzzle is gun1 on 0.70's guns and blade1_e on ours (docs/item-models.md)
            if (points == null || !points.TryWorld(Slot + "gun1", out var muzzle) && !points.TryWorld(Slot + "blade1_e", out muzzle)) muzzle = _for.Bones[Hand].position;
            foreach (string fire in new[] { "gunfire", "gunfire2" }) if (ParticleFx.Exists(fire)) ParticleFx.Spawn(fire, muzzle, transform.rotation, 1f, null);
        }
    }
}
