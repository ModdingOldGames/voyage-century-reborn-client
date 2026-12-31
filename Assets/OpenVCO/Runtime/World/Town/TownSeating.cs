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

        sealed partial class Sitter
        {
            public Seat Seat;
            public float Since, Left = -1f, Depth, RiseFrom, Side, Entry;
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

        // Use the exposed end of the bench. On a continuous row favour
        // the nearer end, avoiding a scoot through an occupied neighbour.
        Vector2 Entry(Seat seat, Vector2 from)
        {
            if (seat.Kind != "bench" || _grid == null) return seat.Stand;
            var q = Quaternion.Euler(0, seat.Yaw, 0);
            var right = XZ(q * Vector3.right);
            var centre = XZ(seat.Pos);
            var forward = XZ(q * Vector3.forward);
            bool atTable = Vector2.Dot(seat.Stand - centre, forward) < .1f;
            var front = centre + forward * (atTable ? -.07f : Mathf.Max(.63f, seat.FootReach + .08f));
            float best = float.MaxValue;
            Vector2 result = seat.Stand;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var side = right * sign;
                float penalty = 0;
                foreach (var other in _seats)
                {
                    if (other == seat || other.Kind != "bench") continue;
                    if ((XZ(other.Pos) - centre - side * .56f).sqrMagnitude < .065f)
                        penalty += other.Held || other.By != null ? 16 : 1;
                }
                for (int i = 0; i < 3; i++)
                {
                    var p = front + side * (atTable ? .61f + i * .12f : .61f - i * .15f);
                    if (!_grid.IsWalkable(p.x, p.y) || !_grid.LineOfSight(p.x, p.y, seat.Stand.x, seat.Stand.y)) continue;
                    float score = penalty + Vector2.Distance(p, from) * .25f + i * .34f;
                    if (score < best) { result = p; best = score; }
                }
            }
            return result;
        }

        static Sitter Approach(Seat seat, Transform person)
        {
            var floor = new Vector3(seat.Stand.x, GroundAt(seat.Stand, seat.Pos.y, true), seat.Stand.y);
            var rot = Quaternion.Euler(0, seat.Yaw, 0);
            float across = 0;
            if (seat.Kind == "bench")
            {
                var side = rot * Vector3.right;
                float dx = Vector3.Dot(person.position - seat.Pos, side);
                across = Mathf.Clamp(dx, -.58f, .58f);
                if (Mathf.Abs(across) < .16f)
                {
                    float sign = Vector3.Dot(person.forward, side) >= 0 ? -1 : 1;
                    across = sign * .42f;
                }
            }
            return new Sitter
            {
                Seat = seat,
                From = (person.position - floor).sqrMagnitude < 5f ? person.position : floor,
                Floor = floor,
                Side = across,
                Facing = person.rotation,
                Since = Time.time
            };
        }

        // Match the server's hold before the first walking leg. The last
        // frames already have both feet on the floor when that packet arrives.
        const float BenchExit = 1.54f;
        static float ExitTime(Sitter s) => s.Seat.Ledge ? LedgeExit(s) : s.Seat.Kind == "bench" ? BenchExit :
            s.WalkingAway ? .59f : Mathf.Max(.12f, SitBlendTime);

        void Rise(Sitter s)
        {
            if (s.Left >= 0) return;
            if (s.Seat.Ledge) RiseFromLedge(s);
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
            PrepareLedge(_sitters[v] = Approach(seat, v.transform), null);
            return true;
        }

        static float Ease(float from, float to, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));

        // The leg chains are planted independently of the sitting clip's
        // authored chair height. The hips never travel through the seat edge.
        static void PoseChair(Sitter s, Transform root, ActorAnimator a, Vector3 exit, Quaternion facing, EntityView player = null)
        {
            var bones = a.Bones;
            if (bones == null || bones.Count == 0) return;
            var seat = s.Seat;
            var rot = Quaternion.Euler(0, seat.Yaw, 0);
            var right = rot * Vector3.right;
            var forward = rot * Vector3.forward;
            bool rise = s.Left >= 0;
            bool bench = seat.Kind == "bench";
            float duration = Mathf.Max(.12f, SitBlendTime);
            float t = rise ? Mathf.Clamp01((Time.time - s.Left) / ExitTime(s)) :
                Mathf.Clamp01((Time.time - s.Since) / (duration + (bench ? .84f : .52f)));
            float entry = rise ? s.Entry : (s.Entry = t);
            float turn = Ease(0, .29f, entry);
            bool gettingUp = bench && rise && s.RiseFrom > .7f;
            bool behind = Vector3.Dot(s.Floor - seat.Pos, forward) < .1f;
            float leave = gettingUp ? Ease(behind ? .49f : .665f, .977f, t) : rise ? Ease(.44f, 1, t) : 0;
            // Shift to the end of the bench before lifting off it. Keep the
            // standing and seated clips independent of the walk destination.
            float thrust = gettingUp ? Ease(.26f, .71f, t) : Ease(.08f, .75f, t);
            float shuffle = gettingUp ? Ease(.02f, .31f, t) : 0;
            float tip = gettingUp ? Ease(.05f, .34f, t) * (1 - Ease(.36f, .7f, t)) : 0;
            float depth = s.Depth = rise ? s.RiseFrom * (1 - thrust) : Ease(.26f, bench ? .7f : .84f, t);
            float scoot = Ease(.68f, .985f, entry);
            float rock = Mathf.Sin(scoot * Mathf.PI) * (1 - leave) + Mathf.Sin(shuffle * Mathf.PI) * scoot;
            float clear = gettingUp ? shuffle : rise && behind ? Ease(.02f, .47f, t) * (1 - leave) : 0;
            float across = s.Side * ((1 - scoot) * .41f + (behind ? .68f : .38f) * clear * scoot);
            float fold = Mathf.Sin(depth * Mathf.PI);
            float planted = seat.FootReach;

            root.rotation = Quaternion.Slerp(Quaternion.Slerp(s.Facing, rot, turn), facing, leave);
            // The hips turn toward the clear end as the trailing foot comes
            // around. Release the turn on the last settling step.
            if (gettingUp && behind)
                root.rotation *= Quaternion.Euler(0, Mathf.Sign(s.Side) * 62 * Ease(.31f, .68f, t) * (1 - leave), 0);
            // The palms brace the thighs through entry and exit. Once settled,
            // a player with a wearable weapon can use Z without moving the legs.
            bool armedSeat = !rise && t >= 1f && player && player.State == "sit" &&
                player.TryGetComponent<SheathedWeapon>(out var worn) && worn.Has && !PlayerSmoke.Wanted(player.Entity);
            a.SetHandsFree(!armedSeat);
            if (armedSeat) a.MarkChair();
            if (depth < 1) a.Overlay("standing0", Time.time, 1 - leave);
            a.Overlay(ChairSitClip, Time.time, depth);
            var hips = bones[0];
            var rest = Fit(seat.Kind);
            var ready = seat.Pos + forward * (behind ? .285f : planted + .055f);
            ready.y = s.Floor.y;
            var start = Vector3.Lerp(s.From, ready + right * (s.Side * .72f), turn);
            // Lead around the end when the agreed stand point is in
            // the aisle behind the seat, as on most tavern benches.
            if (gettingUp)
                start = ready + right * s.Side * (behind ? 1.25f : .48f);
            else if (bench && behind)
                start += right * s.Side * (.52f * Mathf.Sin(turn * Mathf.PI) + clear * .84f);
            var anchor = seat.Pos + forward * (rest.x + Mathf.Max(0, planted - .56f) * .31f) + right * across + Vector3.up * rest.y;
            // Sit back, transfer weight to the seat, unweight one hip to
            // shuffle sideways. The stand starts with the chest over the feet.
            var standing = start + (hips.position - root.position);
            var pelvis = Vector3.Lerp(standing, anchor, depth);
            if (behind && rise && bench && !gettingUp)
            {
                // Step out on the same end before following the server into
                // the rear aisle, even when the movement command is short.
                pelvis += right * s.Side * (.56f * Mathf.Sin(leave * Mathf.PI));
            }
            pelvis += Vector3.up * (.028f * rock - .046f * fold)
                + forward * (.081f * fold + .026f * rock + (behind ? .029f : .091f) * tip);
            root.position = Vector3.Lerp(pelvis - (hips.position - root.position), exit, leave);
            if (gettingUp && behind)
                root.position += right * s.Side * (.56f * Mathf.Sin(leave * Mathf.PI));
            if (bones.Count < 16 || leave >= 1) return;
            float hinge = (behind ? 15 : rise ? 35 : 28) * fold + rock * 9;
            if (gettingUp) hinge = (behind ? 15 : 30) * tip + fold * 8 + rock * 5;
            Bend(bones[3], right, hinge * .67f, Vector3.up);
            Bend(bones[12], right, hinge * .33f, Vector3.up);
            Bend(bones[13], forward, rock * Mathf.Sign(s.Side) * 6, Vector3.up);
            Bend(bones[15], right, -hinge * .54f, forward);
            Bend(bones[15], Vector3.up, -s.Side * 32 * rock, forward);
            for (int i = 4; i <= 8; i += 4)
            {
                var thigh = bones[i]; var leg = bones[i + 1]; var foot = bones[i + 2]; var toe = bones[i + 3];
                if (foot.parent != leg || leg.parent != thigh || toe.parent != foot) continue;
                float side = i == 4 ? 1 : -1;
                bool near = side * s.Side > 0;
                float step = near ? Ease(.02f, .21f, entry) : Ease(.12f, .33f, entry);
                float slide = near ? Ease(.8f, 1, entry) : Ease(.63f, .85f, entry);
                float offset = s.Side * (.53f * (1 - slide) + clear * 1.12f);
                float footDepth = behind ? Mathf.Lerp(.315f, planted, depth) : planted;
                Vector3 plantedAt = seat.Pos + right * (side * .163f + offset) + forward * (footDepth + side * .029f);
                plantedAt.y = s.Floor.y + .136f + .082f * Mathf.Sin(step * Mathf.PI)
                    + Mathf.Abs(s.Side) * .108f * Mathf.Sin(slide * Mathf.PI);
                var dir = toe.position - foot.position;
                var target = Vector3.Lerp(s.From + s.Facing * new Vector3(side * .1f, .136f, -.062f), plantedAt, step);
                if (bench && behind)
                    target += right * s.Side * (.5f * Mathf.Sin(step * Mathf.PI));
                float lockFoot = 1 - leave;
                if (gettingUp)
                {
                    // Plant one foot under the knee, advance the other, then
                    // push off. The outside boot leads around a table bench.
                    float tuck = near ? Ease(.015f, .2f, t) : Ease(.135f, .315f, t);
                    float stride = near ? Ease(.435f, .871f, t) : Ease(.567f, .976f, t);
                    float distance = behind ? .31f : Mathf.Max(.47f, planted - .014f);
                    var baseFoot = seat.Pos + forward * (Mathf.Lerp(planted, distance, tuck) + side * .029f);
                    var lane = s.Side * (behind ? 1.14f : .48f);
                    baseFoot += right * (side * .163f + Mathf.Lerp(s.Side * .53f * (1 - slide), lane, tuck));
                    baseFoot.y = s.Floor.y + .136f;
                    Vector3 home = s.Floor + facing * new Vector3(side * .102f, .136f, -.06f);
                    target = Vector3.Lerp(baseFoot, home, stride);
                    if (behind)
                        target += right * (s.Side * .64f * Mathf.Sin(stride * Mathf.PI));
                    target.y += .061f * Mathf.Sin(tuck * Mathf.PI) + .108f * Mathf.Sin(stride * Mathf.PI);
                    lockFoot = 1 - Ease(.905f, 1, t);
                }
                target = Vector3.Lerp(foot.position, target, lockFoot);
                Reach(thigh, leg, foot, target, root.forward + root.right * side * .31f);
                Aim(foot, toe.position - foot.position, Vector3.Lerp(dir, root.forward * .19f + right * side * .043f - Vector3.up * .123f, lockFoot));
                // The original idle holds one fist in mid air. Brace each
                // thigh above the knee during the transfer and relax on it.
                if (bones.Count < 26) continue;
                int j = i == 4 ? 17 : 22;
                var arm = bones[j]; var elbow = bones[j + 1]; var hand = bones[j + 2]; var finger = bones[j + 3];
                if (hand.parent != elbow || elbow.parent != arm || finger.parent != hand) continue;
                float brace = gettingUp ? 1 - Ease(.31f, .63f, t) : Ease(.06f, .54f, depth);
                if (brace <= 0) continue;
                var palm = Vector3.Lerp(thigh.position, leg.position, .57f)
                    + Vector3.up * .125f + right * (side * .063f);
                Vector3 fingers = Vector3.Lerp(finger.position - hand.position, forward * .124f - right * (side * .046f) - Vector3.up * .04f, brace);
                Reach(arm, elbow, hand, Vector3.Lerp(hand.position, palm, brace), right * side * .72f - forward - Vector3.up * .55f);
                Aim(hand, finger.position - hand.position, fingers);
            }
        }

        void SeatFolk(Folk f)
        {
            var s = f.Sitting;
            var t = f.Root.transform;
            if (s.Seat.Ledge) PoseLedge(s, t, f.A, f.Data?.Skeleton?.Bindposes, s.Floor, t.rotation, f);
            else PoseChair(s, t, f.A, s.Floor, Quaternion.Euler(0, s.Seat.Yaw, 0));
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
                    // a townsman the server seats (action 105 on a seat, Zita Corradi in Athens) sits like a player
                    (v.Entity.Category != EntityCategory.Self && v.Entity.Category != EntityCategory.Player && v.Entity.Category != EntityCategory.Npc)) continue;
                _sitters.TryGetValue(v, out var s);
                if (v.State == "sit")
                {
                    var seat = Under(v);
                    if (seat != null && (s == null || s.Seat != seat))
                    {
                        if (seat.By != null) StandUp(seat.By);
                        s = _sitters[v] = Approach(seat, v.transform);
                        PrepareLedge(s, null);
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
                if (s.Left >= 0 && Time.time - s.Left >= ExitTime(s))
                {
                    v.Animator.SetHandsFree(false);
                    _sitters.Remove(v);
                    continue;
                }
                if (s.Seat.Ledge) PoseLedge(s, v.transform, v.Animator, null, v.transform.position, v.transform.rotation, null);
                else PoseChair(s, v.transform, v.Animator, v.transform.position, v.transform.rotation, v);
            }
            _gone.Clear();
            foreach (var kv in _sitters)
                if (!kv.Key || kv.Key.Entity == null || wc.ViewOf(kv.Key.Entity.Id) != kv.Key) _gone.Add(kv.Key);
            foreach (var v in _gone) _sitters.Remove(v);
        }
    }
}
