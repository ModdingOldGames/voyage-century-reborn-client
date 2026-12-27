using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.World
{
    /// <summary>
    /// How bright the painted light (.COL) of a map is at the player's feet: the ground of its baked models in cells of 2 x 2
    /// x 1 m. Tells the own lantern (Lantern) where it is dark. No Unity types, so a tool can measure all maps with it
    /// (the list is in docs/dungeon-lantern.md). Built on a worker thread, read on the main thread.
    /// </summary>
    public sealed class DarkGround
    {
        /// <summary>Painted brightness (0..1, gamma) up to which the lantern burns fully, and from which on it is out.</summary>
        public const float Dark = 0.12f, Bright = 0.26f;
        /// <summary>Ground below this is dark when a map is judged.</summary>
        const float DarkFloor = 0.10f;
        /// <summary>A map is a dark one when at least this share of its walkable ground is darker than DarkFloor.</summary>
        public const float DarkShare = 0.10f;

        const float Cell = 2f, Reach = 6f;

        readonly Dictionary<(int, int, int), Vector2> _cells = new Dictionary<(int, int, int), Vector2>(); // light x area, area

        /// <summary>Share of the walkable ground that is dark, and the mean light of that ground; NaN: no painted ground.</summary>
        public float Share { get; private set; } = float.NaN;
        public float Mean { get; private set; } = float.NaN;
        public bool IsDarkMap => Share >= DarkShare;

        /// <summary>The ground of a drawn model with painted light, as its vertex colours stand now.</summary>
        public void Add(GmModel model)
        {
            foreach (var obj in model.Objects)
            {
                if (!obj.IsVisible || obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var buffer = model.Buffers[obj.BufferIndex];
                if (buffer.Colors.Length < obj.FirstVertex + obj.VertexCount) continue;
                foreach (var (a, b, c) in model.ObjectTriangles(obj))
                    Pieces(buffer.Positions[a], buffer.Positions[b], buffer.Positions[c], (at, area, u, v) =>
                    {
                        float light = Light(buffer.Colors[a]) * (1f - u - v) + Light(buffer.Colors[b]) * u + Light(buffer.Colors[c]) * v;
                        var key = Key(at);
                        _cells.TryGetValue(key, out var sum);
                        _cells[key] = sum + new Vector2(light * area, area);
                    });
            }
        }

        /// <summary>Measures the walkable ground (the scene's walk patch) once all models are in.</summary>
        public void Judge(GmModel walk)
        {
            float all = 0f, lit = 0f, dark = 0f, sum = 0f;
            foreach (var obj in walk.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var buffer = walk.Buffers[obj.BufferIndex];
                foreach (var (a, b, c) in walk.ObjectTriangles(obj))
                    Pieces(buffer.Positions[a], buffer.Positions[b], buffer.Positions[c], (at, area, u, v) =>
                    {
                        all += area; // ground without painted light is not dark: it is drawn in the hour's light
                        if (!(At(at) is float light)) return;
                        lit += area;
                        sum += light * area;
                        if (light < DarkFloor) dark += area;
                    });
            }
            if (lit <= 0f) return;
            Share = dark / all;
            Mean = sum / lit;
        }

        /// <summary>The mean light of the ground within 6 m of a point on it, the nearest counting most, so that it changes
        /// smoothly while walking; null where no painted ground is near.</summary>
        public float? At(Vector3 p)
        {
            int n = (int)MathF.Ceiling(Reach / Cell);
            var (cx, cy, cz) = Key(p);
            float light = 0f, weight = 0f;
            for (int x = cx - n; x <= cx + n; x++)
                for (int z = cz - n; z <= cz + n; z++)
                {
                    float dx = (x + 0.5f) * Cell - p.X, dz = (z + 0.5f) * Cell - p.Z;
                    float near = 1f - (dx * dx + dz * dz) / (Reach * Reach);
                    if (near <= 0f) continue;
                    for (int y = cy - 2; y <= cy + 1; y++)
                        if (_cells.TryGetValue((x, y, z), out var sum)) { light += sum.X * near * near; weight += sum.Y * near * near; }
                }
            return weight > 0f ? light / weight : (float?)null;
        }

        /// <summary>1 where the lantern burns fully, 0 where it is out, soft in between.</summary>
        public static float Need(float light)
        {
            float t = Math.Clamp((Bright - light) / (Bright - Dark), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        static (int, int, int) Key(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z / Cell));

        static float Light(uint c) => (((c >> 16) & 255) * 0.3f + ((c >> 8) & 255) * 0.59f + (c & 255) * 0.11f) / 255f;

        /// <summary>Cuts a triangle that faces up or down (some floors are wound the wrong way) into pieces of a metre or so.</summary>
        static void Pieces(Vector3 a, Vector3 b, Vector3 c, Action<Vector3, float, float, float> piece)
        {
            var cross = Vector3.Cross(b - a, c - a);
            float twice = cross.Length();
            if (twice < 1e-6f || MathF.Abs(cross.Y) < 0.6f * twice) return;
            float longest = MathF.Sqrt(MathF.Max((b - a).LengthSquared(), MathF.Max((c - a).LengthSquared(), (c - b).LengthSquared())));
            int cuts = Math.Clamp((int)MathF.Ceiling(longest), 1, 64);
            float area = twice / 2f / (cuts * cuts);
            for (int i = 0; i < cuts; i++)
                for (int j = 0; j < cuts - i; j++)
                    for (int half = 0; half < (i + j < cuts - 1 ? 2 : 1); half++)
                    {
                        float u = (i + (half + 1) / 3f) / cuts, v = (j + (half + 1) / 3f) / cuts;
                        piece(a * (1f - u - v) + b * u + c * v, area, u, v);
                    }
        }
    }
}
