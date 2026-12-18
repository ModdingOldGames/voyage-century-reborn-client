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
            public float Top, StrikeHeight;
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
                StationAt(new Vector2(4.47f, -53.65f), -45, false, true);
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
            float top = 0;
            if (!hull)
            {
                var bench = TownProps.Make(saw ? "Sawhorse" : "Rib stand", _holder);
                Vector2 centre = p + XZ(rot * Vector3.forward) * .56f;
                bench.transform.SetPositionAndRotation(new Vector3(centre.x, GroundAt(centre, _meY, true), centre.y), rot);
                top = bench.transform.position.y + .906f;
            }
            _stations.Add(new Station { Stand = p, Yaw = yaw, Saw = saw, Hull = hull, Top = top });
        }

        void AssignStation(Folk f)
        {
            var station = f.Station = FreeStation();
            station.Worker = f;
            station.StrikeHeight = 0;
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
            if (_relay)
            {
                // A supply quay has no exit. Take a break ashore and walk
                // back to the pier instead of stepping into the Docker.
                f.Step = 0;
                if (!Go(f, Near(_city.Value, 2f, 6f), g => Pause(g, Random.Range(35f, 90f), "standing0")))
                    Pause(f, 15, "standing0");
            }
            else if (!ToDoor(f, _city)) Pause(f, 5, "standing0");
        }

        static void PoseTrade(Folk f)
        {
            var rig = RigOf(f);
            if (!rig.Ok) { f.Tool.SetActive(false); return; }
            var root = f.Root.transform;
            float elapsed = Time.time - f.StartedWork;
            if (f.Role == Role.Angler)
            {
                FishPose(f, elapsed);
                return;
            }

            var station = f.Station;
            bool saw = station.Saw;
            float w = f.Step % 2 == 1 ? Ease(0, .66f, Mathf.Min(elapsed, f.Until - Time.time)) : 0;
            float t = elapsed * f.Tempo;
            float beat = t + .025f * Mathf.Sin(4.5f * t);
            float push = w * Mathf.Sin(beat * 5.7f);
            // A gradual backswing, accelerating drive, brief contact and
            // damped rebound. Reset at contact between groups of blows.
            float phase = Mathf.Repeat(beat * 1.14f, 1);
            float drive = Mathf.InverseLerp(.58f, .8f, phase);
            float lift = Ease(.08f, .58f, phase) * (1 - drive * drive);
            lift += .105f * Ease(.82f, .89f, phase) * (1 - Ease(.89f, .99f, phase));
            lift *= w * (.94f + .06f * Mathf.Sin(beat * 2.7f));
            if (!saw)
            {
                HammerPose(f, w, lift);
                return;
            }

            float lean = 34 + push * 5;
            WorkStance(f, .158f + .014f * push, .045f * push);
            Posture(f, lean * .52f, -8 * push, 13 - lean * .28f);
            float y = station.Top - root.position.y;
            // Both extremes still span the 23 cm plank. Leave the teeth
            // in the cut during the pause to inspect the work.
            var at = new Vector3(.255f, y + .066f + .005f * push, .153f + .123f * push);
            var pole = root.TransformDirection(new Vector3(.46f, -.61f, -1));
            var hand = root.rotation * Quaternion.Euler(32f - push * 9, 0, 0);
            var pos = Hold(rig, 0, root.TransformPoint(at), hand, pole);
            f.Tool.transform.SetPositionAndRotation(pos, root.rotation);

            // Brace the plank with a flat palm.
            var support = new Vector3(-.175f, y + .012f, .51f);
            Hold(rig, 1, root.TransformPoint(support), root.rotation * Quaternion.Euler(4, 4, -90),
                -root.right * .65f - root.forward - Vector3.up * .39f);
        }

        static void HammerPose(Folk f, float working, float lift)
        {
            var root = f.Root.transform;
            var rig = f.Rig;
            var station = f.Station;
            WorkStance(f, .034f, .058f - .024f * lift);
            Posture(f, 5 - 4 * lift, 10 + 7 * lift, -10 + 3 * lift);
            var bones = f.A.Bones;
            var head = bones.Count > 15 ? bones[15] : null;
            if (head && head.parent == rig.Shoulders)
                Bend(head, Vector3.up, 16, root.forward);

            // Set the nail once per worker. Follow the height of the eyes on
            // this skin, without letting breathing move the contact patch.
            if (station.StrikeHeight == 0)
            {
                float eye = head && rig.MouthLocal.HasValue
                    ? head.TransformPoint(rig.MouthLocal.Value).y + .059f
                    : rig.Shoulders.position.y + .145f;
                station.StrikeHeight = Mathf.Clamp(eye - root.position.y, 1.44f, 1.77f);
            }
            float y = station.StrikeHeight;
            // The face of the rib is 58.8 cm ahead. At full extension the
            // hammer face is 27 cm above the fist and 10.4 cm forward.
            // Swing outside the temple, then uncock the wrist into the nail.
            var cock = lift * (.66f + .34f * lift);
            var at = new Vector3(.215f + .095f * lift, y - .27f + .237f * lift,
                .484f - .174f * lift + .024f * Mathf.Sin(Mathf.PI * lift));
            var idle = new Vector3(.323f, y - .424f, .285f);
            var swing = Quaternion.Euler(-39 * cock, 0, -6 * lift);
            var angle = Quaternion.Slerp(Quaternion.Euler(18, 0, -17), swing, working);
            var hand = root.rotation * Quaternion.Euler(-14 - 39 * cock, -18 - 6 * lift, -8 * lift);
            var pole = root.TransformDirection(new Vector3(.52f + .26f * lift, -1, -.62f));
            var grip = Hold(rig, 0, root.TransformPoint(Vector3.Lerp(idle, at, working)), hand, pole, alignGrip: true);
            f.Tool.transform.SetPositionAndRotation(grip, root.rotation * angle);

            // Steady the timber below the stroke, fingers along its left edge.
            var brace = new Vector3(.092f, y - .406f, .618f);
            Hold(rig, 1, root.TransformPoint(brace), root.rotation * Quaternion.Euler(4, 17, -8),
                -root.right * .8f - root.forward * .45f - Vector3.up, alignGrip: true);
        }

        static void WorkStance(Folk f, float drop, float shift)
        {
            var root = f.Root.transform;
            var bones = f.A.Bones;
            if (bones.Count < 12 || !f.Rig.Shoulders.IsChildOf(bones[3])) return;
            bones[0].position += root.forward * shift - Vector3.up * drop;
            Bend(bones[3], root.right, drop * 114, Vector3.up);
            for (int i = 4; i <= 8; i += 4)
            {
                var thigh = bones[i]; var shin = bones[i + 1]; var foot = bones[i + 2]; var toe = bones[i + 3];
                if (foot.parent != shin || shin.parent != thigh || toe.parent != foot) continue;
                float side = i == 4 ? 1 : -1;
                Vector3 target = root.TransformPoint(new Vector3(.185f * side, .138f, -.175f * side));
                Reach(thigh, shin, foot, target, root.forward + root.right * side * .48f);
                Aim(foot, toe.position - foot.position, root.TransformDirection(new Vector3(side * .049f, -.119f, .183f)));
            }
        }

        static void FishPose(Folk f, float elapsed)
        {
            var rig = f.Rig;
            var root = f.Root.transform;
            float time = f.Fishing ? Mathf.Min(elapsed - .42f, f.Until - Time.time) : 0;
            float cast = Ease(0, 1.55f, time);
            float bob = Mathf.Sin(elapsed * 1.6f) * 1.6f + Mathf.Sin(elapsed * .62f) * 2;
            float tug = Ease(0, .35f, Mathf.Repeat(elapsed, 9)) * (1 - Ease(.35f, 1.25f, Mathf.Repeat(elapsed, 9)));
            Posture(f, cast * 6, -5 * cast, cast * 8);
            var shoulder = rig.Upper[0].position + Vector3.up * .081f + root.right * .038f;
            var q = root.rotation * Quaternion.Euler(-80, 0, 0);
            var rest = shoulder - q * Vector3.up * .26f;
            var outstretched = rig.Shoulders.position + root.TransformDirection(new Vector3(.118f, -.389f, .298f));
            float pitch = Mathf.Lerp(-80, 68 + bob - tug * 13, cast);
            q = root.rotation * Quaternion.Euler(pitch, -15 * cast, 0);
            var at = Vector3.Lerp(rest, outstretched, cast) + root.forward * (.14f * Mathf.Sin(cast * Mathf.PI));
            var wrist = root.rotation * Quaternion.Euler(Mathf.Lerp(-34, -6, cast), -23f - 13f * cast, 0);
            var grip = Hold(rig, 0, at, wrist, root.right * .55f - Vector3.up - root.forward * .16f);
            f.Tool.transform.SetPositionAndRotation(grip, q);
            float support = Ease(.26f, .89f, cast);
            if (support > 0)
                Hold(rig, 1, grip + q * Vector3.up * .201f, root.rotation * Quaternion.Euler(-5, 39, 0),
                    -root.right * .5f - Vector3.up, support);
            float line = Ease(.73f, 1, cast);
            f.Float.SetActive(line > 0); f.Line.SetActive(line > 0);
            if (line <= 0) return;
            var tip = f.Tool.transform.TransformPoint(Vector3.up * 2.39f);
            var point = root.position + root.forward * 4.8f;
            point.y = OceanWaves.SeaLevel + .045f + Mathf.Sin(elapsed * 3) * .035f;
            var delta = (point - tip) * line;
            f.Float.transform.position = tip + delta;
            f.Line.transform.SetPositionAndRotation(tip, Quaternion.FromToRotation(Vector3.up, delta));
            f.Line.transform.localScale = new Vector3(1, delta.magnitude, 1);
        }

        static void Grip(CarryRig r, Transform root, int i, Vector3 p, Vector3 direction)
        {
            float side = Vector3.Dot(r.Upper[i].position - r.Shoulders.position, root.right) > 0 ? 1 : -1;
            Reach(r.Upper[i], r.Fore[i], r.Hand[i], p, root.right * side * .66f - Vector3.up - root.forward * .15f);
            if (r.Finger[i]) Aim(r.Hand[i], r.Finger[i].position - r.Hand[i].position, direction);
        }
    }
}
