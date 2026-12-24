using System.Collections.Generic;
using OpenVCO.Audio;
using OpenVCO.CameraRig;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Pigeons on the squares and gulls at the quays (server docs/city-life.md "Birds"). 0.70 has neither a pigeon nor a sitting
    /// gull, so both are small models of our own (BirdMesh). Pigeons potter about and peck; whoever runs through puts them up, they
    /// circle over the roofs and come down again when it is quiet. Gulls circle low, sit on posts and roofs and call (0.70's own gull
    /// cry). At night and in the rain the pigeons are gone and the gulls sit. Drawn by this client only: nobody can target one.
    /// </summary>
    public sealed partial class TownLife
    {
        enum Wing { Down, Up, Gone }

        sealed class Bird
        {
            public bool Gull; public Transform T; public MeshFilter Filter; public Renderer Body; public Flock Flock;
            public Wing Mode; public Vector3 P, V, Perch; public bool HasPerch; public float Yaw, Phase, Until, FlyAt = -1f, HomeAt, PeckTill, NextGround; public Vector2 Goal; public bool Walks, Landing, Leaving;
            public readonly List<Vector3> Way = new List<Vector3>(); public float Bank;
        }

        sealed class Flock { public bool Gulls; public Vector2 Centre; public float Y, Turn, NextCry, NextLook, NextWhirr; public bool Alarm; public readonly List<Bird> Birds = new List<Bird>(); }

        readonly List<Flock> _flocks = new List<Flock>();
        readonly List<Vector3> _perches = new List<Vector3>();
        bool _birdsDone; int _perchTries, _squareTries; float _bestSquare; Vector2 _square;

        void ClearBirds()
        {
            _flocks.Clear(); _perches.Clear(); _birdsDone = false; _perchTries = _squareTries = 0; _bestSquare = 0f; // drawn under _holder
        }

        // ---- where ----------------------------------------------------------------------------------------------------------------

        void PlaceBirds()
        {
            if (_birdsDone || !OpenAir || Time.time - _sceneAt < 5f) return;
            if (_place == "dock") { LookForPerches(); return; }
            // a few places a frame: the most open one by the shops, off doors, seats and gates
            float area = _grid.OpenCells * _grid.CellSize * _grid.CellSize;
            for (int n = 0; n < 2 && _squareTries < 90; n++, _squareTries++)
            {
                var near = _shops.Count > 0 ? _shops[Random.Range(0, _shops.Count)] : _thresholds.Count > 0 ? _thresholds[0] : new Vector2(Client.World.Self.X, Client.World.Self.Z);
                var q = Near(near, 5f, 32f, 2);
                if (!q.HasValue || !SquareFree(q.Value)) continue;
                float open = Roomy(q.Value, 6f) ? 6f : Roomy(q.Value, 4.5f) ? 4.5f : Roomy(q.Value, 3.2f) ? 3.2f : 0f;
                if (open + Random.value > _bestSquare && open > 0f) { _bestSquare = open + Random.value * .5f; _square = q.Value; }
            }
            if (_squareTries < 90) return;
            if (_bestSquare > 0f)
            {
                MakeFlock(false, _square, area < 6000f ? 5 : 8);
                if (area < 14000f || _flocks.Count > 1) { _birdsDone = true; return; }
            }
            _birdsDone = _flocks.Count != 1; // a big city has a second square
            _squareTries = _birdsDone ? 90 : 0; _bestSquare = 0f;
        }

        bool SquareFree(Vector2 p)
        {
            if (InWild(p) || NearDoor(p, 6f)) return false;
            foreach (var t in _thresholds) if ((t - p).sqrMagnitude < 36f) return false;
            foreach (var s in _shops) if ((s - p).sqrMagnitude < 12f) return false;
            foreach (var o in _furniturePoints) if ((o.P - p).sqrMagnitude < 6f) return false;
            foreach (var s in _seats) if ((s.Stand - p).sqrMagnitude < 6f) return false;
            foreach (var f in _flocks) if ((f.Centre - p).sqrMagnitude < 900f) return false;
            return _game == null || (_game.Centre - p).sqrMagnitude > 200f;
        }

        void LookForPerches()
        {
            Vector2 from = _docker ?? _shipyard ?? (_thresholds.Count > 0 ? _thresholds[0] : XZ(_holder.position));
            for (int n = 0; n < 5 && _perchTries < 700 && _perches.Count < 10; n++, _perchTries++)
            {
                float a = Random.value * Mathf.PI * 2f, r = Mathf.Sqrt(Random.value) * 48f;
                var p = new Vector3(from.x + Mathf.Sin(a) * r, _meY + 26f, from.y + Mathf.Cos(a) * r);
                if (!CameraPatches.Hit(p, Vector3.down, 30f, out var hit) || hit.normal.y < .82f) continue;
                float up = hit.point.y - GroundAt(new Vector2(p.x, p.z), _meY, false);
                if (hit.point.y < _meY + .7f || hit.point.y > _meY + 13f || up < .7f && _grid.IsWalkable(p.x, p.z)) continue;
                // the top of a post, a wall or the ridge: it falls away on two sides at least
                int edge = 0;
                for (int k = 0; k < 4; k++)
                {
                    var side = p + new Vector3(k == 0 ? .5f : k == 1 ? -.5f : 0f, 0f, k == 2 ? .5f : k == 3 ? -.5f : 0f);
                    if (!CameraPatches.Hit(side, Vector3.down, 30f, out var by) || by.point.y < hit.point.y - .25f) edge++;
                }
                if (edge < 2 && _perchTries < 450 || _perches.Exists(o => (o - hit.point).sqrMagnitude < 9f)) continue;
                _perches.Add(hit.point);
            }
            if (_perchTries < 700 && _perches.Count < 10) return;
            _birdsDone = true;
            MakeFlock(true, from, 4);
        }

        void MakeFlock(bool gulls, Vector2 centre, int count)
        {
            var flock = new Flock { Gulls = gulls, Centre = centre, Y = GroundAt(centre, _meY, true), NextCry = Time.time + Random.Range(4f, 12f), Turn = Random.value < .5f ? 1f : -1f };
            _flocks.Add(flock);
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject(gulls ? "gull" : "pigeon");
                go.transform.SetParent(_holder, false);
                var b = new Bird { Gull = gulls, T = go.transform, Filter = go.AddComponent<MeshFilter>(), Body = go.AddComponent<MeshRenderer>(), Flock = flock, Yaw = Random.Range(0f, 360f), Phase = Random.value * 10f, Until = Time.time + Random.Range(1f, 5f) };
                b.Body.sharedMaterial = BirdMesh.Material(gulls);
                b.Body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.transform.localScale = Vector3.one * (gulls ? Random.Range(1.4f, 1.6f) : Random.Range(.92f, 1.06f));
                flock.Birds.Add(b);
                if (!BirdsAbroad(gulls)) { b.Mode = Wing.Gone; b.Body.enabled = false; continue; }
                if (gulls ? i % 2 == 0 && TakePerch(b) : true)
                {
                    b.P = gulls ? b.Perch : Landing(flock) ?? new Vector3(centre.x, flock.Y, centre.y);
                    b.Mode = Wing.Down; b.Until = Time.time + Random.Range(gulls ? 15f : 1f, gulls ? 45f : 5f);
                }
                else { b.Mode = Wing.Up; b.P = CirclePoint(b, Random.value * 6f); b.V = Vector3.forward * 5f; }
            }
        }

        /// <summary>Pigeons only by day in dry weather; a gull at night or in the rain sits where it can.</summary>
        bool BirdsAbroad(bool gulls) => gulls ? _perches.Count > 1 || TownDay.BirdsOut(Hour) && !Raining : TownDay.BirdsOut(Hour) && !Raining;

        // ---- every frame ------------------------------------------------------------------------------------------------------------

        void TickBirds(Vector2 me, float dt)
        {
            if (!OpenAir) return;
            PlaceBirds();
            foreach (var flock in _flocks)
            {
                bool near = (flock.Centre - me).sqrMagnitude < 90f * 90f;
                if (Time.time >= flock.NextLook) { flock.NextLook = Time.time + .15f; Look(flock, me); }
                foreach (var b in flock.Birds)
                {
                    if (b.Mode != Wing.Gone && b.Body.enabled != near) b.Body.enabled = near;
                    if (!near) continue;
                    if (b.Mode == Wing.Gone) { if (BirdsAbroad(b.Gull) && Time.time > b.Until) FlyIn(b); continue; }
                    if (b.FlyAt >= 0f && Time.time >= b.FlyAt) TakeOff(b, me);
                    if (b.Mode == Wing.Up) Fly(b, dt); else Potter(b, dt);
                }
                if (flock.Gulls && near && Time.time > flock.NextCry)
                {
                    flock.NextCry = Time.time + Random.Range(11f, 32f);
                    var b = flock.Birds[Random.Range(0, flock.Birds.Count)];
                    if (b.Mode != Wing.Gone && TownDay.BirdsOut(Hour) && !Raining) VcoAudio.Effect(28, b.P);
                }
            }
        }

        /// <summary>Who comes too near, and how fast; the alarm runs through the flock.</summary>
        void Look(Flock flock, Vector2 me)
        {
            bool abroad = BirdsAbroad(flock.Gulls);
            flock.Alarm = false;
            void Fear(Vector2 at, float speed)
            {
                if ((at - flock.Centre).sqrMagnitude > (flock.Gulls ? 2500f : 81f)) return;
                float reach = speed > 2.2f ? 3.4f : flock.Gulls ? 2.4f : .7f;
                if (speed > 2.2f) flock.Alarm = true;
                foreach (var b in flock.Birds)
                {
                    if (b.Mode != Wing.Down || b.FlyAt >= 0f) continue;
                    if (flock.Gulls && b.P.y > _meY + 3f) continue; // out of reach up there
                    float d = (XZ(b.P) - at).magnitude;
                    if (d < reach)
                    {
                        b.FlyAt = Time.time + Random.value * .12f;
                        if (!flock.Gulls && speed > 2.2f)
                            foreach (var o in flock.Birds) if (o.Mode == Wing.Down && o.FlyAt < 0f && (o.P - b.P).sqrMagnitude < 14f) o.FlyAt = Time.time + Random.Range(.08f, .55f);
                    }
                    else if (d < 1.7f && !flock.Gulls && !b.Walks) { b.Goal = XZ(b.P) + (XZ(b.P) - at).normalized * 1.3f; b.Walks = _grid.IsWalkable(b.Goal.x, b.Goal.y); b.PeckTill = 0f; b.Until = Time.time + 3f; }
                }
            }
            foreach (var o in _others) Fear(o.P, o.Still ? 0f : o.V.magnitude);
            foreach (var f in _folk) Fear(f.P, f.Runs ? f.Vel.magnitude + .4f : Mathf.Min(f.Vel.magnitude, 2f));
            foreach (var s in _strays) if (!s.Hides && !s.Breed.Hen) Fear(s.P, s.Haste > 1f ? 3f : 0f);
            foreach (var b in flock.Birds)
                if (!abroad && b.Mode != Wing.Gone && !b.Leaving && b.FlyAt < 0f) { b.Leaving = true; b.FlyAt = Time.time + Random.Range(.3f, 14f); }
                else if (abroad && b.Leaving && b.Mode == Wing.Down) { b.Leaving = false; b.FlyAt = -1f; }
        }

        void Potter(Bird b, float dt)
        {
            bool pecks = Time.time < b.PeckTill && Mathf.Repeat(Time.time * 2.7f + b.Phase, 1f) < .45f;
            if (b.Gull)
            {
                bool rest = !TownDay.BirdsOut(Hour) || Raining;
                if (Time.time > b.Until)
                {
                    b.Until = Time.time + Random.Range(3f, 9f);
                    b.Yaw += Random.Range(-70f, 70f);
                    if (!rest && Random.value < .16f) b.FlyAt = Time.time;
                }
            }
            else
            {
                if (b.Walks)
                {
                    var to = b.Goal - XZ(b.P);
                    float face = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
                    b.Yaw = Mathf.MoveTowardsAngle(b.Yaw, face, 420f * dt);
                    // walks in little steps, the head stopping between them
                    float pace = .34f * (.55f + .45f * Mathf.Sin(Time.time * 17f + b.Phase));
                    var next = Vector2.MoveTowards(XZ(b.P), b.Goal, pace * dt);
                    if (to.sqrMagnitude < .004f || !_grid.IsWalkable(next.x, next.y)) { b.Walks = false; b.PeckTill = Time.time + Random.Range(.6f, 2.6f); b.Until = b.PeckTill + Random.Range(.2f, 1.8f); }
                    else b.P = new Vector3(next.x, b.P.y, next.y);
                    if (Time.time > b.NextGround) { b.NextGround = Time.time + .4f; b.P.y = GroundAt(next, b.P.y, false); }
                }
                else if (Time.time > b.Until)
                {
                    b.Until = Time.time + Random.Range(.6f, 3f);
                    if (Random.value < .65f)
                    {
                        var goal = b.Flock.Centre + Random.insideUnitCircle * 2.6f;
                        var step = XZ(b.P) + Vector2.ClampMagnitude(goal - XZ(b.P), Random.Range(.4f, 1.4f));
                        if (_grid.IsWalkable(step.x, step.y) && !b.Flock.Birds.Exists(o => o != b && (XZ(o.P) - step).sqrMagnitude < .07f)) { b.Goal = step; b.Walks = true; }
                    }
                    else b.PeckTill = Time.time + Random.Range(.8f, 2.4f);
                }
            }
            Draw(b, pecks && !b.Gull ? BirdMesh.Peck : BirdMesh.Stand);
            b.T.SetPositionAndRotation(b.P, Quaternion.Euler(0f, b.Yaw, 0f));
        }

        void TakeOff(Bird b, Vector2 me)
        {
            b.FlyAt = -1f;
            if (b.Mode == Wing.Down)
            {
                b.HasPerch = false;
                b.Mode = Wing.Up; b.Walks = b.Landing = false;
                var away = (XZ(b.P) - me).sqrMagnitude < 100f ? (XZ(b.P) - me).normalized : Random.insideUnitCircle.normalized;
                b.V = new Vector3(away.x * 2f, 3.2f, away.y * 2f);
                b.Yaw = Mathf.Atan2(away.x, away.y) * Mathf.Rad2Deg;
                b.HomeAt = Time.time + (b.Gull ? Random.Range(20f, 55f) : Random.Range(13f, 26f));
                b.Way.Clear();
                b.Way.Add(ClimbTo(b, away));
                if (!b.Gull && Time.time > b.Flock.NextWhirr) { b.Flock.NextWhirr = Time.time + .5f; BirdMesh.Whirr(b.P); }
            }
            if (!b.Leaving) return;
            // off to its roost, and out of sight there
            if (b.Gull && b.HasPerch) return;
            if (b.Gull && TakePerch(b)) { Descend(b, b.Perch); return; }
            float a = Random.value * Mathf.PI * 2f;
            b.Way.Add(new Vector3(b.P.x + Mathf.Sin(a) * 34f, b.Flock.Y + 17f, b.P.z + Mathf.Cos(a) * 34f));
            b.Way.Add(new Vector3(b.P.x + Mathf.Sin(a) * 85f, b.Flock.Y + 24f, b.P.z + Mathf.Cos(a) * 85f));
        }

        /// <summary>Up and away over the roofs, along a line nothing stands in.</summary>
        Vector3 ClimbTo(Bird b, Vector2 away)
        {
            float first = Mathf.Atan2(away.x, away.y);
            for (int k = 0; k < 12; k++)
            {
                float a = first + (k % 2 == 0 ? 1f : -1f) * ((k + 1) / 2) * .5f, slope = k < 8 ? .85f : 1.9f;
                var dir = new Vector3(Mathf.Sin(a), slope, Mathf.Cos(a)).normalized;
                if (!CameraPatches.Blocks(b.P + Vector3.up * .4f, dir, 14f)) return b.P + dir * 13f;
            }
            return b.P + Vector3.up * 13f;
        }

        Vector3 CirclePoint(Bird b, float angle)
        {
            float r = (b.Gull ? 15f : 8.5f) + 2.5f * Mathf.Sin(b.Phase * 3f), h = (b.Gull ? 12f : 11f) + 2f * Mathf.Sin(b.Phase * 5f + angle * .5f);
            return new Vector3(b.Flock.Centre.x + Mathf.Sin(angle) * r, Mathf.Max(b.Flock.Y, _meY) + h, b.Flock.Centre.y + Mathf.Cos(angle) * r);
        }

        void Fly(Bird b, float dt)
        {
            if (b.Way.Count == 0)
            {
                bool rest = b.Gull && (!TownDay.BirdsOut(Hour) || Raining);
                if (b.Leaving && b.FlyAt < 0f && !(b.Gull && b.HasPerch)) { b.Mode = Wing.Gone; b.Leaving = false; b.Body.enabled = false; b.Until = Time.time + Random.Range(2f, 25f); return; }
                if (b.Gull ? (rest || Time.time > b.HomeAt) && TakePerch(b) : Time.time > b.HomeAt && !b.Flock.Alarm)
                {
                    var to = b.Gull ? b.Perch : Landing(b.Flock);
                    if (to.HasValue) { Descend(b, to.Value); return; }
                    b.HomeAt = Time.time + 5f;
                }
                // round and round, all one way
                float at = Mathf.Atan2(b.P.x - b.Flock.Centre.x, b.P.z - b.Flock.Centre.y) + b.Flock.Turn * .75f;
                var next = CirclePoint(b, at);
                var line = next - b.P;
                if (CameraPatches.Blocks(b.P, line.normalized, line.magnitude)) next.y += 7f;
                b.Way.Add(next);
            }
            var goal = b.Way[0];
            var gap = goal - b.P;
            float d = gap.magnitude, speed = b.Gull ? 6.2f : 8.2f;
            bool last = b.Landing && b.Way.Count == 1;
            if (last) speed = Mathf.Clamp(d * 1.5f, .9f, speed);
            if (last && d < 1.6f)
            {
                b.P = Vector3.MoveTowards(b.P, goal, speed * dt);
                b.V = gap.normalized * speed;
                if (d < .03f)
                {
                    b.P = goal; b.Mode = Wing.Down; b.Landing = false; b.Way.Clear(); b.V = Vector3.zero;
                    b.Until = Time.time + Random.Range(1f, 4f); b.PeckTill = 0f; if (b.Gull) b.Leaving = false;
                    Potter(b, 0f);
                    return;
                }
            }
            else
            {
                b.V = Vector3.RotateTowards(b.V, gap / Mathf.Max(d, .01f) * speed, (last ? 5f : b.Gull ? 1.5f : 2.6f) * dt, 9f * dt);
                b.P += b.V * dt;
                if (d < (last ? .1f : 2.4f) && !last) b.Way.RemoveAt(0);
            }
            var flat = new Vector2(b.V.x, b.V.z);
            float turn = 0f;
            if (flat.sqrMagnitude > .04f)
            {
                float yaw = Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg;
                turn = Mathf.DeltaAngle(b.Yaw, yaw);
                b.Yaw = Mathf.MoveTowardsAngle(b.Yaw, yaw, 360f * dt);
            }
            b.Bank = Mathf.Lerp(b.Bank, dt > 0f ? Mathf.Clamp(-turn / dt * .35f, -38f, 38f) : 0f, 1f - Mathf.Exp(-4f * dt));
            float climb = Mathf.Clamp(-Mathf.Atan2(b.V.y, flat.magnitude + .5f) * Mathf.Rad2Deg, -45f, 25f);
            // gulls hang on the wind and beat now and then; pigeons beat all the way, and brake with quick beats
            bool glides = b.Gull && b.V.y < 1f && !last && Mathf.Repeat(Time.time * .23f + b.Phase, 1f) < .62f;
            float beat = b.Gull ? 2.6f : last || b.V.y > 1.5f ? 8.5f : 6f;
            Draw(b, glides ? BirdMesh.Glide : BirdMesh.Beat + (int)(Mathf.Repeat(Time.time * beat + b.Phase, 1f) * 4f));
            b.T.SetPositionAndRotation(b.P, Quaternion.Euler(climb, b.Yaw, b.Bank));
        }

        void Descend(Bird b, Vector3 to)
        {
            b.Way.Clear();
            var side = b.P - to; side.y = 0f;
            side = side.sqrMagnitude > .01f ? side.normalized : Vector3.forward;
            for (int k = 0; k < 8; k++)
            {
                var from = to + Quaternion.Euler(0f, (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 45f, 0f) * side * 6f + Vector3.up * 5.5f;
                if (k < 7 && CameraPatches.Blocks(from, (to + Vector3.up * .3f - from).normalized, 7.6f)) continue;
                b.Way.Add(from); break;
            }
            b.Way.Add(to);
            b.Landing = true;
        }

        void FlyIn(Bird b)
        {
            float a = Random.value * Mathf.PI * 2f;
            b.P = new Vector3(b.Flock.Centre.x + Mathf.Sin(a) * 80f, b.Flock.Y + 22f, b.Flock.Centre.y + Mathf.Cos(a) * 80f);
            b.V = new Vector3(-Mathf.Sin(a), 0f, -Mathf.Cos(a)) * 6f;
            b.Yaw = a * Mathf.Rad2Deg + 180f;
            b.Mode = Wing.Up; b.Leaving = b.Landing = false; b.Way.Clear(); b.HomeAt = Time.time + Random.Range(8f, 22f);
            b.Body.enabled = true;
        }

        Vector3? Landing(Flock flock)
        {
            for (int i = 0; i < 6; i++)
            {
                var p = flock.Centre + Random.insideUnitCircle * 2.4f;
                if (_grid.IsWalkable(p.x, p.y) && !flock.Birds.Exists(o => o.Mode == Wing.Down && (XZ(o.P) - p).sqrMagnitude < .12f)) return new Vector3(p.x, GroundAt(p, flock.Y, false), p.y);
            }
            return null;
        }

        bool TakePerch(Bird b)
        {
            if (b.HasPerch) return true;
            int first = _perches.Count > 0 ? Random.Range(0, _perches.Count) : 0;
            for (int i = 0; i < _perches.Count; i++)
            {
                var p = _perches[(i + first) % _perches.Count];
                if (b.Flock.Birds.Exists(o => o != b && o.HasPerch && o.Perch == p) || (p - b.P).sqrMagnitude < 9f || p.y < _meY + 3f && RealNear(XZ(p), 4f)) continue;
                b.Perch = p; b.HasPerch = true;
                return true;
            }
            return false;
        }

        static void Draw(Bird b, int pose)
        {
            var mesh = BirdMesh.Pose(b.Gull, pose);
            if (b.Filter.sharedMesh != mesh) b.Filter.sharedMesh = mesh;
        }

        string BirdReport()
        {
            string s = "perches " + _perches.Count;
            foreach (var f in _flocks)
            {
                int down = 0, up = 0;
                foreach (var b in f.Birds) if (b.Mode == Wing.Down) down++; else if (b.Mode == Wing.Up) up++;
                s += " | " + (f.Gulls ? "gulls " : "pigeons ") + f.Birds.Count + " at " + f.Centre.ToString("F1") + " sit " + down + " fly " + up;
                if (f.Gulls) foreach (var b in f.Birds) s += " " + b.P.ToString("F1");
            }
            foreach (var s2 in _strays) if (s2.Breed.Hen) { s += " | hen " + s2.P.ToString("F1") + (s2.Hides ? " asleep" : ""); }
            return s;
        }
    }
}
