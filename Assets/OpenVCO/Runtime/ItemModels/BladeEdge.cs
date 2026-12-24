using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.ItemModels
{
    /// <summary>The cutting edge of a blade mesh. No Unity types: the model check tool judges a delivery with the same code.</summary>
    public static class BladeEdge
    {
        /// <summary>Which side of a blade model its cutting edge lies on, read from the geometry: +1 on +X, -1 on -X, 0 none
        /// found. The 0.70 blades lie along the model's +Z (hilt at the origin, tip at the far end), flat in X / Z. In the
        /// blade (the far 75% of the length, 12 slices across Z), in this order:
        /// - spine: a single-edged blade is modelled with a thick back (both Y faces) and the edge on one vertex (Y = 0);
        ///   the side that is thin in at least twice as many slices as the other (three slices or more) is the edge.
        ///   4000041 (Cutlass family), 4000045, 4000047, 4000048, 4001320 (recurved, edge on its concave side), 4001321;
        /// - curve: else a sabre's edge is its convex side (the centre line bows away from the chord base-tip by 5 mm or
        ///   more on average): 4000209 (sabre), 4000221, 4001322;
        /// - knuckle bow: else the guard bow covers the fingers on the edge side (hilt 3 cm or more wider on that side):
        ///   4000040, 4000044, 4000208 (rapier family);
        /// - else 0: straight double-edged swords with a cross guard (4000039, 4000042, 4000043, 4000046, 4000049, 4000819).
        /// Every 0.70 blade that shows a side has it on +X.</summary>
        public static int Side(GmModel model)
        {
            var pts = new List<Vector3>();
            float zMax = float.MinValue;
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var b = model.Buffers[obj.BufferIndex];
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                {
                    pts.Add(b.Positions[v]);
                    if (b.Positions[v].Z > zMax) zMax = b.Positions[v].Z;
                }
            }
            if (zMax < 0.3f) return 0;
            const int slices = 12;
            float bladeBase = 0.25f * zMax, step = (zMax - bladeBase) / slices;
            var minX = new float[slices]; var maxX = new float[slices]; var minY = new float[slices]; var maxY = new float[slices];
            for (int i = 0; i < slices; i++) { minX[i] = minY[i] = float.MaxValue; maxX[i] = maxY[i] = float.MinValue; }
            float hiltMin = 0f, hiltMax = 0f;
            foreach (var p in pts)
            {
                if (p.Z < 0.02f) { hiltMin = MathF.Min(hiltMin, p.X); hiltMax = MathF.Max(hiltMax, p.X); }
                if (p.Z <= bladeBase) continue;
                int i = Math.Min(slices - 1, (int)((p.Z - bladeBase) / step));
                minX[i] = MathF.Min(minX[i], p.X); maxX[i] = MathF.Max(maxX[i], p.X);
                minY[i] = MathF.Min(minY[i], p.Y); maxY[i] = MathF.Max(maxY[i], p.Y);
            }
            int thinPlus = 0, thinMinus = 0;
            var centres = new List<(float Z, float X)>();
            for (int i = 0; i < slices; i++)
            {
                if (minX[i] > maxX[i]) continue;
                centres.Add((bladeBase + (i + 0.5f) * step, (minX[i] + maxX[i]) / 2f));
                float w = maxX[i] - minX[i];
                if (w < 0.002f) continue;
                float yc = (minY[i] + maxY[i]) / 2f, tPlus = 0f, tMinus = 0f;
                foreach (var p in pts)
                {
                    if (p.Z <= bladeBase || Math.Min(slices - 1, (int)((p.Z - bladeBase) / step)) != i) continue;
                    if (p.X > maxX[i] - 0.2f * w) tPlus = MathF.Max(tPlus, MathF.Abs(p.Y - yc));
                    if (p.X < minX[i] + 0.2f * w) tMinus = MathF.Max(tMinus, MathF.Abs(p.Y - yc));
                }
                float thick = MathF.Max(tPlus, tMinus);
                if (thick > 0.0005f && MathF.Min(tPlus, tMinus) < 0.3f * thick) { if (tPlus < tMinus) thinPlus++; else thinMinus++; }
            }
            if (thinPlus + thinMinus >= 3)
            {
                if (thinPlus >= 2 * thinMinus) return 1;
                if (thinMinus >= 2 * thinPlus) return -1;
            }
            if (centres.Count >= 3)
            {
                var (z0, x0) = centres[0]; var (z1, x1) = centres[centres.Count - 1];
                float dev = 0f;
                foreach (var (z, x) in centres) dev += x - (x0 + (x1 - x0) * (z - z0) / (z1 - z0));
                dev /= centres.Count;
                if (MathF.Abs(dev) > 0.005f) return dev > 0 ? 1 : -1;
            }
            float bow = hiltMax + hiltMin;
            if (MathF.Abs(bow) > 0.03f) return bow > 0 ? 1 : -1;
            return 0;
        }
    }
}
