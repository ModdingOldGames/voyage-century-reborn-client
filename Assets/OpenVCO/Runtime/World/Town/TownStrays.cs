using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using OpenVCO.Core;
using OpenVCO.Rendering;
using OpenVCO.UI;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// A stray dog or cat here and there in the cities and ports (server docs/city-life.md "Strays"): 0.70's own pet models, drawn
    /// and moved by this client only, like the townsfolk. The server knows nothing of them, so nobody and nothing can target,
    /// hit, tame or be credited with one, and a 0.70 client never hears of them. They stroll, stop, look about and now and then
    /// say what a dog or a cat says; a click makes one turn round and answer.
    /// </summary>
    public sealed partial class TownLife
    {
        /// <summary>A breed: the 0.70 actor model and the size it is drawn at (shoulders 0.4-0.6 m for a dog, 0.3 m for a cat).</summary>
        sealed class Breed
        {
            public int Model; public bool Cat, Hen; public float Size, Pace, Height;
            public Breed(int model, bool cat, float size, float pace, float height) { Model = model; Cat = cat; Size = size; Pace = pace; Height = height; }
        }

        static readonly Breed Dalmatian = new Breed(3324128, false, .76f, .95f, .8f), BlackBoxer = new Breed(3324129, false, .7f, 1f, .8f), Boxer = new Breed(3324130, false, .7f, 1f, .8f),
            Collie = new Breed(3324131, false, .74f, .95f, .85f), BlackDog = new Breed(3324132, false, .72f, 1f, .85f), GreyDog = new Breed(3324133, false, .72f, 1f, .85f),
            Chow = new Breed(3324136, false, .85f, .8f, .75f), BlackHound = new Breed(3324137, false, 1f, .8f, .65f), RedHound = new Breed(3324138, false, 1f, .8f, .65f),
            LongHair = new Breed(3324140, true, .95f, .55f, .45f), WhiteCat = new Breed(3324141, true, .95f, .55f, .45f), Tabby = new Breed(3324142, true, 1f, .6f, .48f), GreyTabby = new Breed(3324143, true, 1f, .6f, .48f);

        static readonly Breed Hen = new Breed(3300022, false, .8f, .5f, .4f) { Hen = true };

        static Breed[] DogsOf(string culture)
        {
            switch (culture)
            {
                case "ottoman": case "maghreb": case "arabia": case "africa": case "india": case "southeast": return new[] { Boxer, BlackDog, GreyDog, RedHound };
                case "china": case "korea": case "japan": return new[] { Chow, Boxer, BlackDog };
                default: return new[] { Collie, BlackBoxer, Boxer, BlackDog, GreyDog, BlackHound, RedHound, Dalmatian };
            }
        }

        static Breed[] CatsOf(string culture)
            => culture == "ottoman" || culture == "arabia" || culture == "maghreb" ? new[] { Tabby, GreyTabby, WhiteCat, LongHair } : new[] { Tabby, GreyTabby, Tabby, GreyTabby, WhiteCat };

        static readonly string[] Barks = { "Woof woof!", "Woof!", "Arf arf!", "Ruff!" }, Meows = { "Meow!", "Meow?", "Mrrow!", "Purr purr." }, Clucks = { "Cluck cluck!", "Cluck?", "Bawk!" };

        sealed class Stray
        {
            public Breed Breed; public GameObject Root; public ActorAnimator A; public bool Failed;
            public Vector2 P, Goal, Home; public float Y, GroundY, Yaw, Speed, Until, NextGround, NextSay, AnsweredAt = -100f, BlockedSince = -1f;
            public readonly List<Vector2> Route = new List<Vector2>(); public int RouteAt; public bool Walks; public int Side; public float SideUntil; public Vector2? Look; public string Clip = "";
            /// <summary>Haste: chased, it runs. Hides: out of the rain or asleep somewhere, not drawn. Refuge: its place under a roof.</summary>
            public float Haste = 1f, NextHide; public bool Hides; public Vector2? Refuge;
        }

        readonly List<Stray> _strays = new List<Stray>();
        bool _straysDone;
        Stray _hoverStray, _pressStray, _walkingToStray; float _strayWalkSince;
        /// <summary>QA: at least this many in every town (0 = as the town has them).</summary>
        public static int StrayCount;

        /// <summary>QA (AgentBridge "town"): the strays and children out of doors and where they are, for pictures: they have no entity id.</summary>
        public static string DescribeSmall()
        {
            if (Instance == null) return "no town";
            var c = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder();
            foreach (var s in Instance._strays)
                if (!s.Hides) sb.Append(s.Breed.Cat ? "cat" : s.Breed.Hen ? "hen" : "dog").AppendFormat(c, " {0:0.0} {1:0.0} {2:0.0}{3}\n", s.P.x, s.Y, s.P.y, s.Walks ? " walks" : "");
            foreach (var f in Instance._folk)
                if (f.Role == Role.Child) sb.AppendFormat(c, "child {0:0.0} {1:0.0} {2:0.0}\n", f.P.x, f.Y, f.P.y);
            return sb.Length > 0 ? sb.ToString() : "nobody small";
        }

        void ClearStrays() { _strays.Clear(); _straysDone = false; _hoverStray = _pressStray = _walkingToStray = null; } // the models go with _holder

        /// <summary>How many: by the size of the town, always the same ones in the same place; some have none, a third of the taverns a cat.</summary>
        void PlaceStrays()
        {
            if (_straysDone || Time.time - _sceneAt < 6f) return;
            _straysDone = true;
            var dice = new System.Random(_scene * 31 + 7);
            int count, cats;
            if (_place == "tavern" || _place == "interior")
            {
                count = _keeper.HasValue && dice.Next(3) == 0 ? 1 : 0;
                cats = count;
            }
            else
            {
                float area = _grid.OpenCells * _grid.CellSize * _grid.CellSize;
                count = Math.Max(0, (area < 3000f ? 1 : area < 9000f ? 2 : 3) - (dice.Next(4) == 0 ? 1 : 0));
                cats = count == 0 ? 0 : count == 1 ? dice.Next(2) : 1 + dice.Next(count - 1);
            }
            if (StrayCount > count) { count = StrayCount; cats = count / 2; }
            var dogs = DogsOf(_culture); var tabbies = CatsOf(_culture);
            int dog = dice.Next(dogs.Length), cat = dice.Next(tabbies.Length);
            for (int i = 0; i < count; i++)
            {
                var breed = i < cats ? tabbies[(cat + i) % tabbies.Length] : dogs[(dog + i) % dogs.Length];
                var home = StrayHome(breed.Cat, dice);
                if (!home.HasValue) continue;
                var s = new Stray { Breed = breed, P = home.Value, Home = home.Value, Yaw = dice.Next(360), Until = Time.time + Random.Range(3f, 12f), NextSay = Time.time + Random.Range(15f, 70f) };
                s.Y = s.GroundY = GroundAt(s.P, _meY, true);
                s.Root = new GameObject("stray " + (breed.Cat ? "cat " : "dog ") + breed.Model);
                s.Root.transform.SetParent(_holder, false);
                s.Root.transform.localScale = Vector3.one * breed.Size;
                s.Root.transform.SetPositionAndRotation(new Vector3(s.P.x, s.Y, s.P.y), Quaternion.Euler(0f, s.Yaw, 0f));
                _strays.Add(s);
                _ = LoadStray(s);
            }
            PlaceHens(dice);
        }

        /// <summary>QA: every dog, or every cat, in a row along +X, standing still.</summary>
        void StrayRow(Vector2 from, float yaw, bool cats)
        {
            foreach (var s in _strays) Destroy(s.Root);
            ClearStrays();
            _straysDone = true;
            foreach (var breed in cats ? new[] { LongHair, WhiteCat, Tabby, GreyTabby } : new[] { Dalmatian, BlackBoxer, Boxer, Collie, BlackDog, GreyDog, Chow, BlackHound, RedHound })
            {
                var s = new Stray { Breed = breed, P = from, Home = from, Yaw = yaw, Until = float.MaxValue, NextSay = float.MaxValue };
                from.x += cats ? .7f : .95f;
                s.Y = s.GroundY = GroundAt(s.P, _meY, true);
                s.Root = new GameObject("stray row " + breed.Model);
                s.Root.transform.SetParent(_holder, false);
                s.Root.transform.localScale = Vector3.one * breed.Size;
                _strays.Add(s);
                _ = LoadStray(s);
            }
        }

        /// <summary>Cats keep to crates, stalls and seats, dogs to the tavern, the shops, the docker and the gates; open ground, well apart.</summary>
        Vector2? StrayHome(bool cat, System.Random dice)
        {
            var by = new List<Vector2>();
            if (_place == "tavern" || _place == "interior") { if (_keeper.HasValue) by.Add(_keeper.Value); }
            else if (cat)
            {
                foreach (var f in _furniture) by.Add(new Vector2(f.At.X, f.At.Z));
                foreach (var pile in _piles) by.Add(XZ(pile.Box.center));
                by.AddRange(_shops);
            }
            else
            {
                if (_keeper.HasValue) by.Add(_keeper.Value);
                if (_docker.HasValue) by.Add(_docker.Value);
                if (_market.HasValue) by.Add(_market.Value);
                foreach (var gate in _gates) by.Add(gate.P);
                by.AddRange(_shops);
            }
            if (by.Count == 0) by.AddRange(_shops);
            for (int i = 0; i < 24 && by.Count > 0; i++)
            {
                var spot = Near(by[dice.Next(by.Count)], 2.5f, 9f);
                if (spot.HasValue && StrayMayStand(spot.Value) && !_strays.Exists(o => (o.Home - spot.Value).sqrMagnitude < 144f)) return spot;
            }
            return null;
        }

        bool StrayMayStand(Vector2 p)
        {
            if (InWild(p) || NearDoor(p, DoorKeepOff) || RealNear(p, 1.3f)) return false;
            foreach (var t in _thresholds) if ((t - p).sqrMagnitude < 6f) return false;
            foreach (var f in _folk) if ((f.P - p).sqrMagnitude < 1.2f) return false;
            foreach (var o in _furniturePoints) if ((o.P - p).sqrMagnitude < .8f) return false;
            return true;
        }

        async Task LoadStray(Stray s)
        {
            ActorFactory.ActorData data = null;
            try { data = await ActorFactory.Instance.GetAsync(s.Breed.Model, new Dictionary<string, int>()); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] town life: stray " + s.Breed.Model + ": " + e.Message); }
            if (!s.Root) return;
            if (data == null || !data.Drawable) { s.Failed = true; return; }
            var go = ActorFactory.Instance.Instantiate(data, s.Root.transform);
            go.name = "model " + s.Breed.Model;
            s.A = go.GetComponent<ActorAnimator>();
            StrayClip(s, "standing0");
        }

        static void StrayClip(Stray s, string clip)
        {
            if (!s.A || s.Clip == clip) return;
            s.Clip = clip;
            s.A.Play(true, clip, clip == "running0" ? "walking0" : "standing0", "standing0");
        }

        /// <summary>The townsfolk go round an animal as round anybody else.</summary>
        void GatherStrays()
        {
            foreach (var s in _strays)
                if (s.A && !s.Hides) _others.Add((s.P, s.Walks ? new Vector2(Mathf.Sin(s.Yaw * Mathf.Deg2Rad), Mathf.Cos(s.Yaw * Mathf.Deg2Rad)) * s.Speed : Vector2.zero, !s.Walks));
        }

        void TickStrays(Vector2 me, float dt)
        {
            PlaceStrays();
            for (int i = _strays.Count - 1; i >= 0; i--)
            {
                var s = _strays[i];
                if (s.Failed) { Destroy(s.Root); _strays.RemoveAt(i); continue; }
                float far = (s.P - me).magnitude;
                bool shown = far < ShowRange && !s.Hides;
                if (s.Root.activeSelf != shown) { s.Root.SetActive(shown); s.Clip = ""; if (shown) StrayClip(s, s.Walks ? "walking0" : "standing0"); }
                if (!s.A || StrayHides(s, shown, me) || !shown) continue;
                if (s.Walks) StrollOn(s, dt);
                else
                {
                    s.Speed = 0f;
                    if (s.Look.HasValue) Turn(s, s.Look.Value - s.P, 200f, dt);
                    if (Time.time >= s.Until) Stroll(s);
                }
                if (Time.time >= s.NextGround) { s.NextGround = Time.time + .2f; s.GroundY = GroundAt(s.P, s.Y, false); }
                s.Y = Mathf.Lerp(s.Y, s.GroundY, 1f - Mathf.Exp(-12f * dt));
                s.Root.transform.SetPositionAndRotation(new Vector3(s.P.x, s.Y, s.P.y), Quaternion.Euler(0f, s.Yaw, 0f));
                if (Time.time > s.NextSay)
                {
                    s.NextSay = Time.time + Random.Range(65f, 150f);
                    if (far < 16f && InView(s.P, s.Y)) Say(s);
                }
            }
        }

        void Say(Stray s)
        {
            var lines = s.Breed.Hen ? Clucks : s.Breed.Cat ? Meows : Barks;
            TownBubbles.Say(s.Root.transform, s.Breed.Height + .1f, Loc.Tr(lines[Random.Range(0, lines.Length)]), 3f);
        }

        /// <summary>Three or four hens with one home, in the village-like ports only.</summary>
        void PlaceHens(System.Random dice)
        {
            if (!OpenAir || !TownDay.Villages.Contains(_scene)) return;
            var home = StrayHome(false, dice);
            if (!home.HasValue) return;
            for (int i = 0, n = 3 + dice.Next(2); i < n; i++)
            {
                var at = Near(home.Value, .6f, 3f);
                if (!at.HasValue || !StrayMayStand(at.Value)) continue;
                var s = new Stray { Breed = Hen, P = at.Value, Home = home.Value, Yaw = dice.Next(360), Until = Time.time + Random.Range(1f, 8f), NextSay = Time.time + Random.Range(20f, 90f) };
                s.Y = s.GroundY = GroundAt(s.P, _meY, true);
                s.Root = new GameObject("hen " + i);
                s.Root.transform.SetParent(_holder, false);
                s.Root.transform.localScale = Vector3.one * Hen.Size;
                s.Root.transform.SetPositionAndRotation(new Vector3(s.P.x, s.Y, s.P.y), Quaternion.Euler(0f, s.Yaw, 0f));
                _strays.Add(s);
                _ = LoadStray(s);
            }
        }

        /// <summary>Rain sends them under a roof, night sends dogs and hens to sleep. They only go from sight, and come back, unseen.</summary>
        bool StrayHides(Stray s, bool shown, Vector2 me)
        {
            if (!OpenAir) return false;
            bool wet = Raining, asleep = s.Breed.Hen ? !TownDay.BirdsOut(Hour) : !s.Breed.Cat && !TownDay.DogsOut(Hour);
            if (s.Breed.Hen && !s.Hides && s.Haste <= 1f)
                foreach (var o in _others)
                    if (!o.Still && o.V.sqrMagnitude > 4f && (o.P - s.P).sqrMagnitude < 5f) { s.Haste = 3f; s.NextHide = Time.time + 2f; Stroll(s); break; }
            if (Time.time >= s.NextHide)
            {
                s.NextHide = Time.time + .5f;
                if (s.Breed.Hen && s.Haste > 1f) s.Haste = 1f;
                bool unseen = !shown || !InView(s.P, s.Y);
                if (!wet && !asleep)
                {
                    if (s.Refuge is Vector2 left) { ReleaseShelter(left); s.Refuge = null; s.Haste = 1f; }
                    if (s.Hides && !InView(s.Home, s.Y) && StrayMayStand(s.Home)) { s.Hides = false; s.P = s.Home; s.Walks = false; s.Until = Time.time + Random.Range(2f, 6f); s.NextGround = 0f; }
                }
                else if (!s.Hides)
                {
                    if (unseen && (asleep || !s.Refuge.HasValue)) s.Hides = true;
                    else if (wet && !s.Refuge.HasValue && s != _game?.Dog)
                    {
                        s.Refuge = ShelterFor(s.P, 30f);
                        if (s.Refuge is Vector2 to) RunTo(s, to);
                        else { s.NextHide = Time.time + 3f; if (!s.Walks) { s.Haste = 1.6f; Stroll(s); } }
                    }
                }
            }
            if (s.Hides && s.Root.activeSelf) { s.Root.SetActive(false); s.Clip = ""; }
            if (s.Hides) return true;
            if (s.Refuge.HasValue && !s.Walks) { s.Haste = 1f; s.Until = Time.time + 3f; } // stays there
            return false;
        }

        void RunTo(Stray s, Vector2 to)
        {
            var path = _grid.FindPath(s.P.x, s.P.y, to.x, to.y);
            if (path == null || path.Count == 0) return;
            s.Route.Clear();
            foreach (var q in path) s.Route.Add(new Vector2(q.X, q.Z));
            s.Goal = to; s.RouteAt = 0; s.Walks = true; s.Look = null; s.BlockedSince = -1f; s.Haste = s.Breed.Cat ? 2.6f : 2f;
        }

        /// <summary>Somewhere else near home, not far.</summary>
        void Stroll(Stray s)
        {
            s.Look = null;
            s.Until = Time.time + Random.Range(3f, 7f);
            for (int i = 0; i < 6; i++)
            {
                var goal = s.Breed.Hen ? Near(s.Haste > 1f ? s.P : s.Home, 1f, 5f) : Near(i < 3 || s.Haste > 1f ? s.P : s.Home, s.Haste > 1f ? 7f : 3f, s.Haste > 1f ? 15f : 11f);
                if (!goal.HasValue || (goal.Value - s.Home).sqrMagnitude > 484f || !StrayMayStand(goal.Value)) continue;
                if (s.Breed.Hen && _strays.Exists(o => o != s && !o.Hides && (o.P - goal.Value).sqrMagnitude < .36f)) continue; // one hen's length apart
                var path = _grid.FindPath(s.P.x, s.P.y, goal.Value.x, goal.Value.y);
                if (path == null || path.Count == 0 || CrossesWild(s.P, path)) continue;
                s.Route.Clear();
                float length = 0f; var from = s.P;
                foreach (var q in path) { var p = new Vector2(q.X, q.Z); length += (p - from).magnitude; from = p; if ((p - s.P).sqrMagnitude > .04f) s.Route.Add(p); }
                if (length > 24f || s.Route.Count == 0) continue;
                s.Goal = goal.Value; s.RouteAt = 0; s.Walks = true; s.BlockedSince = -1f; s.Side = 0;
                return;
            }
        }

        void Halt(Stray s, float min, float max)
        {
            s.Walks = false; s.Speed = 0f; s.Until = Time.time + Random.Range(min, max);
            if (s.Breed.Hen) { s.Until = Time.time + Random.Range(2.5f, 9f); StrayClip(s, Random.value < .7f ? "gather0" : "standing0"); return; }
            StrayClip(s, "standing0");
        }

        static float Turn(Stray s, Vector2 to, float rate, float dt)
        {
            if (to.sqrMagnitude < 1e-4f) return 0f;
            float off = Mathf.DeltaAngle(s.Yaw, Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
            s.Yaw += Mathf.Clamp(off, -rate * dt, rate * dt);
            return Mathf.Abs(off);
        }

        /// <summary>A step along the way: it goes where its nose points, bends round whoever stands there and stops when it cannot.</summary>
        void StrollOn(Stray s, float dt)
        {
            while (s.RouteAt < s.Route.Count - 1 && (s.Route[s.RouteAt] - s.P).sqrMagnitude < .12f) s.RouteAt++;
            var to = s.Route[s.RouteAt] - s.P;
            if (s.RouteAt == s.Route.Count - 1 && to.sqrMagnitude < .05f) { Halt(s, 9f, 40f); return; }
            var dir = to.normalized;
            // who is in the way: keep to the side once chosen
            Vector2? near = null; float best = 1.7f;
            void ahead(Vector2 p)
            {
                var d = p - s.P; float m = d.magnitude;
                if (m > 1e-3f && m < best && Vector2.Dot(d / m, dir) > .35f) { best = m; near = p; }
            }
            foreach (var o in _others) if ((o.P - s.P).sqrMagnitude > 1e-4f) ahead(o.P);
            foreach (var f in _folk) ahead(f.P);
            foreach (var o in _strays) if (o != s) ahead(o.P);
            float pace = s.Breed.Pace * s.Haste;
            if (near.HasValue)
            {
                var d = near.Value - s.P;
                if (s.Side == 0 || Time.time > s.SideUntil) s.Side = dir.x * d.y - dir.y * d.x > 0f ? 1 : -1;
                s.SideUntil = Time.time + 1.2f;
                var aside = new Vector2(dir.y, -dir.x) * s.Side;
                float bend = Mathf.InverseLerp(1.7f, .7f, best);
                var turned = (dir + aside * (1.6f * bend)).normalized;
                var probe = s.P + turned * .5f;
                if (_grid.IsWalkable(probe.x, probe.y)) dir = turned;
                if (best < .6f)
                {
                    pace = 0f;
                    if (s.BlockedSince < 0f) s.BlockedSince = Time.time;
                    else if (Time.time - s.BlockedSince > 1.5f) { Halt(s, 1f, 3f); return; }
                }
            }
            else s.BlockedSince = -1f;
            float off = Turn(s, dir, 150f * s.Haste, dt);
            if (off > 50f) pace *= .25f;
            s.Speed = Mathf.MoveTowards(s.Speed, pace, 2.2f * s.Haste * dt);
            StrayClip(s, s.Speed > .08f ? s.Haste > 1f ? "running0" : "walking0" : "standing0");
            if (s.A) s.A.Speed = s.Speed > .08f ? Mathf.Clamp(s.Speed / (s.Breed.Pace * s.Haste), .4f, 1.2f) * StrayGait : 1f;
            float a = s.Yaw * Mathf.Deg2Rad;
            var next = s.P + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (s.Speed * dt);
            if (_grid.IsWalkable(next.x, next.y)) s.P = next;
            else
            {
                // cut a corner too close: straight along the way for a step
                next = s.P + to.normalized * (s.Speed * dt);
                if (_grid.IsWalkable(next.x, next.y)) s.P = next;
                else Halt(s, 1f, 3f);
            }
        }

        /// <summary>How fast the walking clip runs at the breed's own pace.</summary>
        public static float StrayGait = 1f;

        /// <summary>The animal under the pointer, nearer than what is already found there.</summary>
        void HoverStray(Camera cam, Vector2 mouse, ref float best)
        {
            foreach (var s in _strays)
            {
                if (!s.A || s.Hides || !s.Root.activeSelf) continue;
                var middle = s.Root.transform.position + Vector3.up * (s.Breed.Height * .45f);
                var at = cam.WorldToScreenPoint(middle);
                if (at.z < .5f || at.z > 30f || at.z >= best) continue;
                float r = Mathf.Max(9f, (cam.WorldToScreenPoint(middle + cam.transform.up * (s.Breed.Height * .6f)) - at).magnitude);
                if (((Vector2)at - mouse).sqrMagnitude < r * r) { best = at.z; _hoverStray = s; }
            }
        }

        void CallStray(OpenVCO.Client.GameClient c, Stray s, Vector2 me)
        {
            if ((s.P - me).magnitude > TalkDistance)
            {
                _walkingToStray = s; _strayWalkSince = Time.time;
                c.MoveTo(s.P.x, s.P.y);
                Halt(s, 6f, 10f); // it waits for whoever comes
                return;
            }
            _walkingToStray = null;
            if (Time.time - s.AnsweredAt < 2.5f) return;
            s.AnsweredAt = Time.time;
            s.NextSay = Mathf.Max(s.NextSay, Time.time + 60f);
            Halt(s, 5f, 9f);
            s.Look = me;
            Say(s);
        }

        void StrayWalk(OpenVCO.Client.GameClient c, Vector2 me)
        {
            var s = _walkingToStray;
            if (s == null) return;
            if (!_strays.Contains(s) || Time.time - _strayWalkSince > 20f) { _walkingToStray = null; return; }
            if ((s.P - me).magnitude > TalkDistance) return;
            if (c.World.Self.IsMoving(OpenVCO.Client.GameClient.Now)) c.Stop();
            CallStray(c, s, me);
        }

        string StrayReport(Vector2 me)
        {
            var sb = new StringBuilder("strays " + _strays.Count + "\n");
            for (int i = 0; i < _strays.Count; i++)
            {
                var s = _strays[i];
                sb.Append(i).Append(s.Breed.Cat ? " cat " : " dog ").Append(s.Breed.Model).Append(' ').Append(s.P.ToString("F2")).Append(s.Walks ? " walks to " + s.Goal.ToString("F1") : " stands")
                    .Append(" d ").Append((s.P - me).magnitude.ToString("F1", CultureInfo.InvariantCulture)).Append(s.A ? "" : " loading");
                if (Camera.main != null) { var sp = Camera.main.WorldToScreenPoint(s.Root.transform.position + Vector3.up * .2f); if (sp.z > 0) sb.Append(" screen ").Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(Screen.height - sp.y)); }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
