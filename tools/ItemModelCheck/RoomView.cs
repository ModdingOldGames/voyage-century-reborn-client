using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using OpenVCO.Formats;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Textures;
using OpenVCO.ItemModels;
using OpenVCO.Rooms;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>"room --view": pictures of a room drawn by the processor from the game's own room loader: the same parts, pictures and
    /// light, without Unity and without a graphics card. For judging place, scale and light; the game adds people, coronas and shadows.
    /// The pictures may show 0.70 furniture and textures: they are for looking at on this machine, never for delivery.</summary>
    static class RoomView
    {
        static int W = 960, H = 540;

        /// <summary>cameras: "x z yaw pitch distance" divided by semicolons, for pictures of 1920 x 1080 from the player's camera, looking at
        /// 1.6 m above that spot, instead of the usual ones.</summary>
        public static int Run(string folder, string outDir, string client, string items, string cameras = null)
        {
            if (cameras != null) (W, H) = (1920, 1080);
            var game = client == null ? null : new ResourceLocator(Path.Combine(client, "resource"));
            var infos = items == null ? new List<ItemModelInfo>() : ItemModelInfo.Scan(items);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var room = RoomModel.Load(folder, game, id => infos.Find(i => i.Id == id) is ItemModelInfo info ? ItemModel.Load(info) : null);
            double load = clock.Elapsed.TotalMilliseconds; clock.Restart();
            var values = room.File.States.ToDictionary(s => s.Name, s => s.Values[0]);
            string State(string s) => values.TryGetValue(s, out var v) ? v : null;
            if (room.File.IsCamp)
            {
                // the ground it stands on, plain
                var patch = new RoomPart { Id = "ground" };
                var face = new RoomSurface { Texture = "\nground", TwoSided = true };
                foreach (var t in room.Walk)
                {
                    var n = Vector3.Normalize(Vector3.Cross(t.B - t.A, t.C - t.A)); if (n.Y < 0) n = -n;
                    foreach (var c in new[] { t.A, t.B, t.C }) { face.Index.Add(patch.Pos.Count); patch.Pos.Add(c); patch.Nrm.Add(n); patch.Uv.Add(new Vector2(c.X, c.Z)); }
                }
                patch.Surfaces.Add(face);
                RoomModel.Subdivide(patch);
                room.Parts.Add(patch);
            }
            Vector3[][] Bake(float hour) => room.File.IsCamp ? Outdoors(room, hour, State) : RoomLighting.Bake(room, hour, State);
            var light = Bake(12);
            Console.WriteLine($"  view  {room.Parts.Count} parts, {room.Parts.Sum(p => p.Triangles)} triangles and {room.Parts.Sum(p => p.Pos.Count)} corners after cutting, read in {load:0} ms, light in {clock.Elapsed.TotalMilliseconds:0} ms" + (room.File.IsCamp ? "" : $", people {RoomLighting.People(room, 12, State):0.00} by day, {RoomLighting.People(room, 0, State):0.00} by night"));
            foreach (string n in room.Notes) Console.WriteLine("  WARN  " + n);
            Directory.CreateDirectory(outDir);
            void Save(string name, byte[] rgba, int w, int h) => File.WriteAllBytes(Path.Combine(outDir, name + ".png"), PngWriter.Encode(w, h, rgba));
            if (!room.File.IsCamp) Save("plan", RoomPlan.Draw(room.Room), RoomPlan.Size, RoomPlan.Size);
            var textures = new Dictionary<string, PngImage>();
            textures["\nground"] = PngImage.FromRgba(new byte[] { 120, 108, 84, 255, 112, 100, 78, 255, 112, 100, 78, 255, 120, 108, 84, 255 }, 2, 2);
            foreach (string t in room.Parts.SelectMany(p => p.Surfaces).Select(s => s.Texture).Where(t => t != null && !textures.ContainsKey(t)).Distinct().ToList())
            {
                if (room.Images.TryGetValue(t, out var img)) { if (img.Blocks != null) img = img.Unpacked(); textures[t] = img; }
                else { var tx = TxTexture.Load(t); textures[t] = PngImage.FromRgba(tx.DecodeRgba32(), tx.Width, tx.Height); }
            }
            var views = new List<(string Name, Vector3 Eye, Vector3 To)>();
            void Stand(string name, float back)
            {
                var p = room.File.Places.Find(x => x.Name == name);
                if (p == null) return;
                double a = p.Facing * Math.PI / 180;
                var ahead = new Vector3((float)Math.Sin(a), 0, (float)Math.Cos(a));
                var at = new Vector3(p.X, p.Y + 1.6f, p.Z);
                views.Add((name, at - ahead * back + new Vector3(0, back * 0.45f, 0), at + ahead * 3 - new Vector3(0, 0.4f, 0)));
            }
            Stand("entrance", 2); Stand("keeper", 0); Stand("exit", 0);
            foreach (var p in room.File.Places.Where(p => p.Name.StartsWith("story_"))) Stand(p.Name, 1.5f);
            var lo = room.Walk.Select(t => t.A).Aggregate(Vector3.Min); var hi = room.Walk.Select(t => t.B).Concat(room.Walk.Select(t => t.C)).Aggregate(Vector3.Max);
            if (room.File.IsCamp)
            {
                var f = room.File;
                var mid = new Vector3(f.MapX, RoomFile.HeightOn(room.Walk, f.MapX, f.MapZ) ?? 0, f.MapZ);
                views.Clear();
                views.Add(("entrance", mid + new Vector3(0, 2.2f, -f.Radius - 3), mid + new Vector3(0, 1, 0)));
                views.Add(("east", mid + new Vector3(f.Radius + 3, 2.2f, 0), mid + new Vector3(0, 1, 0)));
                views.Add(("above", mid + new Vector3(0, f.Radius * 1.7f, -f.Radius * 1.2f), mid));
            }
            else views.Add(("above", new Vector3((lo.X + hi.X) / 2, hi.Y + Math.Max(hi.X - lo.X, hi.Z - lo.Z) * 0.9f, lo.Z - 4), (lo + hi) / 2));
            if (cameras != null)
            {
                views.Clear();
                foreach (string c in cameras.Split(';'))
                {
                    var n = c.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray();
                    double yaw = n[2] * Math.PI / 180, pitch = n[3] * Math.PI / 180;
                    var at = new Vector3(n[0], (RoomFile.HeightOn(room.Walk, n[0], n[1]) ?? 0) + 1.6f, n[1]);
                    var ahead = new Vector3((float)(Math.Sin(yaw) * Math.Cos(pitch)), -(float)Math.Sin(pitch), (float)(Math.Cos(yaw) * Math.Cos(pitch)));
                    views.Add(("camera" + (views.Count + 1), at - ahead * n[4], at));
                }
                foreach (var v in views) Save(v.Name, Picture(room, light, textures, State, v.Eye, v.To), W, H);
                Console.WriteLine($"        {views.Count} pictures in {outDir}: for looking at here only, never for delivery");
                return 0;
            }
            int count = 1;
            void Shoot(string suffix, Vector3[][] colours, IEnumerable<(string Name, Vector3 Eye, Vector3 To)> which)
            {
                foreach (var v in which) { Save(v.Name + suffix, Picture(room, colours, textures, State, v.Eye, v.To), W, H); count++; }
            }
            Shoot("", light, views);
            Shoot("_night", Bake(0), views.Take(1));
            // every other value of every state, from the entrance and from above
            foreach (var s in room.File.States)
                foreach (string v in s.Values.Skip(1))
                {
                    values[s.Name] = v;
                    Shoot($"_{s.Name}_{v}", Bake(12), views.Where(x => x.Name == "entrance" || x.Name == "above"));
                    values[s.Name] = s.Values[0];
                }
            Console.WriteLine($"        {count} pictures in {outDir}: for looking at here only, never for delivery");
            return 0;
        }

        /// <summary>Plain daylight, or night with the camp's own lights. The game takes the light of the map's own ground instead.</summary>
        static Vector3[][] Outdoors(RoomModel room, float hour, Func<string, string> state)
        {
            float day = RoomLighting.Daylight(hour);
            var sun = Vector3.Normalize(new Vector3(0.5f, 1, -0.4f));
            return room.Parts.Select(p => p.Pos.Select((at, i) =>
            {
                var c = Vector3.Lerp(new Vector3(0.05f, 0.06f, 0.10f), new Vector3(0.30f) + new Vector3(0.22f) * Math.Max(0, Vector3.Dot(p.Nrm[i], sun)), day);
                foreach (var l in room.File.Lights)
                {
                    var to = l.At - at; float d = to.Length();
                    if (d >= l.Range) continue;
                    float fall = 1 - d / l.Range;
                    c += RoomLighting.Now(l, hour, state) * (0.5f * fall * fall * (0.4f + 0.6f * Math.Max(0, Vector3.Dot(p.Nrm[i], to / Math.Max(d, 0.01f)))) * (1 - day));
                }
                return c;
            }).ToArray()).ToArray();
        }

        static byte[] Picture(RoomModel room, Vector3[][] light, Dictionary<string, PngImage> textures, Func<string, string> state, Vector3 eye, Vector3 to)
        {
            var rgba = new byte[W * H * 4];
            var depth = new float[W * H];
            for (int i = 0; i < W * H; i++) { rgba[i * 4] = 20; rgba[i * 4 + 1] = 22; rgba[i * 4 + 2] = 28; rgba[i * 4 + 3] = 255; }
            // left-handed, as Unity: x right, y up, z ahead
            var f = Vector3.Normalize(to - eye); var r = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, f)); var u = Vector3.Cross(f, r);
            float zoom = H / 2f / (float)Math.Tan(30 * Math.PI / 180);
            for (int p = 0; p < room.Parts.Count; p++)
            {
                var part = room.Parts[p];
                if (!part.When.Holds(state)) continue;
                var cam = part.Pos.Select(v => new Vector3(Vector3.Dot(v - eye, r), Vector3.Dot(v - eye, u), Vector3.Dot(v - eye, f))).ToArray();
                foreach (var s in part.Surfaces)
                {
                    var tex = s.Texture != null && textures.TryGetValue(s.Texture, out var t) ? t : PngImage.FromRgba(new byte[] { 255, 0, 255, 255 }, 1, 1);
                    for (int i = 0; i + 2 < s.Index.Count; i += 3)
                    {
                        // cut off what is behind the eye
                        var poly = new List<(Vector3 P, Vector2 Uv, Vector3 C)>();
                        for (int k = 0; k < 3; k++)
                        {
                            int a = s.Index[i + k], b = s.Index[i + (k + 1) % 3];
                            var (pa, pb) = (cam[a], cam[b]);
                            const float Near = 0.1f;
                            if (pa.Z >= Near) poly.Add((pa, part.Uv[a], light[p][a]));
                            if (pa.Z >= Near != pb.Z >= Near) { float q = (Near - pa.Z) / (pb.Z - pa.Z); poly.Add((Vector3.Lerp(pa, pb, q), Vector2.Lerp(part.Uv[a], part.Uv[b], q), Vector3.Lerp(light[p][a], light[p][b], q))); }
                        }
                        for (int k = 2; k < poly.Count; k++) Fill(rgba, depth, zoom, poly[0], poly[k - 1], poly[k], tex, s.Cutout, s.TwoSided);
                    }
                }
            }
            return rgba;
        }

        static void Fill(byte[] rgba, float[] depth, float zoom, (Vector3 P, Vector2 Uv, Vector3 C) a, (Vector3 P, Vector2 Uv, Vector3 C) b, (Vector3 P, Vector2 Uv, Vector3 C) c, PngImage tex, bool cutout, bool twoSided)
        {
            Vector2 S(Vector3 v) => new Vector2(W / 2f + v.X / v.Z * zoom, H / 2f - v.Y / v.Z * zoom);
            var (pa, pb, pc) = (S(a.P), S(b.P), S(c.P));
            float area = (pb.X - pa.X) * (pc.Y - pa.Y) - (pb.Y - pa.Y) * (pc.X - pa.X);
            // y grows downwards here: the front (clockwise to the eye) has a positive area
            if (Math.Abs(area) < 1e-6f || (!twoSided && area < 0)) return;
            int x0 = Math.Max(0, (int)Math.Min(pa.X, Math.Min(pb.X, pc.X))), x1 = Math.Min(W - 1, (int)Math.Max(pa.X, Math.Max(pb.X, pc.X)) + 1);
            int y0 = Math.Max(0, (int)Math.Min(pa.Y, Math.Min(pb.Y, pc.Y))), y1 = Math.Min(H - 1, (int)Math.Max(pa.Y, Math.Max(pb.Y, pc.Y)) + 1);
            // where a point of the screen lies on the picture
            Vector2 On(float px, float py)
            {
                float wa = ((pb.X - px) * (pc.Y - py) - (pb.Y - py) * (pc.X - px)) / area, wb = ((pc.X - px) * (pa.Y - py) - (pc.Y - py) * (pa.X - px)) / area, wc = 1 - wa - wb;
                float za = wa / a.P.Z, zb = wb / b.P.Z, zc = wc / c.P.Z;
                return (a.Uv * za + b.Uv * zb + c.Uv * zc) / (za + zb + zc);
            }
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wa = ((pb.X - px) * (pc.Y - py) - (pb.Y - py) * (pc.X - px)) / area, wb = ((pc.X - px) * (pa.Y - py) - (pc.Y - py) * (pa.X - px)) / area, wc = 1 - wa - wb;
                    if (wa < 0 || wb < 0 || wc < 0) continue;
                    float za = wa / a.P.Z, zb = wb / b.P.Z, zc = wc / c.P.Z, inv = za + zb + zc;
                    int at = y * W + x;
                    if (inv <= depth[at]) continue;
                    var uv = (a.Uv * za + b.Uv * zb + c.Uv * zc) / inv;
                    var t = Sample(tex, uv, On(px + 1, py) - uv, On(px, py + 1) - uv);
                    if (cutout && t.W < 128) continue;
                    var col = (a.C * za + b.C * zb + c.C * zc) / inv * 2;
                    depth[at] = inv;
                    rgba[at * 4] = (byte)Math.Min(255, t.X * col.X); rgba[at * 4 + 1] = (byte)Math.Min(255, t.Y * col.Y); rgba[at * 4 + 2] = (byte)Math.Min(255, t.Z * col.Z);
                }
        }

        /// <summary>As the graphics card reads it: trilinear, up to eight steps along the longer side of the pixel's footprint.</summary>
        static Vector4 Sample(PngImage tex, Vector2 uv, Vector2 dx, Vector2 dy)
        {
            var size = new Vector2(tex.Width, tex.Height);
            float lx = (dx * size).Length(), ly = (dy * size).Length();
            var (axis, most, least) = lx > ly ? (dx, lx, ly) : (dy, ly, lx);
            int steps = Math.Clamp((int)Math.Ceiling(most / Math.Max(least, 1f)), 1, 8);
            float level = Math.Clamp((float)Math.Log2(Math.Max(most / steps, 1f)), 0, tex.Levels.Count - 1);
            int l0 = (int)level, l1 = Math.Min(l0 + 1, tex.Levels.Count - 1);
            var sum = Vector4.Zero;
            for (int i = 0; i < steps; i++)
            {
                var at = uv + axis * ((i + 0.5f) / steps - 0.5f);
                sum += l1 == l0 || level - l0 < 0.01f ? Bilinear(tex, l0, at) : Vector4.Lerp(Bilinear(tex, l0, at), Bilinear(tex, l1, at), level - l0);
            }
            return sum / steps;
        }

        static Vector4 Bilinear(PngImage tex, int level, Vector2 uv)
        {
            int w = Math.Max(1, tex.Width >> level), h = Math.Max(1, tex.Height >> level);
            var d = tex.Levels[level];
            float x = (uv.X - (float)Math.Floor(uv.X)) * w - 0.5f, y = (1 - (uv.Y - (float)Math.Floor(uv.Y))) * h - 0.5f;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            Vector4 At(int px, int py) { int q = (((py % h) + h) % h * w + ((px % w) + w) % w) * 4; return new Vector4(d[q], d[q + 1], d[q + 2], d[q + 3]); }
            return Vector4.Lerp(Vector4.Lerp(At(x0, y0), At(x0 + 1, y0), fx), Vector4.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), fx), fy);
        }
    }
}
