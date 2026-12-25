using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// The light of a room of our own, one colour for each corner of its triangles, in the form of the 0.70 scenes' baked light:
    /// the picture is multiplied by twice this colour (0.5 = as painted). So a room looks lit at the lowest settings too, and needs
    /// no light of the graphics card. The surroundings give "ambient"; every lamp adds light that fades out at its range and does
    /// not pass what stops the camera. Windows follow the time of day.
    /// </summary>
    public static class RoomLighting
    {
        /// <summary>How much a lamp of strength 1 adds close to it, in shares of the picture's own brightness.</summary>
        const float LampGain = 0.95f;
        /// <summary>Shadow of a wall is not tested this close to the lit surface (m): the wall itself lies there.</summary>
        const float Skin = 0.25f;

        public static Vector3 ColorOf(RoomLight l) => l.Color ?? (l.Kind == "window" ? new Vector3(0.92f, 0.96f, 1f) : l.Kind == "lamp" ? new Vector3(1f, 0.86f, 0.64f) : l.Kind == "fire" ? new Vector3(1f, 0.66f, 0.36f) : new Vector3(1f, 0.82f, 0.58f));

        /// <summary>0 at night .. 1 by day, gliding over the hours of dawn and dusk.</summary>
        public static float Daylight(float hour)
        {
            hour = ((hour % 24) + 24) % 24;
            float Glide(float from, float to) { float t = Math.Max(0, Math.Min(1, (hour - from) / (to - from))); return t * t * (3 - 2 * t); }
            return Glide(5, 8) * (1 - Glide(17, 20));
        }

        /// <summary>A lamp's colour and strength now; zero when it is out.</summary>
        public static Vector3 Now(RoomLight l, float hour, Func<string, string> state)
        {
            if (!l.When.Holds(state)) return Vector3.Zero;
            var c = ColorOf(l) * l.Strength;
            if (l.Kind != "window") return c;
            float day = Daylight(hour);
            return c * day + new Vector3(0.10f, 0.13f, 0.20f) * l.Strength * (1 - day);
        }

        /// <summary>The colours (0..1) of every part's corners.</summary>
        public static Vector3[][] Bake(RoomModel room, float hour, Func<string, string> state)
        {
            Vector3 ambient; (ambient, hour) = room.File.LookNow(state, hour);
            var sky = room.File.Sky ? SkyLight(hour) : Vector3.Zero;
            var lamps = Lamps(room, hour, state);
            float day = Daylight(hour);
            var result = new Vector3[room.Parts.Count][];
            Parallel.For(0, room.Parts.Count, i =>
            {
                var part = room.Parts[i];
                var c = new Vector3[part.Pos.Count];
                var tint = new Vector3[c.Length]; var glow = new float[c.Length]; var both = new bool[c.Length];
                foreach (var s in part.Surfaces) foreach (int v in s.Index) { tint[v] = s.Tint; glow[v] = s.Daylight ? s.Glow * (0.15f + 0.85f * day) : s.Glow; both[v] = s.TwoSided; }
                for (int v = 0; v < c.Length; v++)
                {
                    var light = At(ambient, lamps, part.Pos[v], part.Nrm[v], both[v]) + sky * Open(room, part.Pos[v], part.Nrm[v]);
                    light = Vector3.Lerp(light, new Vector3(1.5f), glow[v]);
                    c[v] = Vector3.Min(Soft(light) * tint[v] * 0.5f, Vector3.One);
                }
                result[i] = c;
            });
            return result;
        }

        /// <summary>The light people get in this room, as a share of a noon street's: the mean over the ground, at breast height.</summary>
        public static Vector3 People(RoomModel room, float hour, Func<string, string> state)
        {
            Vector3 ambient; (ambient, hour) = room.File.LookNow(state, hour);
            var sky = room.File.Sky ? SkyLight(hour) : Vector3.Zero;
            var lamps = Lamps(room, hour, state);
            Vector3 sum = Vector3.Zero; float area = 0;
            var (x0, z0, side) = RoomPlan.Area(room.Room);
            for (float x = x0 + 0.5f; x < x0 + side; x += 1.5f)
                for (float z = z0 + 0.5f; z < z0 + side; z += 1.5f)
                    if (room.Room.HeightAt(x, z) is float y) { var p = new Vector3(x, y + 1.3f, z); sum += At(ambient, lamps, p, Vector3.Zero, true) + sky * Open(room, p, Vector3.Zero); area++; }
            var mean = area > 0 ? sum / area : Vector3.One;
            return Vector3.Min(Vector3.Max(mean, new Vector3(0.3f)), new Vector3(1.15f));
        }

        /// <summary>What the open sky gives by the hour, in shares of the picture's own brightness.</summary>
        static Vector3 SkyLight(float hour) => Vector3.Lerp(new Vector3(0.10f, 0.13f, 0.20f), new Vector3(0.62f, 0.61f, 0.57f), Daylight(hour));

        static readonly Vector3[] Up = { Vector3.UnitY, Tilted(1, 0), Tilted(-1, 0), Tilted(0, 1), Tilted(0, -1) };
        static Vector3 Tilted(float x, float z) => Vector3.Normalize(new Vector3(x, 1.2f, z));

        /// <summary>How much of the sky a point sees, 0 .. 1: straight up and four ways aslant, past what stops the camera.</summary>
        static float Open(RoomModel room, Vector3 p, Vector3 n)
        {
            if (!room.File.Sky) return 0;
            float seen = 0, of = 0;
            foreach (var up in Up)
            {
                float share = n == Vector3.Zero ? 1 : Math.Max(0, 0.35f + 0.65f * Vector3.Dot(n, up));
                of += 1;
                if (share > 0 && !Blocked(room.Camera, p + n * 0.05f, up, float.MaxValue)) seen += share;
            }
            return seen / of;
        }

        /// <summary>Whether the sky is seen straight up from anywhere one can walk.</summary>
        public static bool AnyOpen(List<(Vector3 A, Vector3 B, Vector3 C)> camera, RoomFile room) =>
            room.Walk.Any(t => { var m = (t.A + t.B + t.C) / 3; return new[] { m, (t.A + m) / 2, (t.B + m) / 2, (t.C + m) / 2 }.Any(p => !Blocked(camera, p + Vector3.UnitY, Vector3.UnitY, float.MaxValue)); });

        sealed class Lamp { public Vector3 At, Color; public float Range; public List<(Vector3 A, Vector3 B, Vector3 C)> Walls; }

        static List<Lamp> Lamps(RoomModel room, float hour, Func<string, string> state)
        {
            var list = new List<Lamp>();
            foreach (var l in room.File.Lights)
            {
                var c = Now(l, hour, state);
                if (c == Vector3.Zero) continue;
                // only the walls within its reach can stand in its way
                var near = room.Camera.Where(t =>
                {
                    var lo = Vector3.Min(t.A, Vector3.Min(t.B, t.C)); var hi = Vector3.Max(t.A, Vector3.Max(t.B, t.C));
                    return Vector3.DistanceSquared(Vector3.Max(lo, Vector3.Min(hi, l.At)), l.At) < l.Range * l.Range;
                }).ToList();
                list.Add(new Lamp { At = l.At, Color = c, Range = l.Range, Walls = near });
            }
            return list;
        }

        /// <summary>Above the picture's own brightness it grows ever slower, up to twice.</summary>
        static Vector3 Soft(Vector3 v)
        {
            float S(float x) => x <= 1 ? x : 1 + (x - 1) / (1 + (x - 1));
            return new Vector3(S(v.X), S(v.Y), S(v.Z));
        }

        /// <param name="n">Normal; zero = lit from all sides (a person).</param>
        static Vector3 At(Vector3 ambient, List<Lamp> lamps, Vector3 p, Vector3 n, bool bothSides)
        {
            // a little shape where no lamp reaches: ceilings darker than floors
            var sum = ambient * (n == Vector3.Zero ? 1f : 0.93f + 0.07f * n.Y);
            foreach (var l in lamps)
            {
                var to = l.At - p;
                float d = to.Length();
                if (d >= l.Range) continue;
                float share = d / l.Range, fade = 1 - share * share;
                fade *= fade;
                float facing = 0.7f;
                if (n != Vector3.Zero && d > 0.01f)
                {
                    float dot = Vector3.Dot(n, to / d);
                    facing = Math.Max(0, 0.25f + 0.75f * (bothSides ? Math.Max(dot, -0.6f * dot) : dot));
                }
                if (facing <= 0 || Hidden(l, p, to, d)) continue;
                sum += l.Color * (LampGain * fade * facing);
            }
            return sum;
        }

        static bool Hidden(Lamp l, Vector3 p, Vector3 to, float d)
        {
            if (d <= Skin * 1.5f) return false;
            return Blocked(l.Walls, p, to / d, d - 0.02f);
        }

        static bool Blocked(List<(Vector3 A, Vector3 B, Vector3 C)> walls, Vector3 p, Vector3 dir, float far)
        {
            foreach (var (a, b, c) in walls)
            {
                // Moeller-Trumbore, from the surface to the lamp
                var ab = b - a; var ac = c - a;
                var h = Vector3.Cross(dir, ac);
                float det = Vector3.Dot(ab, h);
                if (Math.Abs(det) < 1e-7f) continue;
                var s = p - a;
                float u = Vector3.Dot(s, h) / det;
                if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(s, ab);
                float v = Vector3.Dot(dir, q) / det;
                if (v < 0 || u + v > 1) continue;
                float t = Vector3.Dot(ac, q) / det;
                if (t > Skin && t < far) return true;
            }
            return false;
        }
    }

    /// <summary>The room from above for the minimap: a drawn plan, floor on dark ground, furniture and walls in ink.</summary>
    public static class RoomPlan
    {
        public const int Size = 512;

        /// <summary>The square the plan shows: smallest x and z, and its side.</summary>
        public static (float X, float Z, float Side) Area(RoomFile room)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var (a, b, c) in room.Walk)
                foreach (var v in new[] { a, b, c }) { x0 = Math.Min(x0, v.X); x1 = Math.Max(x1, v.X); z0 = Math.Min(z0, v.Z); z1 = Math.Max(z1, v.Z); }
            float side = Math.Max(x1 - x0, z1 - z0) + 4;
            return ((x0 + x1 - side) / 2, (z0 + z1 - side) / 2, side);
        }

        /// <summary>RGBA, rows top to bottom, turned as 0.70 turns its maps: the smallest z at the top, x growing to the left.</summary>
        public static byte[] Draw(RoomFile room)
        {
            var (x0, z0, side) = Area(room);
            var blocks = room.Blocks.Where(b => b.When.Holds(room.Start)).ToList();
            var height = new float?[Size * Size];
            Parallel.For(0, Size, row =>
            {
                float z = z0 + (row + 0.5f) / Size * side;
                for (int i = 0; i < Size; i++) height[row * Size + i] = room.HeightAt(x0 + side - (i + 0.5f) / Size * side, z);
            });
            var known = height.Where(h => h != null).Select(h => h.Value).ToList();
            float low = known.Count > 0 ? known.Min() : 0, span = Math.Max(1f, known.Count > 0 ? known.Max() - low : 1);
            int line = Math.Max(1, (int)(0.12f / side * Size));
            var rgba = new byte[Size * Size * 4];
            Parallel.For(0, Size, row =>
            {
                float z = z0 + (row + 0.5f) / Size * side;
                for (int i = 0; i < Size; i++)
                {
                    int at = row * Size + i;
                    float x = x0 + side - (i + 0.5f) / Size * side;
                    var c = new Vector3(30, 26, 22);
                    if (height[at] is float h)
                    {
                        c = Vector3.Lerp(new Vector3(186, 163, 118), new Vector3(222, 204, 164), (h - low) / span);
                        if (room.InWall(x, z, h, 0)) c = new Vector3(66, 48, 32);
                        else foreach (var b in blocks) { float d = b.Bottom - h < 1.9f && b.Top - h > 0.35f ? b.Distance(x, z) : 1; if (d <= 0) { c = new Vector3(128, 98, 64); break; } if (d < 0.07f) c = new Vector3(66, 48, 32); }
                    }
                    else
                        for (int k = 0; k < 8; k++)
                        {
                            int r = row + new[] { 0, 0, 1, -1, 1, 1, -1, -1 }[k] * line, q = i + new[] { 1, -1, 0, 0, 1, -1, 1, -1 }[k] * line;
                            if (r >= 0 && r < Size && q >= 0 && q < Size && height[r * Size + q] != null) { c = new Vector3(92, 70, 46); break; }
                        }
                    rgba[at * 4] = (byte)c.X; rgba[at * 4 + 1] = (byte)c.Y; rgba[at * 4 + 2] = (byte)c.Z; rgba[at * 4 + 3] = 255;
                }
            });
            return rgba;
        }
    }
}
