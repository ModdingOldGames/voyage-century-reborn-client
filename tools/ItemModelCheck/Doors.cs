using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.ItemModels;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>
    /// The outside doors of halls and places: delivered as "town pieces" in a room's door/ folder, in the game wall props, which
    /// rooms.json on the server names as the door's Model. The blocking boxes do not go into the .glb; they are noted in the .json.
    /// </summary>
    static class Doors
    {
        // numbers are given out once and never used for another door
        static readonly (string File, int Id, string Name)[] Known =
        {
            ("door-black-pennant", 4990021, "Door of the Black Pennant's House, Genoa"),
            ("door-blackpennant-algiers", 4990022, "Door of the Black Pennant's House, Algiers"),
            ("door-blackpennant-tortue", 4990023, "Door of the Black Pennant's House, Tortue"),
            ("door-eic-bombay", 4990024, "Door of the East India House, Bombay"),
            ("door-eic-istanbul", 4990025, "Door of the East India House, Istanbul"),
            ("door-astrolabe-alexandria", 4990026, "Door of the Astrolabe Society's House, Alexandria"),
            ("door-astrolabe-malacca", 4990027, "Door of the Astrolabe Society's House, Malacca"),
            ("door-payhouse", 4990028, "Gate of the Pay House"),
            ("door-starwell", 4990029, "Door of the Star Well"),
            ("door-eic-london", 4990030, "Door of the East India House, London"),
            ("door-astrolabe-lisbon", 4990031, "Door of the Astrolabe Society's House, Lisbon"),
        };
        const int StandIn = 4000254;

        /// <summary>Turns every door of a delivery into a prop folder in &lt;to&gt;/props, for "check" and "package".</summary>
        public static int Run(string from, string to)
        {
            var found = Directory.GetFiles(from, "door-*.glb", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "door").OrderBy(f => f, StringComparer.Ordinal).ToList();
            int bad = 0;
            foreach (string f in found)
            {
                var known = Known.FirstOrDefault(k => k.File == Path.GetFileNameWithoutExtension(f));
                if (known.Id == 0) { bad++; Console.WriteLine($"FAIL {f}: no number is given to this door (Doors.cs)"); continue; }
                Make(f, known.Id, known.Name, to);
                Console.WriteLine($"  {known.Id} {known.File}");
            }
            foreach (var k in Known.Where(k => !found.Any(f => Path.GetFileNameWithoutExtension(f) == k.File))) { bad++; Console.WriteLine($"FAIL {k.File}: not in {from}"); }
            Console.WriteLine($"{found.Count} door(s), {bad} problem(s)");
            return bad > 0 ? 1 : 0;
        }

        static JsonArray Rounded(JsonNode v) => new JsonArray(v.AsArray().Select(x => (JsonNode)Math.Round((double)x, 3)).ToArray());

        static void Make(string file, int id, string name, string to)
        {
            byte[] data = File.ReadAllBytes(file);
            int length = BitConverter.ToInt32(data, 12);
            var gltf = JsonNode.Parse(Encoding.UTF8.GetString(data, 20, length));
            var nodes = gltf["nodes"].AsArray();
            var scene = gltf["scenes"][0]["nodes"].AsArray();
            string idText = id.ToString();
            var drawn = new JsonArray();
            var solid = new JsonArray();
            foreach (int n in scene.Select(n => (int)n))
            {
                var node = nodes[n];
                var mesh = gltf["meshes"][(int)node["mesh"]];
                if (!((string)node["name"]).StartsWith("solid_", StringComparison.Ordinal)) { drawn.Add(n); mesh["name"] = idText; continue; }
                if (node.AsObject().Any(p => p.Key is "translation" or "rotation" or "scale" or "matrix")) throw new FormatException(file + ": a blocking box is moved by its node");
                var box = gltf["accessors"][(int)mesh["primitives"][0]["attributes"]["POSITION"]];
                solid.Add(new JsonObject { ["min"] = Rounded(box["min"]), ["max"] = Rounded(box["max"]) });
            }
            // delivered with the front to +Z; a prop looks to -Z of its .glb
            nodes.Add(new JsonObject { ["name"] = idText, ["rotation"] = new JsonArray(0, 1, 0, 0), ["children"] = drawn });
            gltf["scenes"][0]["nodes"] = new JsonArray(nodes.Count - 1);

            string slug = Path.GetFileNameWithoutExtension(file), folder = Path.Combine(to, "props", id + "_" + slug);
            Directory.CreateDirectory(Path.Combine(folder, "textures"));
            var text = Encoding.UTF8.GetBytes(gltf.ToJsonString()).ToList();
            while (text.Count % 4 != 0) text.Add((byte)' ');
            int rest = 20 + length;
            using (var o = new BinaryWriter(File.Create(Path.Combine(folder, id + "_" + slug + ".glb"))))
            {
                o.Write(data, 0, 8);
                o.Write(20 + text.Count + data.Length - rest);
                o.Write(text.Count);
                o.Write(data, 16, 4);
                o.Write(text.ToArray());
                o.Write(data, rest, data.Length - rest);
            }
            File.WriteAllBytes(Path.Combine(folder, "textures", id + ".png"), GlbFile.Read(data).Image(0));

            var j = JsonNode.Parse(File.ReadAllText(Path.ChangeExtension(file, ".json")));
            var prop = new JsonObject
            {
                ["id"] = id, ["kind"] = "prop", ["name"] = name, ["mount"] = "wall", ["fallback_070_model"] = StandIn,
                ["tris"] = j["tris"].DeepClone(),
                ["door"] = new JsonObject
                {
                    ["scene"] = j["scene"].DeepClone(), ["place"] = j["place"].DeepClone(),
                    ["solid_note"] = "metres; x to the right as one stands before the door, y up from the ground, z out of the wall", ["solid"] = solid,
                },
                ["licence"] = j["licence"].DeepClone(), ["author"] = j["author"].DeepClone(), ["provenance"] = j["provenance"].DeepClone(),
            };
            if (j["size_m"]?["behind_wall"] is JsonNode into && (double)into > 0) prop["door"]["set_into"] = Math.Round((double)into, 3);
            File.WriteAllText(Path.Combine(folder, id + "_" + slug + ".json"), prop.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n") + "\n");
        }
    }
}
