// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine),
// src/libs/animation/src/action_player_imp.cpp (Execute, MoveNormal/Reverse/Pingpong/RPingpong, CheckEvents),
// src/libs/animation/src/action_info.cpp (CheckEvent), src/libs/animation/src/animation_service_imp.cpp (.ani keys), GPL-3.0
using System;
using System.Collections.Generic;
using OpenVCO.Formats.Animation;
using OpenVCO.Rendering;
using UnityEngine;
using SN = System.Numerics;
using AnimationClip = OpenVCO.Formats.Animation.AnimationClip;
using AnimationEvent = OpenVCO.Formats.Animation.AnimationEvent;

namespace OpenVCO.World
{
    /// <summary>
    /// Plays the original client's skeletal clips (.ani frame ranges of one .an) by posing bone transforms every frame:
    /// local rotation = slerp of the .an quaternions (D3DX quaternions are used as-is: same handedness as Unity), local
    /// position = BON offset, root position = lerp of the root track * BON root scale. Works in player builds (no
    /// AnimationClip assets, no Animator). Cross-fades between clips.
    /// Playback follows Storm's action player (VCO's Animation.dll): a clip's position runs 0..1 at
    /// 0.001 x fps / (end - start) x speed per ms (.ani "speed", default 1); "type" normal | reverse (starts at the end and
    /// runs back) | pingpong (forward then back) | rpingpong (back then forward); events fire once per pass when the
    /// position crosses their frame in the direction their mode allows (normal = forward only, reverse = backward only,
    /// always = both), the fired mask clearing on every loop restart.
    /// </summary>
    public sealed class ActorAnimator : MonoBehaviour
    {
        const float FadeTime = 0.2f;

        Transform[] _bones;
        Skeleton _skeleton;
        AniFile _clips;
        AnFile _an;

        enum PlayType { Normal, Reverse, Pingpong, RPingpong }

        struct ClipState
        {
            public AnimationClip Clip; public float Time; public bool Loop;
            public float Position; public bool Forward; public PlayType Type; public float Rate; public bool Stopped;
            public float Pace; // 0 = the clip's own; else a factor for this clip only (stride, breathing)
            public LoopClip Round; // how a plain clip that loops closes its round (null: every other clip)
            public uint Fired; // events already fired in this pass (Storm's events mask; at most 32 per clip)
        }

        // typed .ani keys from OpenVCO.Formats (AnimationClip.Playback / Speed)
        static PlayType TypeOf(AnimationClip c) => c.Playback switch
        {
            AnimationPlayback.Reverse => PlayType.Reverse,
            AnimationPlayback.PingPong => PlayType.Pingpong,
            AnimationPlayback.ReversePingPong => PlayType.RPingpong,
            _ => PlayType.Normal,
        };

        static float RateOf(AnimationClip c) => c.Speed > 0f ? c.Speed : 1f;

        /// <summary>A clip at its start: reverse and rpingpong begin at the end, running back (Storm ResetPosition).</summary>
        ClipState Start(AnimationClip clip, bool loop)
        {
            var type = TypeOf(clip);
            bool back = type == PlayType.Reverse || type == PlayType.RPingpong;
            return new ClipState { Clip = clip, Loop = loop, Type = type, Rate = RateOf(clip), Position = back ? 1f : 0f, Forward = !back,
                Round = loop && type == PlayType.Normal && _skeleton != null ? LoopClip.Of(_skeleton, clip) : null };
        }
        ClipState _current, _previous;
        float _fade = 1f;
        Quaternion[] _scratch;
        Vector3 _scratchRoot;

        // The pose shown while two clips blend. A third clip that comes meanwhile blends on from it: from the second clip's own
        // pose, which was not reached yet, the figure jumped.
        Quaternion[] _shown;
        Vector3 _shownRoot;
        bool _fromShown;

        /// <summary>Limbs follow a curve through the keys in a clip that loops (animals and monsters, World/LoopClip).</summary>
        public bool Curve;
        /// <summary>QA: everybody straight from key to key, to compare looks and cost.</summary>
        public static bool Curves = true;
        /// <summary>The clip on now makes no sound or effect (a creature that stretches while it waits).</summary>
        public bool Silent;

        void BlendFromHere()
        {
            _fromShown = _fade < 1f && _previous.Clip != null && _shown != null;
            if (_fromShown)
            {
                (_scratch, _shown) = (_shown, _scratch);
                _scratchRoot = _shownRoot;
            }
            _previous = _current;
            Silent = false;
        }

        // Track the actual hand meshes on this instance. Pack avatars redirect their bones to
        // new wrists but keep these objects. Leave equipment, stats and renderer fade state alone.
        List<GameObject> _handItems;
        bool _handsFree;
        /// <summary>Whatever clip starts, the things in the hands stay away (a player smokes, PlayerSmoke).</summary>
        internal bool KeepHandsFree;
        /// <summary>The weapon in the second hand (OffhandArm), one of the hand items.</summary>
        internal GameObject OffHandItem;
        internal bool HandsFree => _handsFree;
        /// <summary>A bone's turn in the rest pose.</summary>
        internal Quaternion Rest(int bone) => Q(_an.Rotations[bone][0]);
        internal void RegisterHandItem(GameObject item) => (_handItems ??= new List<GameObject>()).Add(item);

        internal void SetHandsFree(bool free)
        {
            free |= KeepHandsFree;
            if (_handItems == null || free == _handsFree) return;
            _handsFree = free;
            foreach (var item in _handItems) if (item) item.SetActive(!free);
        }

        public float Speed = 1f;
        /// <summary>.ani events ("step09", "t, 58, s_weapon", "asuba0_1" ...) as the current clip passes their frame.</summary>
        public event Action<AnimationEvent> EventFired;
        AnimationClip _lastClip;
        public string CurrentClip => _current.Clip?.Name;
        /// <summary>The current clip has played out (a one-shot holding its last frame).</summary>
        public bool CurrentStopped => _current.Clip == null || _current.Stopped;
        public System.Collections.Generic.IReadOnlyList<Transform> Bones => _bones;

        /// <summary>How each bone stood when the skin was modelled: without it nothing can be said about where a face or a palm points.</summary>
        internal Matrix4x4[] Bindposes { get; private set; }

        public void Init(ActorFactory.SkeletonData data, Transform[] bones)
        {
            _bones = bones;
            _skeleton = data.Skeleton;
            Bindposes = data.Bindposes;
            _clips = data.Clips;
            _an = _skeleton.Animation;
            _scratch = new Quaternion[bones.Length];
            // Bind pose: frame 0 with the root at its BON offset (what the skinned vertices were exported in).
            for (int b = 0; b < bones.Length; b++)
            {
                bones[b].localPosition = V(_skeleton.Offsets[b]);
                bones[b].localRotation = Q(_an.Rotations[b][0]);
            }
        }

        /// <summary>Plays the current clip at the rate that keeps its feet on the ground at that speed (<see cref="StrideSpeed"/>).
        /// It holds for this clip only: a blow, a wound or a death that follows plays at its own rate.</summary>
        public void Stride(float speed)
        {
            _current.Pace = StrideSpeed.Rate(_skeleton, _current.Clip, speed);
        }

        /// <summary>Plays the clip on now, and only it, so much faster or slower.</summary>
        public void Pace(float rate) => _current.Pace = rate;

        static float PaceOf(in ClipState s) => s.Pace > 0f ? s.Pace : 1f;

        /// <summary>Goes on from another moment of the current clip, without the sounds that lie before it.</summary>
        public void StartAt(float phase)
        {
            if (_current.Clip == null) return;
            Phase = phase;
            _current.Fired = uint.MaxValue; // until the next round
        }

        /// <summary>The head of a creature turned aside on top of its clip (degrees, to its right): half by the head's bone, half
        /// by the neck's. -1: none.</summary>
        internal int HeadBone = -1;
        internal float HeadYaw;

        void TurnHead()
        {
            if (HeadBone < 1 || HeadBone >= _bones.Length || Mathf.Abs(HeadYaw) < 0.05f) return;
            var up = transform.up;
            _bones[HeadBone].parent.Rotate(up, HeadYaw * 0.5f, UnityEngine.Space.World);
            _bones[HeadBone].Rotate(up, HeadYaw * 0.5f, UnityEngine.Space.World);
        }

        /// <summary>Metres a hopping body is ahead of (or behind) an even pace at this moment of its clip (<see cref="StrideSpeed.HopLead"/>).</summary>
        public float HopLead(float speed)
        {
            var c = _current;
            if (c.Clip == null || c.Type != PlayType.Normal || !c.Loop || _an == null || Speed <= 0f) return 0f;
            float seconds = (c.Clip.EndFrame - c.Clip.StartFrame) / (_an.FramesPerSecond * c.Rate * Speed * PaceOf(c));
            return StrideSpeed.HopLead(_skeleton, c.Clip, c.Position) * seconds * speed;
        }

        public bool HasClip(string name) => _clips?.Find(name) != null;

        /// <summary>QA: the current clip, its events and how many clips of the .ani carry events.</summary>
        public string Describe()
        {
            var c = _current.Clip;
            int withEvents = 0;
            if (_clips != null) foreach (var k in _clips.Clips) if (k.Events.Count > 0) withEvents++;
            string ev = c == null ? "" : string.Join(" | ", c.Events.ConvertAll(e => e.Name + "@" + e.Frame));
            return "clip " + (c?.Name ?? "-") + " frames " + (c != null ? c.StartFrame + ".." + c.EndFrame : "-") + " now " + (c != null ? FrameOf(_current).ToString("0.0") : "-")
                + " type " + _current.Type + " speed " + _current.Rate.ToString("0.##") + (_current.Forward ? " fwd" : " back") + (_current.Stopped ? " stopped" : "")
                + " events [" + ev + "] clipsWithEvents " + withEvents + " listeners " + (EventFired != null ? EventFired.GetInvocationList().Length : 0);
        }

        /// <summary>Plays the first clip of names that exists; keeps playing if it is already current. Returns the clip name.</summary>
        public string Play(bool loop, params string[] names)
        {
            if (_clips == null) return null;
            foreach (string n in names)
            {
                var clip = _clips.Find(n);
                if (clip == null) continue;
                SetHandsFree(false);
                if (_current.Clip == clip) return clip.Name;
                BlendFromHere();
                _current = Start(clip, loop);
                _fade = _previous.Clip != null ? 0f : 1f;
                return clip.Name;
            }
            return null;
        }

        /// <summary>Clip length in seconds, or 0 when the clip does not exist.</summary>
        public float Length(string name)
        {
            var clip = _clips?.Find(name);
            if (clip == null || _an == null || _an.FramesPerSecond <= 0) return 0f;
            var type = TypeOf(clip);
            float passes = type == PlayType.Pingpong || type == PlayType.RPingpong ? 2f : 1f;
            return passes * Mathf.Max(0f, clip.EndFrame - clip.StartFrame) / _an.FramesPerSecond / RateOf(clip);
        }

        /// <summary>Seconds after its start at which a clip's weapon strikes: its hit sounds ("asubs4_4") and its gunfire ("pat39"),
        /// in order. Empty for a clip that strikes nothing (the stances) or does not run plainly forward.</summary>
        public float[] StrikeTimes(string name)
        {
            var clip = _clips?.Find(name);
            if (clip == null || _an == null || _an.FramesPerSecond <= 0 || TypeOf(clip) != PlayType.Normal) return Array.Empty<float>();
            var times = new List<float>();
            foreach (var e in clip.Events)
            {
                string n = e.Name?.Trim() ?? "";
                if (!n.StartsWith("asub", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("pat", StringComparison.OrdinalIgnoreCase)) continue;
                times.Add((e.ClampedFrame(clip) - clip.StartFrame) / _an.FramesPerSecond / RateOf(clip) / Mathf.Max(0.1f, Speed));
            }
            times.Sort();
            return times.ToArray();
        }

        /// <summary>A clip's events in order, with the seconds after its start. Empty for a clip that does not run plainly forward.</summary>
        internal List<(float At, AnimationEvent Event)> EventsOf(string name)
        {
            var list = new List<(float, AnimationEvent)>();
            var clip = _clips?.Find(name);
            if (clip == null || _an == null || _an.FramesPerSecond <= 0 || TypeOf(clip) != PlayType.Normal) return list;
            foreach (var e in clip.Events) list.Add(((e.ClampedFrame(clip) - clip.StartFrame) / _an.FramesPerSecond / RateOf(clip), e));
            list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return list;
        }

        /// <summary>Plays the first existing clip once from its start (restarting it if current) and holds its last frame.
        /// Returns (clip name, length in seconds), or (null, 0) when none exists.</summary>
        public (string Name, float Length) PlayOnce(params string[] names) => PlayOnce(false, names);

        internal (string Name, float Length) PlayOnce(bool handsFree, params string[] names)
        {
            if (_clips == null) return (null, 0f);
            foreach (string n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                var clip = _clips.Find(n);
                if (clip == null) continue;
                SetHandsFree(handsFree);
                BlendFromHere();
                _current = Start(clip, false);
                _fade = _previous.Clip != null ? 0f : 1f;
                _lastClip = null;
                return (clip.Name, Length(clip.Name));
            }
            return (null, 0f);
        }

        /// <summary>Shows the last frame of the first existing clip at once (no cross-fade, no events) and holds it: a corpse
        /// that was already lying when it came into view. Returns the clip name, or null when none exists.</summary>
        public string Hold(params string[] names)
        {
            if (_clips == null) return null;
            foreach (string n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                var clip = _clips.Find(n);
                if (clip == null) continue;
                SetHandsFree(false);
                _previous = default;
                _current = Start(clip, false);
                // where a played-out pass stops: normal / rpingpong at the end, reverse / pingpong back at the start
                _current.Position = _current.Type == PlayType.Normal || _current.Type == PlayType.RPingpong ? 1f : 0f;
                _current.Stopped = true;
                _current.Fired = uint.MaxValue;
                _fade = 1f;
                _lastClip = clip;
                return clip.Name;
            }
            return null;
        }

        /// <summary>Shows a clip exactly so many seconds after its start and holds it there (item pictures): the game's own
        /// playback, type and speed of the clip included, without a cross-fade. Past the end it goes round. False: the .ani
        /// has no such clip.</summary>
        public bool ShowAt(string name, float seconds)
        {
            var clip = _clips?.Find(name);
            if (clip == null) return false;
            float length = Length(clip.Name);
            if (length > 0f && seconds > length) seconds %= length;
            SetHandsFree(false);
            _previous = default;
            _current = Start(clip, false);
            _fade = 1f;
            Advance(ref _current, Mathf.Max(0f, seconds));
            Speed = 0f;
            return true;
        }

        /// <summary>The names of all clips this figure has.</summary>
        public IEnumerable<string> ClipNames { get { if (_clips != null) foreach (var c in _clips.Clips) yield return c.Name; } }

        void LateUpdate()
        {
            if (_bones == null || _current.Clip == null) return;
            float dt = Time.deltaTime * Speed * PaceOf(_current);
            _current.Time += dt;
            Advance(ref _current, dt);
            if (EventFired != null && !Silent) FireEvents();
            if (_fade < 1f)
            {
                float before = Time.deltaTime * Speed * PaceOf(_previous);
                _previous.Time += before;
                Advance(ref _previous, before);
                _fade = Mathf.Min(1f, _fade + Time.deltaTime / FadeTime);
            }
            if (_fade < 1f && _previous.Clip != null)
            {
                if (!_fromShown) Sample(_previous, true);
                Sample(_current, false, _fade);
                _shown ??= new Quaternion[_bones.Length];
                for (int b = 0; b < _bones.Length; b++) _shown[b] = _bones[b].localRotation;
                _shownRoot = _bones[0].localPosition;
            }
            else Sample(_current, false);
            TurnHead();
            if (Reach != 1f) ApplyReach();
        }

        /// <summary>
        /// A longer stride without a new clip (Swift Stride, Game/SwiftStride.cs): the thighs and calves swing further round the
        /// clip's own middle pose by this factor (1 = as drawn). EntityView sets it with the playback rate for a player running
        /// faster than the base run, so the feet slide no more than in the normal run.
        /// </summary>
        public float Reach = 1f;

        int[] _legs;
        readonly System.Collections.Generic.Dictionary<string, Quaternion[]> _legMiddles = new System.Collections.Generic.Dictionary<string, Quaternion[]>();

        /// <summary>The thigh and calf of each leg, found in the bind pose (the bones carry no names): from the lowest bone on
        /// each side up its parents, the first joint at knee height (20 % of the figure) and the first at hip height (40 %).</summary>
        int[] LegBones()
        {
            var bind = _skeleton.BindWorld;
            int[] parents = _skeleton.Parents;
            float low = float.MaxValue, top = float.MinValue;
            for (int b = 2; b < bind.Length; b++) { low = Mathf.Min(low, bind[b].M42); top = Mathf.Max(top, bind[b].M42); }
            float height = top - low;
            var legs = new System.Collections.Generic.List<int>();
            if (height <= 0f) return legs.ToArray();
            foreach (int side in new[] { -1, 1 })
            {
                int foot = -1;
                for (int b = 2; b < bind.Length; b++)
                    if (Mathf.Sign(bind[b].M41) == side && Mathf.Abs(bind[b].M41) > 0.01f * height && (foot < 0 || bind[b].M42 < bind[foot].M42)) foot = b;
                if (foot < 0) continue;
                int calf = -1, thigh = -1;
                for (int b = foot; b > 0 && thigh < 0; b = parents[b] < 0 || parents[b] == b ? 0 : parents[b])
                {
                    float y = (bind[b].M42 - low) / height;
                    if (calf < 0 && y >= 0.2f) calf = b;
                    else if (calf >= 0 && y >= 0.4f) thigh = b;
                }
                if (calf > 0 && thigh > 0 && thigh != calf) { legs.Add(thigh); legs.Add(calf); }
            }
            return legs.Count == 4 ? legs.ToArray() : new int[0];
        }

        void ApplyReach()
        {
            if (_legs == null)
            {
                _legs = LegBones();
            }
            if (_legs.Length == 0 || _current.Clip == null) return;
            if (!_legMiddles.TryGetValue(_current.Clip.Name, out var middle))
            {
                // the clip's middle pose per leg bone: the normalised sum of its frames (hemisphere-aligned)
                middle = new Quaternion[_legs.Length];
                int first = Mathf.Clamp(_current.Clip.StartFrame, 0, _an.FrameCount - 1), last = Mathf.Clamp(_current.Clip.EndFrame, first, _an.FrameCount - 1);
                for (int i = 0; i < _legs.Length; i++)
                {
                    var r = _an.Rotations[_legs[i]];
                    Quaternion q0 = Q(r[first]);
                    Vector4 sum = Vector4.zero;
                    for (int f = first; f <= last; f++)
                    {
                        Quaternion q = Q(r[f]);
                        if (Quaternion.Dot(q, q0) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        sum += new Vector4(q.x, q.y, q.z, q.w);
                    }
                    sum.Normalize();
                    middle[i] = new Quaternion(sum.x, sum.y, sum.z, sum.w);
                }
                _legMiddles[_current.Clip.Name] = middle;
            }
            for (int i = 0; i < _legs.Length; i++)
            {
                Transform bone = _bones[_legs[i]];
                bone.localRotation = Quaternion.SlerpUnclamped(middle[i], bone.localRotation, Reach);
            }
        }

        /// <summary>Storm ActionPlayerImp::Execute: moves the position by dt x fps / span x rate in the clip's type.</summary>
        void Advance(ref ClipState s, float dt)
        {
            if (s.Clip == null || s.Stopped || _an == null) return;
            float span = s.Round != null ? s.Round.Total : s.Clip.EndFrame - s.Clip.StartFrame;
            if (span <= 0) return;
            float d = dt * _an.FramesPerSecond / span * s.Rate;
            switch (s.Type)
            {
                case PlayType.Normal:
                    s.Position += d;
                    if (s.Position >= 1f)
                    {
                        if (s.Loop) { s.Fired = 0; s.Position -= (int)s.Position; }
                        else { s.Position = 1f; s.Stopped = true; }
                    }
                    break;
                case PlayType.Reverse:
                    s.Position -= d;
                    if (s.Position <= 0f)
                    {
                        if (s.Loop) { s.Fired = 0; s.Position -= (int)s.Position - 1f; }
                        else { s.Position = 0f; s.Stopped = true; }
                    }
                    break;
                case PlayType.Pingpong:
                    if (s.Forward)
                    {
                        s.Position += d;
                        if (s.Position >= 1f) { s.Position = 1f - (s.Position - (int)s.Position); s.Forward = false; }
                    }
                    else
                    {
                        s.Position -= d;
                        if (s.Position < 0f)
                        {
                            if (s.Loop) { s.Fired = 0; s.Position = -(s.Position - (int)s.Position); s.Forward = true; }
                            else { s.Position = 0f; s.Stopped = true; }
                        }
                    }
                    break;
                case PlayType.RPingpong:
                    if (!s.Forward)
                    {
                        s.Position -= d;
                        if (s.Position < 0f) { s.Fired = 0; s.Position = -(s.Position - (int)s.Position); s.Forward = true; }
                    }
                    else
                    {
                        s.Position += d;
                        if (s.Position >= 1f)
                        {
                            if (s.Loop) { s.Fired = 0; s.Position = 1f - (s.Position - (int)s.Position); s.Forward = false; }
                            else { s.Position = 1f; s.Stopped = true; }
                        }
                    }
                    break;
            }
            s.Position = Mathf.Clamp01(s.Position);
        }

        /// <summary>Storm CheckEvents / ActionInfo::CheckEvent over the current clip's events.</summary>
        void FireEvents()
        {
            var clip = _current.Clip;
            if (clip != _lastClip) { _lastClip = clip; }
            if (clip.Events.Count == 0) return;
            float span = _current.Round != null ? _current.Round.Total : clip.EndFrame - clip.StartFrame;
            int n = Mathf.Min(clip.Events.Count, 32);
            for (int i = 0; i < n; i++)
            {
                uint mask = 1u << i;
                if ((_current.Fired & mask) != 0) continue;
                var e = clip.Events[i];
                float at = span > 0 ? Mathf.Clamp01((e.ClampedFrame(clip) - clip.StartFrame) / span) : 0f;
                // typed event mode (AnimationEvent.FiresWhen: normal forward, reverse backward, always both)
                if (!e.FiresWhen(!_current.Forward)) continue;
                bool hit = _current.Forward ? _current.Position >= at : _current.Position <= at;
                if (!hit) continue;
                _current.Fired |= mask;
                try { EventFired(e); }
                catch (Exception ex) { Debug.LogWarning("[OpenVCO] animation event " + e.Name + ": " + ex.Message); }
            }
        }

        float FrameOf(ClipState s)
        {
            if (s.Round != null) return s.Round.Start + Mathf.Min(s.Round.Span, Mathf.Clamp01(s.Position) * s.Round.Total);
            int last = _an.FrameCount - 1;
            int start = Mathf.Clamp(s.Clip.StartFrame, 0, last);
            int end = Mathf.Clamp(s.Clip.EndFrame, start, last);
            float span = end - start;
            if (span <= 0) return start;
            return start + Mathf.Clamp01(s.Position) * span;
        }

        /// <summary>Poses the bones from a clip. toScratch stores the pose for blending; weight blends from the stored pose.</summary>
        void Sample(ClipState s, bool toScratch, float weight = 1f)
        {
            if (s.Round == null || (s.Round.Close <= 0f && !(Curve && Curves))) { SampleFrame(FrameOf(s), toScratch, weight); return; }
            var cut = s.Round.At(s.Position);
            for (int b = 0; b < _bones.Length; b++)
            {
                var q = Q(LoopClip.Rotation(_an.Rotations[b], cut, Curve && Curves));
                if (toScratch) _scratch[b] = q;
                else _bones[b].localRotation = weight < 1f ? Quaternion.Slerp(_scratch[b], q, weight) : q;
            }
            var root = Vector3.Scale(V(LoopClip.Position(_an.RootPositions, cut, Curve && Curves)), V(_skeleton.RootScale));
            if (toScratch) _scratchRoot = root;
            else _bones[0].localPosition = weight < 1f ? Vector3.Lerp(_scratchRoot, root, weight) : root;
        }

        /// <summary>Overlays a clip's pose on the pose this frame's LateUpdate sampled, blended in by weight (0..1). The clip
        /// loops at its own rate over time (s). For callers that run after LateUpdate (World/Town/TownLifeLate: the 0.70
        /// seated set-7 pose of the man / woman rigs for players and bots on chairs and benches).</summary>
        public bool Overlay(string name, float time, float weight)
        {
            var clip = _clips?.Find(name);
            if (clip == null || _bones == null || _an == null || weight <= 0f) return false;
            float span = clip.EndFrame - clip.StartFrame;
            float pos = span > 0 ? time * _an.FramesPerSecond * RateOf(clip) / span : 0f;
            var s = new ClipState { Clip = clip, Position = pos - Mathf.Floor(pos) };
            if (weight >= 1f) { Sample(s, false); return true; }
            for (int b = 0; b < _bones.Length; b++) _scratch[b] = _bones[b].localRotation;
            _scratchRoot = _bones[0].localPosition;
            Sample(s, false, weight);
            return true;
        }

        /// <summary>Normalized position in the current clip. QA freezes a pose with Speed 0 and a set phase.</summary>
        public float Phase { get => _current.Position; set => _current.Position = Mathf.Clamp01(value); }

        /// <summary>A bone's local rotation in a clip at a normalized position, without posing the bones (World/Town/TownLife:
        /// a porter's arms start from the standing pose, so the carry does not follow the walk's arm swing).</summary>
        public bool ClipRotation(string name, float position, int bone, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var clip = _clips?.Find(name);
            if (clip == null || _an == null || _bones == null || bone < 0 || bone >= _bones.Length) return false;
            float frame = FrameOf(new ClipState { Clip = clip, Position = position });
            int f0 = Mathf.Clamp((int)frame, 0, _an.FrameCount - 1);
            int f1 = Mathf.Min(f0 + 1, _an.FrameCount - 1);
            var r = _an.Rotations[bone];
            rotation = Quaternion.Slerp(Q(r[f0]), Q(r[f1]), frame - f0);
            return true;
        }

        /// <summary>Pose this actor at an absolute source frame for asset inspection, including subframes.</summary>
        public void PoseAtFrame(float frame) => SampleFrame(Mathf.Clamp(frame, 0, _an.FrameCount - 1), false, 1f);

        void SampleFrame(float frame, bool toScratch, float weight)
        {
            int f0 = Mathf.Clamp((int)frame, 0, _an.FrameCount - 1);
            int f1 = Mathf.Min(f0 + 1, _an.FrameCount - 1);
            float t = frame - f0;
            for (int b = 0; b < _bones.Length; b++)
            {
                var r = _an.Rotations[b];
                var q = Quaternion.Slerp(Q(r[f0]), Q(r[f1]), t);
                if (toScratch) _scratch[b] = q;
                else _bones[b].localRotation = weight < 1f ? Quaternion.Slerp(_scratch[b], q, weight) : q;
            }
            var root = Vector3.Lerp(V(_an.RootPositions[f0]), V(_an.RootPositions[f1]), t);
            root = Vector3.Scale(root, V(_skeleton.RootScale));
            if (toScratch) _scratchRoot = root;
            else _bones[0].localPosition = weight < 1f ? Vector3.Lerp(_scratchRoot, root, weight) : root;
        }

        static Quaternion Q(SN.Quaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        static Vector3 V(SN.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
