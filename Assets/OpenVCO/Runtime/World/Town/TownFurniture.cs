using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Navigation;
using OpenVCO.Rendering;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// The benches, stools, stumps, logs and crates put down in the streets and on the quays (server data/game/seats.json,
    /// "TownLife Props"; server docs/city-life.md "Seats in the open"). They are pieces of 0.70 scene models, cut out of the
    /// player's own install (<see cref="SeatProps"/>) and lit like the street they stand in. The townsfolk walk round them, and a
    /// part of them, more towards evening and hardly any in the rain, sits down for a minute or a few; two on a bench talk.
    /// </summary>
    public sealed partial class TownLife
    {
        /// <summary>The share of the townsfolk sitting out of doors by day, in the evening (17-21 h), at night and in the rain.</summary>
        public static float SitDay = 0.17f, SitEvening = 0.25f, SitNight = 0.12f, SitRain = 0.05f;
        /// <summary>Seconds one stays on a seat out of doors.</summary>
        public static Vector2 SitSeconds = new Vector2(60f, 240f);

        sealed class Furniture { public PlacedSeat At; public SeatProp Prop; public GameObject Root; public bool Missing; }
        readonly List<Furniture> _furniture = new List<Furniture>();
        /// <summary>Points along the furniture, half a metre apart: what a walker steps round.</summary>
        readonly List<(Vector2 P, int Prop)> _furniturePoints = new List<(Vector2, int)>();
        bool _furnitureOnGrid;

        static readonly Dictionary<string, Task<GmModel>> Pieces = new Dictionary<string, Task<GmModel>>();
        static readonly Dictionary<string, (Mesh Mesh, Material[] Materials)> PieceMeshes = new Dictionary<string, (Mesh, Material[])>();

        /// <summary>Reads "TownProps scene count (prop x y z heading)...".</summary>
        void OnProps(string text)
        {
            var w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3 || !int.TryParse(w[1], out int scene) || scene != _scene || _furniture.Count > 0) return;
            for (int k = 3; k + 4 < w.Length; k += 5)
            {
                var prop = SeatProps.Of(w[k]);
                if (prop == null) continue;
                var at = new PlacedSeat { Prop = w[k], X = F(w[k + 1]), Y = F(w[k + 2]), Z = F(w[k + 3]), Heading = int.Parse(w[k + 4], CultureInfo.InvariantCulture) };
                int index = _furniture.Count;
                _furniture.Add(new Furniture { At = at, Prop = prop });
                int n = Mathf.Max(1, Mathf.CeilToInt(prop.Width / 0.5f));
                for (int i = 0; i < n; i++)
                {
                    var p = SeatProps.At(at, ((i + 0.5f) / n - 0.5f) * prop.Width, 0f);
                    _furniturePoints.Add((new Vector2(p.X, p.Y), index));
                }
            }
            LinkSeats();
            foreach (var f in _furniture) _ = Draw(f, _holder);
        }

        /// <summary>Which places belong to which piece (seats and pieces come in two messages).</summary>
        void LinkSeats()
        {
            foreach (var s in _seats) s.Prop = -1;
            for (int i = 0; i < _furniture.Count; i++)
                foreach (var place in SeatProps.Places(_furniture[i].At))
                    foreach (var s in _seats)
                        if (s.Prop < 0 && (s.Pos - new Vector3(place.X, place.Y, place.Z)).sqrMagnitude < 0.004f)
                        {
                            s.Prop = i;
                            // the feet in front of the piece, whatever its depth
                            s.FootReach = Mathf.Max(0.44f, _furniture[i].Prop.Depth / 2f - _furniture[i].Prop.Forward + 0.17f);
                        }
        }

        async Task Draw(Furniture f, Transform holder)
        {
            try
            {
                var assets = VcoAssets.Instance;
                if (assets == null) return;
                string id = f.Prop.Id;
                if (!Pieces.TryGetValue(id, out var load))
                {
                    string path = assets.Locator.FindModel(f.Prop.Model);
                    Pieces[id] = load = path == null ? Task.FromResult<GmModel>(null) : Task.Run(() => SeatProps.Cut(GmModel.Load(path), f.Prop));
                }
                var piece = await load;
                if (!holder || holder != _holder) return;
                if (piece == null) { Unseat(f); return; }
                if (!PieceMeshes.TryGetValue(id, out var drawn) || !drawn.Mesh)
                {
                    var mesh = VcoAssets.BuildMesh(piece, "seat " + id, out int[] materials, false);
                    string folder = f.Prop.Model.Substring(0, f.Prop.Model.LastIndexOf('/'));
                    drawn = PieceMeshes[id] = (mesh, materials.Select(m =>
                    {
                        int t = m >= 0 && m < piece.Materials.Length ? piece.Materials[m].DiffuseTexture : -1;
                        return assets.ActorMaterial(t >= 0 && t < piece.Textures.Length ? assets.Locator.FindTexture(piece.Textures[t], f.Prop.TextureFolders, folder) : null);
                    }).ToArray());
                }
                var go = f.Root = new GameObject("seat " + id);
                go.transform.SetParent(holder, false);
                go.transform.SetPositionAndRotation(new Vector3(f.At.X, f.At.Y, f.At.Z), Quaternion.Euler(0f, f.At.Heading / 10f, 0f));
                go.AddComponent<MeshFilter>().sharedMesh = drawn.Mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = drawn.Materials;
                LitShadows.Register(r);
                BakedPropLight.Apply(go);
                // somebody's table in the street: the meal stands on it
                if (id == "crate-meal") TownProps.Make("Supper", go.transform).transform.localPosition = new Vector3(0f, f.Prop.Height + .003f, 0f);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] town life: seat " + f.Prop.Id + ": " + e.Message); Unseat(f); }
        }

        /// <summary>An install without the piece: nobody sits on nothing.</summary>
        void Unseat(Furniture f)
        {
            f.Missing = true;
            int index = _furniture.IndexOf(f);
            foreach (var s in _seats) if (s.Prop == index && s.By != null) StandUp(s.By);
        }

        bool Usable(Seat s) => s.Prop < 0 || s.Prop < _furniture.Count && !_furniture[s.Prop].Missing;

        void ClearFurniture()
        {
            _furniture.Clear(); _furniturePoints.Clear(); _furnitureOnGrid = false; // drawn under _holder, which goes with the scene
        }

        /// <summary>Takes the ground under the furniture out of the townsfolk's own copy of the grid; nobody else's ways change.</summary>
        void FurnishGrid()
        {
            if (_furnitureOnGrid || _grid == null || _furniture.Count == 0) return;
            _furnitureOnGrid = true;
            // the cells one stands in before sitting down stay open
            var open = new HashSet<(int, int)>();
            foreach (var f in _furniture)
                foreach (float right in f.Prop.Places)
                    foreach (float aside in new[] { -.35f, 0f, .35f })
                        foreach (float ahead in new[] { .63f, SeatProps.StandAhead })
                        {
                            var p = SeatProps.At(f.At, right + aside, f.Prop.Forward + ahead);
                            open.Add(_grid.Cell(p.X, p.Y));
                        }
            var grid = _grid;
            _grid = _grid.Without((x, z) =>
            {
                if (open.Contains(grid.Cell(x, z))) return false;
                foreach (var f in _furniture)
                {
                    float a = f.At.Heading / 10f * Mathf.Deg2Rad, dx = x - f.At.X, dz = z - f.At.Z, sin = Mathf.Sin(a), cos = Mathf.Cos(a);
                    if (Mathf.Abs(dx * cos - dz * sin) < f.Prop.Width / 2f + 0.2f && Mathf.Abs(dx * sin + dz * cos) < f.Prop.Depth / 2f + 0.2f) return true;
                }
                return false;
            });
        }

        // ---- who sits down --------------------------------------------------------------------------------------------------

        static float SitShare => Raining ? SitRain : Night ? SitNight : Hour >= 17f ? SitEvening : SitDay;

        int SittingOut() { int n = 0; foreach (var f in _folk) if (f.Seat != null && f.Seat.Outside) n++; return n; }

        /// <summary>Room for one more on the seats out of doors: one at least in a small crowd, except in the rain.</summary>
        bool MoreMaySit() => (_furniture.Count > 0 || _seats.Exists(s => s.Edge)) && SittingOut() < (Raining ? Mathf.FloorToInt(_folk.Count * SitShare) : Mathf.Max(1, Mathf.RoundToInt(_folk.Count * SitShare)));

        static bool MaySit(Folk f) => (f.Role == Role.Walker || f.Role == Role.Gentry) && f.Leader == null && Time.time >= f.NextSit;

        /// <summary>A free place out of doors near the point; now and then the one beside somebody, for a talk.</summary>
        Seat OpenSeat(Folk f, float range)
        {
            var free = new List<Seat>();
            var beside = new List<Seat>();
            foreach (var s in _seats)
            {
                if (!s.Outside || s.Edge && !EdgeFits(f, s) || s.Held || s.By != null || !Usable(s) || !PoseFits(f, s) || RealNear(XZ(s.Pos), 0.6f)) continue;
                if ((XZ(s.Pos) - f.P).sqrMagnitude > range * range || InWild(XZ(s.Pos))) continue;
                (Mate(s) != null ? beside : free).Add(s);
            }
            if (beside.Count > 0 && (free.Count == 0 || Random.value < 0.45f)) return beside[Random.Range(0, beside.Count)];
            return free.Count > 0 ? free[Random.Range(0, free.Count)] : null;
        }

        /// <summary>Who has the other place of the same piece.</summary>
        Folk Mate(Seat s)
        {
            if (s != null && s.Edge)
            {
                foreach (var o in _seats) if (o != s && o.Edge && o.By != null && (o.Pos - s.Pos).sqrMagnitude < 1.7f && Mathf.Abs(Mathf.DeltaAngle(o.Yaw, s.Yaw)) < 30f) return o.By;
                return null;
            }
            if (s == null || s.Prop < 0) return null;
            foreach (var o in _seats) if (o != s && o.Prop == s.Prop && o.By != null) return o.By;
            return null;
        }

        bool SitOutside(Folk f) => MaySit(f) && !HasFollower(f) && MoreMaySit() && Random.value < 0.6f && GoSit(f, OpenSeat(f, 32f));

        /// <summary>When one comes into a town some already sit there.</summary>
        bool SitsAlready(Folk f)
        {
            if (!MaySit(f) || Time.time - _sceneAt > 15f || !MoreMaySit() || Random.value > 0.5f) return false;
            var seat = OpenSeat(f, 60f);
            if (seat == null || seat.Kind == "floor") return false;
            seat.By = f; f.Seat = seat;
            f.P = seat.Stand;
            f.Y = f.GroundY = GroundAt(f.P, seat.Pos.y, true);
            f.Root.transform.SetPositionAndRotation(new Vector3(f.P.x, f.Y, f.P.y), Quaternion.Euler(0f, seat.Yaw, 0f));
            SitOn(f);
            if (f.Sitting == null) return false;
            f.Sitting.Since -= seat.Ledge ? LedgePoses.DownSeconds * 1.2f : SitBlendTime + 1f;
            f.SitUntil = Time.time + Random.Range(20f, SitSeconds.y);
            return true;
        }

        /// <summary>Two on a bench: one turns to the other and talks, the other turns too and listens.</summary>
        bool SeatTalk(Folk f)
        {
            var mate = Mate(f.Seat);
            if (mate == null || mate.State != State.Sit || mate.Sitting == null || mate.Sitting.Depth < 1f || mate.Sitting.Left >= 0f || mate.Gesture != null) return false;
            float seconds = Random.Range(4.5f, 9f);
            if (mate.SitUntil - Time.time < 3f) return false;
            StartGesture(f, "Talk", false, seconds, mate);
            StartGesture(mate, "Listen", false, seconds, f);
            if (Time.time > _chatterAt && Client?.World?.Self != null && (f.P - SelfPos(Client)).magnitude < 20f && InView(f.P, f.Y))
            {
                _chatterAt = Time.time + Random.Range(14f, 26f);
                TownBubbles.Say(f.Root.transform, SayHeight(f, f.Height * 0.75f), PickLine(true), 4.5f);
            }
            return true;
        }

        /// <summary>The head turned to the neighbour, nods, and the speaker's hand moving with the words.</summary>
        static void PoseSeatTalk(IdleGesture g, CarryRig rig, Transform root, Transform neck, Transform head, float t)
        {
            if (g.Mate == null || !g.Mate.Root) return;
            float w = Ease(0f, .12f, t) * (1f - Ease(.88f, 1f, t)), time = Time.time;
            var to = g.Mate.Root.transform.position - root.position;
            float turn = Mathf.Clamp(Mathf.DeltaAngle(root.eulerAngles.y, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg), -58f, 58f) * w;
            var front = root.forward;
            Bend(neck, Vector3.up, turn * .35f, front);
            Bend(head, Vector3.up, turn * .65f, front);
            bool speaks = g.Kind == "Talk";
            float nod = speaks ? 3.5f * Mathf.Sin(time * 5.1f) : 7f * Mathf.Max(0f, Mathf.Sin(time * 4.4f)) * Mathf.Max(0f, Mathf.Sin(time * .9f));
            Bend(head, root.right, nod * w, front);
            if (!speaks || g.OneHanded) return;
            float beat = Mathf.Max(0f, Mathf.Sin(time * 1.7f)) * w;
            var hand = neck.position + front * .33f + root.right * (.2f + .05f * Mathf.Sin(time * 3.3f)) - Vector3.up * (.31f - .05f * Mathf.Sin(time * 4.7f));
            PoseArm(rig, root, 0, hand, front + Vector3.up * .5f, beat);
        }
    }
}
