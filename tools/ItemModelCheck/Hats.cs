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
        public static IEnumerable<HatHead> HeadsUnder(ActorResolver resolver, Dictionary<(int, int), HatHead> cache, bool wraps, string sex)
        {
            foreach (int face in Faces)
            {
                bool female = face % 2 == 0;
                if ((sex == "male" && female) || (sex == "female" && !female)) continue;
                foreach (int hair in HatHead.Stock(face) ? new[] { wraps && !female ? 2 : 1 } : new[] { 0, 1, 2 })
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
                if (p.Y < tuck.Band + 0.004f) continue;
                float d = tuck.Outside(p);
                if (d < 0.001f) continue;
                area += a; depth = MathF.Max(depth, d);
            }
            return (area, depth);
        }

        public static List<(HatHead Head, (float Area, float Depth) Before, (float Area, float Depth) After)> Rows(ActorResolver resolver, Dictionary<(int, int), HatHead> cache, ItemModel m, string sex)
        {
            var tuck = m.Tuck ?? new HairTuck(m.Main);
            float low = m.Main.BoundsCenter.Y - m.Main.BoundsSize.Y / 2; // ActorFactory.HatWraps
            return HeadsUnder(resolver, cache, low < -0.045f, sex).AsParallel().AsOrdered().Select(head =>
            {
                var before = Through(tuck, head);
                return (head, before, m.Tuck == null || before.Area == 0 ? before : Through(tuck, head.Tucked(tuck)));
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
                if (!tuck.Covers) { Console.WriteLine($"{Path.GetFileName(info.Folder)}: no closed crown, the hair stays as it is"); continue; }
                var rows = Rows(resolver, cache, m, info.Json["sex"].Text(""));
                var still = rows.Where(r => Seen(r.After)).ToList();
                bad += still.Count;
                Console.WriteLine($"{Path.GetFileName(info.Folder)}: band {tuck.Band:0.000} m, crown inside to {tuck.Top:0.000} m; {rows.Count} heads, hair outside the crown on {rows.Count(r => Seen(r.Before))} before tucking (up to {rows.Max(r => r.Before.Area):0} cm2), on {still.Count} after");
                foreach (var r in all ? rows : still)
                    Console.WriteLine($"  {(Seen(r.After) ? "FAIL" : "ok  ")} face {r.Head.Face} {(r.Head.Female ? "female" : "male  ")} head/{r.Head.Hair}: before {r.Before.Area,6:0.0} cm2, {r.Before.Depth * 100:0.0} cm out; after {r.After.Area:0.0} cm2, {r.After.Depth * 100:0.0} cm");
            }
            Console.WriteLine(bad == 0 ? "no hair comes through" : $"{bad} problem(s)");
            return bad > 0 ? 1 : 0;
        }
    }
}
