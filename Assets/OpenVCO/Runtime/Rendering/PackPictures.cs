using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenVCO.Rendering
{
    /// <summary>
    /// A character pack's model brings pictures the game never draws (relief, roughness): about 45 % of all the picture
    /// points of the packs, unpacked on the main thread and kept in memory. The head of the .glb is rewritten so that a tiny
    /// picture stands in their place. What is drawn, the base colours, stays as it is, and so does the file on the disk.
    /// </summary>
    public static class PackPictures
    {
        const string Tiny = "{\"mimeType\":\"image/png\",\"uri\":\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==\"}";

        /// <summary>Header and JSON chunk for a .glb whose remaining bytes follow from where the stream stands afterwards.
        /// Null when the file is not such a container: then it is read as it is.</summary>
        public static byte[] Head(Stream glb, out int left)
        {
            left = 0;
            var head = Read(glb, 20);
            if (head == null || BitConverter.ToUInt32(head, 0) != 0x46546C67 || BitConverter.ToUInt32(head, 4) != 2 || BitConverter.ToUInt32(head, 16) != 0x4E4F534A) return null;
            long total = BitConverter.ToUInt32(head, 8), length = BitConverter.ToUInt32(head, 12);
            if (total < 20 + length || total > int.MaxValue) return null;
            var json = Read(glb, (int)length);
            if (json == null) return null;
            string text = Encoding.UTF8.GetString(json), slim;
            try { slim = Without(text, out left); }
            catch (FormatException) { slim = text; left = 0; }
            var body = Encoding.UTF8.GetBytes(slim);
            int padded = (body.Length + 3) / 4 * 4;
            var made = new byte[20 + padded];
            Buffer.BlockCopy(head, 0, made, 0, 20);
            BitConverter.GetBytes((uint)(total - length + padded)).CopyTo(made, 8);
            BitConverter.GetBytes((uint)padded).CopyTo(made, 12);
            Buffer.BlockCopy(body, 0, made, 20, body.Length);
            for (int i = 20 + body.Length; i < made.Length; i++) made[i] = 0x20;
            return made;
        }

        static byte[] Read(Stream from, int count)
        {
            var data = new byte[count];
            for (int at = 0; at < count;)
            {
                int n = from.Read(data, at, count - at);
                if (n <= 0) return null;
                at += n;
            }
            return data;
        }

        /// <summary>The glTF text with every picture that is no material's base colour replaced.</summary>
        public static string Without(string json, out int left)
        {
            left = 0;
            var root = Members(json, 0);
            if (!root.TryGetValue("images", out var images) || !root.TryGetValue("textures", out var textures) || !root.TryGetValue("materials", out var materials)) return json;
            var sources = new List<int>();
            foreach (var t in Items(json, textures.from))
            {
                // a texture that names its picture in another way (an extension): nothing is touched
                if (!Members(json, t.from).TryGetValue("source", out var source)) return json;
                sources.Add(Int(json, source));
            }
            var drawn = new HashSet<int>();
            foreach (var m in Items(json, materials.from))
                if (Members(json, m.from).TryGetValue("pbrMetallicRoughness", out var pbr) && Members(json, pbr.from).TryGetValue("baseColorTexture", out var colour)
                    && Members(json, colour.from).TryGetValue("index", out var index) && Int(json, index) is int i && i >= 0 && i < sources.Count)
                    drawn.Add(sources[i]);
            var made = new StringBuilder(json.Length);
            int at = 0, n = 0;
            foreach (var (from, to) in Items(json, images.from))
            {
                if (!drawn.Contains(n++))
                {
                    made.Append(json, at, from - at).Append(Tiny);
                    at = to;
                    left++;
                }
            }
            return made.Append(json, at, json.Length - at).ToString();
        }

        static int Int(string json, (int from, int to) span)
            => int.Parse(json.Substring(span.from, span.to - span.from), NumberStyles.Integer, CultureInfo.InvariantCulture);

        static Dictionary<string, (int from, int to)> Members(string json, int at)
        {
            var all = new Dictionary<string, (int, int)>();
            at = Expect(json, at, '{');
            while (Peek(json, ref at) != '}')
            {
                int name = at;
                at = Skip(json, at);
                string key = json.Substring(name + 1, at - name - 2);
                at = Expect(json, at, ':');
                Peek(json, ref at);
                int from = at;
                at = Skip(json, at);
                all[key] = (from, at);
                if (Peek(json, ref at) == ',') { at++; Peek(json, ref at); }
            }
            return all;
        }

        static List<(int from, int to)> Items(string json, int start)
        {
            var all = new List<(int, int)>();
            int at = Expect(json, start, '[');
            while (Peek(json, ref at) != ']')
            {
                int from = at;
                at = Skip(json, at);
                all.Add((from, at));
                if (Peek(json, ref at) == ',') at++;
            }
            return all;
        }

        static char Peek(string json, ref int at)
        {
            while (at < json.Length && (json[at] is ' ' or '\t' or '\r' or '\n')) at++;
            return at < json.Length ? json[at] : throw new FormatException("the glTF text ends too early");
        }

        static int Expect(string json, int at, char what) => Peek(json, ref at) == what ? at + 1 : throw new FormatException(what + " expected in the glTF text");

        /// <summary>The place after the value that begins here.</summary>
        static int Skip(string json, int at)
        {
            char c = Peek(json, ref at);
            if (c == '"')
            {
                for (at++; at < json.Length && json[at] != '"'; at++) if (json[at] == '\\') at++;
                return at < json.Length ? at + 1 : throw new FormatException("an open text in the glTF text");
            }
            if (c is '{' or '[')
            {
                int depth = 0;
                while (at < json.Length)
                {
                    c = json[at];
                    if (c == '"') { at = Skip(json, at); continue; }
                    if (c is '{' or '[') depth++;
                    at++;
                    if ((c is '}' or ']') && --depth == 0) return at;
                }
                throw new FormatException("an open bracket in the glTF text");
            }
            int from = at;
            while (at < json.Length && !(json[at] is ',' or '}' or ']' or ' ' or '\t' or '\r' or '\n')) at++;
            return at > from ? at : throw new FormatException("a value expected in the glTF text");
        }
    }
}
