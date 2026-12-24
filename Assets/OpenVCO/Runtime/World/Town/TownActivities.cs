using System.Collections.Generic;
using OpenVCO.Client.World;
using OpenVCO.Game;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        sealed class IdleGesture
        {
            public string Kind;
            public float Since, Duration;
            public GameObject Item;
            public bool FromPlate;
            public Folk Mate; public bool OneHanded; public float Cycle, Held;
        }

        sealed partial class Folk
        {
            public IdleGesture Gesture;
            public float NextGesture = Time.time + Random.Range(2f, 9f);
            public int Meals;
        }

        // Reuse the same post-animation posing on real, stationary service NPCs.
        // Never write an action to their entity or delay a dialogue response.
        readonly Dictionary<EntityView, Folk> _services = new Dictionary<EntityView, Folk>();

        void ClearActivities()
        {
            foreach (var pair in _services)
            {
                if (pair.Key) pair.Key.FinishingIdle = false;
                EndGesture(pair.Value);
            }
            _services.Clear(); _tablesDone = false;
        }

        void ServiceIdles()
        {
            var wc = WorldController.Instance;
            if (!wc || Client?.World?.Self == null) return;
            Vector2 me = SelfPos(Client);
            foreach (var kv in wc.Views)
            {
                var v = kv.Value;
                if (!v || v.Entity == null || v.Entity.Category != EntityCategory.Npc || v.IsShip ||
                    EntityView.ModelOf(v.Entity) / 100000 != 32 || !v.Animator || !v.Animator.isActiveAndEnabled ||
                    v.BodyData == null || v.Animator.Bones.Count < 25 || (XZ(v.transform.position) - me).sqrMagnitude > 38 * 38) continue;
                if (!_services.TryGetValue(v, out var f) || f.A != v.Animator)
                {
                    if (f != null) EndGesture(f);
                    _services[v] = f = new Folk
                    {
                        A = v.Animator,
                        Root = v.gameObject,
                        Data = v.BodyData,
                        Loaded = true,
                        NextGesture = Time.time + Random.Range(3f, 26f)
                    };
                }
                if (v.State != "stand" || v.Entity.Int("Dead") != 0)
                {
                    if (f.Gesture != null) EndGesture(f);
                    v.FinishingIdle = false;
                    f.NextGesture = Time.time + 7f;
                    continue;
                }
                if (f.Gesture == null && v.Listener == null && Time.time >= f.NextGesture)
                {
                    int i = Random.Range(0, 10);
                    string choice = i < 5 ? "Look" : i < 7 ? "Yawn" : i == 7 ? "Bread" : i == 8 ? "Cheese" : "Bottle";
                    StartGesture(f, choice, false);
                }
                if (f.Gesture != null) PoseGesture(f);
                v.FinishingIdle = f.Gesture != null;
            }
            _gone.Clear();
            foreach (var pair in _services)
            {
                var v = pair.Key;
                if (v && v.Animator && v.Animator.isActiveAndEnabled && v.Entity != null &&
                    wc.ViewOf(v.Entity.Id) == v && (XZ(v.transform.position) - me).sqrMagnitude <= 38 * 38) continue;
                if (v) v.FinishingIdle = false;
                EndGesture(pair.Value);
                _gone.Add(v);
            }
            foreach (var v in _gone) _services.Remove(v);
        }

        void AnimateIdle(Folk f)
        {
            if (f.Gesture?.Kind == "Pipe") { PosePipe(f); return; }
            if (f.State == State.Chat && f.Gesture == null && Time.time >= f.NextGesture)
            {
                f.NextGesture = Time.time + Random.Range(6f, 15f);
                if (TakePipe(f)) return;
            }
            bool sitting = f.State == State.Sit;
            if (!sitting && (f.State != State.Idle || f.Leader != null || OnDuty(f) || f.Seat != null ||
                f.Role == Role.Dancer || f.Role == Role.Singer || f.Role == Role.Barmaid))
            {
                if (f.Gesture != null) EndGesture(f);
                return;
            }
            if (f.Gesture != null) { PoseGesture(f); return; }
            if (Time.time < f.NextGesture || sitting && (f.Step == 0 || f.Sitting != null && f.Sitting.Depth < 1f)) return;
            if ((sitting ? f.SitUntil : f.Until) - Time.time < 3.6f) return;
            if (Random.value < .7f && TakePipe(f)) return;
            if (sitting && f.Seat != null && f.Seat.Outside && Random.value < .6f && SeatTalk(f)) return;
            bool patron = f.Role == Role.BarPatron || f.Role == Role.Drinker;
            bool served = sitting && f.Seat != null && f.Seat.Plate;
            int roll = Random.Range(0, 10);
            string kind;
            if (served && (f.Meals % 3 == 0 || roll < 3))
                kind = f.Seat.Plate.name == "Fruit" ? "Fruit bite" : f.Seat.Plate.name == "Stew" ? "Spoon" : "Meat";
            else if (patron && (roll >= 4 || !sitting)) kind = "Wine";
            else if (sitting && roll < (f.Seat != null && f.Seat.Outside ? 2 : 5)) kind = "Book";
            else if (sitting && roll < 5) kind = "Look";
            else kind = roll == 5 ? "Look" : roll == 6 ? "Yawn" : roll == 7 ? "Bottle" : roll == 8 ? "Bread" : roll == 9 ? "Cheese" : "Meat";
            if (f.Parasol != null || f.Lantern != null || f.Monk != null) kind = "Look"; // the right hand is taken; and no monk eats or drinks in the street
            if (f.Role == Role.Child && kind != "Look" && kind != "Yawn") kind = "Bread"; // no bottle and no tavern fare
            StartGesture(f, kind, served && (kind == "Fruit bite" || kind == "Spoon" || kind == "Meat"));
        }

        void StartGesture(Folk f, string kind, bool fromPlate, float seconds = 0f, Folk mate = null)
        {
            f.NextGesture = Time.time + Random.Range(12f, 27f);
            if (!RigOf(f).Ok) return;
            float duration = seconds > 0f ? seconds : kind == "Book" ? Random.Range(10f, 19f) : kind == "Yawn" ? 3.1f : kind == "Look" ? 3.45f : 4.55f;
            f.Meals++;
            var g = f.Gesture = new IdleGesture { Kind = kind, Duration = duration, Since = Time.time, FromPlate = fromPlate, Mate = mate, OneHanded = f.Parasol != null || f.Lantern != null };
            if (kind != "Look" && kind != "Yawn" && mate == null)
            {
                g.Item = kind == "Wine" && f.Bottle ? f.Bottle : TownProps.Make(kind, f.Root.transform);
                g.Item.transform.localScale = Vector3.one * .001f;
                g.Item.SetActive(true);
                f.Parts = null;
            }
            if (f.State == State.Sit)
            {
                f.SitUntil = Mathf.Max(f.SitUntil, Time.time + duration + .6f);
                f.NextGesture = Time.time + duration + Random.Range(5f, 14f);
            }
            else f.Until = Mathf.Max(f.Until, Time.time + duration + .25f);
        }

        void EndGesture(Folk f)
        {
            var item = f.Gesture?.Item;
            if (item)
            {
                if (item == f.Bottle) item.SetActive(false);
                else Destroy(item);
                f.Parts = null;
            }
            f.Gesture = null;
        }

        // 0.70 wine bottle 4000219 has a modelling pivot away from its grip.
        // Normalise by mesh extents and identify the neck by the narrower end.
        static void FitBottle(GameObject go)
        {
            var t = go.transform;
            var v = new List<Vector3>();
            var box = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                foreach (var vert in mf.sharedMesh.vertices)
                {
                    var p = t.InverseTransformPoint(mf.transform.TransformPoint(vert));
                    if (v.Count == 0) box = new Bounds(p, Vector3.zero); else box.Encapsulate(p);
                    v.Add(p);
                }
            }
            if (v.Count == 0) return;
            int axis = box.size.y > box.size.x ? 1 : 0;
            if (box.size.z > box.size[axis]) axis = 2;
            // The wine model is tilted even in object space. Its narrow
            // lip is offset from the bounds centre; compare end diameters
            // about their own centres and align the line between them.
            Bounds End(float sign)
            {
                bool started = false;
                var slice = new Bounds();
                foreach (var p in v)
                    if (sign * (p[axis] - box.center[axis]) > .68f * box.extents[axis])
                    {
                        if (!started) { slice = new Bounds(p, Vector3.zero); started = true; }
                        else slice.Encapsulate(p);
                    }
                return slice;
            }
            var hi = End(1); var lo = End(-1);
            var dir = hi.center - lo.center;
            if (hi.size.sqrMagnitude > lo.size.sqrMagnitude) dir = -dir;
            if (dir.sqrMagnitude < 1e-6f) return;
            var rotation = Quaternion.Euler(BottleEuler) * Quaternion.FromToRotation(dir, Vector3.up);
            var mid = (hi.center + lo.center) * .5f;
            float top = float.MinValue, bottom = float.MaxValue;
            foreach (var p in v)
            {
                float y = (rotation * (p - mid)).y;
                top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y);
            }
            float scale = .294f / Mathf.Max(.001f, top - bottom);
            t.localScale = Vector3.one * scale;
            t.localRotation = rotation;
            t.localPosition = Vector3.up * (.17f - top * scale) + BottleOffset - rotation * (mid * scale);
        }

        static void Bend(Transform bone, Vector3 axis, float degrees, Vector3 direction)
        {
            if (bone) Aim(bone, direction, Quaternion.AngleAxis(degrees, axis) * direction);
        }

        static void PoseArm(CarryRig r, Transform root, int i, Vector3 point, Vector3 dir, float weight)
        {
            var a = r.Upper[i]; var b = r.Fore[i]; var c = r.Hand[i];
            var qa = a.localRotation; var qb = b.localRotation; var qc = c.localRotation;
            Grip(r, root, i, point, dir);
            a.localRotation = Quaternion.Slerp(qa, a.localRotation, weight);
            b.localRotation = Quaternion.Slerp(qb, b.localRotation, weight);
            c.localRotation = Quaternion.Slerp(qc, c.localRotation, weight);
        }

        void PoseGesture(Folk f)
        {
            var g = f.Gesture;
            float t = (Time.time - g.Since) / g.Duration;
            if (t >= 1) { EndGesture(f); return; }
            var rig = f.Rig;
            var root = f.Root.transform;
            var up = Vector3.up; var front = root.forward; var right = root.right;
            var neck = rig.Shoulders;
            var bones = f.A.Bones;
            var head = bones.Count > 15 && bones[15].parent == neck ? bones[15] : neck;
            float w = Ease(0, .17f, t) * (1 - Ease(.83f, 1, t));
            float bite = Ease(.25f, .46f, t) * (1 - Ease(.57f, .78f, t));
            float sip = Ease(.36f, .51f, t) * (1 - Ease(.58f, .72f, t));
            bool drink = g.Kind == "Wine" || g.Kind == "Bottle";
            if (g.Kind == "Look")
            {
                float turn = w * (33 - 66 * Ease(.35f, .7f, t));
                Bend(neck, up, turn * .48f, front);
                Bend(head, up, turn * .62f, front);
                return;
            }
            if (g.Mate != null) { PoseSeatTalk(g, rig, root, neck, head, t); return; }
            if (g.Kind == "Book")
            {
                float read = Ease(.01f, .09f, t) * (1 - Ease(.91f, .99f, t));
                Bend(head, right, read * 25, front);
                Bend(head, up, Mathf.Sin(t * 27) * 7 * read, front);
                var centre = neck.position + front * .369f - up * (.23f + .14f * (1 - read) + .012f * Mathf.Sin(t * 25));
                if (f.Seat?.Plate) centre.y = Mathf.Max(centre.y, f.Seat.Plate.transform.position.y + .18f);
                var rot = root.rotation * Quaternion.Euler(-33, 0, Mathf.Sin(t * 16) * 3);
                g.Item.transform.SetPositionAndRotation(centre, rot);
                g.Item.transform.localScale = Vector3.one * read;
                for (int i = 0; i < 2; i++)
                    PoseArm(rig, root, i, centre + rot * new Vector3(i == 0 ? .161f : -.161f, -.044f, -.067f), front, read);
                return;
            }
            float dip = g.FromPlate ? Ease(0, .18f, t) * (1 - Ease(.22f, .43f, t)) + Ease(.59f, .78f, t) * (1 - Ease(.8f, 1, t)) : 0;
            foreach (var spine in rig.Spine)
                Bend(spine, right, (dip * 24 + 3 * w) / rig.Spine.Count, up);
            float tilt = drink ? -17 * sip : g.Kind == "Yawn" ? -14 * bite : 8 * bite + dip * 17 + 2 * Mathf.Sin(38 * t) * w;
            Bend(head, right, tilt, front);
            var mouth = rig.MouthLocal.HasValue ? head.TransformPoint(rig.MouthLocal.Value) :
                head.position + front * .115f + up * (.018f - .001f * tilt);
            if (g.Kind == "Yawn")
            {
                PoseArm(rig, root, 0, mouth + right * .081f + front * .05f - up * .063f, up - right * .6f, w);
                return;
            }
            // Drive the rim or bite point to the moving lips. The wrist
            // follows an arc, with the elbow lifting as the bottle tips.
            bool spoon = g.Kind == "Spoon";
            bool meat = g.Kind == "Meat";
            float reach = drink ? .169f : spoon ? .177f : meat ? .116f : g.Kind == "Bread" ? .06f : .044f;
            float offset = meat ? .031f : g.Kind == "Bread" || g.Kind == "Cheese" ? .038f : g.Kind == "Fruit bite" ? .022f : 0;
            float pitch = drink ? -23f * bite - 76f * sip : -43f * bite;
            // Keep the bowl upright. Scoop across the plate from the right,
            // then turn the handle horizontally rather than flipping it over.
            var angle = spoon ? root.rotation * Quaternion.Euler(-87f - 27f * dip, 110f * (1 - bite), 0)
                : root.rotation * Quaternion.Euler(pitch, -6, 8);
            Vector3 start = neck.position + front * .332f + right * .229f - up * .345f;
            if (f.Seat?.Plate) start.y = Mathf.Max(start.y, f.Seat.Plate.transform.position.y + (drink ? .16f : .12f));
            if (g.FromPlate && f.Seat?.Plate)
            {
                var dish = f.Seat.Plate.transform.position + up * .078f - front * .045f + right * .049f;
                start = Vector3.Lerp(start, spoon ? dish - angle * up * .157f : dish, dip);
            }
            var finish = mouth + front * (drink ? -.008f : .01f) - angle * up * reach;
            var at = Vector3.Lerp(start, finish, bite) + front * (.053f * Mathf.Sin(Mathf.PI * bite));
            float size = g.FromPlate && !spoon ? Ease(.16f, .23f, t) * (1 - Ease(.53f, .62f, t)) :
                Ease(.04f, .16f, t) * (1 - Ease(.82f, .96f, t));
            if (g.Item)
            {
                var frame = spoon ? root.rotation * Quaternion.Euler(9f * dip - 24f * bite, -26f - 23f * bite, -23f)
                    : angle * Quaternion.Euler(0, -23f - 27f * bite, 0);
                var pole = right * (.55f + .30f * bite) - up * (1f - .25f * sip) - front * .16f;
                var shift = angle * up * (offset * size);
                var grip = Hold(rig, 0, at - shift, frame, pole, w);
                g.Item.transform.SetPositionAndRotation(grip + shift, angle);
                g.Item.transform.localScale = Vector3.one * Mathf.Max(.001f, size);
            }
        }
    }
}
