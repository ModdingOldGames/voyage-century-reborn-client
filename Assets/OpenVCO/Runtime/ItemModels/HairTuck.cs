using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// Tucks the hair of a head into one of our hats (docs/item-models.md, "Hair under hats"). The 0.70 heads are one mesh of
    /// face, hair and beard, so hair is known by its place only: what lies on the far side of the hat's wall, seen from the
    /// middle of the head, would stick out and is drawn in to just inside the wall. Everything the wall does not cover stays
    /// where it is: face, ears, beard, the hair below the band, a tail below or behind the hat, the open front of a helmet.
    /// All in the hat's own space (origin s_cap, Y up); no Unity types, so tools/ItemModelCheck runs the same code.
    /// </summary>
    public sealed class HairTuck
    {
        /// <summary>How far inside the wall the hair ends up.</summary>
        public const float Margin = 0.004f;
        /// <summary>A wall further from the middle than this is a brim or a plume, not the crown.</summary>
        const float WallReach = 0.17f;
        const float ShortestEdge = 0.004f;
        /// <summary>How far above the brows the front of the head goes from staying as it is to being tucked in whole.</summary>
        const float Ease = 0.03f;
        const int Passes = 7, Around = 48;

        readonly Vector3[] _a, _ab, _ac;
        /// <summary>The flattest way down from the middle at the band to a point of the hat (height by distance): nothing below it is covered.</summary>
        readonly float _lowest;
        /// <summary>The triangles by their direction from the axis: every ray but those that look for the axis starts on it.</summary>
        readonly int[][] _sector;
        const int Sectors = 128;
        /// <summary>Middle of the crown, in x and z.</summary>
        public readonly float X, Z;
        /// <summary>The height where the crown's wall begins, and the inside of its top on the axis.</summary>
        public readonly float Band, Top;
        /// <summary>False: the hat has no closed wall (a ribbon, a hairpin), nothing is tucked.</summary>
        public readonly bool Covers;

        /// <summary>A closed hood ("hide_hair"): what the wall does not hold is left out, but for the neck.</summary>
        public readonly bool Hides;

        /// <param name="band">The .json's "band" (metres above s_cap), or null to find it in the mesh.</param>
        public HairTuck(GmModel hat, float? band = null, bool hides = false)
        {
            Hides = hides;
            var a = new List<Vector3>(); var ab = new List<Vector3>(); var ac = new List<Vector3>();
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var o in hat.Objects)
            {
                var p = hat.Buffers[o.BufferIndex].Positions;
                foreach (var (i, j, k) in hat.ObjectTriangles(o))
                {
                    a.Add(p[i]); ab.Add(p[j] - p[i]); ac.Add(p[k] - p[i]);
                    lo = Math.Min(lo, Math.Min(p[i].Y, Math.Min(p[j].Y, p[k].Y)));
                    hi = Math.Max(hi, Math.Max(p[i].Y, Math.Max(p[j].Y, p[k].Y)));
                }
            }
            _a = a.ToArray(); _ab = ab.ToArray(); _ac = ac.ToArray();
            if (_a.Length == 0) return;
            float x = 0, z = 0;
            for (int turn = 0; turn < 4; turn++)
            {
                // the middle of the wall, over the heights where it is closed or nearly so
                float sx = 0, sz = 0; int rings = 0;
                for (float y = lo + 0.0025f; y < hi; y += 0.005f)
                    if (Ring(x, y, z, out float mx, out float mz) >= Around * 9 / 10) { sx += mx; sz += mz; rings++; if (rings == 16) break; }
                if (rings == 0) return;
                x = sx / rings; z = sz / rings;
            }
            X = x; Z = z;
            _sector = Sort();
            float found = float.NaN;
            for (float y = lo + 0.0025f; y < hi && float.IsNaN(found); y += 0.005f)
                // a hood may be open before the face and the throat; its sides and back count
                if (Ring(x, y, z, out _, out _) >= (hides ? Around * 6 / 10 : Around * 9 / 10)) found = y;
            Band = band ?? found;
            if (float.IsNaN(Band)) return;
            float up = Hit(new Vector3(X, Band, Z), Vector3.UnitY);
            Top = float.IsInfinity(up) ? hi : Band + up;
            _lowest = 0;
            for (int i = 0; i < _a.Length; i++)
                foreach (var p in new[] { _a[i], _a[i] + _ab[i], _a[i] + _ac[i] })
                    if (p.Y < Band) _lowest = Math.Min(_lowest, (p.Y - Band) / (float)Math.Max(Flat(p), 0.02));
            Covers = true;
        }

        /// <summary>For meshes that are no GmModel (the character packs' hair): moves the points of a mesh in hat space that would
        /// stick out and marks them. The meshes are fine enough to go undivided. False when none moved.</summary>
        public bool Apply(Vector3[] points, bool[] moved, float brows)
        {
            if (!Covers) return false;
            if (Hides) brows = float.NegativeInfinity;
            int any = 0;
            System.Threading.Tasks.Parallel.For(0, points.Length, i =>
            {
                var p = points[i];
                if (p.LengthSquared() > 0.36f) return; // an arm of a mesh that is the whole figure
                var q = Tucked(p, brows);
                if (q == p) return;
                points[i] = q; moved[i] = true; System.Threading.Volatile.Write(ref any, 1);
            });
            return any != 0;
        }

        int[][] Sort()
        {
            var lists = new List<int>[Sectors];
            for (int s = 0; s < Sectors; s++) lists[s] = new List<int>();
            for (int i = 0; i < _a.Length; i++)
            {
                Vector3 a = _a[i], b = a + _ab[i], c = a + _ac[i];
                double wa = Math.Atan2(a.X - X, a.Z - Z), wb = Turn(Math.Atan2(b.X - X, b.Z - Z) - wa), wc = Turn(Math.Atan2(c.X - X, c.Z - Z) - wa);
                double from = Math.Min(0, Math.Min(wb, wc)), to = Math.Max(0, Math.Max(wb, wc));
                // a side seen under more than half a turn: the axis goes through the triangle or close by
                bool all = to - from > Math.PI - 0.01 || Math.Min(Flat(a), Math.Min(Flat(b), Flat(c))) < 1e-3;
                int s0 = all ? 0 : (int)Math.Floor((wa + from) / (2 * Math.PI) * Sectors - 0.05), s1 = all ? Sectors - 1 : (int)Math.Floor((wa + to) / (2 * Math.PI) * Sectors + 0.05);
                for (int s = s0; s <= s1; s++) lists[((s % Sectors) + Sectors) % Sectors].Add(i);
            }
            var sorted = new int[Sectors][];
            for (int s = 0; s < Sectors; s++) sorted[s] = lists[s].ToArray();
            return sorted;
        }

        double Flat(Vector3 p) => Math.Sqrt((p.X - X) * (p.X - X) + (p.Z - Z) * (p.Z - Z));
        static double Turn(double w) => w > Math.PI ? w - 2 * Math.PI : w < -Math.PI ? w + 2 * Math.PI : w;

        int Ring(float x, float y, float z, out float midX, out float midZ)
        {
            int hits = 0; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            for (int i = 0; i < Around; i++)
            {
                double w = 2 * Math.PI * (i + 0.37) / Around;
                var d = new Vector3((float)Math.Cos(w), 0, (float)Math.Sin(w));
                float t = Hit(new Vector3(x, y, z), d);
                if (t > WallReach) continue;
                hits++;
                x0 = Math.Min(x0, x + d.X * t); x1 = Math.Max(x1, x + d.X * t); z0 = Math.Min(z0, z + d.Z * t); z1 = Math.Max(z1, z + d.Z * t);
            }
            midX = (x0 + x1) / 2; midZ = (z0 + z1) / 2;
            return hits;
        }

        /// <summary>Distance to the first surface along a unit direction, from either side.</summary>
        float Hit(Vector3 from, Vector3 dir)
        {
            float best = float.PositiveInfinity;
            int[] near = null;
            if (_sector != null && Math.Abs(dir.X) + Math.Abs(dir.Z) > 1e-4f)
                near = _sector[(((int)Math.Floor(Math.Atan2(dir.X, dir.Z) / (2 * Math.PI) * Sectors) % Sectors) + Sectors) % Sectors];
            for (int n = 0, count = near?.Length ?? _a.Length; n < count; n++)
            {
                int i = near != null ? near[n] : n;
                var h = Vector3.Cross(dir, _ac[i]);
                float det = Vector3.Dot(_ab[i], h);
                if (Math.Abs(det) < 1e-12f) continue;
                var s = from - _a[i];
                float u = Vector3.Dot(s, h) / det;
                if (u < -1e-4f || u > 1.0001f) continue;
                var q = Vector3.Cross(s, _ab[i]);
                float v = Vector3.Dot(dir, q) / det;
                if (v < -1e-4f || u + v > 1.0001f) continue;
                float t = Vector3.Dot(_ac[i], q) / det;
                if (t > 1e-4f && t < best) best = t;
            }
            return best;
        }

        /// <summary>The wall's distance from the middle at a height in a direction (0 = front, the face's side), infinite where it is open.</summary>
        public float Wall(float y, double turn) => Hit(new Vector3(X, y, Z), new Vector3((float)Math.Sin(turn), 0, (float)Math.Cos(turn)));

        /// <summary>How far a point lies outside the wall that covers it: below zero inside, negative infinity where nothing covers it.</summary>
        public float Outside(Vector3 p) => Reach(p, out _, out float length, out float wall) ? length - wall : float.NegativeInfinity;

        bool Reach(Vector3 p, out Vector3 dir, out float length, out float wall)
        {
            // from the axis at the point's own height, so that hair under a brim is not taken for hair behind the wall;
            // in the dome and below the band from the nearest height inside the crown
            var from = new Vector3(X, Math.Max(Band, Math.Min(p.Y, Band + (Top - Band) * 0.4f)), Z);
            dir = p - from; length = dir.Length(); wall = float.PositiveInfinity;
            if (!Covers || length < 0.02f || (p.Y < Band && p.Y - Band < _lowest * (float)Flat(p))) return false;
            dir /= length;
            wall = Hit(from, dir);
            if (dir.Y > 0.5f)
                // a knob or a plume on the top leaves a pinhole on the axis: look beside it as well
                for (int i = 0; i < 4; i++)
                    wall = Math.Min(wall, Hit(from, Vector3.Normalize(dir + new Vector3(i < 2 ? 0.08f : -0.08f, 0, i % 2 == 0 ? 0.08f : -0.08f))));
            return !float.IsInfinity(wall);
        }

        /// <summary>The height (hat space) below which the front of a head is face and stays as it is, however low a hat is worn:
        /// the brows, 4.5 cm above the tip of the nose, which is the foremost point of the middle. 0.70's men carry the face
        /// 4 cm higher above s_cap than its women. A forelock can hang as far forward as the nose or a little further (faces
        /// 3101014 and 3101022), so the tip is the lowest place that comes within 8 mm of the foremost point.</summary>
        public static float Brows(IEnumerable<Vector3> head)
        {
            var middle = new List<Vector3>();
            float front = 0;
            foreach (var p in head)
                if (Math.Abs(p.X) < 0.015f && p.Y > -0.06f && p.Y < 0.06f && p.Z > 0) { middle.Add(p); front = Math.Max(front, p.Z); }
            float low = float.PositiveInfinity;
            foreach (var p in middle)
                if (p.Z >= front - 0.008f) low = Math.Min(low, p.Y);
            float z = 0, y = float.NegativeInfinity;
            foreach (var p in middle)
                if (p.Y <= low + 0.02f && p.Z > z) { z = p.Z; y = p.Y; }
            return y + 0.045f;
        }

        /// <summary>The 0.70 head drawn under one of our hats. The third head of these women's faces is made for a closed helmet: a
        /// bare back of the head and loose strips of hair. The second is the same hair, whole below the crown, from the same picture.</summary>
        /// <remarks>Under a closed hood always the second: the third often has no nape, and its hair is left out anyway.</remarks>
        public static int HeadUnder(int face, int hair, bool hides = false) => hair == 2 && (hides || face == 3101024 || face == 3101026 || face == 3101028) ? 1 : hair;

        /// <summary>In front of the ears and below the brows.</summary>
        bool IsFace(Vector3 p, float brows) => p.Y < brows && p.Z - Z > 0.03f;

        /// <summary>Where a point goes; the point itself when it may stay.</summary>
        public Vector3 Tucked(Vector3 p, float brows = float.NegativeInfinity)
        {
            if (IsFace(p, brows) || !Reach(p, out var dir, out float length, out float wall) || length <= wall - Margin) return p;
            float pull = length - Math.Max(wall - Margin, 0.01f);
            // a lock over the temple crosses the line of the brows: its pull grows bit by bit above it, or the lock is torn there
            if (p.Z - Z > 0.03f && p.Y < brows + Ease) { float t = (p.Y - brows) / Ease; pull *= t * t * (3 - 2 * t); }
            return p - dir * pull;
        }

        /// <summary>Hair that hangs over a neck, laid on it.</summary>
        static Vector3 OnNeck(Vector3 p)
        {
            float x = p.X / 0.05f, z = (p.Z + 0.015f) / 0.055f, out2 = x * x + z * z;
            if (out2 > 1f) { float by = 1f / (float)Math.Sqrt(out2); p.X *= by; p.Z = (p.Z + 0.015f) * by - 0.015f; }
            return new Vector3(p.X, Math.Max(p.Y, -0.145f), p.Z);
        }

        /// <summary>Chin and throat before the ears, which a hood never hides.</summary>
        static bool IsChin(Vector3 p) => p.Z > 0f && p.Y > -0.125f && Math.Abs(p.X) < 0.09f;
        /// <summary>Where the neck of every 0.70 head lies: the face and neck end at y -0.145, at most 6.3 cm to the side and 10 cm
        /// back; what hangs lower or further out is hair (measured on all 36 faces in each hair style).</summary>
        static bool IsNeck(Vector3 p) => p.Y < -0.04f && p.Y > -0.15f && Math.Abs(p.X) < 0.066f && p.Z > -0.105f && p.Z < 0.085f;

        /// <summary>Hair to be left out under a closed hood: beyond its wall, or lower than 4 cm
        /// above the height where the wall closes all round, where one would see it from behind and below (never the chin). A gap in the wall above the
        /// band (the net before the eyes, an open front) shows the face, which stays.</summary>
        /// <param name="hair">True for a mesh that is hair alone: then no face or neck is spared, and the locks beside the face go too.</param>
        bool Bare(Vector3 p, bool hair = false)
        {
            var d = p - new Vector3(X, Math.Max(Band, Math.Min(p.Y, Band + (Top - Band) * 0.4f)), Z);
            if (d.Length() < 0.02f) return false;
            if (hair && Math.Abs(p.X) > 0.055f && p.Y < 0.06f && p.Z > 0f) return true;
            bool low = p.Y < Math.Max(Band, Math.Min(Band + 0.04f, -0.1f));
            if (!hair) low &= !IsChin(p) && p.Y < -0.04f && (p.Y < -0.13f || Math.Abs(p.X) > 0.09f || p.Z < -0.105f);
            return low || (Reach(p, out _, out float length, out float wall) && length > wall + 0.001f);
        }

        /// <summary>Whether a triangle (hat space, tucked) shows outside a closed hood. The neck's own triangles stay.</summary>
        /// <param name="neck">False for a mesh that is hair alone.</param>
        public bool LeftOut(Vector3 a, Vector3 b, Vector3 c, bool neck = true)
        {
            if (!Hides || !Covers || (neck && IsNeck(a) && IsNeck(b) && IsNeck(c))) return false;
            bool hair = !neck;
            if (Bare(a, hair) || Bare(b, hair) || Bare(c, hair) || Bare((a + b) / 2, hair) || Bare((b + c) / 2, hair) || Bare((c + a) / 2, hair) || Bare((a + b + c) / 3, hair)) return true;
            // a sliver between those points; larger triangles (the face at the rim of an open front) stay whole
            float longest = (float)Math.Sqrt(Math.Max((b - a).LengthSquared(), Math.Max((c - b).LengthSquared(), (a - c).LengthSquared())));
            if (longest > 0.02f || longest < 0.002f) return false;
            int n = (int)Math.Ceiling(longest / 0.002f);
            for (int u = 0; u <= n; u++)
                for (int v = 0; v <= n - u; v++)
                    if (Bare(a + (b - a) * u / n + (c - a) * v / n, hair)) return true;
            return false;
        }

        /// <summary>Whether a triangle belongs to a strand of hair that could show beside the face in the open front of a hood, or below its hem. The
        /// 0.70 heads have no material for hair, but their strands are sheets of their own: no edge joins them to the head at the
        /// same place in the texture. The largest piece of the mesh with the nose is the head (190 to 280 triangles on
        /// every face); neck and ears stay too. Four women and a man (3101004, 3102002, 3102004, 3102006, 3101007) have no nape under their hair: theirs
        /// is laid on the neck instead, or one would look into it (<paramref name="nape"/>).</summary>
        bool[] Strands(GmVertexBuffer mesh, Matrix4x4 toHat, List<(int A, int B, int C)> tris, out bool nape)
        {
            var at = new Vector3[mesh.Positions.Length];
            for (int v = 0; v < at.Length; v++) at[v] = Vector3.Transform(mesh.Positions[v], toHat);
            var ids = new Dictionary<(int, int, int, int, int), int>();
            int Corner(int v)
            {
                var p = at[v]; var uv = mesh.UVs.Length > 0 ? mesh.UVs[0][v] : Vector2.Zero;
                var key = ((int)Math.Round(p.X * 5000), (int)Math.Round(p.Y * 5000), (int)Math.Round(p.Z * 5000), (int)Math.Round(uv.X * 400), (int)Math.Round(uv.Y * 400));
                if (!ids.TryGetValue(key, out int id)) ids[key] = id = ids.Count;
                return id;
            }
            var piece = new int[tris.Count];
            int Root(int t) { while (piece[t] != t) t = piece[t] = piece[piece[t]]; return t; }
            var edges = new Dictionary<long, int>();
            for (int t = 0; t < tris.Count; t++)
            {
                piece[t] = t;
                int a = Corner(tris[t].A), b = Corner(tris[t].B), c = Corner(tris[t].C);
                foreach (var (i, j) in new[] { (a, b), (b, c), (c, a) })
                {
                    if (i == j) continue;
                    long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
                    if (edges.TryGetValue(key, out int other)) piece[Root(t)] = Root(other); else edges[key] = t;
                }
            }
            var count = new int[tris.Count]; var stays = new bool[tris.Count];
            for (int t = 0; t < tris.Count; t++) { count[Root(t)]++; stays[t] = true; }
            int largest = 0;
            for (int t = 0; t < tris.Count; t++) if (count[t] > count[largest]) largest = t;
            var neck = (bool[])stays.Clone(); var ear = (bool[])stays.Clone();
            for (int t = 0; t < tris.Count; t++)
                foreach (int v in new[] { tris[t].A, tris[t].B, tris[t].C })
                {
                    int r = Root(t); var p = at[v];
                    neck[r] &= IsNeck(p) || (IsChin(p) && p.Y < 0f && Math.Abs(p.X) < 0.066f) || (p.Y >= -0.04f && p.Y < 0.02f && Math.Abs(p.X) < 0.066f && p.Z < 0.03f);
                    ear[r] &= Math.Abs(p.X) > 0.06f && Math.Abs(p.X) < 0.115f && p.Y > -0.03f && p.Y < 0.085f && p.Z > -0.045f && p.Z < 0.035f;
                }
            bool face = false, back = false;
            for (int t = 0; t < tris.Count; t++)
                foreach (int v in new[] { tris[t].A, tris[t].B, tris[t].C })
                {
                    face |= at[v].Z > 0.09f && Math.Abs(at[v].X) < 0.03f;
                    back |= neck[Root(t)] && at[v].Z < -0.06f;
                }
            nape = !face && !back && tris.Count > 0;
            // where the neck is whole (one piece, from the nape to the throat), loose sheets behind it are hair that lies close (3101014, hair 1)
            var least = new float[tris.Count]; var most = new float[tris.Count];
            for (int t = 0; t < tris.Count; t++) { least[t] = float.MaxValue; most[t] = float.MinValue; }
            for (int t = 0; t < tris.Count; t++)
                foreach (int v in new[] { tris[t].A, tris[t].B, tris[t].C }) { int r = Root(t); least[r] = Math.Min(least[r], at[v].Z); most[r] = Math.Max(most[r], at[v].Z); }
            bool wholeNeck = false;
            for (int t = 0; t < tris.Count; t++) wholeNeck |= !face && Root(t) == t && neck[t] && count[t] >= 10 && least[t] < -0.06f && most[t] > 0f;
            if (wholeNeck)
                for (int t = 0; t < tris.Count; t++) if (Root(t) == t && neck[t] && count[t] < 10 && most[t] < 0f) neck[t] = false;
            var strand = new bool[tris.Count];
            for (int t = 0; t < tris.Count; t++) { int r = Root(t); strand[t] = !nape && !(face && r == largest) && !neck[r] && !ear[r]; }
            return strand;
        }

        bool Pokes(Vector3 p) => Reach(p, out _, out float length, out float wall) && length > wall - Margin * 0.25f;

        // summed from both ends alike, so that the two triangles on an edge decide alike
        bool PokesBetween(Vector3 a, Vector3 b) => Pokes((a + b) / 2) || Pokes(a * 0.75f + b * 0.25f) || Pokes(b * 0.75f + a * 0.25f);
        bool PokesWithin(Vector3 a, Vector3 b, Vector3 c)
        {
            var m = (a + b + c) / 3;
            return Pokes(m) || Pokes((a + m) / 2) || Pokes((b + m) / 2) || Pokes((c + m) / 2);
        }

        sealed class Mesh
        {
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<uint> C = new List<uint>();
            public List<Vector2>[] T;
            public List<float> W; public List<byte> B;
            public readonly List<Vector3> Out = new List<Vector3>();
            public float Brows;
        }

        /// <summary>
        /// The head with its hair tucked in, or the same model when nothing sticks out. Triangles that cross the wall are
        /// divided, so the step from tucked to free hair lies at the wall. <paramref name="toHat"/> takes the head's bind space
        /// to the hat's. In a skinned model the tucked points follow <paramref name="headBone"/> alone, like the hat, so
        /// they stay inside in every pose.
        /// </summary>
        /// <param name="brows">Below it the front of the head is left alone (<see cref="Brows"/> of the whole head).</param>
        public GmModel Apply(GmModel head, Matrix4x4 toHat, int headBone, float brows)
        {
            if (!Covers || !Matrix4x4.Invert(toHat, out var back)) return head;
            bool any = false;
            foreach (var o in head.Objects)
            {
                var p = head.Buffers[o.BufferIndex].Positions;
                foreach (var (i, j, k) in head.ObjectTriangles(o))
                {
                    Vector3 a = Vector3.Transform(p[i], toHat), b = Vector3.Transform(p[j], toHat), c = Vector3.Transform(p[k], toHat);
                    if (Pokes(a) || Pokes(b) || Pokes(c) || Pokes((a + b) / 2) || Pokes((b + c) / 2) || Pokes((c + a) / 2) || Pokes((a + b + c) / 3)) { any = true; break; }
                }
                if (any) break;
            }
            if (!any && !Hides) return head;
            // nothing comes out of a closed hood, a lock before the face neither
            if (Hides) brows = float.NegativeInfinity;

            var objects = new GmObject[head.Objects.Length];
            var buffers = new GmVertexBuffer[head.Objects.Length];
            var indices = new List<ushort>();
            for (int n = 0; n < objects.Length; n++)
            {
                var o = head.Objects[n];
                var src = head.Buffers[o.BufferIndex];
                var m = new Mesh { Brows = brows, T = new List<Vector2>[src.UVs.Length] };
                for (int s = 0; s < m.T.Length; s++) m.T[s] = new List<Vector2>();
                if (src.IsSkinned) { m.W = new List<float>(); m.B = new List<byte>(); }
                bool nape = false;
                var whole = new List<(int A, int B, int C)>();
                foreach (var (i, j, k) in head.ObjectTriangles(o)) whole.Add((i, j, k));
                var strand = Hides ? Strands(src, toHat, whole, out nape) : null;
                var of = new Dictionary<int, int>();
                int Vertex(int v)
                {
                    if (of.TryGetValue(v, out int at)) return at;
                    of[v] = at = m.P.Count;
                    m.P.Add(nape ? OnNeck(Vector3.Transform(src.Positions[v], toHat)) : Vector3.Transform(src.Positions[v], toHat)); m.N.Add(src.Normals[v]); m.C.Add(src.Colors[v]);
                    for (int s = 0; s < m.T.Length; s++) m.T[s].Add(src.UVs[s][v]);
                    if (src.IsSkinned) { m.W.Add(src.BlendWeights[v]); for (int q = 0; q < 4; q++) m.B.Add(src.BoneIndices[v * 4 + q]); }
                    m.Out.Add(Tucked(m.P[at], brows));
                    return at;
                }
                var tris = new List<(int A, int B, int C)>();
                for (int t = 0; t < whole.Count; t++)
                    if (strand == null || !strand[t]) tris.Add((Vertex(whole[t].A), Vertex(whole[t].B), Vertex(whole[t].C)));
                for (int pass = 0; pass < Passes && m.P.Count < 20000; pass++)
                {
                    var next = new List<(int, int, int)>(tris.Count);
                    var middles = new Dictionary<long, int>();
                    foreach (var (i, j, k) in tris)
                    {
                        int ij = Split(m, middles, i, j), jk = Split(m, middles, j, k), ki = Split(m, middles, k, i);
                        int cuts = (ij >= 0 ? 1 : 0) + (jk >= 0 ? 1 : 0) + (ki >= 0 ? 1 : 0);
                        if (cuts == 3) { next.Add((i, ij, ki)); next.Add((ij, j, jk)); next.Add((ki, jk, k)); next.Add((ij, jk, ki)); }
                        else if (cuts == 2)
                        {
                            var (a, b, c, ab, bc) = ki < 0 ? (i, j, k, ij, jk) : ij < 0 ? (j, k, i, jk, ki) : (k, i, j, ki, ij);
                            next.Add((ab, b, bc)); next.Add((a, ab, bc)); next.Add((a, bc, c));
                        }
                        else if (cuts == 1)
                        {
                            var (a, b, c, ab) = ij >= 0 ? (i, j, k, ij) : jk >= 0 ? (j, k, i, jk) : (k, i, j, ki);
                            next.Add((a, ab, c)); next.Add((ab, b, c));
                        }
                        else if (PokesWithin(m.Out[i], m.Out[j], m.Out[k]) && Vector3.Cross(m.Out[j] - m.Out[i], m.Out[k] - m.Out[i]).Length() > ShortestEdge * ShortestEdge)
                        {
                            int c = Middle(m, Middle(m, i, j), k);
                            next.Add((i, j, c)); next.Add((j, k, c)); next.Add((k, i, c));
                        }
                        else next.Add((i, j, k));
                    }
                    bool same = next.Count == tris.Count;
                    tris = next;
                    if (same) break;
                }
                Settle(m, tris);
                if (Hides) tris.RemoveAll(t => LeftOut(m.Out[t.A], m.Out[t.B], m.Out[t.C]));
                if (m.P.Count > ushort.MaxValue) return head;
                int count = m.P.Count;
                var buffer = new GmVertexBuffer { Type = src.Type, Stride = src.Stride, VertexCount = count, Positions = new Vector3[count], Normals = m.N.ToArray(), Colors = m.C.ToArray(), UVs = new Vector2[m.T.Length][] };
                for (int s = 0; s < m.T.Length; s++) buffer.UVs[s] = m.T[s].ToArray();
                if (src.IsSkinned) { buffer.BlendWeights = m.W.ToArray(); buffer.BoneIndices = m.B.ToArray(); }
                for (int v = 0; v < count; v++)
                {
                    // under a hood the hair inside goes with the head too, or it swings out through the cloth when he runs
                    bool moved = m.Out[v] != m.P[v] || (Hides && !IsNeck(m.P[v]));
                    buffer.Positions[v] = Vector3.Transform(m.Out[v], back);
                    if (moved && src.IsSkinned) { buffer.BlendWeights[v] = 1; buffer.BoneIndices[v * 4] = buffer.BoneIndices[v * 4 + 1] = (byte)headBone; }
                }
                buffers[n] = buffer;
                objects[n] = new GmObject
                {
                    ParentName = o.ParentName, Name = o.Name, Flags = o.Flags, BoundsCenter = o.BoundsCenter, BoundsRadius = o.BoundsRadius, BufferIndex = n,
                    TriangleCount = tris.Count, FirstTriangle = indices.Count / 3, VertexCount = count, FirstVertex = 0, MaterialIndex = o.MaterialIndex, Unused = o.Unused, Extra = o.Extra,
                };
                foreach (var (i, j, k) in tris) { indices.Add((ushort)i); indices.Add((ushort)j); indices.Add((ushort)k); }
            }
            return new GmModel
            {
                Flags = head.Flags, BoundsSize = head.BoundsSize, BoundsCenter = head.BoundsCenter, BoundsRadius = head.BoundsRadius, StringTable = head.StringTable, NameOffsets = head.NameOffsets,
                Textures = head.Textures, Materials = head.Materials, Lights = head.Lights, Labels = head.Labels, Objects = objects, Indices = indices.ToArray(), Buffers = buffers, Collision = head.Collision,
            };
        }

        /// <summary>Flat triangles behind a hollow of the wall (a fold, a knob) still cut through it: their covered corners go further in.</summary>
        void Settle(Mesh m, List<(int A, int B, int C)> tris)
        {
            var deeper = new HashSet<int>();
            for (int turn = 0; turn < 6; turn++)
            {
                deeper.Clear();
                foreach (var (i, j, k) in tris)
                {
                    if (!PokesBetween(m.Out[i], m.Out[j]) && !PokesBetween(m.Out[j], m.Out[k]) && !PokesBetween(m.Out[k], m.Out[i]) && !PokesWithin(m.Out[i], m.Out[j], m.Out[k])) continue;
                    foreach (int v in new[] { i, j, k }) if (m.Out[v] != m.P[v] || (m.P[v].Y > Band && !IsFace(m.P[v], m.Brows) && !float.IsNegativeInfinity(Outside(m.P[v])))) deeper.Add(v);
                }
                if (deeper.Count == 0) return;
                foreach (int v in deeper)
                {
                    var p = m.Out[v];
                    var d = p - new Vector3(X, Math.Max(Band, Math.Min(p.Y, Band + (Top - Band) * 0.4f)), Z);
                    float length = d.Length();
                    if (length > 0.02f) m.Out[v] = p - d / length * 0.005f;
                }
            }
        }

        /// <summary>The new point on an edge that leaves the hat between its ends, or -1. Depends on the edge's positions only,
        /// so the triangles on both sides (and across a UV seam) divide it alike and no crack opens.</summary>
        int Split(Mesh m, Dictionary<long, int> middles, int i, int j)
        {
            long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
            if (middles.TryGetValue(key, out int at)) return at;
            at = Vector3.DistanceSquared(m.P[i], m.P[j]) > ShortestEdge * ShortestEdge && PokesBetween(m.Out[i], m.Out[j]) ? Middle(m, i, j) : -1;
            middles[key] = at;
            return at;
        }

        int Middle(Mesh m, int i, int j)
        {
            int at = m.P.Count;
            m.P.Add((m.P[i] + m.P[j]) / 2);
            var n = m.N[i] + m.N[j];
            m.N.Add(n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : m.N[i]);
            uint c = 0;
            for (int s = 0; s < 32; s += 8) c |= (((m.C[i] >> s) & 255) + ((m.C[j] >> s) & 255)) / 2 << s;
            m.C.Add(c);
            foreach (var t in m.T) t.Add((t[i] + t[j]) / 2);
            if (m.W != null) Blend(m, i, j);
            m.Out.Add(Tucked(m.P[at], m.Brows));
            return at;
        }

        /// <summary>Two influences per vertex: the two strongest of the ends' four.</summary>
        static void Blend(Mesh m, int i, int j)
        {
            var sum = new SortedDictionary<byte, float>();
            void Put(byte bone, float w) { sum.TryGetValue(bone, out float old); sum[bone] = old + w; }
            foreach (int v in new[] { i, j }) { Put(m.B[v * 4], m.W[v] / 2); Put(m.B[v * 4 + 1], (1 - m.W[v]) / 2); }
            byte first = 0, second = 0; float w1 = -1, w2 = -1;
            foreach (var s in sum)
                if (s.Value > w1) { second = first; w2 = w1; first = s.Key; w1 = s.Value; }
                else if (s.Value > w2) { second = s.Key; w2 = s.Value; }
            if (w2 <= 0) { second = first; w2 = 0; }
            m.W.Add(w1 / (w1 + w2)); m.B.Add(first); m.B.Add(second); m.B.Add(0); m.B.Add(0);
        }
    }
}
