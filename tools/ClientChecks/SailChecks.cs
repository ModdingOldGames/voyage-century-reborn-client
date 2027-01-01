using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;
using OpenVCO.Rendering;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>
    /// Sails of two yards that share corner names are both drawn (SailGroups; Soldier96 2026-12-26: the Caraoelle Sailboat showed a
    /// yard without its sail). Grouped by name alone, the second yard's corners overwrote the first's.
    /// </summary>
    static class SailChecks
    {
        public static void Run(Action<bool, string> check, string runtime)
        {
            var lateens = new List<(int, string)> { (1, "st701_1"), (1, "st701_2"), (1, "st701_3"), (2, "st701_1"), (2, "st701_2"), (2, "st701_3") };
            check(SailGroups.Keys(lateens).Distinct().Count() == 2, "sails: two yards with the same corner names make two sails");
            var jib = new List<(int, string)> { (0, "st102_1"), (3, "st102_2"), (3, "st102_3") };
            check(SailGroups.Keys(jib).Distinct().Count() == 1, "sails: one sail whose corners lie on two parts stays one");
            check(SailGroups.Keys(new List<(int, string)> { (0, "rope") })[0] == null, "sails: a label without a corner number is no corner");

            Furling(check, Path.GetFullPath(Path.Combine(runtime, "..", "..", "StreamingAssets", "ItemModels", "ships")));
            string Source(params string[] at) => File.ReadAllText(Path.Combine(runtime, Path.Combine(at)));
            check(Source("World", "EntityView.cs").Contains("_ship.Furl = _sails.Step(") && Source("Rendering", "ShipFactory.cs").Contains("SetUVs(SailFlutter.FurledPlace"), "sails: every ship in sight is told whether she carries sail");

            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string ships = client == null ? null : Path.Combine(client, "resource", "MODELS", "object", "ship");
            if (ships == null || !Directory.Exists(ships)) { Console.WriteLine("skip  sails of the 0.70 hulls: VCO_CLIENT_PATH names no 0.70 install"); return; }
            int Sails(int ship, params string[] files)
            {
                var labels = new List<(int, string)>();
                for (int p = 0; p < files.Length; p++)
                {
                    string path = Path.Combine(ships, ship.ToString(), files[p] + ".gm");
                    if (!File.Exists(path)) return -1;
                    labels.AddRange(GmModel.Load(path).Labels.Where(l => l.NodeName.StartsWith("sail", StringComparison.OrdinalIgnoreCase)).Select(l => (p, l.Name)));
                }
                return SailGroups.Keys(labels).Where(k => k != null).Distinct().Count();
            }
            check(Sails(2011070, "2211470_rey24_01", "2211770_rey27_01") == 2, "sails: the Caraoelle Sailboat's main and mizzen yards carry a sail each");
            check(Sails(2011010, "2211110_rey11_02", "2211410_rey11_02") >= 2, "sails: the Cruiser's fore and main yards carry their own sails");
        }

        /// <summary>A ship at rest has her sails furled, one under way has them set; the change is even at every picture rate
        /// (player report 2027-01-01: "when ur ship dont move, the sails dont go up").</summary>
        static void Furling(Action<bool, string> check, string ships)
        {
            check(new SailRoll().Step(false, 0.02f) == 1f, "sails: a ship that comes into sight at rest has them furled at once");
            check(new SailRoll().Step(true, 0.02f) == 0f, "sails: a ship that comes into sight under way has them set at once");

            foreach (int fps in new[] { 30, 60, 144 })
            {
                float dt = 1f / fps, last = 0f, step = 0f, at = 0f;
                var s = new SailRoll();
                float Sail(bool sailing, float seconds)
                {
                    for (int i = 0; i < (int)Math.Round(seconds * fps); i++) { at = s.Step(sailing, dt); step = Math.Max(step, Math.Abs(at - last)); last = at; }
                    return at;
                }
                check(Sail(true, 1f) == 0f && Sail(false, 0.6f) == 0f && Sail(true, 1f) == 0f, $"sails: a short gap between two courses furls nothing ({fps} pictures a second)");
                float half = Sail(false, SailRoll.StillAfter + SailRoll.Seconds / 2f);
                check(Math.Abs(half - 0.5f) < 0.03f, $"sails: half taken in after half the time ({fps} pictures a second)");
                check(Sail(false, SailRoll.Seconds / 2f + 0.1f) == 1f && s.Furling, $"sails: furled when she lies still ({fps} pictures a second)");
                check(Sail(true, SailRoll.Seconds / 2f) is float up && Math.Abs(up - 0.5f) < 0.03f && Sail(true, SailRoll.Seconds / 2f + 0.1f) == 0f, $"sails: set again under way ({fps} pictures a second)");
                Sail(false, SailRoll.StillAfter + 1f); Sail(true, 0.5f); Sail(false, 0.3f);
                check(step <= 1.55f * dt / SailRoll.Seconds, $"sails: no jump, at most {step:0.000} of the way in a picture ({fps} pictures a second)");
            }

            // a sail of 12 x 8 m on a level yard: the roll hangs close under the yard, and the cloth goes once round it
            Vector3 a = new Vector3(-6, 10, 0), b = new Vector3(6, 10, 0);
            var down = SailRoll.Down(a, b, new Vector3(0, 2, 1), out var along);
            float low = 0f, wide = 0f, seam = 0f;
            for (int x = 0; x <= 8; x++)
                for (int y = 0; y <= 8; y++)
                {
                    var yard = Vector3.Lerp(a, b, x / 8f);
                    var d = SailRoll.Furled(yard, along, down, x / 8f, y / 8f, 8f, out _) - yard;
                    low = Math.Max(low, Vector3.Dot(d, down)); wide = Math.Max(wide, Math.Abs(Vector3.Dot(d, Vector3.Cross(along, down))));
                    if (y == 0 || y == 8) seam = Math.Max(seam, d.Length());
                }
            check(low > 0.3f && low < 0.8f && wide < 0.4f && seam < 0.01f, $"sails: furled they are a roll under the yard ({low:0.00} m deep, {2 * wide:0.00} m wide)");

            int sails = 0, wrong = 0;
            foreach (string file in Directory.GetFiles(ships, "20190??.glb", SearchOption.AllDirectories))
            {
                var glb = GlbFile.Read(File.ReadAllBytes(file));
                var nodes = glb.Nodes.Where(n => n.Mesh >= 0 && n.Name.StartsWith("sail", StringComparison.OrdinalIgnoreCase)).ToList();
                if (nodes.Count == 0) continue;
                sails += nodes.Count;
                var gm = GlbModels.Convert(glb, nodes, Array.Empty<GlbNode>(), i => "cloth");
                foreach (var o in gm.Objects)
                {
                    var buffer = gm.Buffers[o.BufferIndex];
                    var cloth = buffer.UVs[0].Select(t => new Vector2(t.X * 3f, t.Y * 2f)).ToList();
                    var furled = new Vector3[buffer.Positions.Length];
                    SailRoll.FurlGrids(buffer.Positions, cloth, Enumerable.Range(0, o.TriangleCount * 3).Select(i => (int)gm.Indices[o.FirstTriangle * 3 + i]).ToList(), furled, new Vector3[furled.Length]);
                    // the foot comes up to the yard; the yard stays (the cloth's upper edge bellies up to 0.4 m before it)
                    for (int i = 0; i < furled.Length; i++)
                        if (cloth[i].Y < 0.05f ? (furled[i] - buffer.Positions[i]).Length() > 0.5f : cloth[i].Y > 0.95f && furled[i].Y < buffer.Positions[i].Y + 3f) wrong++;
                }
            }
            check(sails >= 15 && wrong == 0, $"sails: the {sails} modelled sails of our own ships furl to their yards ({wrong} points astray)");
        }
    }
}
