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
        sealed class GateRoutes
        {
            readonly NavGrid _nav;
            readonly int[] _parent;
            readonly Vector2 _gate;
            public GateRoutes(NavGrid nav, Vector2 gate)
            {
                _nav = nav;
                _gate = gate;
                _parent = new int[nav.Width * nav.Height];
                if (!nav.IsWalkable(gate.x, gate.y)) return;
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
                    _parent[index] = previous + 1;
                    queue.Enqueue(index);
                }
            }

            int Index(Vector2 p)
            {
                var cell = _nav.Cell(p.x, p.y);
                return cell.Z * _nav.Width + cell.X;
            }

            public bool Reachable(Vector2 p) => _nav.IsWalkable(p.x, p.y) && _parent[Index(p)] != 0;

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
                    if (!_nav.LineOfSight(anchor.x, anchor.y, x, z))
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
