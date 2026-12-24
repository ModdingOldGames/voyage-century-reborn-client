using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Rendering;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        sealed class Freight
        {
            public GameObject Prop;
            public Vector3 Half;
            public bool Barrel;
        }
        sealed class Berth
        {
            public Vector2 Stand;
            public Vector3 Floor;
            public Quaternion Rotation;
            public Freight Stock;
            public Folk Reserved;
            public float Since;
        }
        sealed partial class Folk
        {
            public Freight Load;
            public Berth Slot;
            public int LiftPending;
            public float LiftStarted;
            /// <summary>Failed tries to set off for the gate (a monster zone or the crowd shuts the way).</summary>
            public int Misses;
        }
        List<Berth> _arrivals = new List<Berth>(), _departures = new List<Berth>();
        readonly Queue<Freight> _warehouse = new Queue<Freight>();
        Vector2 _unload, _dispatch;
        Vector2? _city;
        bool _laidOut, _relay;
        bool HasTrade => _place == "dock" || _place == "city" && (_docker.HasValue || _market.HasValue || _shops.Count >= 3);
        int PorterLimit => _place == "city" ? (Night ? 0 : 2) : (Night ? 2 : 5);
        float _dockCheck, _nextHaul;

        void ResetDocks()
        {
            _arrivals.Clear(); _departures.Clear(); _warehouse.Clear(); _frontages.Clear();
            _relay = _laidOut = false; _nextHaul = _dockCheck = _pilesRetry = 0; _city = null;
            _unload = _dispatch = Vector2.zero;
            _access = null; _accessTask = null;
            ClearTrades();
        }
        static bool OnDuty(Folk f) => f.Role == Role.Porter || f.Role == Role.Shipwright || f.Role == Role.Angler || f.Departing;
        static bool Planted(Folk f) => f.Station != null || f.Lift != 0 || f.LiftPending != 0 || f.Fishing;

        void HarbourTick()
        {
            if (Time.time < _dockCheck) return;
            _dockCheck = Time.time + 1;
            if (!_laidOut)
            {
                if (_place == "dock" && !_docker.HasValue && Time.time - _sceneAt < 12f) return;
                // Market tables can contain the same sacks as a dock. Prefer
                // the warehouse district so the shops keep their walking room.
                Vector2? quay = _docker ?? (_place == "city" ? _market : null);
                quay ??= _piles.Count > 0 ? _piles[0].Stands[0] : _shipyard;
                if (_place == "city") quay ??= _shops.Count > 0 ? _shops[0] : _gate;
                if (!quay.HasValue) return;
                // The monster zones decide which gate the porters can reach (server
                // "TownLife Zones"); wait a little longer for them than the crowd does.
                if (!_zonesSeen && Time.time - _sceneAt < 8f) return;
                if (_access == null)
                {
                    if (_accessTask == null)
                    {
                        // The way into town, best first: the city exit, the inland road,
                        // the tavern door, then any walking exit; the nearest of a rank first.
                        // The porters take the first one they reach from the quay without
                        // entering a monster zone. Small supply ports without a town exit,
                        // and ports whose quay the monsters cut off from every gate (the
                        // crabs in the one street from the Istanbul Port pier), shuttle loads
                        // between two actual stacks. A worker never vanishes at an invented gate.
                        var gates = GateStands(quay.Value);
                        if (gates.Count == 0 && Time.time - _sceneAt < 5f) return;
                        var grid = _grid;
                        var wild = _wild.ToArray();
                        var at = quay.Value;
                        _accessTask = Task.Run(() => GateRoutes.Choose(grid, wild, gates, at));
                    }
                    if (!_accessTask.IsCompleted) { _dockCheck = Time.time + .05f; return; }
                    if (_accessTask.IsFaulted || _accessTask.Result == null) { _accessTask = null; _dockCheck = Time.time + 5f; return; }
                    _access = _accessTask.Result;
                    _city = _access.Gate;
                    _relay = _access.Relay;
                    Debug.Log("[OpenVCO] town life: " + _scene + " porters " + (_relay ? "relay on the quay at " : "carry to the gate at ") + _city.Value.ToString("F1") + " (" + _wild.Count + " monster zones)");
                }
                _laidOut = true;
                if (_docker.HasValue || _place == "dock") LayOutTrades(quay.Value);
                var a = QuaySpot(quay.Value, null, out var unloadAxis);
                if (!a.HasValue) { _frontages.Clear(); return; }
                var b = QuaySpot(quay.Value, a, out var dispatchAxis);
                _frontages.Clear();
                if (!b.HasValue) return;
                _unload = a.Value; _dispatch = b.Value;
                MarkZone(_unload, unloadAxis, _arrivals);
                MarkZone(_dispatch, dispatchAxis, _departures);
                _ = StockDock(_holder);
            }
            if (_relay)
            {
                if (_arrivals.Count > 0 && _arrivals.TrueForAll(b => b.Stock == null && b.Reserved == null)
                    && _departures.TrueForAll(b => b.Reserved == null) && !_folk.Exists(f => f.Role == Role.Porter && f.Carry))
                {
                    (_arrivals, _departures) = (_departures, _arrivals);
                    (_unload, _dispatch) = (_dispatch, _unload);
                }
                return;
            }
            // The ship takes exports and unloads imports only off camera, after
            // a real dwell. Never change stock beneath a watching player.
            foreach (var b in _departures)
            {
                if (b.Reserved != null || b.Stock == null || Time.time - b.Since < 45f || InView(XZ(b.Floor), b.Floor.y)) continue;
                foreach (var a in _arrivals)
                {
                    if (a.Stock != null || a.Reserved != null || InView(XZ(a.Floor), a.Floor.y)) continue;
                    SetDown(a, b.Stock); b.Stock = null;
                    return;
                }
            }
        }

        // The scenes are static meshes. Recover the actual line of each long
        // upright face (including pier fascias), rather than using a world AABB.
        readonly struct Frontage
        {
            public readonly Vector2 A, Along;
            public readonly float Length, Low, High;
            public Frontage(Vector2 a, Vector2 along, float length, float low, float high)
            {
                A = a; Along = along; Length = length; Low = low; High = high;
            }
        }

        static void ReadFrontages(List<Frontage> edges, MeshFilter filter, Mesh mesh)
        {
            var tx = filter.transform.localToWorldMatrix;
            var points = mesh.vertices;
            for (int i = 0; i < points.Length; i++) points[i] = tx.MultiplyPoint3x4(points[i]);
            var indices = mesh.triangles;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                float lo = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                float hi = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (hi - lo < .26f) continue;
                var normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < .24f || normal.y * normal.y > .025f * normal.sqrMagnitude) continue;
                var along = new Vector2(normal.z, -normal.x).normalized;
                float u = Vector2.Dot(XZ(b - a), along);
                float v = Vector2.Dot(XZ(c - a), along);
                float start = Mathf.Min(0, Mathf.Min(u, v));
                float length = Mathf.Max(0, Mathf.Max(u, v)) - start;
                if (length >= 1.65f) edges.Add(new Frontage(XZ(a) + along * start, along, length, lo, hi));
            }
        }

        readonly List<Frontage> _frontages = new List<Frontage>();

        Vector2 CargoAxis(Vector2 p, float y)
        {
            float best = 0;
            Vector2 axis = Vector2.right;
            foreach (var e in _frontages)
            {
                if (e.High < y - .65f || e.Low > y + 1.25f) continue;
                Vector2 delta = p - e.A;
                float projection = Vector2.Dot(delta, e.Along);
                float d2 = (delta - e.Along * Mathf.Clamp(projection, 0, e.Length)).sqrMagnitude;
                if (d2 > 24 * 24) continue;
                // Prefer a broad wall or quay in front of this stack over a
                // protruding short end, or an edge across the square.
                float score = Mathf.Min(9, e.Length) / (d2 + 2);
                if (projection < -.3f || projection > e.Length + .3f) score *= .32f;
                if (score <= best) continue;
                axis = e.Along; best = score;
            }
            if (axis.x < 0 || (axis.x == 0 && axis.y < 0)) axis = -axis;
            return axis;
        }

        static Vector2 BerthPoint(Vector2 centre, Vector2 axis, int i, float reach)
        {
            float offset = (i / 2 - 1.5f) * .59f;
            float depth = (i % 2 == 0 ? 1 : -1) * (.305f + reach);
            return centre + axis * offset + new Vector2(-axis.y, axis.x) * depth;
        }

        // Two separate, level strips next to real cargo or on the Docker's quay.
        // Leave the Docker, doors and landing lanes clear, validate the route in
        // advance so a second island/platform can't strand a loaded porter.
        Vector2? QuaySpot(Vector2 dock, Vector2? avoid, out Vector2 axis)
        {
            axis = Vector2.right;
            var spots = new List<Vector2>();
            foreach (var pile in _piles)
                foreach (var p in pile.Stands)
                    if ((p - dock).sqrMagnitude < 23 * 23) spots.Add(p + (p - XZ(pile.Box.center)).normalized * 1.6f);
            for (int r = 5; r <= 38; r += 3)
                for (int i = 0; i < 24; i++)
                    spots.Add(dock + new Vector2(Mathf.Sin(i * .2618f), Mathf.Cos(i * .2618f)) * r);
            for (int attempt = 0; attempt < 2; ++attempt)
                foreach (var p in spots)
                {
                    if ((p - dock).sqrMagnitude < 14 || avoid.HasValue && (p - avoid.Value).sqrMagnitude < (attempt == 0 ? 64 : 25) ||
                        !_grid.IsWalkable(p.x, p.y) || !Roomy(p, attempt == 0 ? 1.9f : 1.26f) || RealNear(p, 1.8f) || NearDoor(p, 4) ||
                        _stations.Exists(s => (s.Stand - p).sqrMagnitude < 9) ||
                        _pier.HasValue && (_pier.Value - p).sqrMagnitude < 6 ||
                        _access != null && !_access.Reachable(p)) continue;
                    float y = GroundAt(p, _meY, true);
                    axis = CargoAxis(p, y);
                    bool ok = true;
                    for (int i = 0; i < 8; i++)
                    {
                        var q = BerthPoint(p, axis, i, LiftReach);
                        var floor = BerthPoint(p, axis, i, 0);
                        float limit = attempt == 0 ? .14f : .29f;
                        if (!_grid.LineOfSight(p.x, p.y, q.x, q.y) ||
                            Mathf.Abs(GroundAt(q, y, true) - y) > limit ||
                            Mathf.Abs(GroundAt(floor, y, true) - y) > limit ||
                            _access != null && !_access.Reachable(q)) { ok = false; break; }
                    }
                    if (!ok || !Connected(p, _city ?? dock)) continue;
                    return p;
                }
            return null;
        }

        bool Connected(Vector2 a, Vector2 b)
        {
            if (_access != null && _city == b) return _access.Reachable(a);
            var path = _grid.FindPath(a.x, a.y, b.x, b.y, 12000, 4);
            return path != null && path.Count > 0 && (new Vector2(path[path.Count - 1].X, path[path.Count - 1].Z) - b).sqrMagnitude < 1;
        }

        void MarkZone(Vector2 p, Vector2 axis, List<Berth> zone)
        {
            for (int i = 0; i < 8; i++)
            {
                int side = i % 2 == 0 ? 1 : -1;
                Vector2 q = BerthPoint(p, axis, i, 0);
                zone.Add(new Berth
                {
                    Floor = new Vector3(q.x, GroundAt(q, _meY, true), q.y),
                    Stand = BerthPoint(p, axis, i, LiftReach),
                    Rotation = Quaternion.Euler(0, (side == 1 ? 180 : 0) - Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg, 0)
                });
            }
        }

        async Task StockDock(Transform owner)
        {
            ActorFactory.ActorData data = null;
            try { data = await (_crateData ??= ActorFactory.Instance.GetAsync(CrateModel, new Dictionary<string, int>())); }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] dock parcel: " + e.Message); }
            if (!owner || owner != _holder) return;
            // Allocate once. A piece is on one berth, in the warehouse, or on
            // one person's rig. There is no mesh creation on pickup or drop.
            for (int i = 0; i < 16; i++)
            {
                var load = new Freight { Barrel = i % 2 == 0 };
                if (load.Barrel) load.Prop = TownProps.Make("Cask", owner);
                else if (data != null && data.Drawable)
                {
                    load.Prop = new GameObject("Goods");
                    load.Prop.transform.SetParent(owner, false);
                    SquareUp(ActorFactory.Instance.Instantiate(data, load.Prop.transform), CrateSize);
                }
                else load.Prop = TownProps.Make("Bale", owner);
                load.Half = HalfSize(load.Prop.transform);
                if (i < 8) SetDown(_arrivals[i], load);
                else if (!_relay && i < 10) SetDown(_departures[i - 8], load);
                else Store(load);
            }
        }

        void Store(Freight load)
        {
            load.Prop.SetActive(false);
            load.Prop.transform.SetParent(_holder, true);
            _warehouse.Enqueue(load);
        }

        void SetDown(Berth b, Freight load)
        {
            b.Stock = load; b.Since = Time.time;
            var t = load.Prop.transform;
            t.SetParent(_holder, true);
            t.SetPositionAndRotation(b.Floor + Vector3.up * load.Half.y, b.Rotation);
            // Leaving a distant or fading porter must not leave the detached
            // parcel wearing the porter's range fade.
            if (load.Prop.activeSelf) FadeParts(load.Prop.GetComponentsInChildren<Renderer>(true), 1f);
            load.Prop.SetActive(true);
        }

        Berth Available(List<Berth> zone, bool take)
        {
            foreach (var slot in zone)
            {
                if ((slot.Stock != null) != take || slot.Reserved != null) continue;
                bool busy = RealNear(slot.Stand, .65f);
                foreach (var other in zone)
                    if (other.Reserved != null && (slot.Stand - other.Stand).sqrMagnitude < 1.1f) busy = true;
                if (!busy) return slot;
            }
            return null;
        }
        bool CanDeliver() => !_relay && _city.HasValue && _warehouse.Count > 0 && DoorFree(_city.Value) && Available(_departures, false) != null;
        bool HaulAvailable() => _city.HasValue && (CanDeliver() || Available(_arrivals, true) != null);

        bool TryOutbound(out Vector2? at)
        {
            at = CanDeliver() ? _city : null;
            return at.HasValue;
        }

        void TakeCityLoad(Folk f)
        {
            f.Slot = Available(_departures, false);
            f.Slot.Reserved = f;
            PutOn(f, _warehouse.Dequeue());
            f.Face = f.Yaw = Mathf.Atan2(f.Slot.Stand.x - f.P.x, f.Slot.Stand.y - f.P.y) * Mathf.Rad2Deg;
        }

        void PutOn(Folk f, Freight load)
        {
            f.Load = load; f.Crate = load.Prop; f.CrateHalf = load.Half;
            f.Crate.transform.SetParent(f.Root.transform, true);
            f.Crate.SetActive(true); f.Parts = null; f.Carry = true;
        }

        void ReleaseJob(Folk f)
        {
            if (f.Load != null) Store(f.Load);
            if (f.Slot != null) f.Slot.Reserved = null;
            if (f.Station != null) f.Station.Worker = null;
            if (f.Role == Role.Angler) _nextFishing = Time.time + Random.Range(70, 170);
        }

        void Haul(Folk f)
        {
            if (f.LiftPending != 0)
            {
                int dir = f.LiftPending; f.LiftPending = 0;
                StartLift(f, dir);
                return;
            }
            if (f.Lift != 0)
            {
                if (f.Lift < 0)
                {
                    SetDown(f.Slot, f.Load);
                    f.Crate = null; f.Load = null; f.Carry = f.Inbound = false; f.Parts = null;
                }
                else f.Inbound = false;
                f.Lift = 0; f.Slot.Reserved = null; f.Slot = null;
                Pause(f, Random.Range(.7f, 1.6f), "standing0");
                return;
            }
            if (_relay && f.Carry && f.Slot == null)
            {
                f.Slot = Available(_departures, false);
                if (f.Slot == null) { Pause(f, 2, "standing0"); return; }
                f.Slot.Reserved = f;
                f.Inbound = true;
            }
            if (f.Carry && !f.Inbound)
            {
                if (ToDoor(f, _city)) { f.Purpose = "deliver to city"; f.Misses = 0; return; }
                // No way to the gate from here: never stand holding the load for ever.
                // After a second try it goes onto the dispatch stack, the quay's other end.
                if (++f.Misses < 2) { Pause(f, 3, "standing0"); return; }
                f.Slot = Available(_departures, false);
                if (f.Slot == null)
                {
                    if (!InView(f.P, f.Y)) f.Failed = true;
                    else Pause(f, 3, "standing0");
                    return;
                }
                f.Slot.Reserved = f;
                f.Inbound = true;
            }
            if (f.Slot == null)
            {
                f.Slot = Available(_arrivals, true);
                if (f.Slot == null)
                {
                    if (_relay || !ToDoor(f, _city))
                    {
                        // nothing to lift and no way out: leave unseen rather than loiter for ever
                        if (!_relay && ++f.Misses > 2 && !InView(f.P, f.Y)) f.Failed = true;
                        else Pause(f, 5, "standing0");
                    }
                    return;
                }
                f.Slot.Reserved = f;
            }
            if (!Go(f, f.Slot.Stand, g =>
            {
                g.Look = XZ(g.Slot.Floor);
                g.LiftPending = g.Carry ? -1 : 1;
                Pause(g, .65f, "standing0");
            }))
            {
                Pause(f, 3, "standing0");
                if (++f.Misses > 3 && !InView(f.P, f.Y)) f.Failed = true;
                return;
            }
            f.Misses = 0;
            f.Purpose = f.Inbound ? "city to dispatch" : "collect import";
        }

        void StartLift(Folk f, int dir)
        {
            if (f.Slot != null)
            {
                if (dir > 0)
                {
                    PutOn(f, f.Slot.Stock);
                    f.Slot.Stock = null;
                }
                f.LiftAt = f.Slot.Floor + Vector3.up * f.CrateHalf.y;
                f.LiftRot = f.Slot.Rotation;
                f.Look = XZ(f.LiftAt);
            }
            else // isolated pose preview
            {
                f.LiftRot = f.Root.transform.rotation;
                f.LiftAt = f.Root.transform.position + Vector3.up * f.CrateHalf.y + f.Root.transform.forward * LiftReach;
            }
            f.LiftStarted = Time.time;
            f.Lift = dir;
            Work(f, 1.05f, "pickup0");
        }

        static float LiftPhase(Folk f)
        {
            if (f.Lift == 0) return 1f;
            if (f.A.CurrentClip == "pickup0") return f.A.Phase;
            return Mathf.InverseLerp(f.LiftStarted, f.Until, Time.time);
        }

        // Editor probe. Count each physical parcel exactly once, including
        // pieces out of sight and in the middle of changing hands.
        string HarbourReport()
        {
            var pieces = new HashSet<GameObject>();
            int total = 0, colliders = 0, imports = 0, exports = 0, carried = 0;
            bool connected = _access != null && _arrivals.Count == 8 && _departures.Count == 8;
            void Count(Freight load)
            {
                if (load == null) return;
                total++;
                if (!load.Prop || !pieces.Add(load.Prop)) return;
                colliders += load.Prop.GetComponentsInChildren<Collider>(true).Length;
            }
            void Check(List<Berth> zone, ref int occupied)
            {
                foreach (var b in zone)
                {
                    if (b.Stock != null) occupied++;
                    Count(b.Stock);
                    connected = connected && _access.Reachable(b.Stand);
                }
            }
            Check(_arrivals, ref imports);
            Check(_departures, ref exports);
            foreach (var load in _warehouse) Count(load);
            foreach (var f in _folk) if (f.Load != null) { Count(f.Load); carried++; }
            bool valid = connected && pieces.Count == 16 && total == 16 && colliders == 0 && (_unload - _dispatch).sqrMagnitude >= 25;
            return $"{(valid ? "OK" : "CHECK")} scene {_scene} gate {_city} access {connected} unload {_unload} dispatch {_dispatch} " +
                $"cargo {pieces.Count}/{total} imports {imports} exports {exports} carried {carried} stored {_warehouse.Count} " +
                $"colliders {colliders} stations {_stations.Count} fishing {_pier}";
        }

        // Roll the barrel up around the right shoulder, then support the
        // bottom hoop on the back. A straight line would go through the chest.
        void CarryBarrel(Folk f, CarryRig rig)
        {
            var root = f.Root.transform;
            float t = LiftPhase(f);
            float weight = f.Lift > 0 ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f, .84f, t)) :
                f.Lift < 0 ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.04f, .46f, t)) : 1;
            // Tilt from the pelvis, leaving the leg chains in the walk
            // cycle. The neck counter-rotates to keep sight of the path.
            var bones = f.A.Bones;
            float sway = Mathf.Sin((Time.time + f.Id) * 4.7f);
            float lean = 22f + 1.8f * sway;
            if (bones.Count > 8 && rig.Shoulders.IsChildOf(bones[3]) &&
                bones[4].parent == bones[3] && bones[8].parent == bones[3])
            {
                // Both thighs also hang from this pelvis joint. Undo the
                // extra pitch on their chains to keep the walking footfalls.
                var before = bones[3].localRotation;
                Bend(bones[3], root.right, lean * .66f * weight, Vector3.up);
                var undo = Quaternion.Inverse(bones[3].localRotation) * before;
                bones[4].localRotation = undo * bones[4].localRotation;
                bones[8].localRotation = undo * bones[8].localRotation;
            }
            Posture(f, lean * .48f * weight, 0, -16f * weight);
            var rot = root.rotation * Quaternion.Euler(lean, 0, sway * 2);
            var centre = rig.Shoulders.position + rot * new Vector3(0, -.19f, -.322f);
            float arc = Mathf.Sin(weight * Mathf.PI);
            centre = Vector3.Lerp(f.LiftAt, centre, weight) + arc * (.49f * root.right + .26f * Vector3.up);
            rot = Quaternion.Slerp(f.LiftRot, rot, weight) * Quaternion.Euler(0, 0, arc * 42);
            f.Crate.transform.SetPositionAndRotation(centre, rot);
            for (int i = 0; i < 2; i++)
            {
                float side = Vector3.Dot(rig.Upper[i].position - rig.Shoulders.position, root.right) > 0 ? 1 : -1;
                Vector3 target = centre + rot * new Vector3(side * .193f, -.1f - .142f * weight, .108f * weight);
                Reach(rig.Upper[i], rig.Fore[i], rig.Hand[i], target, root.right * side - Vector3.up);
                if (rig.Finger[i]) Aim(rig.Hand[i], rig.Finger[i].position - rig.Hand[i].position, -root.right * side - root.forward);
            }
        }
    }
}
