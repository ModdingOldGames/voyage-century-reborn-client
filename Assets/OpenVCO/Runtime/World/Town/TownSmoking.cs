using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenVCO.Core;
using OpenVCO.Formats.Actors;
using OpenVCO.Rendering;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Pipes and water pipes (server docs/city-life.md "Pipes and water pipes"): a few men of the crowd take out a pipe where they stand at a
    /// wall, sit or chat, and in Ottoman and Arab towns three men share a water pipe on a carpet. Hands, mouths and hoses come from
    /// Smoking, Faces and CoffeeRound (OpenVCO.Formats), the shapes from SmokeProps; the smoke is one small particle system for all.
    /// </summary>
    public sealed partial class TownLife
    {
        sealed partial class Folk
        {
            public string Pipe; public bool PipeAsked;
            public readonly TobaccoSmoke.Plume Plume = new TobaccoSmoke.Plume();
            public Transform Glow;
        }

        /// <summary>Pipes and water pipes can be switched off (QA).</summary>
        public static bool SmokeEnabled = true;
        /// <summary>Most pipe smokers of a street, dock or tavern at a time.</summary>
        public static int PipesInStreet = 4, PipesInTavern = 2;
        int _pipes;

        // ---- who smokes -----------------------------------------------------------------------------------------------------------

        /// <summary>The pipe of a man, or null: decided once for each, a few per place, only free hands and faces it fits.</summary>
        string PipeOf(Folk f)
        {
            if (!SmokeEnabled || f.Monk != null || f.Woman || f.Parasol != null || f.Lantern != null || f.Tool || f.Carry || f.Crate) return null;
            if (f.PipeAsked) return f.Pipe;
            if (_place == "interior" || f.Role != Role.Walker && f.Role != Role.Gentry && f.Role != Role.Merchant && f.Role != Role.Drinker && f.Role != Role.BarPatron) return null;
            f.PipeAsked = true;
            if (!Faces.Mouth(f.Model, out _) || Faces.PaintedCap(f.Model) || TownHandItems.Models.Contains(f.Model)) return null;
            int have = 0;
            foreach (var g in _folk) if (g.Pipe != null && !g.GoHome) have++;
            if (have < (_place == "tavern" ? PipesInTavern : PipesInStreet) && Random.value < .5f) f.Pipe = SmokeProps.For(_culture, _pipes++);
            return f.Pipe;
        }

        /// <summary>Seated, in a chat, or at the edge of the street: nobody stops in the middle of the way for a pipe.</summary>
        bool PipePlace(Folk f)
        {
            if (Raining && !Covered(f.P, f.Y) || f.GoHome || f.Departing) return false;
            if (f.State == State.Sit || f.State == State.Chat) return true;
            if (f.State != State.Idle || _place == "tavern") return f.State == State.Idle;
            if (NearDoor(f.P, 3f) || _grid == null) return false;
            var free = Vector2.zero; int shut = 0;
            for (int i = 0; i < 12; i++)
            {
                var d = new Vector2(Mathf.Sin(i * Mathf.PI / 6f), Mathf.Cos(i * Mathf.PI / 6f));
                if (_grid.IsWalkable(f.P.x + d.x * 1.3f, f.P.y + d.y * 1.3f)) free += d; else shut++;
            }
            if (shut < 3 || free.sqrMagnitude < .5f) return false;
            f.Look = f.P + free.normalized * 4f; // his back to the wall or the water
            return true;
        }

        bool TakePipe(Folk f)
        {
            if (PipeOf(f) == null || !PipePlace(f)) return false;
            var g = new IdleGesture { Kind = "Pipe", Since = Time.time, Cycle = Smoking.Turn + Random.Range(5f, 11f) };
            g.Duration = 1.2f + g.Cycle * Random.Range(2, 5);
            g.Item = TownProps.Make(f.Pipe, f.Root.transform);
            g.Item.transform.localScale = Vector3.one * .001f;
            f.Gesture = g; f.Parts = null;
            f.NextGesture = Time.time + g.Duration + Random.Range(20f, 60f);
            if (f.State == State.Sit) f.SitUntil = Mathf.Max(f.SitUntil, Time.time + g.Duration + .8f);
            else if (f.State == State.Idle) f.Until = Mathf.Max(f.Until, Time.time + g.Duration + .8f);
            return true;
        }

        /// <summary>A pipe in the hand: goes on while he stands, sits or chats; otherwise it is put away within a second, whatever his legs do.</summary>
        void PosePipe(Folk f)
        {
            var g = f.Gesture;
            float t = Time.time - g.Since;
            bool on = t < g.Duration && SmokeEnabled && (f.State == State.Idle || f.State == State.Sit || f.State == State.Chat || f.State == State.Talk) &&
                f.Leader == null && !Carrying(f) && !f.GoHome && !(Raining && !Covered(f.P, f.Y));
            g.Held = Mathf.MoveTowards(g.Held, on ? 1f : 0f, Time.deltaTime / .8f);
            if (!on && g.Held <= 0f) { EndGesture(f); return; }
            var m = Smoking.At(Mathf.Repeat(t - 1.2f, g.Cycle));
            if (t < 1.2f) m = default;
            float w = Mathf.SmoothStep(0f, 1f, g.Held);
            var pipe = SmokeProps.Of(f.Pipe);
            if (!HoldSmoke(f, m, w, g.Item.transform, false, pipe, out var lips)) { EndGesture(f); return; }
            g.Item.transform.localScale = Vector3.one * Mathf.Max(.001f, Mathf.SmoothStep(0f, 1f, g.Held * 2.2f));
            if (g.Held < 1f) return;
            var ember = g.Item.transform.TransformPoint(PoseRig.U(pipe.Ember));
            Smoke(f, ember, lips, m, 1f);
            Glow(ref f.Glow, g.Item.transform, PoseRig.U(pipe.Ember), .022f, m.Draw);
        }

        // ---- hand and mouth --------------------------------------------------------------------------------------------------------

        static readonly int[] SmokeBones = { FloorPoses.Head, FloorPoses.RightArm, FloorPoses.RightArm + 1, FloorPoses.RightArm + 2, FloorPoses.RightArm + 3,
            FloorPoses.LeftArm, FloorPoses.LeftArm + 1, FloorPoses.LeftArm + 2 };
        static readonly Quaternion[] SmokeWas = new Quaternion[8];

        static bool HoldSmoke(Folk f, in Smoking.Moment m, float w, Transform thing, bool cup, in SmokeProps.Pipe pipe, out Vector3 lips)
        {
            lips = default;
            var rig = f.Floor ??= FloorRig(f);
            return rig.Ok && Faces.Mouth(f.Model, out var mouth) &&
                HoldSmoke(rig, f.A.Bones, f.Root.transform, mouth, HandHolds.FistOf(f.Model), false, m, w, Time.time + f.Id * 1.7f, thing, cup, pipe, out lips);
        }

        /// <summary>Puts the thing into the right fist and moves it as Smoking says, w: how much of it (0 the pose as it was); lap: the other hand
        /// on the thigh when he sits on a chair.</summary>
        internal static bool HoldSmoke(PoseRig rig, IReadOnlyList<Transform> bones, Transform root, System.Numerics.Vector3 mouth, HandHolds.Fist fist, bool lap,
            in Smoking.Moment m, float w, float time, Transform thing, bool cup, in SmokeProps.Pipe pipe, out Vector3 lips)
        {
            for (int i = 0; i < SmokeBones.Length; i++) SmokeWas[i] = bones[SmokeBones[i]].localRotation;
            if (lap) Smoking.Lap(rig);
            var p = cup ? Smoking.Cup(rig, mouth, m, time, fist) : Smoking.Hold(rig, pipe, mouth, m, time, fist);
            var at = root.TransformPoint(PoseRig.U(p.At));
            var turn = root.rotation * Quaternion.LookRotation(PoseRig.U(p.Away), PoseRig.U(p.Up));
            if (w < 1f)
            {
                // on its way it stays in the fist
                var hand = bones[FloorPoses.RightArm + 2];
                var local = hand.InverseTransformPoint(at); var held = Quaternion.Inverse(hand.rotation) * turn;
                for (int i = 0; i < SmokeBones.Length; i++) { var b = bones[SmokeBones[i]]; b.localRotation = Quaternion.Slerp(SmokeWas[i], b.localRotation, w); }
                at = hand.TransformPoint(local); turn = hand.rotation * held;
            }
            thing.SetPositionAndRotation(at, turn);
            lips = root.TransformPoint(PoseRig.U(rig.With(FloorPoses.Head, mouth)));
            return true;
        }

        // ---- smoke and glow --------------------------------------------------------------------------------------------------------

        void Smoke(Folk f, Vector3? ember, Vector3 lips, in Smoking.Moment m, float size)
            => TobaccoSmoke.Emit(f.Plume, ember, lips, f.Root.transform.forward, f.Id % 2 == 0 ? 24f : -24f, m, size, Hour);

        void Glow(ref Transform glow, Transform on, Vector3 at, float size, float draw)
            => TobaccoSmoke.Glow(ref glow, on, at, size, draw, Night || _place == "tavern");

        // ---- the carpets -------------------------------------------------------------------------------------------------------------

        /// <summary>A carpet with its water pipe; the three men are people of _devout with a place on it.</summary>
        sealed class Carpet
        {
            public Vector3 Home; public float Yaw, Time; public int Variant;
            public readonly Devout[] Men = new Devout[3];
            public GameObject Things, Cup; public Transform Pipe, Glow; public float Draw;
            public readonly Transform[] Ends = new Transform[2]; public readonly Hose[] Hoses = { new Hose(), new Hose() };
            public readonly Mesh[] Shapes = new Mesh[2];
        }

        sealed partial class Devout
        {
            public Carpet Carpet; public int Seat;
            /// <summary>1 the hose or cup in the hand .. 0 laid down; what he does just now; walking off the carpet.</summary>
            public float Hold = 1f; public bool Stepping;
        }

        readonly List<Carpet> _carpets = new List<Carpet>();
        static readonly List<Hose.Limb> Limbs = new List<Hose.Limb>();
        /// <summary>Where a hose lies when nobody has it: the tip on the carpet and the way to the hose.</summary>
        static readonly (Vector3 At, Vector3 Away)[] Laid =
        {
            (new Vector3(.33f, .026f, .03f), new Vector3(-.50f, 0f, .86f).normalized), (new Vector3(-.31f, .026f, .63f), new Vector3(.35f, 0f, -.94f).normalized),
        };
        /// <summary>The way off the carpet for each man.</summary>
        static readonly Vector3[] Off = { new Vector3(1.62f, 0f, -.12f), new Vector3(-1.62f, 0f, .30f), new Vector3(1.62f, 0f, .26f) };

        /// <summary>The pipe is lit before noon; the first man comes then, the coffee drinker after midday, the third towards evening. By half past midnight all are gone.</summary>
        static bool CarpetHours(int seat, float h) => seat == 0 ? h >= 11f || h < .4f : seat == 1 ? h >= 16f || h < .2f : h >= 13f && h < 23.5f;

        bool CarpetDry(Carpet c) => !DevoutRain() || Covered(XZ(c.Home), c.Home.y + .1f);

        Carpet NewCarpet(int variant, Vector3 at, float yaw)
        {
            var c = new Carpet { Variant = variant, Home = at, Yaw = yaw, Time = Random.Range(0f, CoffeeRound.Round) };
            _carpets.Add(c);
            return c;
        }

        void ClearSmoking()
        {
            foreach (var c in _carpets) Roll(c);
            _carpets.Clear(); _pipes = 0;
            TobaccoSmoke.Clear();
        }

        void Roll(Carpet c)
        {
            if (c.Things) Destroy(c.Things);
            foreach (var m in c.Shapes) if (m) Destroy(m);
            c.Things = null; c.Cup = null; c.Glow = null; c.Shapes[0] = c.Shapes[1] = null;
        }

        static bool OnCarpets(List<Carpet> all, float x, float z)
        {
            foreach (var c in all)
            {
                float a = c.Yaw * Mathf.Deg2Rad, dx = x - c.Home.x, dz = z - c.Home.z;
                if (Mathf.Abs(dx * Mathf.Cos(a) - dz * Mathf.Sin(a)) < CoffeeRound.Aside + .12f && Mathf.Abs(dx * Mathf.Sin(a) + dz * Mathf.Cos(a)) < CoffeeRound.Deep + .12f) return true;
            }
            return false;
        }

        /// <summary>Carpets are laid and rolled up while nobody looks.</summary>
        void TickCarpets(Vector2 me, float dt)
        {
            foreach (var c in _carpets)
            {
                c.Time += dt;
                bool men = false;
                foreach (var d in c.Men) men |= d?.F != null && !_folk.Contains(d.F);
                bool open = SmokeEnabled && DevoutEnabled && CarpetHours(0, Hour) && CarpetDry(c);
                bool unseen = Time.time - _sceneAt < 12f || !InView(XZ(c.Home), c.Home.y);
                if (!c.Things && open && unseen) Spread(c);
                else if (c.Things && !open && !men && unseen) Roll(c);
                if (c.Things) { bool shown = (XZ(c.Home) - me).magnitude < ShowRange; if (c.Things.activeSelf != shown) c.Things.SetActive(shown); }
            }
        }

        void Spread(Carpet c)
        {
            c.Things = new GameObject("water pipe");
            c.Things.transform.SetParent(_holder, false);
            c.Things.transform.SetPositionAndRotation(c.Home, Quaternion.Euler(0f, c.Yaw, 0f));
            // what never moves takes the baked light of its place; hoses, mouthpieces and the cup are lit like what people hold
            var still = new GameObject("still");
            still.transform.SetParent(c.Things.transform, false);
            foreach (var (name, at, yaw) in CoffeeRound.Things)
            {
                var go = TownProps.Make(CoffeeRound.Which(name, c.Variant), still.transform);
                go.transform.localPosition = PoseRig.U(at) + (name == "carpet" ? Vector3.zero : Vector3.up * (AlmsProps.MatHeight * .8f));
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                if (name == "narghile") c.Pipe = go.transform;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) LitShadows.Register(r);
            }
            for (int i = 0; i < 2; i++)
            {
                c.Ends[i] = TownProps.Make("hose-end", c.Things.transform).transform;
                c.Ends[i].localPosition = Laid[i].At; c.Ends[i].localRotation = Quaternion.LookRotation(Laid[i].Away);
                c.Shapes[i] = TownProps.HoseMesh(c.Things.transform);
            }
            c.Cup = TownProps.Make("coffee-cup", c.Things.transform);
            c.Cup.SetActive(false);
            BakedPropLight.Apply(still);
        }

        /// <summary>After the people are posed: hands, mouthpieces, cup, coals, and the hoses last.</summary>
        void PoseCarpets()
        {
            var cam = Camera.main;
            foreach (var c in _carpets)
            {
                if (!c.Things || !c.Things.activeSelf) continue;
                bool near = cam && (cam.transform.position - c.Home).sqrMagnitude < 26f * 26f;
                var root = c.Things.transform;
                float draw = 0f; bool cup = false;
                for (int seat = 0; seat < 3; seat++)
                {
                    var d = c.Men[seat]; var f = d?.F;
                    bool there = f != null && !_folk.Contains(f) && f.Loaded && f.A && f.Root && f.Root.activeSelf && !d.Stepping && f.Floor != null && f.Floor.Ok;
                    var m = there && near && d.Hold >= 1f ? CoffeeRound.Do(seat, c.Time) : default;
                    float hold = there ? Mathf.SmoothStep(0f, 1f, d.Hold) : 0f;
                    var lips = Vector3.zero;
                    if (seat == 2)
                    {
                        cup = there && hold > .02f && HoldSmoke(f, m, hold, c.Cup.transform, true, default, out lips);
                        if (cup) c.Cup.transform.localScale = Vector3.one * Mathf.Clamp(hold * 1.6f, .001f, 1f);
                        continue;
                    }
                    var end = c.Ends[seat]; var pipe = SmokeProps.Of("hose-end");
                    if (hold > 0f && HoldSmoke(f, m, hold, end, false, pipe, out lips))
                    {
                        if (hold < 1f)
                        {
                            // laid down on the carpet, or taken up from there
                            end.localPosition = Vector3.Lerp(Laid[seat].At, end.localPosition, hold);
                            end.localRotation = Quaternion.Slerp(Quaternion.LookRotation(Laid[seat].Away), end.localRotation, hold);
                        }
                        else if (near) Smoke(f, null, lips, m, 1.6f);
                        draw = Mathf.Max(draw, m.Draw);
                    }
                    else { end.localPosition = Laid[seat].At; end.localRotation = Quaternion.LookRotation(Laid[seat].Away); }
                    Limbs.Clear(); Limbs.Add(CoffeeRound.Belly);
                    if (there)
                    {
                        var man = f.Root.transform;
                        CoffeeRound.Limbs(f.Floor, d.Look.Lift + AlmsProps.MatHeight, Limbs, v => PoseRig.N(root.InverseTransformPoint(man.TransformPoint(PoseRig.U(v)))));
                    }
                    var (port, way) = SmokeProps.Port(CoffeeRound.PortYaw(seat));
                    var joint = end.localPosition + end.localRotation * PoseRig.U(pipe.Ember);
                    c.Hoses[seat].Move(CoffeeRound.Pipe + port + new System.Numerics.Vector3(0f, AlmsProps.MatHeight * .8f, 0f), way, PoseRig.N(joint), PoseRig.N(end.localRotation * Vector3.back),
                        AlmsProps.MatHeight * .8f, Limbs, near ? Mathf.Min(Time.deltaTime, .05f) : 0f);
                    if (near || c.Shapes[seat].bounds.size == Vector3.zero) TownProps.HoseShape(c.Shapes[seat], c.Hoses[seat]);
                }
                if (c.Cup.activeSelf != cup) c.Cup.SetActive(cup);
                c.Draw = Mathf.Lerp(c.Draw, draw, 1f - Mathf.Exp(-3f * Time.deltaTime));
                Glow(ref c.Glow, c.Pipe, Vector3.up * SmokeProps.Coals, .085f, c.Draw);
            }
        }

        /// <summary>He lays down what he holds before he gets up, and the man at the wall lets the others out first.</summary>
        bool MayRise(Devout d, float dt)
        {
            if (d.Carpet == null) return true;
            if (d.Leaving && d.Seat == 0)
                foreach (var o in d.Carpet.Men) if (o != d && o?.F != null && !_folk.Contains(o.F) && !DevoutHoursOf(o)) return false;
            d.Hold = Mathf.MoveTowards(d.Hold, d.Leaving ? 0f : 1f, dt / 1.6f);
            return d.Hold <= 0f;
        }

        bool DevoutHoursOf(Devout d) => d.Carpet == null ? DevoutHours(d.Look.Kind) : SmokeEnabled && CarpetHours(d.Seat, Hour) && CarpetDry(d.Carpet);

        /// <summary>On his feet he walks round the others to the edge of the carpet; from there he is one of the townsfolk. True when he is there.</summary>
        bool SteppedOff(Devout d, float dt)
        {
            if (d.Carpet == null) return true;
            var f = d.F;
            var to = XZ(d.Carpet.Home + Quaternion.Euler(0f, d.Carpet.Yaw, 0f) * Off[d.Seat]);
            var way = to - f.P;
            if (!d.Stepping) { d.Stepping = true; if (f.A) { f.A.Speed = 1f; } }
            if (way.magnitude < .06f) return true;
            float yaw = Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg, off = Mathf.Abs(Mathf.DeltaAngle(f.Yaw, yaw));
            f.Yaw = f.Face = Mathf.MoveTowardsAngle(f.Yaw, yaw, 210f * dt);
            if (off < 40f) { f.P = Vector2.MoveTowards(f.P, to, .95f * dt); if (f.A) f.A.Play(true, WalkNames); }
            f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0f, f.Yaw, 0f));
            return false;
        }

        // ---- QA ------------------------------------------------------------------------------------------------------------------------

        /// <summary>QA (town.txt): "smoke" lists pipes and carpets, "smoke all" hands a pipe to everybody who may have one, "smoke now" lets them draw.</summary>
        string SmokeQa(string[] w)
        {
            if (w.Length > 1 && w[1] == "all")
                foreach (var f in _folk) if (f.Loaded && f.Pipe == null && Faces.Mouth(f.Model, out _) && !Faces.PaintedCap(f.Model)) { f.PipeAsked = true; f.Pipe = SmokeProps.For(_culture, _pipes++); f.NextGesture = 0f; }
            if (w.Length > 1 && w[1] == "now") { foreach (var f in _folk) if (f.Pipe != null) f.NextGesture = 0f; foreach (var c in _carpets) c.Time = 0f; }
            var sb = new StringBuilder("smoke particles " + TobaccoSmoke.Alive + "\n");
            foreach (var f in _folk) if (f.Pipe != null) sb.Append(f.Id).Append(' ').Append(f.Model).Append(' ').Append(f.Role).Append(' ').Append(f.Pipe).Append(' ').Append(f.State).Append(f.Gesture?.Kind == "Pipe" ? " smokes " : " ").Append(f.P.ToString("F1")).Append('\n');
            foreach (var c in _carpets) sb.Append("carpet ").Append(c.Variant).Append(' ').Append(c.Home.ToString("F2")).Append(" yaw ").Append(c.Yaw.ToString("F0", CultureInfo.InvariantCulture)).Append(c.Things ? " spread" : " rolled").Append(Covered(XZ(c.Home), c.Home.y + .1f) ? " covered" : " open").Append('\n');
            return sb.ToString();
        }
    }
}
