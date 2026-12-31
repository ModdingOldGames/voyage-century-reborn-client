using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>A 0.70 head in the space of a hat worn on it (origin s_cap): the parts the client draws under one hat.</summary>
    sealed class HatHead
    {
        public const int HeadBone = 15;
        public int Face, Hair;
        public bool Female => Face % 2 == 0;
        public readonly List<(GmModel Model, Matrix4x4 ToHat, ActorPart Part)> Parts = new List<(GmModel, Matrix4x4, ActorPart)>();

        public static bool Stock(int face) => (face >= 3101001 && face <= 3101009) || (face >= 3102001 && face <= 3102006);

        /// <summary>The head as ActorFactory puts it together, or null when the install has no such face or hair.</summary>
        public static HatHead Load(ActorResolver resolver, int face, int hair)
        {
            var recipe = resolver.Resolve(face % 2 == 0 ? 3001002 : 3001001, n => n == "Face" ? face : n == "Hair" ? hair : 0);
            if (recipe == null) return null;
            var loaded = recipe.Parts.Select(p => (Part: p, Model: GmModel.Load(p.ModelPath))).ToList();
            GmLabel Label(string name) => loaded.SelectMany(l => l.Model.Labels).FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
            var cap = Label("s_cap");
            if (cap == null || !Matrix4x4.Invert(cap.Matrix, out var toHat)) return null;
            var head = new HatHead { Face = face, Hair = hair };
            var source = "/" + face + ".ini";
            GmModel neck = null;
            foreach (var (part, gm) in loaded)
            {
                if (!part.Visible || !("/" + part.Source.Replace('\\', '/')).EndsWith(source, StringComparison.OrdinalIgnoreCase)) continue;
                var to = toHat;
                if (part.Kind == ActorPartKind.Rigid)
                {
                    var mount = Label(part.Point);
                    var m = mount?.Matrix ?? Matrix4x4.Identity;
                    if (m.IsIdentity && neck != null && Mirrored(neck, gm)) m = Matrix4x4.CreateScale(-1, 1, 1);
                    to = m * toHat;
                }
                else neck ??= gm;
                head.Parts.Add((gm, to, part));
            }
            return head.Parts.Count == 0 ? null : head;
        }

        /// <summary>ActorFactory.HeadFitsBetterMirrored.</summary>
        static bool Mirrored(GmModel neck, GmModel head)
        {
            int gain = 0;
            var to = head.Buffers.SelectMany(b => b.Positions).ToList();
            foreach (var p in neck.Buffers.SelectMany(b => b.Positions).Distinct())
            {
                var r = new Vector3(-p.X, p.Y, p.Z);
                bool direct = to.Any(q => Vector3.DistanceSquared(p, q) <= 1e-6f), flipped = to.Any(q => Vector3.DistanceSquared(r, q) <= 1e-6f);
                if (direct != flipped) gain += flipped ? 1 : -1;
            }
            return gain > 0;
        }

        public HatHead Tucked(HairTuck tuck)
        {
            var h = new HatHead { Face = Face, Hair = Hair };
            float brows = HairTuck.Brows(Points());
            foreach (var (gm, to, part) in Parts) h.Parts.Add((tuck.Apply(gm, to, HeadBone, brows), to, part));
            return h;
        }

        public IEnumerable<Vector3> Points() => Parts.SelectMany(p => p.Model.Buffers.SelectMany(b => b.Positions).Select(v => Vector3.Transform(v, p.ToHat)));

        /// <summary>Points spread over the surface, about 3 mm apart, each with the area it stands for (cm2).</summary>
        public IEnumerable<(Vector3 P, float Area)> Surface()
        {
            foreach (var (gm, to, _) in Parts)
                foreach (var o in gm.Objects)
                {
                    var p = gm.Buffers[o.BufferIndex].Positions;
                    foreach (var (i, j, k) in gm.ObjectTriangles(o))
                    {
                        Vector3 a = Vector3.Transform(p[i], to), b = Vector3.Transform(p[j], to), c = Vector3.Transform(p[k], to);
                        float area = Vector3.Cross(b - a, c - a).Length() / 2 * 1e4f;
                        float edge = MathF.Max((b - a).Length(), MathF.Max((c - b).Length(), (a - c).Length()));
                        int n = Math.Max(1, Math.Min(40, (int)MathF.Ceiling(edge / 0.003f)));
                        for (int u = 0; u < n; u++)
                            for (int v = 0; v < n - u; v++)
                            {
                                float s = (u + 1f / 3) / n, t = (v + 1f / 3) / n;
                                yield return (a + (b - a) * s + (c - a) * t, area * 2 / (n * (n + 1f)));
                            }
                    }
                }
        }
    }
}

namespace OpenVCO.ItemModelCheck
{
    /// <summary>"hats": every hat on every head.</summary>
    static class Hats
    {
        /// <summary>The faces of the 0.70 install: 3101001-3101030 and 3102001-3102006, odd ones male, even ones female.</summary>
        public static readonly int[] Faces = Enumerable.Range(3101001, 30).Concat(Enumerable.Range(3102001, 6)).ToArray();
        /// <summary>Less than this is a few strands where the crown meets the brim: looked for in pictures and not found.</summary>
        public static bool Seen((float Area, float Depth) r) => r.Area > 5f || (r.Area > 0.3f && r.Depth > 0.012f);

        /// <summary>The heads the client draws under this hat: the creation faces in the cut ActorFactory.HatCut picks, the others
        /// in each of their hair styles.</summary>
        public static IEnumerable<HatHead> HeadsUnder(ActorResolver resolver, Dictionary<(int, int), HatHead> cache, bool wraps, string sex, bool hides = false)
        {
            foreach (int face in Faces)
            {
                bool female = face % 2 == 0;
                if ((sex == "male" && female) || (sex == "female" && !female)) continue;
                foreach (int hair in HatHead.Stock(face) ? new[] { wraps && !female && !hides ? 2 : 1 } : new[] { 0, 1, 2 }.Where(h => HairTuck.HeadUnder(face, h, hides) == h))
                {
                    if (!cache.TryGetValue((face, hair), out var head)) cache[(face, hair)] = head = HatHead.Load(resolver, face, hair);
                    if (head != null) yield return head;
                }
            }
        }

        /// <summary>Hair outside the crown's wall above the band: area (cm2) and how far (m). Below the band hair may lie on a
        /// drooping brim, which is no fault.</summary>
        public static (float Area, float Depth) Through(HairTuck tuck, HatHead head)
        {
            float area = 0, depth = 0;
            foreach (var (p, a) in head.Surface())
            {
                if (tuck.Hides)
                {
                    // under a closed hood whatever shows is wrong, below it too
                    // the chin rests on the edge of the face opening (a few mm before it on some women): skin, no hair hangs there
                    if (MathF.Abs(p.X) < 0.03f && p.Z > 0.06f && p.Y < -0.05f) continue;
                    if (tuck.LeftOut(p, p, p)) { float far = tuck.Outside(p); area += a; depth = MathF.Max(depth, float.IsNegativeInfinity(far) || p.Y < tuck.Band ? 0.013f : far); }
                    continue;
                }
                if (p.Y < tuck.Band + 0.004f) continue;
                float d = tuck.Outside(p);
                if (d < 0.001f) continue;
                area += a; depth = MathF.Max(depth, d);
            }
            return (area, depth);
        }

        /// <summary>Under a closed hood: looks at the neck from all sides, level and from below, and counts the looks (of 576) that met the
        /// hood or the head before the hair was left out and go through the figure now.</summary>
        public static int Holes(ItemModel m, HatHead before, HatHead after)
        {
            static List<(Vector3, Vector3, Vector3, Vector3)> Sided(GmModel gm, Matrix4x4 to) => gm.Objects.SelectMany(o => { var b = gm.Buffers[o.BufferIndex]; var p = b.Positions; var n = b.Normals; return gm.ObjectTriangles(o).Select(t => (Vector3.Transform(p[t.Item1], to), Vector3.Transform(p[t.Item2], to), Vector3.Transform(p[t.Item3], to), Vector3.TransformNormal(n[t.Item1] + n[t.Item2] + n[t.Item3], to))); }).ToList();
            // the first surface a look meets: 1 from outside, -1 its inside, 0 none
            static int Side(List<(Vector3, Vector3, Vector3, Vector3)> tris, Vector3 from, Vector3 dir)
            {
                float best = float.MaxValue; int side = 0;
                foreach (var (a, b, c, n) in tris)
                {
                    Vector3 ab = b - a, ac = c - a, h = Vector3.Cross(dir, ac);
                    float det = Vector3.Dot(ab, h);
                    if (MathF.Abs(det) < 1e-12f) continue;
                    var s = from - a;
                    float u = Vector3.Dot(s, h) / det;
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(s, ab);
                    float v = Vector3.Dot(dir, q) / det, t = Vector3.Dot(ac, q) / det;
                    if (v < 0 || u + v > 1 || t <= 0) continue;
                    int faces = Vector3.Dot(n, dir) < 0 ? 1 : -1;
                    // hair sheets lie twice, front and back, a millimetre apart: the side turned to the eye counts
                    if (t < best - 0.002f) { best = t; side = faces; } else if (t < best + 0.002f) { best = MathF.Min(best, t); side = Math.Max(side, faces); }
                }
                return side;
            }
            static List<(Vector3, Vector3, Vector3)> Tris(GmModel gm, Matrix4x4 to) => gm.Objects.SelectMany(o => { var p = gm.Buffers[o.BufferIndex].Positions; return gm.ObjectTriangles(o).Select(t => (Vector3.Transform(p[t.Item1], to), Vector3.Transform(p[t.Item2], to), Vector3.Transform(p[t.Item3], to))); }).ToList();
            var hood = Tris(m.Main, Matrix4x4.Identity);
            var had = before.Parts.SelectMany(p => Tris(p.Model, p.ToHat)).ToList();
            var has = after.Parts.SelectMany(p => Tris(p.Model, p.ToHat)).ToList();
            static bool Hits(List<(Vector3, Vector3, Vector3)> tris, Vector3 from, Vector3 dir)
            {
                foreach (var (a, b, c) in tris)
                {
                    Vector3 ab = b - a, ac = c - a, h = Vector3.Cross(dir, ac);
                    float det = Vector3.Dot(ab, h);
                    if (MathF.Abs(det) < 1e-12f) continue;
                    var s = from - a;
                    float u = Vector3.Dot(s, h) / det;
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(s, ab);
                    float v = Vector3.Dot(dir, q) / det;
                    if (v >= 0 && u + v <= 1 && Vector3.Dot(ac, q) / det > 0) return true;
                }
                return false;
            }
            int holes = 0;
            float neckEnd = after.Points().Min(p => p.Y);
            const float body = -0.15f, collar = 0.11f; // the clothes: nobody looks up through the chest
            foreach (float y in new[] { -0.05f, -0.08f, MathF.Max(-0.11f, neckEnd + 0.03f) })
                foreach (float up in new[] { 0f, -0.35f, -0.7f, -1.05f })
                    for (int i = 0; i < 48; i++)
                    {
                        double w = 2 * Math.PI * (i + 0.37) / 48;
                        var at = new Vector3(0, y, before.Female ? 0f : 0.02f);
                        var from = at + 0.6f * new Vector3((float)(Math.Sin(w) * Math.Cos(up)), (float)Math.Sin(up), (float)(Math.Cos(w) * Math.Cos(up)));
                        var dir = Vector3.Normalize(at - from);
                        if (dir.Y > 0) { var through = at - dir * ((y - body) / dir.Y); if (new Vector2(through.X, through.Z - at.Z).Length() < collar) continue; }
                        if (!Hits(hood, from, dir) && !Hits(has, from, dir) && Hits(had, from, dir)) holes++;
                    }
            // from behind and level, down to the collar of the clothes: whoever met hair or skin there must not look into the head now
            var sidedHad = before.Parts.SelectMany(p => Sided(p.Model, p.ToHat)).ToList();
            var sidedHas = after.Parts.SelectMany(p => Sided(p.Model, p.ToHat)).ToList();
            float clothes = before.Female ? -0.108f : -0.085f;
            for (float y = -0.05f; y >= clothes; y -= 0.006f)
                for (int i = -8; i <= 8; i++)
                {
                    double w = Math.PI + i * 0.13;
                    foreach (float x in new[] { -0.045f, -0.03f, -0.015f, 0f, 0.015f, 0.03f, 0.045f })
                    {
                        var dir = new Vector3(-(float)Math.Sin(w), 0, -(float)Math.Cos(w));
                        var from = new Vector3(x, y, before.Female ? -0.02f : 0f) - dir * 0.6f;
                        if (!Hits(hood, from, dir) && Side(sidedHad, from, dir) == 1 && Side(sidedHas, from, dir) != 1) holes++;
                    }
                }
            return holes;
        }

        public static List<(HatHead Head, (float Area, float Depth) Before, (float Area, float Depth) After)> Rows(ActorResolver resolver, Dictionary<(int, int), HatHead> cache, ItemModel m, string sex)
        {
            var tuck = m.Tuck ?? new HairTuck(m.Main);
            float low = m.Main.BoundsCenter.Y - m.Main.BoundsSize.Y / 2; // ActorFactory.HatWraps
            return HeadsUnder(resolver, cache, low < -0.045f, sex, tuck.Hides).AsParallel().AsOrdered().Select(head =>
            {
                var before = Through(tuck, head);
                if (!tuck.Hides) return (head, before, m.Tuck == null || before.Area == 0 ? before : Through(tuck, head.Tucked(tuck)));
                var under = head.Tucked(tuck);
                var after = Through(tuck, under);
                int holes = Holes(m, head, under);
                return (head, before, holes == 0 ? after : (after.Area + 100f * holes, after.Depth));
            }).ToList();
        }

        public static int Run(string folder, string client, bool all)
        {
            if (client == null) { Console.Error.WriteLine("hats needs the 0.70 install (--client <voyage>)"); return 2; }
            var one = ItemModelInfo.Read(Path.GetFullPath(folder));
            var hats = (one != null ? new List<ItemModelInfo> { one } : ItemModelInfo.Scan(folder)).Where(i => i.Kind == ItemModelKind.Hat).ToList();
            if (hats.Count == 0) { Console.Error.WriteLine("no hat in " + folder); return 2; }
            var resolver = new ActorResolver(new ResourceLocator(Path.Combine(client, "resource")));
            var cache = new Dictionary<(int, int), HatHead>();
            int bad = 0;
            foreach (var info in hats)
            {
                ItemModel m;
                try { m = ItemModel.Load(info); }
                catch (Exception e) { Console.WriteLine($"{Path.GetFileName(info.Folder)}: {e.Message}"); bad++; continue; }
                var tuck = m.Tuck ?? new HairTuck(m.Main);
                if (!tuck.Covers) { Console.WriteLine($"{Path.GetFileName(info.Folder)}: no closed crown, {(tuck.Hides ? "FAIL: hide_hair needs one" : "the hair stays as it is")}"); if (tuck.Hides) bad++; continue; }
                var rows = Rows(resolver, cache, m, info.Json["sex"].Text(""));
                var still = rows.Where(r => Seen(r.After)).ToList();
                bad += still.Count;
                Console.WriteLine($"{Path.GetFileName(info.Folder)}: band {tuck.Band:0.000} m, crown inside to {tuck.Top:0.000} m; {rows.Count} heads, hair outside the crown on {rows.Count(r => Seen(r.Before))} before {(tuck.Hides ? "leaving it out" : "tucking")} (up to {rows.Max(r => r.Before.Area):0} cm2), on {still.Count} after");
                foreach (var r in all ? rows : still)
                    Console.WriteLine($"  {(Seen(r.After) ? "FAIL" : "ok  ")} face {r.Head.Face} {(r.Head.Female ? "female" : "male  ")} head/{r.Head.Hair}: before {r.Before.Area,6:0.0} cm2, {r.Before.Depth * 100:0.0} cm out; after {r.After.Area:0.0} cm2, {r.After.Depth * 100:0.0} cm");
            }
            Console.WriteLine(bad == 0 ? "no hair comes through" : $"{bad} problem(s)");
            return bad > 0 ? 1 : 0;
        }
    }
}
