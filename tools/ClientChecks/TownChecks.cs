using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Models;
using OpenVCO.World.Town;

namespace OpenVCO.ClientChecks
{
    /// <summary>The townsfolk's model lists (TownCultures): only fully dressed children, and no child among the grown-ups.</summary>
    static class TownChecks
    {
        /// <summary>The barely dressed child models of 0.70, with the numbers of their texture variants.</summary>
        static readonly int[] Never = { 3203005, 3205015, 3206015, 3207015 };

        public static void Run(Action<bool, string> check)
        {
            foreach (int id in Never) check(!TownCultures.DressedChildren.Contains(id), "child model " + id + " is not on the list of dressed children");
            var pools = TownCultures.AllPools().ToList();
            var all = new HashSet<int>(TownCultures.AllModels());
            check(!Never.Any(all.Contains), "no list of any town holds a barely dressed child");
            for (int i = 0; i < pools.Count; i++)
            {
                var p = pools[i];
                check(p.Guards.Length == 1 && TownCultures.Soldiers.Contains(p.Guards[0]), "pool " + i + ": the watch wears one uniform, a town soldier's");
                check(p.Children.Length > 0 && p.Children.All(TownCultures.DressedChildren.Contains), "pool " + i + ": has children, all fully dressed");
                var grown = new[] { p.Men, p.Women, p.Workers, p.Gentry, p.Guards, p.Dancers }.SelectMany(l => l).ToList();
                check(!grown.Any(TownCultures.DressedChildren.Contains), "pool " + i + ": no child among the grown-ups");
            }
            check(new TownCultures.Pool { Children = new[] { 3203005, 3202007, 3205015, 3201003 } }.Children.SequenceEqual(new[] { 3202007 }), "a model that is not on the list cannot get into a children's list");

            Day(check);
            Lamps(check);

            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string models = client == null ? null : Path.Combine(client, "resource", "MODELS", "object");
            if (models == null || !Directory.Exists(models)) { Console.WriteLine("skip  heights of the models: VCO_CLIENT_PATH names no 0.70 install"); return; }
            var wrong = new List<string>();
            foreach (int id in all)
            {
                float h = Height(models, id);
                if (h > 0f && h < 1.375f != TownCultures.DressedChildren.Contains(id)) wrong.Add(id + " " + h.ToString("0.00"));
            }
            check(wrong.Count == 0, "everybody whose mesh is under 1.375 m is a listed child, everybody else is not" + (wrong.Count > 0 ? ": " + string.Join(", ", wrong) : ""));
            Hands(check, models, all);
        }

        /// <summary>The street lamps' clock (LampClock): none by day, all at night, one after another at dusk and dawn, all in a storm.</summary>
        static void Lamps(Action<bool, string> check)
        {
            var places = Enumerable.Range(0, 40).Select(i => LampClock.Place(i * 13.7f - 200f, i * i * 1.9f - 90f)).ToList();
            int Lit(float hour, float storm = 0f) => places.Count(p => LampClock.Lit(p, hour, storm));
            check(places.Min() < .15f && places.Max() > .85f && places.Distinct().Count() > 35, "every lamp has its own place in the row");
            check(Lit(6f) == 0 && Lit(12f) == 0 && Lit(17.9f) == 0, "no street lamp burns by day");
            check(Lit(20f) == 40 && Lit(0f) == 40 && Lit(4f) == 40, "every street lamp burns at night");
            check(Lit(19f) > 8 && Lit(19f) < 32 && Lit(5f) > 8 && Lit(5f) < 32, "half way through dusk and dawn some burn and some do not");
            int jump = 0;
            for (int i = 0; i < 1440; i++) jump = Math.Max(jump, Math.Abs(Lit((i + 1) / 60f) - Lit(i / 60f)));
            check(jump <= 4, "never more than a tenth of the lamps change in one second: " + jump + " of 40");
            check(Lit(12f, 1f) == 40 && Lit(12f, .5f) > 8 && Lit(12f, .5f) < 32, "a thunderstorm by day lights them one after another");
        }

        /// <summary>The day of a town (TownDay): full by day, quiet but not dead at night, and never a jump from one minute to the next.</summary>
        static void Day(Action<bool, string> check)
        {
            check(TownDay.Streets(12f) == 1f && TownDay.Streets(15f) == 1f, "the streets are full at noon and in the afternoon");
            check(TownDay.Streets(2f) > .1f && TownDay.Streets(2f) < .3f, "at two in the morning a few people are left, not none");
            check(TownDay.Taverns(20f) > 1.2f && TownDay.Taverns(20f) > 2f * TownDay.Taverns(9f), "the taverns are fullest in the evening");
            float street = 0f, tavern = 0f;
            for (int i = 0; i < 1440; i++)
            {
                float a = i / 60f, b = (i + 1) / 60f; // one real second
                street = Math.Max(street, Math.Abs(TownDay.Streets(b) - TownDay.Streets(a)));
                tavern = Math.Max(tavern, Math.Abs(TownDay.Taverns(b) - TownDay.Taverns(a)));
            }
            check(street * 20f < .2f && tavern * 12f < .2f, "of twenty people less than one leaves or comes in five seconds: " + street.ToString("0.0000") + ", " + tavern.ToString("0.0000") + " a second");
            bool kids = false, evening = true, drunk = false, dark = true;
            for (float h = 0f; h < 24f; h += .05f)
            {
                if ((h >= 18f || h < 7.9f) && TownDay.ChildrenOut(h)) kids = true;
                if (h > 5f && h < 20f && TownDay.Drunks(h) > 0) drunk = true;
                if ((h >= 19f || h < 5f) && !TownDay.Lanterns(h)) dark = false;
                if (h > 9f && h < 17f && (!TownDay.ChildrenOut(h) || TownDay.Lanterns(h) || !TownDay.BirdsOut(h) || !TownDay.DogsOut(h))) evening = false;
            }
            check(!kids, "no child is out from dusk to morning");
            check(!drunk, "no drunk is about by day");
            check(dark, "the lanterns burn all night");
            check(evening, "by day: children, birds and dogs, no lanterns");
            check(TownDay.InRain(0f) == 1f && TownDay.InRain(.5f) < 1f && TownDay.InRain(1f) < TownDay.InRain(.5f) && TownDay.InRain(1f) > .3f, "rain thins the streets, heavy rain more");
        }

        /// <summary>Nobody of any town list has a stick, sword, basket or fan of the mesh in a hand once TownHandItems has been through it,
        /// and the list of those who had one is complete: whatever job, load, parasol, lantern or prayer comes, the hands are free.</summary>
        static void Hands(Action<bool, string> check, string folder, HashSet<int> all)
        {
            var holders = new List<int>(); var still = new List<string>(); var odd = new List<string>();
            foreach (int id in all)
            {
                string path = FileOf(folder, id);
                if (path == null) continue;
                var gm = GmModel.Load(path);
                int taken = 0; float far = 0f; int left = 0, right = 0;
                foreach (var o in gm.Objects)
                {
                    if (o.TriangleCount <= 0 || !o.IsVisible) continue;
                    var b = gm.Buffers[o.BufferIndex];
                    if (b.BoneIndices == null || b.BlendWeights == null) continue;
                    var tris = gm.ObjectTriangles(o).SelectMany(t => new[] { t.A, t.B, t.C }).ToArray();
                    foreach (var name in new[] { "s_weapon", "s_weapon2" })
                    {
                        var hand = gm.Labels.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                        if (hand == null || hand.BoneIndex <= 0) continue;
                        int bone = hand.BoneIndex; var at = hand.Position;
                        float Weight(int v)
                        {
                            float w = Math.Min(1f, Math.Max(0f, b.BlendWeights[v]));
                            bool x = b.BoneIndices[v * 4] == bone || b.BoneIndices[v * 4] == bone + 1, y = b.BoneIndices[v * 4 + 1] == bone || b.BoneIndices[v * 4 + 1] == bone + 1;
                            return (x ? w : 0f) + (y ? 1f - w : 0f);
                        }
                        var held = TownHandItems.Held(tris, b.Positions.Length, v => (b.Positions[v].X, b.Positions[v].Y, b.Positions[v].Z), Weight, (at.X, at.Y, at.Z));
                        var pieces = TownHandItems.Held(tris, b.Positions.Length, v => (b.Positions[v].X, b.Positions[v].Y, b.Positions[v].Z), Weight, (at.X, at.Y, at.Z), 0f);
                        for (int i = 0; i < held.Length; i++)
                        {
                            if (held[i]) { taken++; continue; }
                            if (pieces[i]) { if (name == "s_weapon") right++; else left++; }
                            for (int k = 0; k < 3; k++)
                            {
                                int v = tris[i * 3 + k];
                                if (Weight(v) < .8f) continue;
                                far = Math.Max(far, System.Numerics.Vector3.Distance(b.Positions[v], at));
                            }
                        }
                    }
                }
                if (taken > 0) holders.Add(id);
                if (far > TownHandItems.Reach) still.Add(id + " " + far.ToString("0.00"));
                if (Math.Abs(left - right) > 4) odd.Add(id + " " + left + "/" + right);
            }
            check(holders.All(TownHandItems.Models.Contains) && TownHandItems.Models.All(id => holders.Contains(id) || !all.Contains(id)), "TownHandItems lists everybody with something built into a hand: " + string.Join(", ", holders));
            check(still.Count == 0, "without it nobody's hand reaches further than a hand" + (still.Count > 0 ? ": " + string.Join(", ", still) : ""));
            check(odd.Count == 0, "what is left loose in the hands is the same on both sides (bracelets, cuffs), so nothing small is held in one" + (odd.Count > 0 ? ": " + string.Join(", ", odd) : ""));
        }

        static string FileOf(string folder, int id)
        {
            foreach (int k in new[] { id, id - 1000, id - 2000 }) { string path = Path.Combine(folder, k + ".GM"); if (File.Exists(path)) return path; }
            return null;
        }

        static float Height(string folder, int id)
        {
            // 3206xxx and 3207xxx are the 3205xxx meshes in other clothes
            foreach (int k in new[] { id, id - 1000, id - 2000 })
            {
                string path = Path.Combine(folder, k + ".GM");
                if (!File.Exists(path)) continue;
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var b in GmModel.Load(path).Buffers) foreach (var v in b.Positions) { lo = Math.Min(lo, v.Y); hi = Math.Max(hi, v.Y); }
                return hi - lo;
            }
            return 0f;
        }
    }
}
