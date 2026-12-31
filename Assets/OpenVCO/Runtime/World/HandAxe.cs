using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.World
{
    /// <summary>
    /// An axe held in one hand: 0.70's action set 8. The clips are in every movement file and ActGroup.ini knows them, but no
    /// 0.70 weapon used them. Which axes are so held the server says; here everything is measured on the model, so that a new
    /// axe needs no entry anywhere. Lengths in metres along the model's Z, the hand at 0, the head at the far end.
    /// </summary>
    public static class HandAxe
    {
        public const int Set = 8;
        /// <summary>[ours] More shaft than this below the hand gets in the way of the forearm; then the hand takes the axe lower, and this much is left.</summary>
        public const float Longest = .25f, Left = .15f;
        /// <summary>[ours] A head that hangs lower than this under the grip nears the ground: such an axe hangs more slanting. The second number is for a chair.</summary>
        public const float Drop = 1f, SeatedDrop = .6f;
        const float Hangs = 33f; // degrees off the plumb line of a blade at the hip (wear.*.json)
        const float Room = .02f;

        /// <summary>How the axe is built, seen from where the hand holds it.</summary>
        public readonly struct Shape
        {
            /// <summary>How far the model is moved along its shaft, how far it reaches beyond the hand and below it, and where the head is thickest.</summary>
            public readonly float Slide, Reach, Tail, Head;
            /// <summary>How far the head stands out to the model's -Y and +Y.</summary>
            public readonly float Minus, Plus;
            public Shape(float slide, float reach, float tail, float head, float minus, float plus) { Slide = slide; Reach = reach; Tail = tail; Head = head; Minus = minus; Plus = plus; }

            /// <summary>Degrees the head is held off the leg at the hip; <paramref name="left"/>: at the left one, where the model's -Y is inside.</summary>
            public float Off(bool left, float pivot)
            {
                float inside = left ? Minus : Plus;
                return inside <= Room || Head <= pivot + .1f ? 0f : MathF.Atan2(inside - Room, Head - pivot) * 57.29578f;
            }

            /// <summary>Degrees it hangs more slanting than a blade, so that the head keeps off the ground.</summary>
            public float Slant(bool seated) => Math.Clamp(MathF.Acos(Math.Min(1f, (seated ? SeatedDrop : Drop) / Math.Max(.1f, Reach))) * 57.29578f - Hangs, 0f, 40f);
        }

        public static Shape Of(GmModel model)
        {
            var points = new List<Vector3>();
            foreach (var obj in model.Objects)
            {
                if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
                var at = model.Buffers[obj.BufferIndex].Positions;
                for (int v = obj.FirstVertex; v < obj.FirstVertex + obj.VertexCount; v++)
                    points.Add(at[v]);
            }
            return Of(points);
        }

        public static Shape Of(IReadOnlyList<Vector3> points)
        {
            float least = float.MaxValue, most = float.MinValue;
            foreach (var p in points) { least = MathF.Min(least, p.Z); most = MathF.Max(most, p.Z); }
            if (points.Count == 0) return default;
            float slide = -least > Longest ? -least - Left : 0f, minus = 0f, plus = 0f, thick = 0f, head = most;
            foreach (var p in points)
            {
                if (p.Z < .4f * most) continue;
                minus = MathF.Max(minus, -p.Y); plus = MathF.Max(plus, p.Y);
                if (MathF.Abs(p.Y) > thick) { thick = MathF.Abs(p.Y); head = p.Z; }
            }
            return new Shape(slide, most + slide, -least - slide, head + slide, minus, plus);
        }
    }
}
