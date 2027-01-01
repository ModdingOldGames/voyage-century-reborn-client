using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Models;
using OpenVCO.Formats;
using OpenVCO.Rendering;

namespace OpenVCO.ClientChecks
{
    /// <summary>A hat never moves a weapon in the hand (FistPoint): every face, every body, every head of the face, every hat.</summary>
    static class FistPointChecks
    {
        public static void Run(Action<bool, string> check, string client)
        {
            string factory = File.ReadAllText(Path.Combine(client, "OpenVCO", "Runtime", "Rendering", "ActorFactory.cs"));
            check(factory.Contains("FistPoint.Shift(loaded.Bare ?? loaded.Models, handBone)") && factory.Contains("FistPoint.Bare(look, bareHair)")
                && factory.Contains("int bare = hatOn ? HairStyle(face, hair) : style;") && factory.Contains("AppearanceKey(properties) + grip +")
                && factory.Contains("loaded.Bare?.AddRange("), "the figure measures the fist without its hat");
            string install = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH"), resource = install == null ? null : Path.Combine(install, "resource");
            if (resource == null || !Directory.Exists(resource)) { Console.WriteLine("skip  the grip under a hat: VCO_CLIENT_PATH names no 0.70 install"); return; }
            var resolver = new ActorResolver(new ResourceLocator(resource));
            var read = new Dictionary<string, GmModel>();
            List<(ActorPart, GmModel)> Parts(int rig, Func<string, int?> look)
            {
                var found = new List<(ActorPart, GmModel)>();
                foreach (var part in resolver.Resolve(rig, look).Parts)
                {
                    if (!read.TryGetValue(part.ModelPath, out var gm)) read[part.ModelPath] = gm = new GmModel { Labels = GmModel.Load(part.ModelPath).Labels }; // the meshes would fill the memory
                    found.Add((part, gm));
                }
                return found;
            }
            int[] Ids(string folder, string pattern) => Directory.GetFiles(Path.Combine(resource, "ini", "objects", folder), pattern)
                .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f), out int id) ? id : 0).Where(id => id > 0).OrderBy(id => id).ToArray();
            var bodies = Ids("", "340*.ini");
            var hats = Ids("hat", "4*.ini");
            check(bodies.Length > 300 && hats.Length > 50, $"the grip under a hat: {bodies.Length} bodies and {hats.Length} hats read");
            int looks = 0, moved = 0;
            float before = 0f;
            var faces = new SortedSet<int>();
            void Look(int face, int body, int hat, int bareHair, int hair, ref float worst)
            {
                int rig = face % 2 == 0 ? 3001002 : 3001001;
                Func<string, int?> Of(int head, int cap) => name => name == "Face" ? face : name == "BodyType" ? body : name == "Hair" ? head : name == "Hat" ? cap : 0;
                var bare = Parts(rig, Of(bareHair, 0));
                var worn = Parts(rig, Of(hair, hat));
                var measured = Parts(rig, FistPoint.Bare(Of(hair, hat), bareHair));
                foreach (int hand in new[] { 19, 24 })
                {
                    var want = FistPoint.Shift(bare, hand);
                    worst = Math.Max(worst, (FistPoint.Shift(measured, hand) - want).Length());
                    float old = (FistPoint.Shift(worn, hand) - want).Length();
                    looks++;
                    if (old > .001f) { moved++; faces.Add(face); before = Math.Max(before, old); }
                }
            }
            var all = Ids("", "310????.ini").Where(f => Parts(f % 2 == 0 ? 3001002 : 3001001, n => n == "Face" ? f : 0).Any(p => p.Item1.Visible)).ToArray();
            check(all.Length >= 30, $"the grip under a hat: {all.Length} faces read");
            foreach (int face in all)
            {
                float worst = 0f;
                foreach (int body in bodies.Where(b => b % 2 == face % 2))
                    for (int hair = 1; hair <= 2; hair++) Look(face, body, hats[0], 0, hair, ref worst);
                check(worst == 0f, $"face {face}: the grip under a hat is the grip without one in both hands, in all clothes ({worst * 100:0.0} cm)");
            }
            float byHat = 0f;
            foreach (int hat in hats) foreach (int face in new[] { 3101001, 3101002, 3101007 }) Look(face, face % 2 == 0 ? 3403001 : 3401001, hat, 0, 1, ref byHat);
            check(byHat == 0f, $"no hat of {hats.Length} moves the grip under a hat ({byHat * 100:0.0} cm)");
            check(moved > 0, $"the grip under a hat: {looks} grips compared; measured with the hat on, {moved} would move, up to {before * 100:0.0} cm, faces {string.Join(" ", faces)}");
        }
    }
}
