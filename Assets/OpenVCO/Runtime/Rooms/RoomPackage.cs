using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;

namespace OpenVCO.Rooms
{
    /// <summary>What may lie in Assets/StreamingAssets/Rooms, the folder a release ships: one folder a room with the files the game
    /// reads, its licence and where it comes from. The Unity build stops on a problem; the check tool's "roompackage" fills it.</summary>
    public static class RoomPackage
    {
        /// <summary>Numbers of test rooms: never released.</summary>
        public const int FirstTest = 1998900;
        /// <summary>Numbers of camps, and of test camps among them.</summary>
        public const int FirstCamp = 1997001, LastCamp = 1997999, FirstTestCamp = 1997900;
        public static bool IsTest(int number) => number >= FirstTest || number >= FirstTestCamp && number <= LastCamp;
        public const string Licence = "LICENSE.txt";

        /// <summary>The files of a room that are released, as paths inside its folder.</summary>
        public static List<string> Files(PlacesFile f) =>
            f.Pieces.Select(p => p.Glb).Append(f.Shell).Where(n => n.Length > 0).Distinct()
                .Concat(new[] { f.IsCamp ? RoomModel.CampName : RoomModel.PlacesName, f.Name + ".json", Licence }).ToList();

        /// <summary>Copies a room's released files. Its pictures go into Rooms/pictures, one file for all rooms that use it, named by the
        /// artist's picture; shrink may return a smaller one to be written under that name, or null for the picture as it is.</summary>
        public static void Copy(PlacesFile f, string folder, string target, Func<string, byte[], byte[]> shrink = null)
        {
            void Put(string to, byte[] bytes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.WriteAllBytes(to, bytes);
            }
            foreach (string rel in Files(f))
            {
                var bytes = File.ReadAllBytes(Path.Combine(folder, rel));
                if (rel.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                {
                    var glb = GlbFile.Read(bytes);
                    bytes = glb.WithoutImages(i =>
                    {
                        var picture = glb.Image(i) ?? throw new FormatException(rel + ": a picture outside the file; package from the delivery");
                        string key = SharedPictures.Key(picture), name = SharedPictures.Folder + key + ".png", to = RoomModel.PicturePath(target, name);
                        var small = shrink?.Invoke(key, picture);
                        if (small == null && File.Exists(to) && !File.ReadAllBytes(to).SequenceEqual(picture)) throw new FormatException($"{rel}: {name} is there already and is another picture (or one that was halved)");
                        if (small != null || !File.Exists(to)) Put(to, small ?? picture);
                        return name;
                    });
                }
                Put(Path.Combine(target, rel), bytes);
            }
        }

        /// <summary>The shared pictures the rooms of a folder name.</summary>
        public static HashSet<string> Wanted(string root)
        {
            var wanted = new HashSet<string>(StringComparer.Ordinal);
            foreach (string dir in Directory.GetDirectories(root).Where(d => Path.GetFileName(d) != "pictures"))
                foreach (string glb in Directory.GetFiles(dir, "*.glb", SearchOption.AllDirectories))
                    try { wanted.UnionWith(SharedPictures.Named(GlbFile.Read(File.ReadAllBytes(glb)))); }
                    catch (Exception e) when (e is IOException || e is FormatException) { } // Problems says it
            return wanted;
        }

        /// <summary>What is wrong with a room's papers, or null.</summary>
        public static string Papers(string folder, PlacesFile f)
        {
            if (!File.Exists(Path.Combine(folder, Licence))) return "no " + Licence;
            string file = Path.Combine(folder, f.Name + ".json");
            if (!File.Exists(file)) return $"no {f.Name}.json with \"licence\" and \"provenance\"";
            try
            {
                var j = JsonValue.Parse(File.ReadAllText(file));
                if (Array.IndexOf(ItemModelPackage.Licences, j["licence"].Text("")) < 0) return $"{f.Name}.json: licence \"{j["licence"].Text("")}\" is not one we can ship";
                if (j["provenance"].Count == 0) return f.Name + ".json: no provenance";
            }
            catch (FormatException e) { return f.Name + ".json: " + e.Message; }
            return null;
        }

        /// <summary>Everything that must not be released, one line each; empty when the folder is clean or not there.</summary>
        public static List<string> Problems(string root)
        {
            var bad = new List<string>();
            if (!Directory.Exists(root)) return bad;
            foreach (string file in Directory.GetFiles(root)) if (!Meta(file)) bad.Add(Path.GetFileName(file) + ": not part of a room");
            var numbers = new Dictionary<int, string>();
            foreach (string dir in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(dir);
                if (name == "pictures") continue;
                PlacesFile f;
                try { f = PlacesFile.Parse(File.ReadAllText(RoomModel.PlacesPath(dir))); }
                catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException) { bad.Add($"{name}: {Path.GetFileName(RoomModel.PlacesPath(dir))}: {e.Message}"); continue; }
                foreach (string p in f.Problems) bad.Add($"{name}: {p}");
                if (IsTest(f.Room)) bad.Add(name + ": a test room");
                if (numbers.TryGetValue(f.Room, out string other)) bad.Add($"{name}: has the number of {other}"); else numbers[f.Room] = name;
                if (Papers(dir, f) is string papers) bad.Add($"{name}: {papers}");
                var wanted = new HashSet<string>(Files(f), StringComparer.OrdinalIgnoreCase);
                foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(dir.Length).TrimStart('/', '\\').Replace('\\', '/');
                    if (Meta(file)) continue;
                    if (!wanted.Remove(rel)) { bad.Add($"{name}/{rel}: the game does not read it"); continue; }
                    if (!rel.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var glb = GlbFile.Read(File.ReadAllBytes(file));
                        if (glb.Generator.IndexOf(ItemModelPackage.DumpGenerator, StringComparison.OrdinalIgnoreCase) >= 0) bad.Add($"{name}/{rel}: an OpenVCO.Dump export of a 0.70 model");
                        if (glb.Json["images"].Items().Any(i => i["bufferView"].Exists)) bad.Add($"{name}/{rel}: holds its own copy of a picture; package it with \"roompackage\"");
                    }
                    catch (Exception e) when (e is IOException || e is FormatException) { bad.Add($"{name}/{rel}: {e.Message}"); }
                }
                foreach (string rel in wanted.Where(w => w.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))) bad.Add($"{name}/{rel}: missing");
            }
            SharedPictures.Problems(root, Wanted(root), bad);
            return bad;
        }

        static bool Meta(string file) => file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase);
    }
}
