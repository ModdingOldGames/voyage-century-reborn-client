using System;
using System.Linq;
using System.Numerics;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The fighting stance between two blows (EntityView.ReadyClip) and when a blow arrives (SkillHits): every weapon of one hand or two
    /// has 0.70's attackingN, holds it with as many hands as it strikes with, and its blows say when they land, before the next one is due.</summary>
    static class StanceChecks
    {
        // The game's figures stand under a root with the scale -1. The hold of one pistol has to be the same there, only mirrored:
        // the second hand's knuckles, its own directions, and every turn of a finger.
        static void Mirrors(Action<bool, string> check)
        {
            Vector3 M(Vector3 v) => new Vector3(-v.X, v.Y, v.Z);
            (Vector3 x, Vector3 y, Vector3 z) Palm(Vector3 x, Vector3 y) => (x, y, Vector3.Cross(x, y));
            Vector3 In((Vector3 x, Vector3 y, Vector3 z) p, Vector3 v) => p.x * v.X + p.y * v.Y + p.z * v.Z;
            Vector3 By((Vector3 x, Vector3 y, Vector3 z) p, Vector3 turn, Vector3 v) { float a = turn.Length(); return a < 1e-6f ? v : Vector3.Transform(v, Quaternion.CreateFromAxisAngle(In(p, turn) / a, a)); }
            var along = Vector3.Normalize(new Vector3(.3f, .8f, -.5f)); var fore = Vector3.Normalize(Vector3.Cross(along, new Vector3(.2f, .1f, .9f)));
            var one = Palm(along, fore); var other = Palm(M(along), M(fore)); var any = new Vector3(.02f, -.05f, .07f);
            foreach (float palm in new[] { .066f, .088f, .109f })
            {
                var hold = PistolCup.Of(palm); var seen = hold.Mirrored(); float off = 0f;
                void Same(Vector3 a, Vector3 b) => off = Math.Max(off, Vector3.Distance(M(a), b));
                Same(In(one, hold.Knuckles), In(other, seen.Knuckles)); Same(In(one, hold.Shift), In(other, seen.Shift));
                foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY }) Same(In(one, Vector3.Transform(axis, hold.Turn)), In(other, Vector3.Transform(axis, seen.Turn)));
                foreach (var (a, b) in new[] { (hold.Thumb, seen.Thumb), (hold.GripThumb, seen.GripThumb), (Vector3.UnitZ * hold.Lean, Vector3.UnitZ * seen.Lean),
                    (Vector3.UnitY * hold.ThumbEnds, Vector3.UnitY * seen.ThumbEnds), (Vector3.UnitY * hold.First, Vector3.UnitY * seen.First), (Vector3.UnitY * hold.Second, Vector3.UnitY * seen.Second),
                    (Vector3.UnitY * hold.Near.X, Vector3.UnitY * seen.Near.X), (Vector3.UnitY * hold.Near.Y, Vector3.UnitY * seen.Near.Y), (Vector3.UnitY * hold.Near.Z, Vector3.UnitY * seen.Near.Z), (Vector3.UnitY * hold.Near.W, Vector3.UnitY * seen.Near.W),
                    (Vector3.UnitY * hold.Middle.X, Vector3.UnitY * seen.Middle.X), (Vector3.UnitY * hold.Middle.Y, Vector3.UnitY * seen.Middle.Y), (Vector3.UnitY * hold.Middle.Z, Vector3.UnitY * seen.Middle.Z), (Vector3.UnitY * hold.Middle.W, Vector3.UnitY * seen.Middle.W) }) Same(By(one, a, any), By(other, b, M(any)));
                check(off < 1e-4f, $"one pistol in both hands, palm {palm * 1000f:0} mm: the same hold under the game's mirrored root ({off * 1000f:0.00} mm off)");
            }
        }

        // the server's pace of the plain blows in seconds (CombatRuleSet.AttackMilliseconds)
        static readonly (int Set, string What, float Pace, bool Both)[] Arms =
        {
            (0, "bare hands", 1.4f, false), (1, "two-handed axe", 1.7f, true), (2, "falchion", 1.4f, false), (4, "sword", 1.4f, false),
            (6, "long gun", 2.1f, true), (8, "one-handed axe", 1.7f, false), (9, "two-handed falchion", 1.4f, true), (11, "two-handed sword", 1.4f, true),
        };

        public static void Run(Action<bool, string> check)
        {
            Mirrors(check);
            foreach (var rig in CaptainMoves.All("fighting stance"))
            {
                float fps = rig.Skeleton.Animation.FramesPerSecond;
                Vector3[] At(int frame) => rig.Skeleton.Evaluate(frame).Select(m => m.Translation).ToArray();
                float Hands(Vector3[] p) => Vector3.Distance(p[19], p[24]) * 100f;
                foreach (var (set, what, pace, both) in Arms)
                {
                    var ready = rig.Clips.Find("attacking" + set);
                    var calm = rig.Clips.Find("standing" + set);
                    check(ready != null && calm != null, $"{rig.File}, {what}: a fighting stance and a calm one");
                    if (ready == null || calm == null) continue;
                    Vector3[] first = At(ready.StartFrame), last = At(ready.EndFrame), rest = At(calm.StartFrame);
                    float reach = set is 9 or 11 ? 35f : 80f; // a hilt, or a shaft
                    string landed = "";
                    bool told = true, same = false; // the newer woman's second sweep with a great sword ends in one hand, as 0.70 drew it
                    float apart = 0f;
                    for (int n = 1; n <= 2; n++)
                    {
                        var blow = rig.Clips.Find("attack" + set + "_" + n);
                        var hit = blow?.Events.FirstOrDefault(e => e.Name.Trim().StartsWith("asub", StringComparison.OrdinalIgnoreCase) || e.Name.Trim().StartsWith("pat", StringComparison.OrdinalIgnoreCase));
                        if (hit == null) { told = false; continue; }
                        float at = (hit.ClampedFrame(blow) - blow.StartFrame) / fps;
                        told &= at > 0f && at < pace;
                        var struck = At(hit.ClampedFrame(blow));
                        landed += $" {at:0.00} s with the hands {Hands(struck):0} cm apart,";
                        same |= !both || Hands(struck) < reach;
                        var end = At(blow.EndFrame);
                        apart = Math.Max(apart, Enumerable.Range(2, 24).Max(b => Vector3.Distance(end[b] - end[2], first[b] - first[2])) * 100f);
                    }
                    check(told, $"{rig.File}, {what}: the blow lands after{landed} and the next is due after {pace:0.0} s");
                    bool closed = !both || Hands(first) < reach;
                    check(same && closed, $"{rig.File}, {what}: hands calm {Hands(rest):0} cm, ready {Hands(first):0} cm apart; ends of the stance {Enumerable.Range(2, 24).Max(b => Vector3.Distance(first[b], last[b])) * 100f:0.0} cm, blow to stance {apart:0} cm; feet {Vector3.Distance(first[6], first[10]) * 100f:0} cm apart");
                }
            }
        }
    }
}
