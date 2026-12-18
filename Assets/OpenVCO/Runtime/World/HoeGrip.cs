using System;
using System.Globalization;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Both hands on a hoe while standing and walking (Soldier96 2026-12-18 ICON-01: "the hoe handling is wrong... pickaxe and
    /// axe is right"; the right hand did not hold it). The hoe (object\4000050 on object\4999999's label "02", see
    /// ActorFactory.IsHoe) is held in the left fist like the picks and felling axes and shares their ActionSet 3, whose
    /// standing3 / walking3 carry a pick across the body in the left fist, head up, the right hand free. A pick's head is two-pointed, so that reads; a hoe's blade then points at the sky. The planting
    /// clip plant3 already swings it in both fists, blade down into the soil, and stays as it is.
    /// Over the idle and moving clips of an actor that holds a hoe (ActorFactory: points hoe_grip / hoe_butt / hoe_head /
    /// hoe_blade on the left hand's bone), after the clip has posed the bones (ActorAnimator.Posed):
    /// - standing, turning, combat stance: the hoe stands planted in front of the feet, blade forward on the ground, the left
    ///   fist where the 0.70 mount holds it and the right hand above it at the shaft's end, as one leans on a hoe;
    /// - walking, jogging, running: carried in both hands, the shaft slanting forward and down, the head off the ground,
    ///   blade down.
    /// Each arm is a two-bone reach (upper arm, forearm) with the hand turned onto the shaft: the left hand so the shaft and
    /// blade lie as wanted, the right so its weapon axis (label s_weapon +Z, where a held weapon's handle lies) runs along the
    /// shaft towards the head. The hold fades in and out with the clip changes. Values in metres of the 0.70 rigs [estimate:
    /// chosen by eye on the man and woman rigs, no 0.70 source shows a hoe held at rest].
    /// </summary>
    public sealed class HoeGrip : MonoBehaviour
    {
        // live tuning (AgentBridge "hoegrip <field> <value>")
        public static float RestForward = 0.42f, RestSide = 0.06f, RestLean = 0.22f, RestGround = 0.03f;
        public static float CarryForward = 0.30f, CarrySide = 0.04f, CarryHeight = 0.92f, CarryDip = 0.62f;
        public static float RightAt = -0.11f, FadeTime = 0.25f;
        public static bool Enabled = true;

        ActorAnimator _anim;
        Transform[] _upper = new Transform[2], _fore = new Transform[2], _hand = new Transform[2];
        // hand-local points: [0] right hand: weapon label and its +Z point; left hand: the hoe
        Vector3 _rLabel, _rAxis, _grip, _head, _blade;
        // full hold from the first frame (ItemCapture / the bot pictures pose a few frames only), fading on clip changes
        float _w = 1f, _carry;
        readonly Quaternion[] _fk = new Quaternion[6];

        /// <summary>QA: how the last actor with a hoe was set up (AgentBridge "hoegrip").</summary>
        public static string LastAttach = "-";
        static int _live;

        public static HoeGrip Attach(GameObject model, ActorAnimator anim, ActorFactory.ActorData data)
        {
            if (model == null || anim == null || data?.Skeleton?.Bindposes == null) return null;
            ActorFactory.ActorPoint Find(string a, string b = null)
            {
                foreach (var p in data.Points)
                    if (string.Equals(p.Name, a, StringComparison.OrdinalIgnoreCase) || (b != null && string.Equals(p.Name, b, StringComparison.OrdinalIgnoreCase))) return p;
                return null;
            }
            var grip = Find("hoe_grip");
            if (grip == null) return null;
            var head = Find("hoe_head"); var blade = Find("hoe_blade");
            var label = Find("hoe_rhand"); var axis = Find("hoe_rhand_z");
            var bones = anim.Bones;
            var bind = data.Skeleton.Bindposes;
            LastAttach = data.Recipe?.ObjectId + ": head " + (head != null) + " blade " + (blade != null) + " label " + (label?.Bone ?? -1)
                + " axis " + (axis != null) + " grip bone " + grip.Bone;
            if (head == null || blade == null || label == null || axis == null || bones == null) return null;
            int lb = grip.Bone, rb = label.Bone;
            if (lb < 0 || rb < 0 || lb == rb || lb >= bones.Count || rb >= bones.Count || lb >= bind.Length || rb >= bind.Length) return null;
            LastAttach += " ok";
            var g = model.AddComponent<HoeGrip>();
            g._anim = anim;
            int[] hands = { rb, lb };
            for (int i = 0; i < 2; i++)
            {
                var h = bones[hands[i]];
                var f = h.parent; var u = f != null ? f.parent : null;
                if (u == null) { Destroy(g); return null; }
                g._hand[i] = h; g._fore[i] = f; g._upper[i] = u;
            }
            Vector3 L(int bone, Vector3 p) => bind[bone].MultiplyPoint3x4(p);
            g._rLabel = L(rb, label.Position); g._rAxis = L(rb, axis.Position);
            g._grip = L(lb, grip.Position); g._head = L(lb, head.Position); g._blade = L(lb, blade.Position);
            anim.Posed += g.Pose;
            _live++;
            return g;
        }

        void OnDestroy() { _live--; if (_anim != null) _anim.Posed -= Pose; }

        static bool Rest(string clip) => clip.StartsWith("standing", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("turning", StringComparison.OrdinalIgnoreCase)
            || clip.StartsWith("cstate", StringComparison.OrdinalIgnoreCase);

        static bool Moving(string clip) => clip.StartsWith("walking", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("bwalking", StringComparison.OrdinalIgnoreCase)
            || clip.StartsWith("jogging", StringComparison.OrdinalIgnoreCase) || clip.StartsWith("running", StringComparison.OrdinalIgnoreCase);

        void Pose()
        {
            string clip = _anim.CurrentClip ?? "";
            bool rest = Rest(clip), moving = Moving(clip);
            float step = FadeTime > 0f ? Time.deltaTime / FadeTime : 1f;
            _w = Mathf.MoveTowards(_w, Enabled && (rest || moving) && _hand[1].gameObject.activeInHierarchy ? 1f : 0f, step);
            if (moving) _carry = Mathf.MoveTowards(_carry, 1f, step); else if (rest) _carry = Mathf.MoveTowards(_carry, 0f, step);
            if (_w <= 0f) return;
            for (int i = 0; i < 2; i++) { _fk[i * 3] = _upper[i].localRotation; _fk[i * 3 + 1] = _fore[i].localRotation; _fk[i * 3 + 2] = _hand[i].localRotation; }

            var root = transform;
            Vector3 up = Vector3.up, fwd = Vector3.ProjectOnPlane(root.forward, up).normalized;
            // the right side: from the left shoulder to the right (the s_weapon arm)
            var right = Vector3.ProjectOnPlane(_upper[0].position - _upper[1].position, up);
            right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.Cross(up, fwd);
            float ground = root.position.y;
            Vector3 feet = new Vector3(root.position.x, ground, root.position.z);
            float length = (_hand[1].TransformPoint(_head) - _hand[1].TransformPoint(_grip)).magnitude;

            // where the shaft goes (grip -> head) and where the blade points, at rest and carried
            var restDir = (-up + fwd * RestLean).normalized;
            var restHead = feet + fwd * RestForward + right * RestSide + up * RestGround;
            var restGrip = restHead - restDir * length;
            var carryGrip = feet + fwd * CarryForward + right * CarrySide + up * CarryHeight;
            var carryDir = (fwd - up * CarryDip).normalized;
            var dir = Vector3.Slerp(restDir, carryDir, _carry).normalized;
            var gripAt = Vector3.Lerp(restGrip, carryGrip, _carry);
            var bladeTo = Vector3.Slerp(fwd, -up, _carry);

            // left hand: the hoe's shaft and blade as wanted, the fist on its point
            var pole = (-right * 0.6f - fwd * 0.5f - up * 0.3f);
            for (int k = 0; k < 2; k++)
            {
                TurnLeft(dir, bladeTo);
                var hand = _hand[1];
                Reach(_upper[1], _fore[1], hand, gripAt - (hand.TransformPoint(_grip) - hand.position), pole);
            }
            TurnLeft(dir, bladeTo);

            // right hand: on the shaft near its end, the weapon axis along the shaft towards the head
            var l = _hand[1];
            Vector3 gw = l.TransformPoint(_grip), hw = l.TransformPoint(_head);
            var shaft = (hw - gw).normalized;
            var target = l.TransformPoint(_grip + (_head - _grip).normalized * RightAt);
            var rpole = (right * 0.6f - fwd * 0.5f - up * 0.3f);
            for (int k = 0; k < 2; k++)
            {
                TurnRight(shaft);
                var hand = _hand[0];
                Reach(_upper[0], _fore[0], hand, target - (hand.TransformPoint(_rLabel) - hand.position), rpole);
            }
            TurnRight(shaft);

            if (_w < 1f)
                for (int i = 0; i < 2; i++)
                {
                    _upper[i].localRotation = Quaternion.Slerp(_fk[i * 3], _upper[i].localRotation, _w);
                    _fore[i].localRotation = Quaternion.Slerp(_fk[i * 3 + 1], _fore[i].localRotation, _w);
                    _hand[i].localRotation = Quaternion.Slerp(_fk[i * 3 + 2], _hand[i].localRotation, _w);
                }
        }

        void TurnLeft(Vector3 dir, Vector3 bladeTo)
        {
            var h = _hand[1];
            Aim(h, h.TransformVector(_head - _grip), dir);
            Vector3 bladeNow = h.TransformPoint(_blade) - h.TransformPoint(_head);
            Aim(h, Vector3.ProjectOnPlane(bladeNow, dir), Vector3.ProjectOnPlane(bladeTo, dir));
        }

        void TurnRight(Vector3 shaft)
        {
            var h = _hand[0];
            Aim(h, h.TransformVector(_rAxis - _rLabel), shaft);
            // twist round the shaft so the wrist lies towards the shoulder (the forearm runs to the elbow, not across)
            var at = h.TransformPoint(_rLabel);
            Aim(h, Vector3.ProjectOnPlane(h.position - at, shaft), Vector3.ProjectOnPlane(_upper[0].position - at, shaft));
        }

        /// <summary>Turns a bone so a world vector from it becomes another, in the parent's local space (the actor root is
        /// mirrored, localScale -1 on x, where world rotation setters do not hold; see World/Town/TownLife.Aim).</summary>
        static void Aim(Transform bone, Vector3 from, Vector3 to)
        {
            var p = bone.parent;
            if (p == null || from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) return;
            bone.localRotation = Quaternion.FromToRotation(p.InverseTransformVector(from), p.InverseTransformVector(to)) * bone.localRotation;
        }

        /// <summary>Two-bone reach: the wrist to the target, the elbow bent towards the pole (World/Town/TownLife.Reach).</summary>
        static void Reach(Transform upper, Transform fore, Transform hand, Vector3 target, Vector3 pole)
        {
            Vector3 s = upper.position;
            float a = (fore.position - s).magnitude, b = (hand.position - fore.position).magnitude;
            if (a < 1e-4f || b < 1e-4f) return;
            var to = target - s;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * 0.999f);
            var dir = to.normalized;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            var bend = Vector3.ProjectOnPlane(pole, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();
            var elbow = s + dir * (a * cos) + bend * (a * Mathf.Sqrt(1f - cos * cos));
            Aim(upper, fore.position - s, elbow - s);
            Aim(fore, hand.position - fore.position, s + dir * d - fore.position);
        }

        /// <summary>QA: reads or sets a tuning value ("hoegrip", "hoegrip RestForward 0.5", "hoegrip Enabled 0").</summary>
        public static string Command(string rest)
        {
            var p = rest.Trim().Split(' ');
            var fields = typeof(HoeGrip).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (p.Length >= 2)
                foreach (var f in fields)
                    if (string.Equals(f.Name, p[0], StringComparison.OrdinalIgnoreCase))
                    {
                        if (f.FieldType == typeof(bool)) f.SetValue(null, p[1] != "0" && p[1] != "false");
                        else f.SetValue(null, float.Parse(p[1], CultureInfo.InvariantCulture));
                    }
            var sb = new System.Text.StringBuilder("live " + _live + " last " + LastAttach + "\n");
            if (p[0] == "points")
                foreach (var ap in FindObjectsByType<ActorPoints>(FindObjectsSortMode.None))
                {
                    var d = ap.Data;
                    if (d == null) continue;
                    bool tool = false;
                    foreach (var part in d.Parts) if (ActorFactory.IsHoe(part.Part.ModelPath)) tool = true;
                    if (!tool) continue;
                    sb.Append(d.Recipe?.ObjectId).Append(':');
                    foreach (var part in d.Parts) sb.Append(' ').Append(System.IO.Path.GetFileName(part.Part.ModelPath)).Append('/').Append(part.Part.Point).Append('/').Append(part.UsesAttachmentSocket);
                    sb.Append("\n  ");
                    foreach (var pt in d.Points) if (pt.Group == "hoe") sb.Append(pt.Name).Append('@').Append(pt.Bone).Append(' ').Append(ap.World(pt).ToString("F3")).Append(' ');
                    sb.Append('\n');
                }
            foreach (var f in fields) sb.Append(f.Name).Append(' ').Append(Convert.ToString(f.GetValue(null), CultureInfo.InvariantCulture)).Append("  ");
            return sb.ToString();
        }
    }
}
