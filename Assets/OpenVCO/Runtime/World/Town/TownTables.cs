using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        bool _tablesDone;
        readonly struct TableFace
        {
            readonly Vector2 _a, _u, _v;
            readonly float _den;
            public readonly float Y;
            public TableFace(Vector3 a, Vector3 b, Vector3 c)
            {
                _a = XZ(a); _u = XZ(b) - _a; _v = XZ(c) - _a; Y = a.y;
                _den = Cross(_u, _v);
            }
            static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
            public bool Covers(Vector2 p)
            {
                if (Mathf.Abs(_den) < 1e-5f) return false;
                p -= _a;
                float u = Cross(p, _v) / _den, v = Cross(_u, p) / _den;
                return u >= -.001f && v >= -.001f && u + v <= 1.001f;
            }
        }

        // Old scenes have no table transforms. Probe the actual horizontal
        // polygons, including low dining tables. Require support under the rim
        // as well as the centre; an empty chair by the wall gets no floating plate.
        void FitFurniture()
        {
            var root = GameObject.Find("Scene " + _scene);
            if (!root || !_holder) return;
            _tablesDone = true;
            bool tavern = _place == "tavern";
            if (!tavern && !_seats.Exists(s => s.Kind == "bench")) return;
            var faces = new List<TableFace>();
            var props = new List<Vector3>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (!m || !m.isReadable) continue;
                var tx = mf.transform.localToWorldMatrix;
                var v = m.vertices;
                var ix = m.triangles;
                for (int i = 0; i < v.Length; i++) v[i] = tx.MultiplyPoint3x4(v[i]);
                if (tavern) props.AddRange(v);
                for (int j = 0; j + 2 < ix.Length; j += 3)
                {
                    Vector3 a = v[ix[j]], b = v[ix[j + 1]], c = v[ix[j + 2]];
                    if (Mathf.Abs(a.y - b.y) > .025f || Mathf.Abs(a.y - c.y) > .025f ||
                        Mathf.Abs(Vector3.Cross(b - a, c - a).y) < .022f) continue;
                    faces.Add(new TableFace(a, b, c));
                }
            }
            // The navigation mesh is often flat below decorative steps. Find
            // the front edge of the last riser so neither boot enters its face.
            foreach (var seat in _seats)
            {
                if (seat.Kind != "bench") continue;
                var forward = XZ(Quaternion.Euler(0, seat.Yaw, 0) * Vector3.forward);
                var centre = XZ(seat.Pos);
                float floor = GroundAt(seat.Stand, seat.Pos.y, true);
                foreach (var face in faces)
                {
                    if (face.Y < floor + .045f || face.Y > seat.Pos.y + .02f) continue;
                    for (float d = .65f; d >= .28f && d + .155f > seat.FootReach; d -= .025f)
                    {
                        if (!face.Covers(centre + forward * d)) continue;
                        seat.FootReach = d + .155f;
                        break;
                    }
                }
            }
            if (!tavern) return;

            bool Support(Vector2 point, float y)
            {
                foreach (var f in faces)
                    if (Mathf.Abs(f.Y - y) < .018f && f.Covers(point)) return true;
                return false;
            }
            var dishes = new List<Vector2>();
            // Keep some tables and spare places clear. Stable choices keep
            // the room consistent on re-entry and cap the number of draws.
            var menu = new System.Random(_scene);
            int capacity = Mathf.Min(_seats.Count, Mathf.Max(18, _seats.Count / 3));
            int remaining = _seats.Count;
            foreach (var s in _seats)
            {
                if (menu.Next(remaining--) >= capacity - dishes.Count) continue;
                var forward = XZ(Quaternion.Euler(0, s.Yaw, 0) * Vector3.forward);
                bool floor = s.Kind == "floor";
                float ground = GroundAt(s.Stand, s.Pos.y, true);
                for (float d = .52f; d <= .94f && !s.Plate; d += .07f)
                {
                    var p = XZ(s.Pos) + forward * d;
                    if (dishes.Exists(other => (other - p).sqrMagnitude < .16f)) continue;
                    foreach (var f in faces)
                    {
                        float rise = f.Y - ground;
                        if (rise < (floor ? .28f : .62f) || rise > (floor ? .59f : 1.13f) ||
                            f.Y < s.Pos.y + .10f || !f.Covers(p)) continue;
                        bool supported = true;
                        for (int i = 0; i < 8; i++)
                            if (!Support(p + new Vector2(Mathf.Sin(i * .7854f), Mathf.Cos(i * .7854f)) * .164f, f.Y))
                            { supported = false; break; }
                        if (!supported) continue;
                        // Existing pottery and candlesticks can sit on otherwise
                        // usable flat surfaces. Test the volume over the plate.
                        foreach (var vertex in props)
                        {
                            float dy = vertex.y - f.Y;
                            if (dy > .02f && dy < .27f && (XZ(vertex) - p).sqrMagnitude < .034f)
                            {
                                supported = false;
                                break;
                            }
                        }
                        if (!supported) continue;
                        string meal = dishes.Count % 3 == 0 ? "Stew" : dishes.Count % 3 == 1 ? "Fruit" : "Supper";
                        s.Plate = TownProps.Make(meal, _holder);
                        s.Plate.transform.position = new Vector3(p.x, f.Y + .003f, p.y);
                        dishes.Add(p);
                        break;
                    }
                }
            }
        }
    }
}
