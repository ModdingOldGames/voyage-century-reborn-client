using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// What a creature or a pet does while it stands about, so that it does not repeat one short clip in step with its whole
    /// pack: its own pace (up to 10 % off) and its own moment to begin at; a clip of about a second plays at half its speed,
    /// drifting a little from breath to breath (the tiger panted every 0.73 s); now and then another clip its rig has, without
    /// its sounds; and where there is none, a small turn of the head. Never in a fight, on a way or while it is called.
    /// </summary>
    sealed class CreatureIdle
    {
        /// <summary>A standing clip shorter than this is slowed down.</summary>
        const float ShortClip = 1.2f, ShortClipPace = 0.55f;
        /// <summary>Seconds without a fight or a step before it does something else.</summary>
        const float CalmAfter = 8f;
        /// <summary>QA: without the turns of the head.</summary>
        public static bool HeadTurns = true;

        // people's rigs (goblins, pirates, mummies) have dozens of gestures: only those that suit a lonely watch
        static readonly string[] ForPeople = { "lookaround0", "overlook0_1", "stretch0_1", "scratch0_1" };
        static readonly string[] ForBeasts = { "standing0_1", "lookaround0", "nod0_2" };

        readonly ActorAnimator _anim;
        readonly float _own, _seed;
        readonly string[] _extras;
        readonly bool _sits;
        readonly float _restLeast, _restMost;
        bool _begun, _busy;
        string _stand;
        float _next, _sitUntil, _calmFrom, _headNext, _headGoal, _headPace;

        /// <summary>longRest: a beast of burden of our own lies for a minute or two; the 0.70 beasts sit 8 to 20 seconds.</summary>
        public CreatureIdle(ActorAnimator anim, ActorPoints points, int id, bool longRest = false)
        {
            _anim = anim;
            (_restLeast, _restMost) = longRest ? (40f, 120f) : (8f, 20f);
            var random = new System.Random(id * 7919 + 17);
            _own = 0.9f + 0.2f * (float)random.NextDouble();
            _seed = (float)random.NextDouble() * 100f;
            bool people = anim.HasClip("kiss0_1");
            _extras = System.Array.FindAll(people ? ForPeople : ForBeasts, anim.HasClip);
            _sits = !people && anim.HasClip("sitdown0") && anim.HasClip("sitting0") && anim.HasClip("standup0");
            if (!people && _extras.Length == 0 && !_sits) anim.HeadBone = Head(anim, points);
        }

        /// <summary>The bone of a beast's head, where it is carried well before the body on a neck of its own; else -1.</summary>
        static int Head(ActorAnimator anim, ActorPoints points)
        {
            if (points == null || anim.Bindposes == null) return -1;
            var label = points.Data.Points.Find(p => p.Name == "s_head" && p.Bone > 2 && p.Bone < anim.Bones.Count);
            if (label == null) return -1;
            Vector3 At(int bone) => anim.Bindposes[bone].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 head = At(label.Bone), body = At(2);
            var neck = anim.Bones[label.Bone].parent;
            return head.z - body.z > 0.5f * Mathf.Max(0.2f, body.y) && neck != null && neck != anim.Bones[0] && neck != anim.Bones[2] ? label.Bone : -1;
        }

        /// <summary>It lies, or is on its way down or up: it cannot take a step now.</summary>
        public bool Down => _busy && (_anim.CurrentClip == "sitdown0" || _anim.CurrentClip == "sitting0" || (_anim.CurrentClip == "standup0" && !_anim.CurrentStopped));

        /// <summary>Its owner leaves: up within so many seconds, however long the clip is.</summary>
        public void Rise(float seconds)
        {
            if (_anim.CurrentClip != "standup0") { _anim.PlayOnce("standup0"); _anim.Silent = true; _sitUntil = 0f; }
            _anim.Pace(Mathf.Max(1f, _anim.Length("standup0") / seconds));
        }

        /// <summary>It walks, fights or falls.</summary>
        public void Stop()
        {
            _busy = false;
            _calmFrom = Time.time;
            _sitUntil = 0f;
            _headGoal = 0f;
            _anim.HeadYaw = Mathf.MoveTowards(_anim.HeadYaw, 0f, 60f * Time.deltaTime);
        }

        /// <summary>Every frame it stands. again: plays its standing clip. False: nothing to add.</summary>
        public void Stand(int set, float lastWound)
        {
            float now = Time.time;
            if (!_begun)
            {
                _begun = true;
                _anim.StartAt(Mathf.Repeat(_seed * 7.3f, 1f));
                _next = now + 4f + _seed % 14f;
                _headNext = now + 3f + _seed % 7f;
            }
            bool calm = now - _calmFrom > CalmAfter && now - lastWound > CalmAfter;
            if (_busy)
            {
                if (_sitUntil > 0f)
                {
                    if (_anim.CurrentClip == "sitdown0" && _anim.CurrentStopped) { _anim.Play(true, "sitting0"); _anim.Silent = true; }
                    else if (_anim.CurrentClip == "sitting0" && (now > _sitUntil || !calm)) { _anim.PlayOnce("standup0"); _anim.Silent = true; _sitUntil = 0f; }
                    return;
                }
                if (!_anim.CurrentStopped && calm) return;
                _busy = false;
                _next = now + Random.Range(9f, 24f);
                EntityView.PlayStanding(_anim, set);
            }
            if (_stand != _anim.CurrentClip || _stand == null) _stand = _anim.CurrentClip;
            float length = _anim.Length(_stand);
            bool brief = length > 0.2f && length < ShortClip;
            float drift = Mathf.PerlinNoise(_seed, now * 0.13f) - 0.5f;
            _anim.Pace(_own * (brief ? ShortClipPace * (1f + 0.3f * drift) : 1f + 0.06f * drift));
            if (calm && set == 0 && now >= _next && (_extras.Length > 0 || _sits))
            {
                int pick = Random.Range(0, _extras.Length + (_sits ? 1 : 0));
                if (pick < _extras.Length) _anim.PlayOnce(_extras[pick]);
                else { _anim.PlayOnce("sitdown0"); _sitUntil = now + Random.Range(_restLeast, _restMost); }
                _anim.Silent = true;
                _busy = true;
                return;
            }
            if (_anim.HeadBone < 0) return;
            if (!calm || !HeadTurns) _headGoal = 0f;
            else if (now >= _headNext)
            {
                bool back = _headGoal != 0f;
                _headGoal = back ? 0f : Random.Range(6f, 13f) * (Random.value < 0.5f ? -1f : 1f);
                _headNext = now + (back ? Random.Range(5f, 13f) : Random.Range(2f, 4.5f));
            }
            _anim.HeadYaw = Mathf.SmoothDamp(_anim.HeadYaw, _headGoal, ref _headPace, 0.55f, 25f);
        }
    }
}
