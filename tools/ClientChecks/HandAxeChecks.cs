using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using OpenVCO.Formats.Models;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The axes held in one hand (World/HandAxe): every model the 46 articles show, measured from its own file, in the hand and at both hips.</summary>
    static class HandAxeChecks
    {
        // The server decides which articles these are (HandAxeModels of its content generator). The list is only for this check.
        static readonly int[] Old = { 4000050, 4001280, 4001300, 4001310, 4002413, 4002414, 4003054, 4003055, 4003056 };
        static readonly int[] Ours = { 4900003, 4900047, 4900054, 4900060, 4900062 };
        static readonly int[] Regripped = { 4003055, 4003056 };

        public static void Run(Action<bool, string> check, string assets)
        {
            var rigs = CaptainMoves.All("one-handed axes");
            if (rigs.Count == 0) return;
            string models = Path.Combine(Environment.GetEnvironmentVariable("VCO_CLIENT_PATH"), "resource", "MODELS", "object");
            var axes = new List<(int id, List<Vector3> points)>();
            foreach (int id in Old)
            {
                string path = new[] { models, Path.Combine(models, "xinwuqi") }.SelectMany(d => Directory.GetFiles(d, id + ".gm")).FirstOrDefault();
                check(path != null, "one-handed axe " + id + " is in the 0.70 files");
                if (path == null) continue;
                var gm = GmModel.Load(path);
                axes.Add((id, gm.Objects.Where(o => o.TriangleCount > 0).SelectMany(o => gm.Buffers[o.BufferIndex].Positions.Skip(o.FirstVertex).Take(o.VertexCount)).ToList()));
            }
            foreach (int id in Ours)
            {
                string folder = Directory.GetDirectories(Path.Combine(assets, "StreamingAssets", "ItemModels"), id + "_*").FirstOrDefault();
                string glb = folder == null ? null : Directory.GetFiles(folder, "*.glb").FirstOrDefault(f => !f.Contains("_effect"));
                if (glb == null) Console.WriteLine("skip  one-handed axe " + id + ": its model is not in this client");
                else axes.Add((id, Points(glb)));
            }
            string wear = Path.Combine(assets, "StreamingAssets", "OpenVCO");
            foreach (var (id, points) in axes)
            {
                var axe = HandAxe.Of(points);
                float length = points.Max(p => p.Z) - points.Min(p => p.Z);
                check(axe.Tail >= .07f && axe.Tail <= HandAxe.Longest && MathF.Abs(axe.Reach + axe.Tail - length) < .001f,
                    $"axe {id}: {length*100:0} cm long, moved {axe.Slide*100:0}, {axe.Tail*100:0} below the hand, {axe.Reach*100:0} beyond it");
                if (id < 4900000) check(axe.Slide > 0 == Regripped.Contains(id), $"axe {id}: a new grip only where the shaft is in the way");
                foreach (var rig in rigs)
                foreach (bool left in new[] { true, false })
                {
                    var place = JsonDocument.Parse(File.ReadAllText(Path.Combine(wear, (left ? "wear." : "wear_left.") + rig.Sex + ".json"))).RootElement.GetProperty("places").GetProperty(left ? "sabre" : "Lsabre");
                    float pivot = place.GetProperty("pivot").GetSingle();
                    foreach (string name in new[] { "standing0", "walking0", "running0" })
                    {
                        var clip = rig.Clips.Find(name);
                        float ground = 9, off = 9;
                        for (int f = clip.StartFrame; f <= clip.EndFrame; f++)
                        {
                            var (at, turn) = Bones(rig, f);
                            var rotation = Turn(place.GetProperty("rotation"));
                            var slanting = rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, axe.Slant(false) / 57.29578f);
                            var about = Vector(place.GetProperty("position")) + Vector3.Transform(Vector3.UnitZ, rotation) * pivot;
                            var pitch = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector(place.GetProperty("pitchAxis"))), axe.Off(left, pivot) / 57.29578f);
                            Vector3 On(Vector3 p) => at[3] + Vector3.Transform(about + Vector3.Transform(Vector3.Transform(p - Vector3.UnitZ * pivot, slanting), pitch), turn[3]);
                            // the thigh's swing is left out: it only takes the axe away from the leg
                            foreach (var p in points)
                            {
                                var q = On(p + Vector3.UnitZ * axe.Slide);
                                ground = MathF.Min(ground, q.Y);
                                if (f != clip.StartFrame || p.Z < .3f) continue;
                                int k = left ? 8 : 4;
                                off = MathF.Min(off, MathF.Min(OtherSide.Apart(q, q, at[k], at[k + 1]), OtherSide.Apart(q, q, at[k + 1], at[k + 2])));
                            }
                        }
                        check(ground > .02f && off > .06f, $"axe {id} at the {(left ? "left" : "right")} hip, {rig.File} {name}: {ground*100:0} cm above the ground, {off*100:0} cm from the leg's bones");
                    }
                }
            }
        }

        static (Vector3[] at, Quaternion[] turn) Bones(CaptainMoves rig, int frame)
        {
            var s = rig.Skeleton; var at = new Vector3[OtherSide.Bones]; var turn = new Quaternion[OtherSide.Bones];
            for (int b = 0; b < OtherSide.Bones; b++)
            {
                var own = s.Animation.Rotations[b][frame];
                if (b == 0) { turn[0] = own; at[0] = s.Animation.RootPositions[frame] * s.RootScale; continue; }
                int up = s.Parents[b];
                turn[b] = Quaternion.Normalize(turn[up] * own); at[b] = at[up] + Vector3.Transform(s.Offsets[b], turn[up]);
            }
            return (at, turn);
        }

        static Vector3 Vector(JsonElement v) => new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());
        static Quaternion Turn(JsonElement q) => Quaternion.Normalize(new Quaternion(q[0].GetSingle(), q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle()));

        // ours point down -Z in the file; the client turns them round as it loads them
        static List<Vector3> Points(string glb)
        {
            byte[] all = File.ReadAllBytes(glb);
            int length = BitConverter.ToInt32(all, 12);
            using var json = JsonDocument.Parse(new ReadOnlyMemory<byte>(all, 20, length));
            var root = json.RootElement; var found = new List<Vector3>();
            int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetInt32() : 0;
            foreach (var mesh in root.GetProperty("meshes").EnumerateArray())
            foreach (var part in mesh.GetProperty("primitives").EnumerateArray())
            {
                var a = root.GetProperty("accessors")[part.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
                var view = root.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
                int start = 28 + length + Int(view, "byteOffset") + Int(a, "byteOffset"), step = Math.Max(12, Int(view, "byteStride"));
                for (int i = 0; i < a.GetProperty("count").GetInt32(); i++)
                    found.Add(new Vector3(BitConverter.ToSingle(all, start + i * step), BitConverter.ToSingle(all, start + i * step + 4), -BitConverter.ToSingle(all, start + i * step + 8)));
            }
            return found;
        }
    }
}
