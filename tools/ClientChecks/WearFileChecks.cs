using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The places of the put-away weapons (World/WeaponsAway): Z works only with these files, and every kind of weapon needs its place on both captains.</summary>
    static class WearFileChecks
    {
        public static void Run(Action<bool, string> check, string assets)
        {
            string folder = Path.Combine(assets, "StreamingAssets", "OpenVCO");
            JsonElement Read(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, name))).RootElement;
            foreach (var (files, kinds) in new[]
            {
                ("wear", new[] { "sword", "sabre", "greatsword", "axe1", "axe", "polearm", "tool", "gun", "pistol", "longpistol" }),
                ("wear_left", new[] { "Ldagger", "Lsabre", "Lpistol" }), ("wear_newaxes", new[] { "axe", "polearm" }),
            })
            {
                foreach (string sex in new[] { "man", "woman" })
                {
                    var places = Read(files + "." + sex + ".json").GetProperty("places");
                    var missing = kinds.Where(k => !places.TryGetProperty(k, out _)).ToList();
                    check(missing.Count == 0, $"put away, {files}.{sex}: every kind has its place" + (missing.Count == 0 ? "" : ", but not " + string.Join(", ", missing)));
                }
                var pushes = Read(files + "_push_pose.json");
                check(kinds.All(k => pushes.TryGetProperty(k, out var outfits) && outfits.EnumerateObject().Count() >= 110), $"put away, {files}: each kind knows the outfits");
            }
            foreach (string clips in new[] { "wear_draw_hip", "wear_draw_back", "offhand_blade", "offhand_pistol" })
                foreach (string sex in new[] { "man", "woman" })
                {
                    var made = Read(clips + "." + sex + ".json").GetProperty("clips");
                    check(made.TryGetProperty("draw", out _) && made.TryGetProperty("put_away", out _), $"put away, {clips}.{sex}: drawing and putting away are there");
                }
            // a file of the newer movement set stands for the common one as a whole: what it lacks would count as 0, or stop an arm
            foreach (string own in Directory.GetFiles(folder, "*.new.json").Select(Path.GetFileName))
            {
                string common = own.Replace(".new.json", ".json");
                if (common == ModelPush) continue; // only the models that need it
                bool there = File.Exists(Path.Combine(folder, common));
                var lacks = there ? Lacking(Read(common), Read(own), common.StartsWith("offhand", StringComparison.Ordinal) || common.StartsWith("wear_draw", StringComparison.Ordinal) ? "clips" : common.Contains("_push_pose") ? null : "places").ToList() : null;
                check(there && lacks.Count == 0, $"put away, {own}: " + (!there ? "there is no " + common : "has all that " + common + " has" + (lacks.Count == 0 ? "" : ", but not " + string.Join(", ", lacks.Take(8)))));
            }
            foreach (string file in new[] { ModelPush, ModelPush.Replace(".json", ".new.json") }.Where(f => File.Exists(Path.Combine(folder, f))))
            {
                var wrong = Read(file).EnumerateObject().Where(m => !Regex.IsMatch(m.Name, "^49[0-9]{5}$") || !Understood(m.Value)).Select(m => m.Name).ToList();
                check(wrong.Count == 0, $"put away, {file}: models with push and pitch, or one pair for each posture" + (wrong.Count == 0 ? "" : ", but not " + string.Join(", ", wrong)));
            }
            // OffhandArm.ReadArm refuses a file whose collar bone is far from the skeleton's: that must not happen in either movement set
            foreach (var moves in CaptainMoves.All("axes of the arm's movements"))
                foreach (string kind in new[] { "offhand_blade", "offhand_pistol", "wear_draw_hip", "wear_draw_back" })
                {
                    string name = kind + "." + moves.Sex + ".json", own = name.Replace(".json", ".new.json");
                    if (moves.Modern && File.Exists(Path.Combine(folder, own))) name = own;
                    var file = Read(name);
                    int bone = kind.StartsWith("offhand", StringComparison.Ordinal) ? 21 : 14;
                    int place = file.GetProperty("bones").EnumerateArray().Select(b => b.GetInt32()).ToList().IndexOf(bone);
                    if (place < 0) continue;
                    var rest = Quaternion.Normalize(moves.Skeleton.Animation.Rotations[bone][0]);
                    double most = 0;
                    foreach (var clip in file.GetProperty("clips").EnumerateObject().Where(c => !c.Name.StartsWith("draw", StringComparison.Ordinal) && !c.Name.StartsWith("put_away", StringComparison.Ordinal)))
                    {
                        var q = clip.Value.GetProperty("frames")[0][place].EnumerateArray().Select(v => v.GetSingle()).ToArray();
                        most = Math.Max(most, 2 * Math.Acos(Math.Min(1, Math.Abs(Quaternion.Dot(rest, Quaternion.Normalize(new Quaternion(q[0], q[1], q[2], q[3])))))) * 180 / Math.PI);
                    }
                    check(most <= OtherSide.SameAxes, $"{name} fits {moves.File}: the collar bone is {most:0} degrees off its first frame");
                }
            check(Read("wear_newaxes_models.json").GetProperty("models").GetArrayLength() == 10, "put away: the ten axes with the leaning shaft are named");
        }

        const string ModelPush = "wear_model_push.json";

        /// <summary>The kinds and their outfits, or the places or clips, that only the first one has.</summary>
        static IEnumerable<string> Lacking(JsonElement common, JsonElement own, string part)
        {
            if (part != null) { common = common.GetProperty(part); if (!own.TryGetProperty(part, out own)) { yield return part; yield break; } }
            foreach (var kind in common.EnumerateObject())
                if (!own.TryGetProperty(kind.Name, out var other)) yield return kind.Name;
                else if (part == null && kind.Value.ValueKind == JsonValueKind.Object)
                    foreach (var outfit in kind.Value.EnumerateObject())
                        if (!other.TryGetProperty(outfit.Name, out _)) yield return kind.Name + " " + outfit.Name;
        }

        static bool Understood(JsonElement lie)
        {
            if (lie.ValueKind != JsonValueKind.Object) return false;
            var names = lie.EnumerateObject().ToList();
            bool Pair(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.EnumerateObject().All(n => n.Name is "push" or "pitch" && n.Value.ValueKind == JsonValueKind.Number);
            return Pair(lie) || names.All(n => n.Name is "stand" or "battle" or "walk" or "run" or "sit" && Pair(n.Value));
        }
    }
}
