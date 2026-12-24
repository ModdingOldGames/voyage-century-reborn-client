using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Core;
using OpenVCO.Rendering;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// The day and the weather in the streets (server docs/city-life.md "Day and night", "Rain"). The number of people follows
    /// TownDay; whoever is too many walks home into a doorway or to the tavern, one after another, and in the morning they come out
    /// of the doors again. When it rains they hurry under the nearest roof or indoors; vendors, porters and the watch stay. At night
    /// the watch carries lanterns and a few good-natured drunks are about near the tavern. All of it in this client only.
    /// </summary>
    public sealed partial class TownLife
    {
        sealed partial class Folk
        {
            public bool GoHome, Hurries, WalkRuns;
            public float FleeAt = -1f, WalkPace, DryAt, SwayAt = Random.Range(0f, 9f), NextMumble = Time.time + Random.Range(8f, 25f);
            public Vector2? Shelter;
            public Lantern Lantern;
        }

        /// <summary>QA (town.txt "rhythm"): the hour and the rain the townsfolk go by, -1 = the real ones.</summary>
        public static float QaHour = -1f, QaRain = -1f;

        /// <summary>The rain over the streets, 0..1 (0 indoors), and whether it is worth running from.</summary>
        static float RainNow => QaRain >= 0f ? QaRain : CityWeather.RainAmount;
        static bool Raining => QaRain >= 0f ? QaRain > .12f : CityWeather.Raining;
        static bool HeavyRain => QaRain >= 0f ? QaRain > .6f : CityWeather.HeavyRain;
        /// <summary>Weather for a parasol: neither rain nor the last half minute before it.</summary>
        static bool Sunny => !Raining && (QaRain >= 0f || CityWeather.RainWarning < 0f || CityWeather.RainWarning > 30f);

        readonly List<Vector2> _tavernDoors = new List<Vector2>();
        float _homeAt, _dry = 1f;
        bool _wasRaining;

        void ClearRhythm()
        {
            _tavernDoors.Clear(); _roofs.Clear(); _shelters.Clear(); _roofCell = 0; _roofsDone = false;
            _dry = 1f; _wasRaining = false; _homeAt = 0f;
            _rings = null; _game = null; _playAt = 0f;
            ClearBirds();
        }

        /// <summary>How many of n belong in the streets at this hour and in this weather.</summary>
        int OutNow(int n) => Mathf.Max(3, Mathf.RoundToInt(n * TownDay.Streets(Hour) * _dry));

        /// <summary>The same for the corner of a tavern keeper in the open street.</summary>
        static int CornerCount => Mathf.Clamp(Mathf.RoundToInt(TavernCornerCount * TownDay.Taverns(Hour)), 2, 7);

        int DrunksWanted => !OpenAir || !TavernSpot.HasValue ? 0 : _place == "dock" ? Mathf.Min(1, TownDay.Drunks(Hour)) : TownDay.Drunks(Hour);

        /// <summary>Guests of a tavern by the hour, never more than its seats and the bar take.</summary>
        int GuestsNow(int n)
        {
            int seats = 0;
            foreach (var s in _seats) if (!s.Held) seats++;
            return Mathf.Clamp(Mathf.RoundToInt(n * TownDay.Taverns(Hour)), 5, Mathf.Max(6, seats + 7)); // barmaid, singer, two dancers, three at the bar
        }

        void RhythmTick(Vector2 me, float dt)
        {
            if (OpenAir)
            {
                ScanRoofs();
                RainWatch(dt);
                PlayTick(me);
                Mumble(me);
                Lamps();
            }
            if (Time.time < _homeAt) return;
            _homeAt = Time.time + Random.Range(1.5f, 4.5f);
            SendHome();
        }

        // ---- going home -----------------------------------------------------------------------------------------------------

        void SendHome()
        {
            int leaving = 0, drunks = 0, wanted = Wanted();
            foreach (var f in _folk) { if (f.GoHome || f.Departing) leaving++; if (f.Role == Role.Drunk && !f.GoHome) drunks++; }
            wanted -= Mathf.Max(0, DrunksWanted - drunks); // somebody goes home for them
            Folk pick = null; float best = float.MinValue;
            bool late = !TownDay.ChildrenOut(Hour);
            foreach (var f in _folk)
            {
                if (f.Staged || f.GoHome || f.Departing || f.GateBound || !f.Loaded) continue;
                float score;
                if (f.Role == Role.Child) { if (!late) continue; score = 100f; }
                else if (f.Role == Role.Drunk) { if (drunks <= DrunksWanted) continue; score = 50f; }
                else if (f.Role == Role.Porter && _place == "city" && Night) { if (f.Load != null || f.Slot != null || f.Lift != 0 || f.LiftPending != 0) continue; score = 40f; }
                else if (_folk.Count - leaving <= wanted) continue;
                else if (_place == "tavern") { if (f.Role != Role.Drinker && f.Role != Role.BarPatron) continue; score = 0f; }
                else if (f.Role == Role.Walker || f.Role == Role.Gentry) score = 10f;
                else if (f.Role == Role.Merchant && Night || f.Role == Role.Drinker || f.Role == Role.BarPatron) score = 5f;
                else continue;
                score += Random.value * 9f - (f.Shelter.HasValue ? 6f : 0f) - (_talkOf.ContainsKey(f) ? 4f : 0f);
                if (score > best) { best = score; pick = f; }
            }
            if (pick == null) return;
            if (_place == "tavern") { pick.LeaveAt = Time.time; if (pick.State == State.Sit) pick.SitUntil = Mathf.Min(pick.SitUntil, Time.time + Random.Range(2f, 12f)); return; }
            pick.GoHome = true;
            foreach (var g in _folk) if (g.Leader == pick) g.GoHome = true;
            if (pick.State == State.Sit) pick.SitUntil = Mathf.Min(pick.SitUntil, Time.time + Random.Range(2f, 14f));
            else if (pick.State == State.Idle) pick.Until = Mathf.Min(pick.Until, Time.time + Random.Range(.5f, 4f));
        }

        /// <summary>To a doorway, in the evening rather the tavern's; without one off the square and away, seen by nobody.</summary>
        void HeadHome(Folk f)
        {
            var doors = new List<Vector2>(_thresholds);
            doors.Sort((a, b) => (a - f.P).sqrMagnitude.CompareTo((b - f.P).sqrMagnitude));
            if (f.Role != Role.Child && f.Role != Role.Drunk && _tavernDoors.Count > 0 && TownDay.TavernCalls(Hour) && Random.value < .45f)
                doors.Insert(0, _tavernDoors[Random.Range(0, _tavernDoors.Count)]);
            for (int i = 0; i < doors.Count && i < 4; i++)
                if (ToDoor(f, doors[i])) { f.Purpose = "going home"; return; }
            Vector2 me = Client?.World?.Self != null ? SelfPos(Client) : f.P;
            for (int i = 0; i < 8; i++)
            {
                var q = Near(f.P, 14f, 45f, 4);
                if (q.HasValue && (q.Value - me).sqrMagnitude > (f.P - me).sqrMagnitude && Go(f, q, null)) { f.Purpose = "going home"; return; }
            }
            Pause(f, Random.Range(6f, 12f), "standing0");
        }

        /// <summary>What the hour and the weather want of somebody who has nothing to do; false: the usual round.</summary>
        bool Rhythm(Folk f)
        {
            if (!OpenAir || f.Leader != null) return false;
            if (f.Shelter is Vector2 spot)
            {
                if ((f.P - spot).sqrMagnitude > 2f) { ReleaseShelter(spot); f.Shelter = null; Unhurry(f); f.FleeAt = Raining ? Time.time + Random.Range(1f, 4f) : -1f; }
                else if (Raining || Time.time < f.DryAt) { Wait(f); return true; }
                else { ReleaseShelter(spot); f.Shelter = null; f.Look = null; }
            }
            if (f.GoHome) { HeadHome(f); return true; }
            if (f.Role == Role.Drunk) { Reel(f); return true; }
            return f.Role == Role.Child && (ChildSits(f) || Play(f));
        }

        // ---- rain ---------------------------------------------------------------------------------------------------------------

        readonly List<Vector2> _roofs = new List<Vector2>();
        readonly Dictionary<Vector2, float> _shelters = new Dictionary<Vector2, float>();
        int _roofCell; bool _roofsDone;

        /// <summary>Under a roof, arch or awning: the roof map of the weather, and the low ones the parasols know.</summary>
        bool Covered(Vector2 p, float y) => CityWeather.Sheltered(new Vector3(p.x, y, p.y)) ||
            _headroom != null && _headroom.Status == TaskStatus.RanToCompletion && _headroom.Result != null && _headroom.Result.LowNear(p.x, p.y, .2f);

        /// <summary>Finds the places under cover, a few cells a frame: beside a wall or stall, off doors, seats, shops and the middle of a passage.</summary>
        void ScanRoofs()
        {
            if (_roofsDone || _grid == null || Time.time - _sceneAt < 3f || !HeadroomRead()) return;
            if (!CityWeather.RoofsKnown && Time.time - _sceneAt < 30f) return; // without a roof map the low roofs alone have to do
            int step = Mathf.Max(1, Mathf.RoundToInt(1f / _grid.CellSize)), across = _grid.Width / step, all = across * (_grid.Height / step);
            for (int n = 0; n < 240 && _roofCell < all; n++, _roofCell++)
            {
                int cx = _roofCell % across * step, cz = _roofCell / across * step;
                if (!_grid.IsOpen(cx, cz)) continue;
                var (x, z) = _grid.Center(cx, cz);
                var p = new Vector2(x, z);
                if (InWild(p) || NearDoor(p, 2f) || AtThreshold(p) || !Beside(p) || !Covered(p, _meY)) continue;
                bool taken = false;
                foreach (var o in _roofs) if ((o - p).sqrMagnitude < 1.1f) { taken = true; break; }
                foreach (var o in _furniturePoints) if ((o.P - p).sqrMagnitude < 1f) { taken = true; break; }
                foreach (var s in _seats) if ((s.Stand - p).sqrMagnitude < .8f) { taken = true; break; }
                foreach (var s in _shops) if ((s - p).sqrMagnitude < 1.8f) { taken = true; break; }
                if (!taken) _roofs.Add(p);
            }
            _roofsDone = _roofCell >= all;
        }

        /// <summary>Something to stand against on one side, room on the other, and no passage between two walls.</summary>
        bool Beside(Vector2 p)
        {
            int open = 0, mask = 0;
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                if (_grid.IsWalkable(p.x + Mathf.Sin(a) * .95f, p.y + Mathf.Cos(a) * .95f)) { open++; mask |= 1 << k; }
            }
            if (open < 3 || open > 7) return false;
            for (int k = 0; k < 4; k++) if ((mask & (1 << k)) == 0 && (mask & (1 << (k + 4))) == 0) return false;
            return true;
        }

        /// <summary>The nearest free place under cover that one can walk to, kept for the asker until ReleaseShelter; null when there is none.</summary>
        Vector2? ShelterFor(Vector2 from, float range)
        {
            var near = new List<Vector2>();
            foreach (var p in _roofs) if (!_shelters.ContainsKey(p) && (p - from).sqrMagnitude < range * range && !RealNear(p, .7f)) near.Add(p);
            near.Sort((a, b) => (a - from).sqrMagnitude.CompareTo((b - from).sqrMagnitude));
            for (int i = 0, tries = 0; i < near.Count && tries < 4; i++)
            {
                if (_folk.Exists(f => (f.P - near[i]).sqrMagnitude < .7f && (f.P - from).sqrMagnitude > .01f)) continue;
                tries++;
                var path = _grid.FindPath(from.x, from.y, near[i].x, near[i].y, 6000, 2);
                if (path == null || CrossesWild(from, path)) continue;
                float length = 0f; var at = from;
                foreach (var q in path) { var p = new Vector2(q.X, q.Z); length += (p - at).magnitude; at = p; }
                if (length > range * 1.6f || (at - near[i]).sqrMagnitude > 1f) continue;
                _shelters[near[i]] = Time.time;
                return near[i];
            }
            return null;
        }

        void ReleaseShelter(Vector2 spot) => _shelters.Remove(spot);

        /// <summary>Oiled paper keeps the rain off: the East Asian ladies walk on under theirs, everybody else's is for the sun.</summary>
        bool PaperUmbrella => _culture == "china" || _culture == "korea" || _culture == "japan";

        bool TakesCover(Folk f)
        {
            if (f.Staged || f.Departing || !f.Loaded) return false;
            switch (f.Role)
            {
                case Role.Walker: case Role.Gentry: return f.Parasol == null || !PaperUmbrella;
                case Role.Child: case Role.Drunk: return true;
                case Role.Monk: return f.Devout == null; // the others know their own roof (TownDevout)
                case Role.BarPatron: return !Covered(f.P, f.Y);
                default: return false;
            }
        }

        void RainWatch(float dt)
        {
            bool rain = Raining;
            // the streets empty within half a minute and fill again over two
            _dry = Mathf.MoveTowards(_dry, TownDay.InRain(RainNow), dt * (rain ? .02f : .005f));
            if (rain != _wasRaining)
            {
                _wasRaining = rain;
                foreach (var f in _folk)
                {
                    if (rain) { if (TakesCover(f) && !f.Shelter.HasValue) f.FleeAt = Time.time + Random.Range(.4f, HeavyRain ? 5f : 11f); }
                    else { f.FleeAt = -1f; f.DryAt = Time.time + Random.Range(2f, 26f); if (f.Shelter.HasValue && f.State == State.Idle) f.Until = Mathf.Min(f.Until, f.DryAt); }
                }
            }
            if (!rain) return;
            for (int i = 0; i < _folk.Count; i++)
            {
                var f = _folk[i];
                if (f.Shelter.HasValue || f.GateBound || f.Departing || f.Hurries || !TakesCover(f)) continue;
                if (f.FleeAt < 0f) f.FleeAt = Time.time + Random.Range(2f, 6f);
                else if (Time.time >= f.FleeAt) Flee(f);
            }
        }

        void Flee(Folk f)
        {
            f.FleeAt = Time.time + Random.Range(8f, 16f); // looks again when nothing was free
            if (f.State == State.Talk) { f.FleeAt = Time.time + 1.5f; return; }
            if (f.Gesture != null) EndGesture(f);
            if (f.State == State.Sit || f.Sitting != null) { f.SitUntil = 0f; f.FleeAt = Time.time + 1.6f; return; }
            Unpair(f);
            if (f.Seat != null) { f.Seat.By = null; f.Seat = null; }
            if (Covered(f.P, f.Y) && Beside(f.P)) { Wait(f); f.FleeAt = Time.time + Random.Range(6f, 12f); return; }
            Vector2? door = null; float nearest = 60f;
            foreach (var d in _thresholds) { float m = (d - f.P).magnitude; if (m < nearest) { nearest = m; door = d; } }
            var spot = ShelterFor(f.P, 38f);
            Hurry(f);
            bool inside = door.HasValue && (!spot.HasValue || nearest < .7f * (spot.Value - f.P).magnitude || Random.value < (f.Role == Role.Child ? .6f : .25f));
            if (inside && ToDoor(f, door)) { if (spot.HasValue) ReleaseShelter(spot.Value); f.Purpose = "out of the rain"; return; }
            if (spot.HasValue && Go(f, spot, g => { Unhurry(g); Wait(g); })) { f.Shelter = spot; f.Purpose = "to shelter"; return; }
            if (spot.HasValue) ReleaseShelter(spot.Value);
            if (!inside && door.HasValue && ToDoor(f, door)) { f.Purpose = "out of the rain"; return; }
            Unhurry(f);
            f.State = State.Idle; f.Until = Time.time; // no roof far and wide: on with it
        }

        void Hurry(Folk f)
        {
            if (f.Hurries) return;
            f.Hurries = true; f.WalkPace = f.Pace; f.WalkRuns = f.Runs;
            bool runs = f.Role == Role.Child || f.Role == Role.Walker && !Lady(f.Model) && !Hoops.Contains(f.Model) && f.Id % 3 != 0;
            f.Runs = runs;
            f.Pace = f.Role == Role.Drunk ? 1f : runs ? Random.Range(2.3f, 2.8f) : Random.Range(1.5f, 1.75f);
        }

        void Unhurry(Folk f)
        {
            if (!f.Hurries) return;
            f.Hurries = false; f.Pace = f.WalkPace; f.Runs = f.WalkRuns;
        }

        /// <summary>Stands under the roof, back to the wall, and looks out at the weather.</summary>
        void Wait(Folk f)
        {
            Vector2 open = Vector2.zero;
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f; var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                if (_grid.IsWalkable(f.P.x + d.x * 1.4f, f.P.y + d.y * 1.4f)) open += d;
            }
            if (open.sqrMagnitude > .1f) f.Look = f.P + open.normalized * 3f;
            float r = Random.value;
            Pause(f, Random.Range(6f, 15f), r < .25f ? "lookaround0" : r < .35f ? "akimbo0" : "standing0", "standing0");
        }

        // ---- the night ----------------------------------------------------------------------------------------------------------

        Vector2? TavernSpot => _tavernDoors.Count > 0 ? _tavernDoors[0] : _keeper;

        /// <summary>Townsmen who have had enough; in Muslim towns it is visiting European sailors.</summary>
        int[] DrunkModels() => (_culture == "ottoman" || _culture == "maghreb" || _culture == "arabia" ? TownCultures.Of("") : _pool).Workers;

        /// <summary>A few unsteady steps, a rest, a laugh at nothing; never far from the tavern.</summary>
        void Reel(Folk f)
        {
            float r = Random.value;
            if (r < .3f) { Pause(f, Random.Range(3f, 9f), "standing0"); return; }
            if (r < .45f) { Work(f, 1f, "hehe0", "wave0", "shrug0"); return; }
            var home = TavernSpot;
            if (Go(f, Near(home ?? f.P, 3.5f, 14f), null)) { Weave(f); return; }
            Pause(f, Random.Range(3f, 6f), "standing0");
        }

        /// <summary>Bends the way into a gentle snake, only over open ground.</summary>
        void Weave(Folk f)
        {
            for (int i = 2; i < f.Route.Count - 3; i++)
            {
                var along = (f.Route[i + 1] - f.Route[i - 1]).normalized;
                var q = f.Route[i] + new Vector2(along.y, -along.x) * (Mathf.Sin(i * .6f + f.SwayAt) * .36f);
                var from = f.Route[i - 1]; var to = f.Route[i + 1];
                if (_grid.IsWalkable(q.x, q.y) && _grid.LineOfSight(from.x, from.y, q.x, q.y) && _grid.LineOfSight(q.x, q.y, to.x, to.y)) f.Route[i] = q;
            }
        }

        /// <summary>Now and then a drunk near the player says something to nobody, and somebody under a roof grumbles about the rain.</summary>
        void Mumble(Vector2 me)
        {
            foreach (var f in _folk)
            {
                if (Time.time < f.NextMumble) continue;
                f.NextMumble = Time.time + Random.Range(24f, 50f);
                bool wet = f.Shelter.HasValue && Raining && Random.value < .4f;
                if (f.Role != Role.Drunk && !wet || !f.Root || f.State == State.Talk || (f.P - me).sqrMagnitude > 256f || !InView(f.P, f.Y)) continue;
                TownBubbles.Say(f.Root.transform, f.Height + .1f, LineFor(f, true), 4.5f);
                return;
            }
        }

        /// <summary>A line that fits the speaker and the weather, else the usual talk.</summary>
        string LineFor(Folk f, bool overheard)
        {
            if (f.Monk != null && DevoutLine(f.Monk.Speech, false) is string own && own.Length > 0) return own;
            if (f.Gesture?.Kind == "Pipe" && !overheard && Random.value < .7f && LineOf("smoke") is string puff) return puff;
            string kind = f.Role == Role.Drunk ? "drunk" : f.Role == Role.Child ? "child" : f.Role == Role.Guard && Night && Random.value < .6f ? "watch" : Raining && Random.value < .5f ? "rain" : null;
            return (kind != null ? LineOf(kind) : null) ?? PickLine(overheard);
        }

        string LineOf(string kind)
        {
            var list = _lines.FindAll(l => l.Kind == kind);
            if (list.Count == 0) return null;
            var fresh = list.FindAll(l => !_said.Contains(l.Text));
            if (fresh.Count == 0) { foreach (var l in list) _said.Remove(l.Text); fresh = list; }
            string line = fresh[Random.Range(0, fresh.Count)].Text;
            _said.Add(line);
            return line;
        }

        // ---- lanterns -----------------------------------------------------------------------------------------------------------

        sealed class Lantern { public GameObject Root; public Transform Glow; public Renderer Shine; public Light Light; public float Raise, Swing, SwingSpeed; public Vector3 Last; }

        /// <summary>The fist from the right shoulder joint (right, up, forward; m): held out at the side, clear of the leg.</summary>
        public static Vector3 LanternHold = new Vector3(.13f, -.37f, .25f);
        static Material _glow;
        static Mesh _glowQuad;
        static readonly int GlowColour = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock _shine;

        /// <summary>The town's own watchmen, who bear no arms, light a lantern at dusk and put it away in the morning.</summary>
        void Lamps()
        {
            bool lit = TownDay.Lanterns(Hour);
            foreach (var f in _folk)
            {
                if (f.Role != Role.Guard || f.Staged) continue;
                if (lit && f.Lantern == null && f.Loaded && RigOf(f).Ok) f.Lantern = MakeLantern(f);
                else if (!lit && f.Lantern != null && f.Lantern.Raise <= 0f) { Destroy(f.Lantern.Root); f.Lantern = null; f.Parts = null; }
            }
        }

        static Lantern MakeLantern(Folk f)
        {
            if (!_glow)
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "lantern glow", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float r = Mathf.Clamp01(1f - new Vector2((x + .5f) / n * 2f - 1f, (y + .5f) / n * 2f - 1f).magnitude);
                        byte v = (byte)(255f * Mathf.Clamp01(r * r * .55f + Mathf.Pow(r, 7f) * .6f));
                        px[y * n + x] = new Color32(v, v, v, 255);
                    }
                tex.SetPixels32(px); tex.Apply(false, true);
                _glow = new Material(Shader.Find("OpenVCO/Particle")) { name = "lantern glow" };
                _glow.SetTexture("_BaseMap", tex);
                _glow.SetFloat("_SrcBlend", 1f); _glow.SetFloat("_DstBlend", 1f);
                _glowQuad = new Mesh { name = "lantern glow" };
                _glowQuad.vertices = new[] { new Vector3(-1, -1), new Vector3(-1, 1), new Vector3(1, 1), new Vector3(1, -1) };
                _glowQuad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                _glowQuad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                _glowQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            }
            var l = new Lantern { Root = TownProps.Make("Lantern", f.Root.transform) };
            l.Root.transform.localScale = Vector3.one * .001f;
            var glow = new GameObject("glow");
            glow.transform.SetParent(l.Root.transform, false);
            glow.transform.localPosition = new Vector3(0f, -.2f, 0f);
            glow.AddComponent<MeshFilter>().sharedMesh = _glowQuad;
            var mr = glow.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _glow;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.Glow = glow.transform; l.Shine = mr;
            f.Parts = null; f.AppliedOpacity = -1f;
            return l;
        }

        /// <summary>After the clip: the lantern in the right fist, swinging a little behind the steps; a drunk's sway.</summary>
        void PoseRhythm(Folk f)
        {
            if (f.Role == Role.Drunk && f.Sitting == null && RigOf(f).Ok)
            {
                float time = Time.time + f.SwayAt, roll = 6.5f * Mathf.Sin(time * 1.3f) + 2.5f * Mathf.Sin(time * 2.9f), lean = 3f + 4f * Mathf.Sin(time * .9f);
                var body = f.Root.transform;
                foreach (var bone in f.Rig.Spine)
                {
                    Bend(bone, body.forward, roll / f.Rig.Spine.Count, Vector3.up);
                    Bend(bone, body.right, lean / f.Rig.Spine.Count, Vector3.up);
                }
            }
            var l = f.Lantern;
            if (l == null || !l.Root) return;
            float dt = Time.deltaTime;
            l.Raise = Mathf.MoveTowards(l.Raise, TownDay.Lanterns(Hour) ? 1f : 0f, dt / 1.3f);
            float raise = Mathf.SmoothStep(0f, 1f, l.Raise);
            var root = f.Root.transform;
            Vector3 up = Vector3.up, fwd = root.forward, right = root.right;
            var at = f.Rig.Upper[0].position + right * LanternHold.x + up * (LanternHold.y + .01f * Mathf.Clamp01(f.Vel.magnitude) * Mathf.Sin(Time.time * 6.5f)) + fwd * LanternHold.z;
            var fist = Hold(f.Rig, 0, at, Quaternion.LookRotation(fwd, up), right * .5f - up * .7f - fwd * .6f, raise);
            // a pendulum pulled by the speed of the hand
            if (dt > 0f)
            {
                float pull = Vector3.Dot(fist - l.Last, fwd) / dt;
                l.Last = fist;
                if (Mathf.Abs(pull) < 6f) l.SwingSpeed += (-38f * l.Swing - 2.2f * l.SwingSpeed + (f.Vel.magnitude - pull) * 34f) * Mathf.Min(dt, .05f);
                l.Swing = Mathf.Clamp(l.Swing + l.SwingSpeed * Mathf.Min(dt, .05f), -14f, 14f);
            }
            l.Root.transform.SetPositionAndRotation(fist, Quaternion.AngleAxis(l.Swing, right) * root.rotation);
            l.Root.transform.localScale = Vector3.one * Mathf.Max(.001f, raise);
            var cam = Camera.main;
            float dark = SceneEnvironment.Instance != null ? SceneEnvironment.Instance.Darkness : 1f;
            float flame = raise * Mathf.Max(0f, Mathf.Min(f.Opacity, f.RangeFade)) * (.9f + .06f * Mathf.Sin(Time.time * 11f + f.Id) + .04f * Mathf.Sin(Time.time * 17.3f));
            if (cam) l.Glow.rotation = cam.transform.rotation;
            l.Glow.localScale = Vector3.one * .62f;
            _shine ??= new MaterialPropertyBlock();
            l.Shine.GetPropertyBlock(_shine);
            _shine.SetColor(GlowColour, new Color(1f, .66f, .3f, 1f) * (flame * Mathf.Lerp(.35f, 1f, dark)));
            l.Shine.SetPropertyBlock(_shine);
            bool shines = DisplayOptions.Lighting && dark > .05f;
            if (shines && !l.Light)
            {
                l.Light = l.Glow.gameObject.AddComponent<Light>();
                l.Light.type = LightType.Point; l.Light.shadows = LightShadows.None; l.Light.range = 6.5f; l.Light.color = new Color(1f, .7f, .4f);
            }
            if (l.Light) { l.Light.enabled = shines; l.Light.intensity = 1.3f * flame * dark; }
        }

        // ---- QA ------------------------------------------------------------------------------------------------------------------

        string RhythmQa(string[] w)
        {
            for (int i = 1; i + 1 < w.Length; i += 2)
                if (w[i] == "hour") QaHour = F(w[i + 1]);
                else if (w[i] == "rain") QaRain = F(w[i + 1]);
            var roles = new SortedDictionary<string, int>();
            int home = 0, dry = 0;
            foreach (var f in _folk)
            {
                roles[f.Role.ToString()] = (roles.TryGetValue(f.Role.ToString(), out int n) ? n : 0) + 1;
                if (f.GoHome) home++;
                if (f.Shelter.HasValue) dry++;
            }
            string s = "hour " + Hour.ToString("F1") + " rain " + RainNow.ToString("F2") + " folk " + _folk.Count + " of " + Wanted() + " going home " + home + " under roofs " + dry + "/" + _roofs.Count + (_roofsDone ? "" : " (reading)")
                + " doors " + _thresholds.Count + " tavern doors " + _tavernDoors.Count + "\n";
            foreach (var r in roles) s += r.Key + " " + r.Value + " ";
            return s + "\n" + PlayReport() + "\n" + BirdReport();
        }
    }
}
