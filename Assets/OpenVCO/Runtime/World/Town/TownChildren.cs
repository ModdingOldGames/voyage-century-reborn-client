using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using OpenVCO.Core;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Textures;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// The children of a town at play (server docs/city-life.md "Children"): tag on an open square, round and round a well, or after
    /// a stray dog, with rests between. Out of doors by day only, home by dusk and indoors when it rains (TownDay, TownRhythm).
    /// Like all townsfolk they exist in this client alone; nothing can target or hurt them.
    /// </summary>
    public sealed partial class TownLife
    {
        sealed partial class Folk { public int RingAt, Cloth; public float PlayPause; }

        sealed class Game
        {
            public Vector2 Centre; public float Radius = 7f;
            public string Kind = "rest"; public float Ends, Next, NextSay;
            public Folk It; public Stray Dog; public Vector2[] Ring; public int Way = 1;
        }

        const float PlayRange = 42f; // well inside DespawnRange, so that they stay
        Game _game;
        float _playAt;
        Task<List<(Vector2 Centre, float Radius)>> _rings;

        /// <summary>Two where 0.70 has a single dressed child model (Levant, Africa), three elsewhere.</summary>
        int MostChildren => _pool.Children.Length < 2 ? 2 : 3;

        bool ChildWanted(int have) => have < MostChildren && TownDay.ChildrenOut(Hour) && TownDay.ChildrenOut(Hour + .4f) && !Raining && _thresholds.Count > 0;

        /// <summary>A child nobody else in town looks like, or the same one in cloth of another colour.</summary>
        int PickChild(Folk f)
        {
            var list = _pool.Children;
            int first = Random.Range(0, list.Length);
            for (int i = 0; i < list.Length; i++)
            {
                int id = list[(first + i) % list.Length];
                if (!_folk.Exists(o => o.Role == Role.Child && o.Model == id)) return id;
            }
            int same = list[first];
            var worn = new HashSet<int>();
            foreach (var o in _folk) if (o.Role == Role.Child && o.Model == same) worn.Add(o.Cloth);
            while (worn.Contains(f.Cloth)) f.Cloth++;
            return same;
        }

        // the boy's robe is undyed; the second one's is blue, a third one's ochre (0.70's own picture, coloured in memory)
        static readonly Color[] Cloths = { Color.white, new Color(.55f, .68f, .86f), new Color(.92f, .74f, .46f) };
        static readonly Dictionary<int, Texture2D> Robes = new Dictionary<int, Texture2D>();
        MaterialPropertyBlock _robe;

        void Dress(Folk f)
        {
            if (f.Cloth == 0 || f.Model != 3202007) return;
            int cloth = f.Cloth % Cloths.Length;
            if (!Robes.TryGetValue(cloth, out var tex) || !tex)
            {
                string path = Path.Combine(ClientConfig.Current.ClientPath, "resource", "textures", "object", "actor", "misc", "3202007b00.bmp.tx");
                try
                {
                    if (!File.Exists(path)) return;
                    var tx = TxTexture.Load(path);
                    byte[] rgba = tx.DecodeRgba32();
                    var px = new Color32[tx.Width * tx.Height];
                    var dye = Cloths[cloth];
                    for (int i = 0; i < px.Length; i++)
                    {
                        // TxTexture rows run from the top, Unity's from the bottom
                        int row = tx.Height - 1 - i / tx.Width, p = (row * tx.Width + i % tx.Width) * 4;
                        float r = rgba[p] / 255f, g = rgba[p + 1] / 255f, b = rgba[p + 2] / 255f;
                        float hi = Mathf.Max(r, Mathf.Max(g, b)), lo = Mathf.Min(r, Mathf.Min(g, b)), sat = hi > 0f ? (hi - lo) / hi : 0f;
                        // linen is pale and grey; skin, sash and shoes keep their colour
                        float k = Mathf.InverseLerp(.38f, .25f, sat) * Mathf.InverseLerp(.22f, .38f, hi);
                        px[i] = new Color(Mathf.Lerp(r, r * dye.r, k), Mathf.Lerp(g, g * dye.g, k), Mathf.Lerp(b, b * dye.b, k), 1f);
                    }
                    tex = new Texture2D(tx.Width, tx.Height, TextureFormat.RGBA32, true) { name = "robe " + cloth, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
                    tex.SetPixels32(px); tex.Apply(true, true);
                    Robes[cloth] = tex;
                }
                catch (Exception e) { Debug.LogWarning("[OpenVCO] town life: robe: " + e.Message); return; }
            }
            _robe ??= new MaterialPropertyBlock();
            foreach (var r in f.Root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i] || mats[i].name.IndexOf("3202007b00", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    // per renderer, as the fades are: a block of one material only would hide those
                    if (mats.Length > 1) { mats[i] = Dyed(mats[i], cloth, tex); r.sharedMaterials = mats; continue; }
                    r.GetPropertyBlock(_robe);
                    _robe.SetTexture("_BaseMap", tex);
                    r.SetPropertyBlock(_robe);
                }
            }
        }

        static readonly Dictionary<int, Material> DyedMaterials = new Dictionary<int, Material>();

        static Material Dyed(Material from, int cloth, Texture2D tex)
        {
            if (DyedMaterials.TryGetValue(cloth, out var m) && m) return m;
            m = new Material(from) { name = "robe " + cloth };
            m.SetTexture("_BaseMap", tex);
            return DyedMaterials[cloth] = m;
        }

        // ---- where they play ------------------------------------------------------------------------------------------------------

        /// <summary>Wells, fountains, trees and the like: small closed islands in open ground with room to run all round.</summary>
        static List<(Vector2, float)> RingsOf(NavGrid grid)
        {
            var found = new List<(Vector2, float)>();
            int w = grid.Width, h = grid.Height, most = Mathf.CeilToInt(5f / grid.CellSize);
            var seen = new bool[w * h];
            var todo = new Stack<int>();
            for (int i = 0; i < seen.Length; i++)
            {
                if (seen[i] || grid.IsOpen(i % w, i / w)) continue;
                int x0 = w, x1 = 0, z0 = h, z1 = 0; bool edge = false;
                seen[i] = true; todo.Push(i);
                while (todo.Count > 0)
                {
                    int c = todo.Pop(), x = c % w, z = c / w;
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); z0 = Math.Min(z0, z); z1 = Math.Max(z1, z);
                    if (x == 0 || z == 0 || x == w - 1 || z == h - 1) { edge = true; continue; }
                    foreach (int n in new[] { c - 1, c + 1, c - w, c + w })
                        if (!seen[n] && !grid.IsOpen(n % w, n / w)) { seen[n] = true; todo.Push(n); }
                }
                int wide = x1 - x0 + 1, deep = z1 - z0 + 1;
                if (edge || wide > most || deep > most || Mathf.Max(wide, deep) * grid.CellSize < .9f || wide > deep * 2 || deep > wide * 2) continue;
                var (ax, az) = grid.Center(x0, z0); var (bx, bz) = grid.Center(x1, z1);
                var centre = new Vector2((ax + bx) / 2f, (az + bz) / 2f);
                float r = new Vector2(wide, deep).magnitude * grid.CellSize / 2f + .75f;
                bool room = true;
                for (int k = 0; k < 16 && room; k++)
                {
                    var p = On(centre, r, k); var q = On(centre, r, k + 1); var o = On(centre, r + 1f, k);
                    room = grid.IsWalkable(p.x, p.y) && grid.IsWalkable(o.x, o.y) && grid.LineOfSight(p.x, p.y, q.x, q.y);
                }
                if (room) found.Add((centre, r));
            }
            return found;
        }

        static Vector2 On(Vector2 centre, float r, int sixteenth)
        {
            float a = sixteenth * Mathf.PI / 8f;
            return centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
        }

        /// <summary>Open ground off the doors, shops, seats and gates; best round a well.</summary>
        Game FindPlayground(Vector2 me)
        {
            bool free(Vector2 p, float shop)
            {
                if (InWild(p) || NearDoor(p, 7f)) return false;
                foreach (var t in _thresholds) if ((t - p).sqrMagnitude < 49f) return false;
                foreach (var s in _shops) if ((s - p).sqrMagnitude < shop * shop) return false;
                foreach (var o in _furniturePoints) if ((o.P - p).sqrMagnitude < 9f) return false;
                foreach (var s in _seats) if ((s.Stand - p).sqrMagnitude < 9f) return false;
                return true;
            }
            var from = _thresholds.Count > 0 ? _thresholds[Random.Range(0, _thresholds.Count)] : Vector2.zero;
            if (_rings.Status == TaskStatus.RanToCompletion)
            {
                var near = _rings.Result.FindAll(o => (o.Centre - me).magnitude < PlayRange);
                near.Sort((a, b) => (a.Centre - me).sqrMagnitude.CompareTo((b.Centre - me).sqrMagnitude));
                foreach (var (centre, r) in near)
                {
                    if (!free(centre, 4.5f)) continue;
                    var at = On(centre, r, 0);
                    var way = _grid.FindPath(from.x, from.y, at.x, at.y, 20000, 3);
                    if (way == null || CrossesWild(from, way)) continue;
                    var g = new Game { Centre = centre, Ring = new Vector2[16], Radius = 7.5f };
                    for (int k = 0; k < 16; k++) g.Ring[k] = On(centre, r, k);
                    return g;
                }
            }
            for (int i = 0; i < 30; i++)
            {
                var q = Near(_shops.Count > 0 && i % 3 == 0 ? _shops[Random.Range(0, _shops.Count)] : me, 6f, PlayRange, 3);
                if (!q.HasValue || (q.Value - me).magnitude > PlayRange || !Roomy(q.Value, i < 18 ? 5f : 3.5f) || !free(q.Value, 5f)) continue;
                var way = _grid.FindPath(from.x, from.y, q.Value.x, q.Value.y, 20000, 3);
                if (way != null && !CrossesWild(from, way)) return new Game { Centre = q.Value, Radius = i < 18 ? 7f : 5f };
            }
            return null;
        }

        // ---- the games --------------------------------------------------------------------------------------------------------------

        /// <summary>A child with nothing to do: to the playground, or ready for the next move of the game.</summary>
        bool Play(Folk f)
        {
            if (_game == null) return false;
            if ((f.P - _game.Centre).magnitude > _game.Radius + 3f)
                if (Go(f, Near(_game.Centre, 1.5f, _game.Radius * .7f), null)) { f.Purpose = "off to play"; return true; }
            if (_game.Kind == "rest")
            {
                foreach (var o in _folk) if (o != f && o.Role == Role.Child && (o.P - f.P).sqrMagnitude < 36f) { f.Look = o.P; break; }
                float r = Random.value;
                Pause(f, Random.Range(2f, 5f), r < .3f ? "hehe0" : r < .6f ? "talking0" : "standing0", "standing0");
            }
            else Pause(f, .35f, "standing0");
            return true;
        }

        bool Plays(Folk f) => f.Role == Role.Child && f.Seat == null && f.Loaded && f.Root && !f.GoHome && !f.GateBound && !f.Departing && !f.Shelter.HasValue && !f.Hurries && f.State != State.Talk && f.Leader == null &&
            (f.P - _game.Centre).magnitude < (_game.Kind == "dog" ? 26f : _game.Radius + 4f);

        void PlayTick(Vector2 me)
        {
            if (_grid == null || _place != "city" && !_folk.Exists(f => f.Role == Role.Child)) return;
            _rings ??= StartRings(_grid);
            if (!TownDay.ChildrenOut(Hour) || Raining) { EndDogChase(); if (_game != null) _game.Kind = "rest"; return; }
            if (_game == null)
            {
                if (Time.time < _playAt || !_rings.IsCompleted || !_folk.Exists(f => f.Role == Role.Child)) return;
                _playAt = Time.time + 8f;
                _game = FindPlayground(me);
                if (_game != null) _game.Ends = Time.time + Random.Range(3f, 8f);
                return;
            }
            if (Time.time < _game.Next) return;
            _game.Next = Time.time + .3f;
            // the crowd is only there round the player: children he has left behind find a new place where he is now
            if ((_game.Centre - me).magnitude > PlayRange + 20f && !_folk.Exists(f => f.Role == Role.Child && f.Loaded && (f.P - me).magnitude < PlayRange))
            {
                EndDogChase(); _game = null; _playAt = 0f; return;
            }
            var kids = _folk.FindAll(Plays);
            if (Time.time >= _game.Ends) NextGame(kids);
            if (kids.Count == 0) return;
            switch (_game.Kind)
            {
                case "tag": Tag(kids); break;
                case "ring": RunRound(kids); break;
                case "dog": ChaseDog(kids); break;
            }
            if (Time.time > _game.NextSay)
            {
                _game.NextSay = Time.time + Random.Range(14f, 30f);
                var f = kids[Random.Range(0, kids.Count)];
                if ((f.P - me).sqrMagnitude < 400f && InView(f.P, f.Y) && LineOf("child") is string line) TownBubbles.Say(f.Root.transform, f.Height + .1f, line, 3.5f);
            }
        }

        static Task<List<(Vector2, float)>> StartRings(NavGrid grid) => Task.Run(() => RingsOf(grid));

        void NextGame(List<Folk> kids)
        {
            EndDogChase();
            if (_game.Kind != "rest" || kids.Count == 0)
            {
                _game.Kind = "rest"; _game.Ends = Time.time + Random.Range(9f, 20f);
                foreach (var f in kids) { f.Arrive = null; f.Route.Clear(); f.Vel = Vector2.zero; Pause(f, Random.Range(1f, 3f), "standing0"); }
                return;
            }
            _game.Ends = Time.time + Random.Range(22f, 45f);
            var dog = _strays.Find(s => !s.Breed.Cat && !s.Breed.Hen && s.A && !s.Hides && (s.P - _game.Centre).sqrMagnitude < 400f);
            float roll = Random.value;
            if (dog != null && (roll < .3f || kids.Count < 2)) { _game.Kind = "dog"; _game.Dog = dog; dog.Haste = 2.3f; dog.Until = 0f; return; }
            if (_game.Ring != null && (roll < .65f || kids.Count < 2))
            {
                _game.Kind = "ring"; _game.Way = Random.value < .5f ? 1 : -1;
                foreach (var f in kids) f.RingAt = Nearest(f.P);
                return;
            }
            if (kids.Count < 2) { _game.Ends = Time.time + 8f; return; }
            _game.Kind = "tag"; _game.It = kids[Random.Range(0, kids.Count)];
        }

        int Nearest(Vector2 p)
        {
            int best = 0;
            for (int k = 1; k < 16; k++) if ((_game.Ring[k] - p).sqrMagnitude < (_game.Ring[best] - p).sqrMagnitude) best = k;
            return best;
        }

        void Tag(List<Folk> kids)
        {
            var it = _game.It;
            if (it == null || !kids.Contains(it)) it = _game.It = kids[Random.Range(0, kids.Count)];
            Folk prey = null; float near = float.MaxValue;
            foreach (var f in kids)
            {
                if (f == it) continue;
                float d = (f.P - it.P).magnitude;
                if (d < near) { near = d; prey = f; }
            }
            if (prey == null) return;
            if (Time.time >= it.PlayPause)
            {
                if (near < 1.2f)
                {
                    // caught: the other one is it now, and lets everybody get away first
                    _game.It = prey; prey.PlayPause = Time.time + 1.9f; it.PlayPause = 0f;
                    prey.Vel = Vector2.zero; prey.Route.Clear(); prey.Look = it.P;
                    Work(prey, 1.4f, "hehe0", "standing0");
                    Dash(it, prey.P);
                    return;
                }
                Go(it, prey.P + prey.Vel * .35f, null);
            }
            foreach (var f in kids)
            {
                if (f == it) continue;
                if ((f.P - it.P).magnitude < 4.2f && (f.State != State.Walk || (f.Goal - it.P).magnitude < 3f)) Dash(f, it.P);
                else if (f.State == State.Idle) f.Look = it.P;
            }
        }

        /// <summary>Away from the chaser, but not off the playground.</summary>
        void Dash(Folk f, Vector2 from)
        {
            Vector2? best = null; float score = float.MinValue;
            for (int i = 0; i < 7; i++)
            {
                var q = Near(_game.Centre, .5f, _game.Radius, 2);
                if (!q.HasValue) continue;
                var way = q.Value - f.P;
                float s = Mathf.Min((q.Value - from).magnitude, 9f) - 5f * Mathf.Max(0f, Vector2.Dot(way.normalized, (from - f.P).normalized)) - (way.magnitude < 2.5f ? 4f : 0f);
                if (s > score) { score = s; best = q; }
            }
            Go(f, best, null);
        }

        void RunRound(List<Folk> kids)
        {
            foreach (var f in kids)
            {
                if (f.State == State.Walk && (f.Goal - f.P).magnitude > 1.3f) continue;
                if ((f.P - _game.Ring[f.RingAt]).magnitude > 3f) f.RingAt = Nearest(f.P);
                f.RingAt = (f.RingAt + 3 * _game.Way + 16) % 16;
                Go(f, _game.Ring[f.RingAt], null);
            }
            if (Random.value < .02f) _game.Way = -_game.Way;
        }

        void ChaseDog(List<Folk> kids)
        {
            var dog = _game.Dog;
            if (dog == null || !_strays.Contains(dog) || dog.Hides || (dog.P - _game.Centre).magnitude > 24f) { _game.Ends = 0f; return; }
            if (!dog.Walks) Stroll(dog);
            for (int i = 0; i < kids.Count; i++)
            {
                var gap = dog.P - kids[i].P;
                if (gap.magnitude < 1.7f) continue; // never treads on it
                Go(kids[i], dog.P - gap.normalized * (1.3f + i * .5f), null);
            }
        }

        void EndDogChase()
        {
            var dog = _game?.Dog;
            if (dog == null) return;
            _game.Dog = null; dog.Haste = 1f;
            if (dog.Root && dog.A) { Halt(dog, 4f, 9f); if (!dog.Hides) Say(dog); }
        }

        string PlayReport() => _game == null ? "no playground, rings " + (_rings != null && _rings.IsCompleted ? _rings.Result.Count.ToString() : "?")
            : "plays " + _game.Kind + " at " + _game.Centre.ToString("F1") + (_game.Ring != null ? " round something" : "") + " for " + (_game.Ends - Time.time).ToString("F0") + " s";
    }
}
