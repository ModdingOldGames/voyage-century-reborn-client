using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Formats.Navigation;
using UnityEngine;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        Task<GateRoutes> _accessTask;
        GateRoutes _access;

        // A single flood from the gate on the immutable grid. The longest
        // docks exceed a pedestrian's usual pathfinding budget. Reuse its
        // predecessor tree for those journeys instead of retrying an expensive
        // search per berth. Four neighbours prohibit diagonal corner cuts.
        // The flood keeps out of the scene's monster zones (server "TownLife
        // Zones"), so every route it gives a porter goes round them.
        sealed class GateRoutes
        {
            readonly NavGrid _nav;
            readonly int[] _parent;
            readonly Vector2 _gate;
            readonly Vector3[] _wild;
            /// <summary>The porters' far end: the gate stand, or (Relay) the quay point both stacks are reached from.</summary>
            public Vector2 Gate => _gate;
            /// <summary>No way into town clear of the monster zones (or none at all): porters shuttle between two stacks.</summary>
            public bool Relay;
            public GateRoutes(NavGrid nav, Vector2 gate, Vector3[] wild = null)
            {
                _nav = nav;
                _gate = gate;
                _wild = wild ?? new Vector3[0];
                _parent = new int[nav.Width * nav.Height];
                if (!nav.IsWalkable(gate.x, gate.y) || InWild(gate)) return;
                int start = Index(gate);
                var queue = new Queue<int>();
                _parent[start] = start + 1;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cell = queue.Dequeue();
                    int x = cell % nav.Width, z = cell / nav.Width;
                    Visit(x - 1, z, cell); Visit(x + 1, z, cell); Visit(x, z - 1, cell); Visit(x, z + 1, cell);
                }
                void Visit(int x, int z, int previous)
                {
                    if (!nav.IsOpen(x, z)) return;
                    int index = z * nav.Width + x;
                    if (_parent[index] != 0) return;
                    var (cx, cz) = nav.Center(x, z);
                    if (InWild(new Vector2(cx, cz))) return;
                    _parent[index] = previous + 1;
                    queue.Enqueue(index);
                }
            }

            bool InWild(Vector2 p)
            {
                foreach (var z in _wild)
                    if ((new Vector2(z.x, z.y) - p).sqrMagnitude < z.z * z.z) return true;
                return false;
            }

            /// <summary>Line of sight on the grid that also stays out of the monster zones (sampled every half metre).</summary>
            bool Clear(Vector2 a, Vector2 b)
            {
                if (!_nav.LineOfSight(a.x, a.y, b.x, b.y)) return false;
                if (_wild.Length == 0) return true;
                int steps = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude * 2f));
                for (int k = 1; k <= steps; k++) if (InWild(Vector2.Lerp(a, b, (float)k / steps))) return false;
                return true;
            }

            int Index(Vector2 p)
            {
                var cell = _nav.Cell(p.x, p.y);
                return cell.Z * _nav.Width + cell.X;
            }

            public bool Reachable(Vector2 p) => _nav.IsWalkable(p.x, p.y) && _parent[Index(p)] != 0;

            /// <summary>Whether a reachable cell lies within range m of p (the berths are laid out round the quay).</summary>
            public bool ReachesNear(Vector2 p, float range)
            {
                var c = _nav.Cell(p.x, p.y);
                int r = Mathf.CeilToInt(range / _nav.CellSize);
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dz * dz > r * r || !_nav.IsOpen(c.X + dx, c.Z + dz)) continue;
                        if (_parent[(c.Z + dz) * _nav.Width + c.X + dx] != 0) return true;
                    }
                return false;
            }

            /// <summary>The porters' routes for a port: the first gate stand (best first) a porter reaches from the quay without
            /// entering a monster zone, else a relay on the quay itself (Istanbul Port: the crabs hold the only street from the
            /// pier into town). Null when even the quay has no open ground.</summary>
            public static GateRoutes Choose(NavGrid nav, Vector3[] wild, List<Vector2> gates, Vector2 quay)
            {
                foreach (var g in gates)
                {
                    var routes = new GateRoutes(nav, g, wild);
                    if (routes.ReachesNear(quay, 12f)) return routes;
                }
                // the open cell nearest the quay outside the zones
                var q = nav.Cell(quay.x, quay.y);
                Vector2? best = null;
                float bestD = float.MaxValue;
                var probe = new GateRoutes(nav, quay, wild);
                for (int dz = -8; dz <= 8; dz++)
                    for (int dx = -8; dx <= 8; dx++)
                    {
                        if (!nav.IsOpen(q.X + dx, q.Z + dz) || dx * dx + dz * dz >= bestD) continue;
                        var (cx, cz) = nav.Center(q.X + dx, q.Z + dz);
                        if (probe.InWild(new Vector2(cx, cz))) continue;
                        best = new Vector2(cx, cz);
                        bestD = dx * dx + dz * dz;
                    }
                return best.HasValue ? new GateRoutes(nav, best.Value, wild) { Relay = true } : null;
            }

            public List<(float X, float Z)> Path(Vector2 from, Vector2 to)
            {
                bool outbound = (from - _gate).sqrMagnitude < .04f;
                if (!outbound && (to - _gate).sqrMagnitude > .04f) return null;
                var remote = outbound ? to : from;
                if (!Reachable(remote)) return null;
                int i = Index(remote);
                var points = new List<Vector2> { remote };
                Vector2 anchor = remote, previous = remote;
                while (_parent[i] != i + 1)
                {
                    i = _parent[i] - 1;
                    var (x, z) = _nav.Center(i % _nav.Width, i / _nav.Width);
                    if (!Clear(anchor, new Vector2(x, z)))
                    {
                        points.Add(previous);
                        anchor = previous;
                    }
                    previous = new Vector2(x, z);
                }
                points.Add(_gate);
                if (outbound) points.Reverse();
                var result = new List<(float, float)>();
                for (int j = 1; j < points.Count; j++) result.Add((points[j].x, points[j].y));
                return result;
            }
        }
    }
}
