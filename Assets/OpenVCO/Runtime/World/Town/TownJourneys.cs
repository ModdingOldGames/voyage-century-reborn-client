using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        sealed partial class Folk
        {
            public float TurnVelocity;
            public float Opacity, AppliedOpacity = -1, RangeFade = 1;
            public Renderer[] Parts;
            public bool Departing;
            public Vector2? Origin;
            public Vector2 LegStart;
            public readonly Queue<Vector2> Visited = new Queue<Vector2>();
            public int Stops;
            public float LeaveAt = Time.time + Random.Range(80f, 180f);
            public int Legs = Random.Range(1, 4);
            public string Purpose = "rest";
        }

        // Only use walking exits that the scene itself publishes. A sailing portal, for
        // instance, would make a pedestrian appear to walk straight into the sea.
        readonly List<Vector2> _thresholds = new List<Vector2>();
        readonly Dictionary<Vector2, float> _usedDoors = new Dictionary<Vector2, float>();
        static readonly int Dissolve = Shader.PropertyToID("_VcoDissolve");
        MaterialPropertyBlock _fade;

        void RegisterDoor(Vector2 p, string name)
        {
            if (_place != "city" && _place != "dock" && _place != "tavern") return;
            if (string.IsNullOrEmpty(name) || name.IndexOf("sail", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("sea", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("dungeon", StringComparison.OrdinalIgnoreCase) >= 0) return;
            var w = _grid.NearestWalkable(p.x, p.y, 5);
            if (!w.HasValue) return;
            var pos = new Vector2(w.Value.X, w.Value.Z);
            if ((pos - p).sqrMagnitude > 2.25f) return;
            if (!_thresholds.Contains(pos)) _thresholds.Add(pos);
            if (_place != "tavern" && name.IndexOf("tavern", StringComparison.OrdinalIgnoreCase) >= 0 && !_tavernDoors.Contains(pos)) _tavernDoors.Add(pos);
        }

        bool DoorFree(Vector2 pos, Folk except = null)
        {
            if (_usedDoors.TryGetValue(pos, out float when) && Time.time < when) return false;
            foreach (var other in _folk)
                if (other != except && !other.Gone && (other.P - pos).sqrMagnitude < 2.25f) return false;
            return !RealNear(pos, 0.75f);
        }

        Vector2? FromDoor(Vector2 me)
        {
            if (_thresholds.Count == 0) return null;
            int first = Random.Range(0, _thresholds.Count);
            for (int i = 0; i < _thresholds.Count; ++i)
            {
                var d = _thresholds[(i + first) % _thresholds.Count];
                if ((d - me).sqrMagnitude < ShowRange * ShowRange && DoorFree(d)) return d;
            }
            return null;
        }

        void Appear(Folk f)
        {
            f.Parts = null;
            f.AppliedOpacity = -1;
            f.Opacity = f.Staged ? 1f : 0f;
            Visibility(f, 0f);
        }

        void Visibility(Folk f, float dt)
        {
            if (!f.Loaded || f.Root == null) return;
            if (!f.Departing) f.Opacity = Mathf.Min(1, f.Opacity + dt / 1.05f);
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.Min(f.Opacity, f.RangeFade));
            if (f.Parts != null && f.AppliedOpacity == amount) return;
            f.Parts ??= f.Root.GetComponentsInChildren<Renderer>(true);
            FadeParts(f.Parts, amount);
            f.AppliedOpacity = amount;
        }

        void FadeParts(Renderer[] parts, float amount)
        {
            _fade ??= new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                if (!part) continue;
                part.GetPropertyBlock(_fade);
                _fade.SetFloat(Dissolve, 1f - amount);
                part.SetPropertyBlock(_fade);
            }
        }

        // Walk the final metre under the doorway arch. This is a one-way commit:
        // avoidance, conversations and new goals can no longer turn the actor back.
        bool CrossDoor(Folk f, float dt)
        {
            if (!f.GateBound && !f.Departing) return false;
            Vector2 to = f.Goal - f.P;
            if (!f.Departing)
            {
                if (to.sqrMagnitude > 1.96f || !_grid.LineOfSight(f.P.x, f.P.y, f.Goal.x, f.Goal.y)) return false;
                if (!DoorFree(f.Goal, f) && to.sqrMagnitude > 0.64f)
                {
                    bool queued = false;
                    foreach (var g in _folk)
                        if (g != f && (g.P - f.Goal).sqrMagnitude < 2.25f &&
                            (!g.GateBound || g.Departing || g.Id < f.Id)) { queued = true; break; }
                    if (queued && f.BlockedFor < 2.5f)
                    {
                        f.BlockedFor += dt;
                        f.Vel = Vector2.zero; f.Real = 0f;
                        Gait(f, dt);
                        return true;
                    }
                }
                f.Departing = true;
                f.Arrive = null;
                _usedDoors[f.Goal] = Time.time + 3.2f;
                f.Purpose = "through doorway";
                WalkClip(f);
            }
            float speed = Mathf.Min(f.Pace, 1.18f);
            f.Vel = to.normalized * speed;
            f.P = Vector2.MoveTowards(f.P, f.Goal, speed * dt);
            f.Opacity = Mathf.Max(0, f.Opacity - dt / 1.24f);
            if (f.Opacity <= 0f) f.Gone = true;
            return true;
        }

        bool ToDoor(Folk f, Vector2? door)
        {
            if (!door.HasValue || !Go(f, door, null)) return false;
            if ((f.Goal - door.Value).sqrMagnitude > .81f)
            {
                f.State = State.Idle;
                f.Route.Clear();
                return false;
            }
            f.GateBound = true;
            f.Purpose = "enter building";
            return true;
        }

        bool IsNewStop(Folk f, Vector2 next)
        {
            Vector2 leg = next - f.P;
            if (leg.sqrMagnitude < 36f || (next - f.LegStart).sqrMagnitude < 49f && f.Stops != 0) return false;
            foreach (var prev in f.Visited)
                if ((prev - next).sqrMagnitude < 64f) return false;
            if (f.Origin.HasValue && (f.Origin.Value - next).sqrMagnitude < 100f) return false;
            return f.Stops == 0 || Vector2.Dot(leg.normalized, (f.P - f.LegStart).normalized) > -0.5f;
        }

        void Remember(Folk f)
        {
            if (f.Visited.Count == 6) f.Visited.Dequeue();
            f.Visited.Enqueue(f.P);
        }

        // A short itinerary with a destination and dwell time. A resident who has
        // exhausted the options can stay and watch the street instead of pacing.
        void Errand(Folk f)
        {
            bool watch = f.Role == Role.Guard, child = f.Role == Role.Child;
            if (!watch && !child && !HasFollower(f) && f.Stops > 0 && f.Stops >= f.Legs)
            {
                var doors = new List<Vector2>(_thresholds);
                doors.Sort((a, b) => (a - f.P).sqrMagnitude.CompareTo((b - f.P).sqrMagnitude));
                foreach (var d in doors)
                    if (IsNewStop(f, d) && ToDoor(f, d)) return;
            }
            if (f.Stops < f.Legs || watch && f.Stops < 4)
            {
                for (int i = 0; i < 10; i++)
                {
                    Vector2? interest = null;
                    if (i < 7 && !child)
                    {
                        if (_shops.Count > 0) interest = _shops[Random.Range(0, _shops.Count)];
                        if (_place == "dock" && i < 2 && Random.value < .32f) interest = Random.value < .5f ? _docker : _shipyard;
                        if (Random.value < .3f) interest = null;
                    }
                    var stop = interest.HasValue ? Near(interest.Value, 1.8f, 4.2f) :
                        Near(f.P, child ? 5f : 9f, child ? 17f : 31f);
                    if (!stop.HasValue || !IsNewStop(f, stop.Value) || RealNear(stop.Value, 0.9f)) continue;
                    if (f.Stops > 0 && Vector2.Dot((stop.Value - f.P).normalized, (f.P - f.LegStart).normalized) < 0f && i < 7) continue;
                    if (_folk.Exists(other => other != f && ((other.P - stop.Value).sqrMagnitude < 2.25f ||
                        other.State == State.Walk && (other.Goal - stop.Value).sqrMagnitude < 4f))) continue;
                    if (!Go(f, stop, g =>
                    {
                        g.Stops++;
                        Remember(g);
                        g.Look = interest;
                        g.Purpose = watch ? "watch post" : interest.HasValue ? "browse" : "rest";
                        Pause(g, child ? Random.Range(6f, 13f) : watch ? Random.Range(23f, 55f) : Random.Range(12f, 34f),
                            "standing0");
                    })) continue;
                    f.LegStart = f.P;
                    f.Purpose = watch ? "on patrol" : interest.HasValue ? "visit stall" : "cross square";
                    return;
                }
            }
            f.Purpose = "loiter";
            Pause(f, Random.Range(28f, 70f), "standing0");
        }
    }
}
