using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using OpenVCO.Client;
using OpenVCO.Formats.Actors;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.UI;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Beggars at the roadside, monks at rest and on their way, people at prayer (server docs/city-life.md "Beggars, monks and
    /// worshippers"). The server names them ("TownDevout"); they are drawn and moved by this client only, nobody can target or give them
    /// anything. Who is on the ground is posed by FloorPoses after the clip and belongs to no crowd; who leaves gets up and walks to a door
    /// as one of the townsfolk. The walking monks are ordinary townsfolk with a role of their own.
    /// </summary>
    public sealed partial class TownLife
    {
        sealed class DevoutLook
        {
            public string Kind, Dye, Speech; public int Model; public float Size, Lift; public bool Down;
            public FloorPoses.Legs Legs; public FloorPoses.Hands Hands; public string[] Props;
        }

        sealed partial class Devout
        {
            public DevoutLook Look; public Vector3 Home; public float HomeYaw; public Folk F;
            /// <summary>On the ground: Down 0 standing .. 1 down. Leaving: gets up, then walks off as one of _folk.</summary>
            public float Down = 1f, Time, NextPlea, AnsweredAt = -100f, Raise, NextLook; public bool Leaving; public Vector2? Shelter;
            public GameObject Ground;
        }

        sealed partial class Folk { public DevoutLook Monk; public Devout Devout; public GameObject Staff, Bowl, HeadWear, Beads; public PoseRig Floor; public StaffStep StaffStep; public float StaffLook, StaffGround; }

        readonly List<Devout> _devout = new List<Devout>();
        readonly List<DevoutLook> _monks = new List<DevoutLook>();
        readonly List<(string Speech, bool Plea, string Text)> _devoutLines = new List<(string, bool, string)>();
        bool _devoutOnGrid;
        float _devoutSaidAt;
        DevoutLook _nextMonk;

        /// <summary>Beggars and monks can be switched off (QA).</summary>
        public static bool DevoutEnabled = true;
        /// <summary>Seconds between two pleas in a town, however many beggars there are.</summary>
        public static float PleaPause = 28f;

        // ---- when they are about: the hours and the rain in one place -----------------------------------------------------------

        bool DevoutHours(string kind)
        {
            float h = Hour;
            switch (kind)
            {
                case "beggar": return h >= 6f && h < 21f;
                case "sitter": return h >= 5f && h < 19f;
                case "monk": return h >= 5f && h < 20f;
                default: return _place == "interior" ? h >= 5f && h < 22f : h >= 6f && h < 19f;
            }
        }

        bool DevoutRain() => _place != "interior" && Raining;

        /// <summary>A roofed place near by to sit out the rain, or null (the town rhythm knows them).</summary>
        Vector2? DevoutShelter(Vector2 from) => ShelterFor(from, 25f);

        void LeaveShelter(Devout d)
        {
            if (d.Shelter is Vector2 spot) ReleaseShelter(spot);
            d.Shelter = null;
        }

        // ---- the server's list ----------------------------------------------------------------------------------------------------

        void OnDevout(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3 || int.Parse(w[1], CultureInfo.InvariantCulture) != _scene) return;
            ClearDevout(); ClearSmoking();
            int at = 3, seat = 0; Carpet carpet = null;
            for (int n = int.Parse(w[2], CultureInfo.InvariantCulture); n > 0 && at + 13 <= w.Length; n--, at += 13)
            {
                var look = new DevoutLook { Kind = w[at], Model = int.Parse(w[at + 1], CultureInfo.InvariantCulture), Dye = w[at + 2] == "-" ? null : w[at + 2], Size = F(w[at + 3]), Lift = F(w[at + 6]),
                    Props = w[at + 7] == "-" ? Array.Empty<string>() : w[at + 7].Split(','), Speech = w[at + 8] };
                look.Down = Enum.TryParse(w[at + 4], out look.Legs) & Enum.TryParse(w[at + 5], out look.Hands);
                if (look.Kind == "monk") { _monks.Add(look); continue; }
                if (look.Kind == "carpet") { carpet = NewCarpet(look.Model, new Vector3(F(w[at + 9]), F(w[at + 10]), F(w[at + 11])), F(w[at + 12]) / 10f); seat = 0; continue; }
                if (!look.Down) continue;
                var d = new Devout
                {
                    Look = look, Home = new Vector3(F(w[at + 9]), F(w[at + 10]), F(w[at + 11])), HomeYaw = F(w[at + 12]) / 10f,
                    Time = Random.Range(0f, 60f), NextPlea = Time.time + Random.Range(8f, 60f),
                };
                if (look.Kind == "smoker")
                {
                    if (carpet == null || seat > 2) continue;
                    d.Carpet = carpet; d.Seat = seat; carpet.Men[seat++] = d;
                }
                _devout.Add(d);
            }
            if (at >= w.Length) return;
            for (int n = int.Parse(w[at++], CultureInfo.InvariantCulture); n > 0 && at + 3 <= w.Length; n--, at += 3)
                _devoutLines.Add((w[at], w[at + 1] == "1", ScriptText.Untoken(w[at + 2])));
        }

        void ClearDevout()
        {
            foreach (var d in _devout)
            {
                if (d.Ground) Destroy(d.Ground);
                if (d.F != null && d.F.Root && !_folk.Contains(d.F)) Destroy(d.F.Root);
            }
            _devout.Clear(); _monks.Clear(); _devoutLines.Clear(); _devoutOnGrid = false; _nextMonk = null;
        }

        /// <summary>The townsfolk walk round them, never over their bowls.</summary>
        void DevoutGrid()
        {
            if (_devoutOnGrid || _grid == null || _devout.Count == 0 && _carpets.Count == 0) return;
            _devoutOnGrid = true;
            _grid = _grid.Without((x, z) =>
            {
                if (OnCarpets(_carpets, x, z)) return true;
                foreach (var d in _devout)
                {
                    if (d.Carpet != null) continue;
                    float a = d.HomeYaw * Mathf.Deg2Rad, dx = x - d.Home.x, dz = z - d.Home.z, right = dx * Mathf.Cos(a) - dz * Mathf.Sin(a), ahead = dx * Mathf.Sin(a) + dz * Mathf.Cos(a);
                    if (Mathf.Abs(right) < .55f && ahead > -.5f && ahead < 1.05f) return true;
                }
                return false;
            });
        }

        void GatherDevout()
        {
            foreach (var d in _devout) if (d.F != null && !_folk.Contains(d.F)) _others.Add((d.F.P, Vector2.zero, true));
        }

        // ---- on the ground --------------------------------------------------------------------------------------------------------

        void TickDevout(Vector2 me, float dt)
        {
            foreach (var d in _devout)
            {
                bool about = DevoutEnabled && DevoutHoursOf(d) && (d.Carpet != null ? (bool)d.Carpet.Things : !DevoutRain() || d.Shelter.HasValue);
                if (d.F == null)
                {
                    // back at the place while nobody looks; when one comes into the town they are there already
                    if (about && !d.Leaving && (Time.time - _sceneAt < 12f || !InView(XZ(d.Home), d.Home.y))) SitDown(d);
                    continue;
                }
                if (_folk.Contains(d.F)) continue;
                if (d.F.Failed || !d.F.Root) { Gone(d); continue; }
                float far = (d.F.P - me).magnitude;
                bool shown = d.F.Loaded && far < ShowRange;
                d.F.RangeFade = Mathf.Clamp01((ShowRange - far) / 6f);
                if (d.F.Root.activeSelf != shown) { d.F.Root.SetActive(shown); if (d.Ground) d.Ground.SetActive(shown); if (shown) { Still(d.F); d.F.Parts = null; } }
                if (d.Shelter.HasValue && !d.Leaving && !DevoutRain()) { LeaveShelter(d); d.Leaving = true; } // dry again: off, and back at the old place later
                if (!about && !d.Leaving)
                {
                    d.Leaving = true;
                    if (d.Carpet == null && DevoutHours(d.Look.Kind) && DevoutRain()) d.Shelter = DevoutShelter(d.F.P);
                    if (!shown || !InView(d.F.P, d.F.Y)) { if (!d.Shelter.HasValue) { Gone(d); continue; } d.Down = 0f; }
                }
                d.Time += dt;
                bool rise = MayRise(d, dt) && d.Leaving;
                d.Down = Mathf.MoveTowards(d.Down, rise ? 0f : 1f, dt / 2.4f);
                if (d.Leaving && d.Down <= 0f) { if (SteppedOff(d, dt)) WalkOff(d); continue; }
                if (!shown) continue;
                Visibility(d.F, dt);
                bool near = far < 9f;
                // a hand is held out to who comes by; a worshipper bows a little deeper now and then
                float raise = d.Look.Hands == FloorPoses.Hands.Beg ? near ? 1f : .25f : Mathf.Max(0f, Mathf.Sin(d.Time * .21f) - .6f) * 2.5f;
                d.Raise = Mathf.MoveTowards(d.Raise, raise, dt / 1.8f);
                float look = 0f;
                if (d.Look.Kind == "beggar" && near) look = Mathf.Clamp(Mathf.DeltaAngle(d.HomeYaw, Mathf.Atan2(me.x - d.F.P.x, me.y - d.F.P.y) * Mathf.Rad2Deg), -38f, 38f);
                d.NextLook = Mathf.Lerp(d.NextLook, look, 1f - Mathf.Exp(-2.2f * dt));
                if (d.Look.Kind == "beggar" && !d.Leaving && Time.time > d.NextPlea)
                {
                    if (far > 13f || Time.time - _devoutSaidAt < PleaPause || Time.time - d.AnsweredAt < 20f || !InView(d.F.P, d.F.Y)) { d.NextPlea = Time.time + Random.Range(3f, 9f); continue; }
                    _devoutSaidAt = Time.time;
                    d.NextPlea = Time.time + Random.Range(75f, 170f);
                    TownBubbles.Say(d.F.Root.transform, HeadHeight(d.F), DevoutLine(d.Look.Speech, true), 5f);
                }
            }
        }

        void SitDown(Devout d)
        {
            var home = d.Shelter.HasValue ? new Vector3(d.Shelter.Value.x, d.F != null ? d.F.Y : d.Home.y, d.Shelter.Value.y) : d.Home;
            var f = d.F ?? new Folk { Id = ++_nextId, Role = Role.Monk, Model = d.Look.Model, Monk = d.Look, Devout = d };
            d.F = f;
            f.P = XZ(home); f.Vel = Vector2.zero; f.State = State.Idle; f.Route.Clear(); f.LoopNames = new[] { "standing0" };
            f.Y = f.GroundY = d.Shelter.HasValue ? GroundAt(f.P, home.y, true) : home.y;
            if (!d.Shelter.HasValue) f.Yaw = d.HomeYaw;
            f.Face = f.Yaw;
            d.Leaving = false; d.Hold = 1f; d.Stepping = false;
            d.Down = f.Root ? 0f : 1f;
            if (!f.Root)
            {
                f.Root = new GameObject("devout " + d.Look.Kind + " " + d.Look.Model);
                f.Root.transform.SetParent(_holder, false);
                f.Root.transform.localScale = Vector3.one * d.Look.Size;
                _ = Load(f);
            }
            else Still(f);
            f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0f, f.Yaw, 0f));
            LayOut(d);
        }

        /// <summary>The mat under them, the bowl, cap or cloth before them: they stay when nobody touches them, and go with their owner.</summary>
        void LayOut(Devout d)
        {
            if (d.Ground) Destroy(d.Ground);
            d.Ground = new GameObject("devout things");
            d.Ground.transform.SetParent(_holder, false);
            d.Ground.transform.SetPositionAndRotation(d.F.Root.transform.position, d.F.Root.transform.rotation);
            foreach (string prop in d.Look.Props)
            {
                if (!AlmsProps.Before(prop) && !AlmsProps.Under(prop)) continue;
                var go = TownProps.Make(AlmsProps.Which(prop, Before(d, prop)), d.Ground.transform);
                if (AlmsProps.Before(prop)) go.transform.localPosition = new Vector3(.1f, 0f, AlmsProps.Ahead(d.Look.Legs) * d.Look.Size);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) LitShadows.Register(r);
            }
            BakedPropLight.Apply(d.Ground);
        }

        /// <summary>How many of those named before him in this place have the same thing under them.</summary>
        int Before(Devout d, string prop)
        {
            int n = 0;
            foreach (var other in _devout)
            {
                if (other == d) break;
                if (Array.IndexOf(other.Look.Props, prop) >= 0) n++;
            }
            return n;
        }

        void Gone(Devout d)
        {
            if (d.Ground) Destroy(d.Ground);
            if (d.F != null) { if (_folk.Contains(d.F)) Remove(d.F); else if (d.F.Root) Destroy(d.F.Root); }
            LeaveShelter(d);
            d.Ground = null; d.F = null; d.Leaving = false; d.Down = 1f;
        }

        /// <summary>Up on the feet: from here on one of the townsfolk on the way to shelter or home.</summary>
        void WalkOff(Devout d)
        {
            if (d.Ground) Destroy(d.Ground);
            d.Ground = null;
            var f = d.F;
            f.Pace = Random.Range(.8f, .95f); f.Lane = 0f; f.Stride = 3f; f.NextGround = -1f;
            f.State = State.Idle; f.Until = Time.time + .4f;
            if (f.A) f.A.Speed = 1f;
            var open = _grid.NearestWalkable(f.P.x, f.P.y, 6);
            if (open.HasValue) f.P = new Vector2(open.Value.X, open.Value.Z);
            _folk.Add(f);
        }

        /// <summary>The role's turn in Decide.</summary>
        void MonkDecides(Folk f)
        {
            var d = f.Devout;
            if (d != null && !_devout.Contains(d)) { f.Gone = true; return; }
            if (d != null && d.Shelter.HasValue)
            {
                if ((f.P - d.Shelter.Value).sqrMagnitude < .5f) { _folk.Remove(f); SitDown(d); return; }
                if (Go(f, d.Shelter, null)) return;
                LeaveShelter(d);
            }
            if (d != null || !DevoutHours("monk") || !DevoutEnabled)
            {
                Vector2? door = null;
                foreach (var t in _thresholds) if (!door.HasValue || (t - f.P).sqrMagnitude < (door.Value - f.P).sqrMagnitude) door = t;
                if (ToDoor(f, door)) return;
                if (!InView(f.P, f.Y)) { f.Gone = true; return; }
                if (Go(f, Near(f.P, 12f, 30f), null)) return;
                Pause(f, 3f, "standing0");
                return;
            }
            if (Random.value < .3f) { Pause(f, Random.Range(3f, 8f), "standing0"); return; }
            Errand(f);
        }

        /// <summary>One monk at a time comes into the streets, by day, until every one the town has is about.</summary>
        bool MonkDue()
        {
            _nextMonk = null;
            if (!DevoutEnabled || !OpenAir || DevoutRain() || _folk.Count < 3 || !DevoutHours("monk")) return false;
            foreach (var look in _monks) if (!_folk.Exists(f => f.Monk == look && f.Devout == null)) { _nextMonk = look; return true; }
            return false;
        }

        void MakeMonk(Folk f)
        {
            f.Monk = _nextMonk; f.Pace = Random.Range(.85f, 1f);
            f.Lane = Random.Range(-.3f, .3f);
        }

        /// <summary>Whoever leaves for good is forgotten, so that the place is free for the next day.</summary>
        void ForgetDevout(Folk f)
        {
            if (f.Devout == null || f.Devout.F != f) return;
            LeaveShelter(f.Devout);
            f.Devout.F = null; f.Devout.Leaving = false; f.Devout.Down = 1f;
        }

        // ---- clothes and things ---------------------------------------------------------------------------------------------------

        void DressMonk(Folk f)
        {
            var look = f.Monk;
            f.Root.transform.localScale = Vector3.one * look.Size;
            if (look.Dye != null)
                foreach (var r in f.Root.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = VcoAssets.Instance.Dyed(mats[i], look.Dye);
                    r.sharedMaterials = mats;
                }
            foreach (string prop in look.Props)
            {
                if (AlmsProps.Before(prop) || AlmsProps.Under(prop)) continue;
                var go = TownProps.Make(prop, f.Root.transform);
                if (prop == "staff") f.Staff = go;
                else if (prop == "bowl-carried") f.Bowl = go;
                else if (AlmsProps.InHand(prop)) f.Beads = go;
                else if (prop == "felt-cap") f.HeadWear = go;
            }
            if (f.Devout != null) Still(f);
            f.Parts = null; f.AppliedOpacity = -1f;
        }

        static void Still(Folk f)
        {
            if (!f.A) return;
            f.A.Play(true, "standing0");
            f.A.Phase = 0f; f.A.Speed = 0f;
        }

        /// <summary>The figure's bones for FloorPoses, in the space of its root.</summary>
        static PoseRig FloorRig(Folk f) => new PoseRig(f.Root.transform, f.A, f.Data?.Skeleton?.Bindposes);

        internal sealed class PoseRig : IPoseRig
        {
            readonly Transform _root; readonly IReadOnlyList<Transform> _bones; readonly Vector3[] _palm = new Vector3[2]; readonly Vector3 _rest; readonly Matrix4x4[] _bind;
            public readonly bool Ok;
            /// <summary>root: the figure's place on the ground, the mirrored model hangs under it.</summary>
            public PoseRig(Transform root, ActorAnimator animator, Matrix4x4[] bind)
            {
                _root = root; _bones = animator.Bones; _bind = bind ?? animator.Bindposes;
                Ok = _bones != null && _bones.Count == 26 && _bones[FloorPoses.RightArm + 2].parent == _bones[FloorPoses.RightArm + 1] && _bones[FloorPoses.LeftArm + 2].parent == _bones[FloorPoses.LeftArm + 1];
                if (!Ok) return;
                // hanging hands show their palms to the thighs; whatever the arms do just now, they are looked at as they hang
                var was = new Quaternion[6];
                for (int i = 0; i < 6; i++)
                {
                    int b = (i < 3 ? FloorPoses.RightArm : FloorPoses.LeftArm) + i % 3;
                    was[i] = _bones[b].localRotation;
                    if (animator.ClipRotation("standing0", 0f, b, out var hanging)) _bones[b].localRotation = hanging;
                }
                for (int i = 0; i < 2; i++)
                {
                    var hand = _bones[i == 0 ? FloorPoses.RightArm + 2 : FloorPoses.LeftArm + 2];
                    float side = _root.InverseTransformPoint(hand.position).x >= 0f ? 1f : -1f;
                    _palm[i] = hand.InverseTransformVector(_root.TransformVector(new Vector3(-side, 0f, 0f)));
                }
                for (int i = 0; i < 6; i++) _bones[(i < 3 ? FloorPoses.RightArm : FloorPoses.LeftArm) + i % 3].localRotation = was[i];
                _rest = _bones[0].localPosition;
            }
            public void Reset() => _bones[0].localPosition = _rest;
            public static System.Numerics.Vector3 N(Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
            public static Vector3 U(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
            public System.Numerics.Vector3 At(int bone) => N(_root.InverseTransformPoint(_bones[bone].position));
            public void Aim(int bone, System.Numerics.Vector3 from, System.Numerics.Vector3 to) => TownLife.Aim(_bones[bone], _root.TransformVector(U(from)), _root.TransformVector(U(to)));
            public void Shift(System.Numerics.Vector3 by) => _bones[0].position += _root.TransformVector(U(by));
            public System.Numerics.Vector3 Palm(int hand) => N(_root.InverseTransformVector(_bones[hand == 0 ? FloorPoses.RightArm + 2 : FloorPoses.LeftArm + 2].TransformVector(_palm[hand])).normalized);
            public System.Numerics.Vector3 With(int bone, System.Numerics.Vector3 atRest)
            {
                var v = U(atRest);
                return N(_root.InverseTransformPoint(_bones[bone].TransformPoint(_bind != null && bone < _bind.Length ? _bind[bone].MultiplyVector(v) : v)));
            }
            public Vector3 Fist(int hand) { int b = hand == 0 ? FloorPoses.RightArm + 2 : FloorPoses.LeftArm + 2; return Vector3.Lerp(_bones[b].position, _bones[b + 1].position, .8f); }
            public Transform Head => _bones[FloorPoses.Head];
        }

        /// <summary>After the clips: everybody on the ground.</summary>
        void PoseDevout()
        {
            foreach (var d in _devout)
            {
                var f = d.F;
                if (f == null || _folk.Contains(f) || !f.Loaded || !f.A || !f.Root || !f.Root.activeSelf) continue;
                f.Floor ??= FloorRig(f);
                if (!f.Floor.Ok) { f.Failed = true; continue; }
                f.Floor.Reset();
                if (d.Stepping) continue;
                bool mat = d.Carpet != null || Array.Exists(d.Look.Props, AlmsProps.Under);
                float down = Mathf.SmoothStep(0f, 1f, d.Down);
                FloorPoses.Apply(f.Floor, new FloorPoses.Pose
                {
                    Legs = d.Look.Legs, Hands = d.Look.Hands, Time = d.Time, Down = down, Raise = d.Raise, Look = d.NextLook,
                    Lift = (d.Look.Lift + (mat ? AlmsProps.MatHeight : 0f)) * down,
                });
                if (f.Beads)
                {
                    // bead after bead goes through the fingers: a small turn, a rest
                    float bead = d.Time / 2.2f, turn = Mathf.Floor(bead) + Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((bead - Mathf.Floor(bead)) * 3f));
                    f.Beads.transform.SetPositionAndRotation(f.Floor.Fist(0), f.Root.transform.rotation * Quaternion.Euler(0f, 24f + 5f * Mathf.Sin(d.Time * .9f), 2.5f * Mathf.Sin(turn * 1.9f)));
                    f.Beads.SetActive(d.Down > .6f);
                }
                Headwear(f);
            }
        }

        static void Headwear(Folk f)
        {
            if (!f.HeadWear || f.HeadWear.transform.parent != f.Root.transform || f.A.Bones.Count <= FloorPoses.Head) return;
            var head = f.A.Bones[FloorPoses.Head];
            f.HeadWear.transform.SetPositionAndRotation(head.position + Vector3.up * (.17f * f.Root.transform.localScale.y), f.Root.transform.rotation);
            f.HeadWear.transform.SetParent(head, true);
        }

        /// <summary>A walking monk: the staff in his fist, set down with each second step, or the bowl held before him in both hands
        /// (HandHolds has the holds, in the figure's own space).</summary>
        void PoseMonk(Folk f)
        {
            Headwear(f);
            if (!f.Staff && !f.Bowl) return;
            var rig = f.Floor ??= FloorRig(f);
            if (f.Staff) f.Staff.SetActive(rig.Ok);
            if (f.Bowl) f.Bowl.SetActive(rig.Ok);
            if (!rig.Ok) return;
            var root = f.Root.transform;
            float speed = Committed ? f.Real : f.Vel.magnitude, size = root.localScale.y;
            if (f.Bowl)
            {
                f.Bowl.transform.localPosition = PoseRig.U(HandHolds.Bowl(rig, .11f, .006f * Mathf.Sin(f.A.Phase * Mathf.PI * 4f) * Mathf.Clamp01(speed)));
                f.Bowl.transform.localRotation = Quaternion.identity;
                return;
            }
            var (grip, length) = HandHolds.Fit(rig);
            bool walking = speed > .15f;
            var aside = root.right * (HandHolds.Side(rig) * HandHolds.Aside(rig) * size);
            if (Time.time >= f.StaffLook)
            {
                f.StaffLook = Time.time + .15f;
                var foot = root.position + root.forward * (walking ? StaffStep.AheadWalking : StaffStep.AheadStanding) + aside;
                // steps and kerbs, but not the foot of a wall or the water beside a quay
                f.StaffGround = Mathf.Clamp(GroundAt(new Vector2(foot.x, foot.z), root.position.y, false), root.position.y - .25f, root.position.y + .25f);
            }
            f.StaffStep ??= new StaffStep();
            var tip = root.InverseTransformPoint(PoseRig.U(f.StaffStep.Step(PoseRig.N(root.position), PoseRig.N(root.forward), PoseRig.N(aside), f.StaffGround, f.A.Phase, walking, Time.deltaTime)));
            var fist = PoseRig.U(HandHolds.Staff(rig, PoseRig.N(tip), grip, HandHolds.FistOf(f.Monk.Model)));
            f.Staff.transform.localPosition = tip;
            f.Staff.transform.localRotation = Quaternion.FromToRotation(Vector3.up, fist - tip);
            f.Staff.transform.localScale = new Vector3(1f, length, 1f);
        }

        // ---- talk -----------------------------------------------------------------------------------------------------------------

        static float HeadHeight(Folk f)
        {
            var bones = f.A ? f.A.Bones : null;
            return bones != null && bones.Count > FloorPoses.Head ? bones[FloorPoses.Head].position.y - f.Root.transform.position.y + .38f : f.Height;
        }

        string DevoutLine(string speech, bool plea)
        {
            var all = _devoutLines.FindAll(l => l.Speech == speech && l.Plea == plea);
            if (all.Count == 0) return "";
            var fresh = all.FindAll(l => !_said.Contains(l.Text));
            if (fresh.Count == 0) { foreach (var l in all) _said.Remove(l.Text); fresh = all; }
            string line = fresh[Random.Range(0, fresh.Count)].Text;
            _said.Add(line);
            return line;
        }

        bool OnGround(Folk f) => f.Devout != null && f.Devout.F == f && !_folk.Contains(f);

        /// <summary>Who kneels or sits stays so and answers quietly.</summary>
        bool AnswerDevout(Folk f)
        {
            if (!OnGround(f)) return false;
            var d = f.Devout;
            if (d.Leaving || Time.time - d.AnsweredAt < TalkCooldown) return true;
            d.AnsweredAt = Time.time;
            _devoutSaidAt = Time.time;
            TownBubbles.Say(f.Root.transform, HeadHeight(f), LineFor(f, false), 5.5f);
            AnswerVoice(f);
            return true;
        }

        void HoverDevout(Camera cam, Vector2 mouse, ref float best)
        {
            foreach (var d in _devout)
            {
                var f = d.F;
                if (f == null || !f.Loaded || !f.Root || !f.Root.activeSelf || _folk.Contains(f)) continue;
                var foot = cam.WorldToScreenPoint(f.Root.transform.position);
                if (foot.z < .5f || foot.z > 40f || foot.z >= best) continue;
                float h = cam.WorldToScreenPoint(f.Root.transform.position + Vector3.up * (HeadHeight(f) - .1f)).y - foot.y, w = Mathf.Max(10f, h * .55f);
                if (h >= 6f && mouse.x > foot.x - w / 2f && mouse.x < foot.x + w / 2f && mouse.y > foot.y - 4f && mouse.y < foot.y + h) { best = foot.z; _hoverFolk = f; }
            }
        }

        // ---- QA -------------------------------------------------------------------------------------------------------------------

        string DevoutReport(Vector2 me)
        {
            var sb = new StringBuilder("devout " + _devout.Count + " monks " + _monks.Count + " lines " + _devoutLines.Count + "\n");
            for (int i = 0; i < _devout.Count; i++)
            {
                var d = _devout[i];
                sb.Append(i).Append(' ').Append(d.Look.Kind).Append(' ').Append(d.Look.Model).Append(' ').Append(d.Home.ToString("F2")).Append(" yaw ").Append(d.HomeYaw.ToString("F0", CultureInfo.InvariantCulture))
                    .Append(d.F == null ? " away" : _folk.Contains(d.F) ? " walks" : d.F.Loaded ? " down " + d.Down.ToString("F1", CultureInfo.InvariantCulture) : " loading")
                    .Append(" d ").Append((XZ(d.Home) - me).magnitude.ToString("F1", CultureInfo.InvariantCulture)).Append('\n');
            }
            foreach (var f in _folk) if (f.Monk != null) sb.Append("walker ").Append(f.Id).Append(' ').Append(f.Model).Append(' ').Append(f.P.ToString("F1")).Append(' ').Append(f.State).Append(f.Devout != null ? " leaving" : "").Append('\n');
            return sb.ToString();
        }

        /// <summary>QA: "devout" lists them, "devout up" sends them off, "devout say N" lets one answer.</summary>
        string DevoutQa(string[] w, Vector2 me)
        {
            if (w.Length > 1 && w[1] == "up") { foreach (var d in _devout) if (d.F != null && !_folk.Contains(d.F)) d.Leaving = true; return "up"; }
            if (w.Length > 2 && w[1] == "say") { var f = _devout[int.Parse(w[2], CultureInfo.InvariantCulture)].F; if (f != null) AnswerDevout(f); return "said"; }
            if (w.Length > 2 && w[1] == "plea") { var d = _devout[int.Parse(w[2], CultureInfo.InvariantCulture)]; d.NextPlea = 0f; _devoutSaidAt = -100f; return "plea"; }
            return DevoutReport(me);
        }
    }
}
