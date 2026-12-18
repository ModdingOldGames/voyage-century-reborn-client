using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Game;
using UnityEngine;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        sealed partial class Folk { public Sitter Sitting; }

        sealed class Sitter
        {
            public Seat Seat;
            public float Since, Left = -1f, Depth, RiseFrom;
            public bool WalkingAway;
            public Vector3 From, Floor;
            public Quaternion Facing;
        }
        readonly Dictionary<EntityView, Sitter> _sitters = new Dictionary<EntityView, Sitter>();
        readonly List<EntityView> _gone = new List<EntityView>();

        void ClearSeating()
        {
            foreach (var pair in _sitters)
                if (pair.Key && pair.Key.Animator) pair.Key.Animator.SetHandsFree(false);
            _sitters.Clear(); _gone.Clear();
        }

        static Sitter Approach(Seat seat, Transform person)
        {
            var floor = new Vector3(seat.Stand.x, GroundAt(seat.Stand, seat.Pos.y, true), seat.Stand.y);
            return new Sitter
            {
                Seat = seat,
                From = (person.position - floor).sqrMagnitude < 5f ? person.position : floor,
                Floor = floor,
                Facing = person.rotation,
                Since = Time.time
            };
        }

        static void Rise(Sitter s)
        {
            if (s.Left >= 0) return;
            s.Left = Time.time;
            s.RiseFrom = s.Depth;
        }

        Seat Under(EntityView v)
        {
            var (x, z) = v.Entity.PositionAt(GameClient.Now);
            foreach (var s in _seats)
                if ((XZ(s.Pos) - new Vector2(x, z)).sqrMagnitude < .09f) return s;
            return null;
        }

        // The placement and 401 arrive before the delayed 105 hold. Intercept
        // only furniture actions; ordinary floor rest keeps its original clips.
        internal bool ChairAction(EntityView v, bool down)
        {
            if (!v || !v.Animator || v.Entity == null || v.IsShip || _seats.Count == 0) return false;
            if (!down)
            {
                if (!_sitters.TryGetValue(v, out var seated) || seated.Seat.Kind == "floor") return false;
                Rise(seated);
                return true;
            }
            var seat = Under(v);
            if (seat == null || seat.Kind == "floor" || !v.Animator.HasClip(ChairSitClip)) return false;
            if (seat.By != null) StandUp(seat.By);
            _sitters[v] = Approach(seat, v.transform);
            return true;
        }

        static float Ease(float from, float to, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));

        // Root animation in world space. Keep the pelvis at standing height
        // during the step and turn, then lower it onto the seat as knees fold.
        // Recompute the compensation from this frame's bones, never the first
        // frame of a blended clip (which differs across skins and weapons).
        static void PoseChair(Sitter s, Transform root, ActorAnimator a, Vector3 exit, Quaternion facing)
        {
            var seat = s.Seat;
            float duration = Mathf.Max(.12f, SitBlendTime);
            bool rise = s.Left >= 0f;
            float t = rise ? Mathf.Clamp01((Time.time - s.Left) / (s.WalkingAway ? .55f : duration)) :
                         Mathf.Clamp01((Time.time - s.Since) / (duration + .36f));
            float depth = s.Depth = rise ? s.RiseFrom * (1 - Ease(.04f, .78f, t)) : Ease(.3f, .93f, t);
            var rot = Quaternion.Euler(0, seat.Yaw, 0);
            root.rotation = rise ? Quaternion.Slerp(rot, facing, Ease(.38f, 1, t)) : Quaternion.Slerp(s.Facing, rot, Ease(0, .41f, t));
            Vector3 foot = rise ? Vector3.Lerp(s.Floor, exit, Ease(.32f, 1, t)) : Vector3.Lerp(s.From, s.Floor, Ease(0, .41f, t));
            if (a.Bones == null || a.Bones.Count == 0) return;
            // Do not blend through sitting0, the cross-legged ground pose.
            a.SetHandsFree(true);
            if (depth < 1) a.Overlay("standing0", Time.time, rise ? 1 - Ease(.66f, 1, t) : 1);
            a.Overlay(ChairSitClip, Time.time, depth);
            var hips = a.Bones[0];
            float lean = Mathf.Sin(depth * Mathf.PI);
            if (lean > 0) hips.rotation = Quaternion.AngleAxis(lean * 9f, root.right) * hips.rotation;
            Vector3 anchor = SeatRoot(seat, root.InverseTransformPoint(hips.position));
            // An intermediate forward weight shift before committing to the cushion.
            var p = Vector3.Lerp(foot, anchor, depth) + rot * Vector3.forward * (.065f * lean);
            p.y = Mathf.Lerp(foot.y, anchor.y, depth);
            root.position = p;
            if (depth > 0) PlantFeet(a, root, s, depth);
        }

        // Standard man/woman Biped chain. The stock clip assumes a taller
        // chair than many stone steps. Fold the legs to the local floor.
        static void PlantFeet(ActorAnimator a, Transform root, Sitter s, float depth)
        {
            var bones = a.Bones;
            if (bones.Count < 12) return;
            for (int i = 4; i <= 8; i += 4)
            {
                var thigh = bones[i]; var leg = bones[i + 1]; var foot = bones[i + 2]; var toe = bones[i + 3];
                if (foot.parent != leg || leg.parent != thigh || toe.parent != foot) continue;
                float side = i == 4 ? 1 : -1;
                Vector3 ideal = s.Seat.Pos + root.right * (side * .16f) + root.forward * .47f;
                ideal.y = s.Floor.y + .135f;
                var dir = toe.position - foot.position;
                float w = Ease(0, .64f, depth);
                Vector3 target = Vector3.Lerp(foot.position, ideal, w);
                Reach(thigh, leg, foot, target, root.forward + root.right * (side * .21f));
                Aim(foot, toe.position - foot.position, Vector3.Lerp(dir, root.forward * .188f - Vector3.up * .123f, w));
            }
        }

        void SeatFolk(Folk f)
        {
            var s = f.Sitting;
            var t = f.Root.transform;
            PoseChair(s, t, f.A, s.Floor, Quaternion.Euler(0, s.Seat.Yaw, 0));
            f.P = XZ(t.position); f.Y = t.position.y;
            f.Face = f.Yaw = t.eulerAngles.y;
        }

        void SeatViews()
        {
            var wc = WorldController.Instance;
            if (!wc) return;
            foreach (var pair in wc.Views)
            {
                var v = pair.Value;
                if (!v || !v.Animator || v.Entity == null ||
                    (v.Entity.Category != EntityCategory.Self && v.Entity.Category != EntityCategory.Player)) continue;
                _sitters.TryGetValue(v, out var s);
                if (v.State == "sit")
                {
                    var seat = Under(v);
                    if (seat != null && (s == null || s.Seat != seat))
                    {
                        if (seat.By != null) StandUp(seat.By);
                        s = _sitters[v] = Approach(seat, v.transform);
                    }
                }
                if (s == null) continue;
                bool moving = v.Entity.IsMoving(GameClient.Now);
                if (s.Seat.Kind == "floor")
                {
                    if (v.State != "sit") { _sitters.Remove(v); continue; }
                    v.transform.rotation = Quaternion.Euler(0, s.Seat.Yaw, 0);
                    if (v.Animator.Bones.Count > 0)
                        v.transform.position = SeatRoot(s.Seat, v.transform.InverseTransformPoint(v.Animator.Bones[0].position));
                    continue;
                }
                // A short move can end before the stand finishes. Keep the
                // faster blend in that case so the knees never bend again.
                s.WalkingAway |= moving;
                if (moving || Under(v) != s.Seat || v.State != "sit" && Time.time - s.Since > 1.8f) Rise(s);
                if (s.Left >= 0 && Time.time - s.Left >= (s.WalkingAway ? .55f : SitBlendTime))
                {
                    v.Animator.SetHandsFree(false);
                    _sitters.Remove(v);
                    continue;
                }
                PoseChair(s, v.transform, v.Animator, v.transform.position, v.transform.rotation);
            }
            _gone.Clear();
            foreach (var kv in _sitters)
                if (!kv.Key || kv.Key.Entity == null || wc.ViewOf(kv.Key.Entity.Id) != kv.Key) _gone.Add(kv.Key);
            foreach (var v in _gone) _sitters.Remove(v);
        }
    }
}
