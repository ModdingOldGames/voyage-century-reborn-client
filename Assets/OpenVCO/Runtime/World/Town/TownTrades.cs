using System.Collections.Generic;
using OpenVCO.Rendering;
using OpenVCO.Game;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        sealed class Station
        {
            public Vector2 Stand;
            public float Yaw;
            public bool Saw, Hull;
            public Folk Worker;
        }
        sealed partial class Folk
        {
            public Station Station;
            public GameObject Tool, Line, Float;
            public bool Fishing;
            public float StartedWork, Tempo;
        }
        readonly List<Station> _stations = new List<Station>();
        Vector2? _pier;
        Vector2 _toWater;
        float _nextFishing;

        void ClearTrades()
        {
            _stations.Clear();
            _pier = null;
            _nextFishing = 0;
        }
        Station FreeStation() => _stations.Find(s => s.Worker == null);

        void LayOutTrades(Vector2 quay)
        {
            FindPier(quay);
            if (!_shipyard.HasValue) return;
            Vector2 yard = _shipyard.Value;
            if (_scene == 1024002)
            {
                // Athens: the ribs under construction behind the two palms.
                yard = new Vector2(2, -55);
                StationAt(new Vector2(3.94f, -53.74f), 0, false, true);
            }
            for (int n = 0; n < 2 && _stations.Count < 2; n++)
            {
                Vector2? chosen = null;
                for (int i = 0; i < 32; i++)
                {
                    float a = (i % 8) * .7854f;
                    Vector2 p = yard + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (3.25f + i / 8 * 1.5f);
                    if (!_grid.IsWalkable(p.x, p.y) || !Roomy(p, 1.65f) || RealNear(p, 2) || NearDoor(p, 4) ||
                        _stations.Exists(s => (s.Stand - p).sqrMagnitude < 10f)) continue;
                    float y = GroundAt(p, _meY, true);
                    if (Mathf.Abs(GroundAt(p + Vector2.right, y, true) - y) > .08f || Mathf.Abs(GroundAt(p - Vector2.right, y, true) - y) > .08f) continue;
                    chosen = p; break;
                }
                if (!chosen.HasValue) break;
                StationAt(chosen.Value, 0, n == 0, false);
            }
        }

        void StationAt(Vector2 p, float yaw, bool saw, bool hull)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            if (!hull)
            {
                var bench = TownProps.Make("Sawhorse", _holder);
                Vector2 centre = p + XZ(rot * Vector3.forward) * .56f;
                bench.transform.SetPositionAndRotation(new Vector3(centre.x, GroundAt(centre, _meY, true), centre.y), rot);
            }
            _stations.Add(new Station { Stand = p, Yaw = yaw, Saw = saw, Hull = hull });
        }

        void AssignStation(Folk f)
        {
            var station = f.Station = FreeStation();
            station.Worker = f;
            f.Face = f.Yaw = station.Yaw;
            f.Tool = TownProps.Make(station.Saw ? "Saw" : "Hammer", f.Root.transform);
        }

        void Shift(Folk f)
        {
            bool rest = f.Step++ % 2 == 1;
            f.State = State.Work;
            f.Tempo = Random.Range(.87f, 1.18f);
            f.StartedWork = Time.time;
            f.Until = Time.time + (rest ? Random.Range(2f, 4f) : Random.Range(6f, 12f));
            f.Purpose = rest ? "inspect joint" : f.Station.Saw ? "saw plank" : "drive nails";
            Loop(f, "standing0");
        }

        // Scan out from the Docker for a shore lip with open water ahead, on
        // the same connected walk surface as the gate. Prefer low timber piers.
        void FindPier(Vector2 dock)
        {
            if (!_city.HasValue) return;
            float best = float.MaxValue;
            for (int i = 0; i < 32; i++)
            {
                Vector2 dir = new Vector2(Mathf.Sin(i * Mathf.PI / 16), Mathf.Cos(i * Mathf.PI / 16));
                for (int j = 3; j <= 29; j++)
                {
                    var p = dock + dir * j;
                    if (!_grid.IsWalkable(p.x, p.y) || _grid.IsWalkable(p.x + dir.x, p.y + dir.y) ||
                        RealNear(p, 1.5f) || NearDoor(p, 3)) continue;
                    float y = GroundAt(p, _meY, true);
                    if (y < OceanWaves.SeaLevel || y - OceanWaves.SeaLevel > 6f) continue;
                    float score = (y - OceanWaves.SeaLevel) * 2 + Mathf.Abs(j - 12) * .15f;
                    if (score >= best) continue;
                    bool sea = true;
                    for (int k = 2; k < 8; k++)
                    {
                        Vector2 q = p + dir * k;
                        if (_grid.IsWalkable(q.x, q.y) || DryLand(q, y)) { sea = false; break; }
                    }
                    if (!sea || !Connected(p, _city.Value)) continue;
                    _pier = p; _toWater = dir; best = score;
                }
            }
        }

        static bool DryLand(Vector2 q, float y)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(q.x, y + 6, q.y), Vector3.down, Hits, 16);
            for (int i = 0; i < n; i++)
                if (Hits[i].point.y > OceanWaves.SeaLevel + .07f &&
                    (Hits[i].collider.GetComponent<LandSurface>() || Hits[i].collider.GetComponent<WalkSurface>())) return true;
            return false;
        }

        bool CanFish() => _pier.HasValue && _city.HasValue && Time.time >= _nextFishing && DoorFree(_city.Value);
        void EquipRod(Folk f)
        {
            f.Tool = TownProps.Make("Fishing pole", f.Root.transform);
            f.Line = TownProps.Make("Line", f.Root.transform);
            f.Float = TownProps.Make("Float", f.Root.transform);
            f.Line.SetActive(false); f.Float.SetActive(false);
        }

        void Fish(Folk f)
        {
            if (f.Step == 0)
            {
                if (Go(f, _pier, g =>
                {
                    g.Step = 1; g.Fishing = true; g.Look = g.P + _toWater;
                    g.Purpose = "fish";
                    g.StartedWork = Time.time;
                    g.State = State.Work;
                    g.Until = Time.time + Random.Range(46f, 95f);
                    Loop(g, "standing0");
                }))
                {
                    Vector2 heading = f.Route[0] - f.P;
                    f.Face = f.Yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
                    f.Purpose = "walk to pier";
                    return;
                }
            }
            f.Fishing = false;
            f.Line.SetActive(false); f.Float.SetActive(false);
            if (!ToDoor(f, _city)) Pause(f, 5, "standing0");
        }

        static void PoseTrade(Folk f)
        {
            var rig = RigOf(f);
            if (!rig.Ok) { f.Tool.SetActive(false); return; }
            var root = f.Root.transform;
            float elapsed = Time.time - f.StartedWork;
            if (f.Role == Role.Angler)
            {
                float cast = f.Fishing ? Mathf.SmoothStep(0, 1, Mathf.Min(elapsed - .45f, (f.Until - Time.time) * 1.3f)) : 0;
                var grip = rig.Shoulders.position + root.TransformDirection(new Vector3(.21f, -.41f, .25f + .18f * cast));
                Grip(rig, root, 0, grip, root.forward);
                var angle = Mathf.Lerp(14, 69 + Mathf.Sin(elapsed * 1.6f) * 2, cast);
                f.Tool.transform.SetPositionAndRotation(rig.Hand[0].position + .064f * root.forward, root.rotation * Quaternion.Euler(angle, 0, 7));
                bool afloat = cast > .1f;
                f.Float.SetActive(afloat); f.Line.SetActive(afloat);
                if (afloat)
                {
                    var tip = f.Tool.transform.TransformPoint(Vector3.up * 2.39f);
                    var point = root.position + root.forward * 4.8f;
                    point.y = OceanWaves.SeaLevel + .045f + Mathf.Sin(elapsed * 3) * .035f;
                    var delta = (point - tip) * cast;
                    f.Float.transform.position = tip + delta;
                    f.Line.transform.SetPositionAndRotation(tip, Quaternion.FromToRotation(Vector3.up, delta));
                    f.Line.transform.localScale = new Vector3(1, delta.magnitude, 1);
                }
                return;
            }
            float t = elapsed * f.Tempo;
            float w = f.Step % 2 == 1 ? Mathf.SmoothStep(0, 1, Mathf.Min(elapsed, f.Until - Time.time) * 2) : 0;
            bool saw = f.Station.Saw, hull = f.Station.Hull;
            float stroke = Mathf.Cos(t * (saw ? 6 : 8));
            float arc = 1 - Mathf.Pow(.5f + .5f * stroke, 3);
            float lean = hull ? 4 : saw ? 31 + stroke * 3 : 20 - arc * 6;
            foreach (var b in rig.Spine) b.rotation = Quaternion.AngleAxis(lean / rig.Spine.Count, root.right) * b.rotation;
            float y = hull ? 1.18f : .907f;
            Vector3 at, idle;
            Quaternion angleWork;
            if (saw)
            {
                at = new Vector3(.255f, y + .077f, .148f + .143f * stroke);
                idle = new Vector3(.255f, y + .106f, .135f);
                angleWork = Quaternion.identity;
            }
            else
            {
                // Head pivots about the grip. At the bottom of the stroke its
                // striking face is flush with the plank (or the vertical rib).
                angleWork = Quaternion.Euler((hull ? 0 : 90) - arc * 62, 0, 0);
                at = hull ? new Vector3(.22f, y - .17f + .11f * arc, .51f - .24f * arc)
                        : new Vector3(.255f, y + .104f + .15f * arc, .29f - .1f * arc);
                idle = new Vector3(.26f, y - .06f, .19f);
                angleWork = Quaternion.Slerp(Quaternion.Euler(12, 0, -12), angleWork, w);
            }
            var pos = root.TransformPoint(Vector3.Lerp(idle, at, w));
            var rotation = root.rotation * angleWork;
            Grip(rig, root, 0, pos - root.forward * .065f, root.forward);
            f.Tool.transform.SetPositionAndRotation(pos, rotation);
            Grip(rig, root, 1, root.TransformPoint(new Vector3(-.2f, y + .042f, hull ? .48f : .445f)), root.forward);
        }

        static void Grip(CarryRig r, Transform root, int i, Vector3 p, Vector3 direction)
        {
            float side = Vector3.Dot(r.Upper[i].position - r.Shoulders.position, root.right) > 0 ? 1 : -1;
            Reach(r.Upper[i], r.Fore[i], r.Hand[i], p, root.right * side * .66f - Vector3.up - root.forward * .15f);
            if (r.Finger[i]) Aim(r.Hand[i], r.Finger[i].position - r.Hand[i].position, direction);
        }
    }
}
