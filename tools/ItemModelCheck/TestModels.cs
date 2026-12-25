using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.ItemModelCheck
{
    /// <summary>
    /// Procedural stand-ins, one of each kind, to test the loader and this check before a real delivery exists: a sabre, a
    /// cocked hat with three dyes, a coat pair, a two-masted galley and a notice board, plus damaged files. All drawn from
    /// numbers in this file. Their ids are the reserved test ids (ItemModelIds.IsTest), which the build refuses.
    /// </summary>
    static class TestModels
    {
        public const int Sabre = 4949901, Hat = 4989901, CoatMale = 3499901, CoatFemale = 3499902, Ship = 2019901, Board = 4994901, Parasol = 4995901;
        public const int BrokenSabre = 4949902, BrokenHat = 4989902, BrokenCoat = 3499903, FiveBoneCoat = 3499904, BrokenShip = 2019902;

        static string _root;

        public static void Write(string root, string client)
        {
            _root = root;
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "LICENSE.txt"), "CC0 1.0. Procedural test models of tools/ItemModelCheck. Not for release.\n");
            File.WriteAllText(Path.Combine(root, "CHANGELOG.md"), "- test models written by ItemModelCheck testmodels\n");
            WriteSabre();
            WriteHat();
            if (client != null)
            {
                WriteCoat(CoatMale, client, "man");
                WriteCoat(CoatFemale, client, "woman");
                WriteCoat(FiveBoneCoat, client, "woman");
            }
            else Console.WriteLine("no 0.70 install found (--client): the coat pair needs its rig and was not written");
            WriteShip();
            WriteBoard();
            WriteParasol();
            WriteBroken();
        }

        static float Noise(float x, float y) { float n = MathF.Sin(x * 127.1f + y * 311.7f) * 43758.547f; return n - MathF.Floor(n); }
        static (float, float, float, float) Shade((float R, float G, float B) c, float k) => (c.R * k, c.G * k, c.B * k, 1f);

        static void Save(int id, string slug, string sub, GlbWriter glb, string json, int size, params Func<float, float, (float, float, float, float)>[] paints)
        {
            string name = sub == "ships" ? id.ToString(CultureInfo.InvariantCulture) : id + "_" + slug;
            string dir = Path.Combine(_root, sub, id + "_" + slug);
            Directory.CreateDirectory(Path.Combine(dir, "textures"));
            var bytes = glb.ToArray();
            File.WriteAllBytes(Path.Combine(dir, name + ".glb"), bytes);
            int tris = Tris(bytes);
            File.WriteAllText(Path.Combine(dir, name + ".json"), "{ " + json.Replace("@TRIS", tris.ToString(CultureInfo.InvariantCulture))
                + $", \"id\": {id}, \"texture\": [{size},{size}], \"variants\": {paints.Length}, \"licence\": \"CC0-1.0\", \"author\": \"ItemModelCheck\", \"provenance\": [\"procedural: tools/ItemModelCheck/TestModels.cs\"] }}\n");
            for (int i = 0; i < paints.Length; i++) File.WriteAllBytes(Path.Combine(dir, "textures", id + (i > 0 ? "_c" + i : "") + ".png"), PngWriter.Rgba(size, size, paints[i]));
        }

        static int Tris(byte[] glb)
        {
            var g = OpenVCO.ItemModels.GlbFile.Read(glb);
            return g.Json["meshes"].Items().Sum(m => m["primitives"].Items().Sum(p => g.Json["accessors"][p["indices"].Int()]["count"].Int() / 3));
        }

        // ---- sabre ------------------------------------------------------------------------------------------------

        static GlbWriter SabreGlb(byte[] png, float scale = 1f)
        {
            var s = new Shape();
            // blade: thick back on -X, the edge a single row on +X, bowed towards the edge; texture u along the blade
            const int n = 14;
            Vector3 Blade(int k, float f)
            {
                float t = k / (float)(n - 1), z = 0.12f + 0.78f * t, w = 0.018f * (1f - 0.85f * MathF.Pow(t, 4f)), x = 0.055f * MathF.Sin(MathF.PI * t) - 0.01f;
                return f < 0.3f ? new Vector3(x + w, 0, z) : new Vector3(x - w, f < 0.6f ? 0.004f : -0.004f, z);
            }
            s.Tube(n, 3, Blade, null, true, true, 0.02f, 0.02f, 0.48f, 0.98f);
            // grip through the fist, pommel, guard plate and knuckle bow on the edge side
            Vector3 Ring(Vector3 c, float rx, float ry, float f) => c + new Vector3(MathF.Cos(f * MathF.Tau) * rx, MathF.Sin(f * MathF.Tau) * ry, 0);
            s.Tube(4, 8, (k, f) => Ring(new Vector3(0, 0, -0.07f + 0.055f * k), 0.014f, 0.011f, f), null, true, true, 0.52f, 0.02f, 0.98f, 0.4f);
            s.Tube(3, 8, (k, f) => Ring(new Vector3(0, 0, -0.095f + 0.0125f * k), k == 1 ? 0.021f : 0.013f, k == 1 ? 0.019f : 0.012f, f), null, true, true, 0.52f, 0.5f, 0.98f, 0.7f);
            s.Box(new Vector3(-0.035f, -0.02f, 0.095f), new Vector3(0.055f, 0.02f, 0.115f), 0.52f, 0.72f, 0.98f, 0.98f);
            s.Tube(6, 5, (k, f) =>
            {
                float a = MathF.PI * k / 5f;
                var c = new Vector3(0.015f + 0.045f * MathF.Sin(a), 0, 0.1f - 0.18f * k / 5f);
                return c + new Vector3(MathF.Cos(f * MathF.Tau) * 0.005f, MathF.Sin(f * MathF.Tau) * 0.007f, 0);
            }, null, false, false, 0.52f, 0.5f, 0.98f, 0.7f);
            for (int i = 0; i < s.Pos.Count; i++) s.Pos[i] *= scale;
            var g = new GlbWriter();
            g.Node(Sabre.ToString(), mesh: g.Mesh(Sabre.ToString(), (s, g.Material("sabre", png))));
            int group = g.Node("paticles_equip");
            g.Node("blade1_b", group, new Vector3(0, 0, 0.2f) * scale);
            g.Node("blade1_e", group, new Vector3(-0.01f, 0, 0.9f) * scale);
            g.Node("s_attack1", group, new Vector3(0.05f, 0, 0.6f) * scale);
            return g;
        }

        static (float, float, float, float) SabrePaint(float u, float v)
        {
            float k = 0.9f + 0.1f * Noise(MathF.Floor(u * 128), MathF.Floor(v * 128));
            if (u < 0.5f) return Shade((0.72f, 0.75f, 0.8f), k * (0.75f + 0.25f * MathF.Sin(u * 12.5f)));
            if (v < 0.45f) return Shade((0.25f, 0.12f, 0.07f), k * (0.7f + 0.3f * MathF.Abs(MathF.Sin(v * 90f))));
            return Shade((0.8f, 0.62f, 0.22f), k);
        }

        const string WeaponJson = "\"kind\": \"weapon\", \"slot\": \"RightHand\", \"sex\": \"unisex\", \"stance\": 2, \"longGun\": null, \"edge\": \"+X\", \"hand\": \"s_weapon\", \"wraps\": false, \"tris\": @TRIS, \"item_keys\": [], \"fallback_070_model\": 4000209";

        static void WriteSabre() => Save(Sabre, "test-sabre", "", SabreGlb(PngWriter.Rgba(256, 256, SabrePaint)), WeaponJson, 256, SabrePaint);

        // ---- hat --------------------------------------------------------------------------------------------------

        static void WriteHat()
        {
            Func<float, float, (float, float, float, float)> Paint((float, float, float) felt) => (u, v) =>
            {
                float k = 0.85f + 0.15f * Noise(MathF.Floor(u * 64), MathF.Floor(v * 64));
                return v > 0.44f && v < 0.5f ? Shade((0.85f, 0.68f, 0.25f), k) : Shade(felt, k * (v < 0.5f ? 0.8f + 0.4f * v : 1f));
            };
            var paints = new[] { Paint((0.12f, 0.16f, 0.32f)), Paint((0.45f, 0.08f, 0.08f)), Paint((0.1f, 0.3f, 0.14f)) };
            var s = new Shape();
            // brim turned up at the sides, then the crown, one closed tube from under the brim to the top
            var r = new[] { 0.13f, 0.2f, 0.205f, 0.145f, 0.14f, 0.13f, 0.08f };
            var y = new[] { 0.02f, 0.03f, 0.036f, 0.036f, 0.12f, 0.19f, 0.21f };
            s.Tube(r.Length, 16, (k, f) =>
            {
                float a = f * MathF.Tau, up = k == 1 || k == 2 ? 0.06f * MathF.Cos(a) * MathF.Cos(a) : 0f;
                return new Vector3(MathF.Cos(a) * r[k] * (k == 1 || k == 2 ? 0.8f : 0.92f), y[k] + up, MathF.Sin(a) * r[k] * 1.08f);
            }, null, false, true, 0, 0.98f, 1, 0.02f);
            var g = new GlbWriter();
            g.Node(Hat.ToString(), mesh: g.Mesh(Hat.ToString(), (s, g.Material("felt", PngWriter.Rgba(128, 128, paints[0])))));
            Save(Hat, "test-hat", "", g, "\"kind\": \"hat\", \"slot\": \"Hat\", \"sex\": \"unisex\", \"wraps\": false, \"tris\": @TRIS, \"item_keys\": [], \"fallback_070_model\": 4000192", 128, paints);
        }

        // ---- coat -------------------------------------------------------------------------------------------------

        static Skeleton Rig(string client, string name) => new Skeleton(AnFile.Load(Path.Combine(client, "resource/animation", name + ".an")), BonFile.Load(Path.Combine(client, "resource/animation", name + ".bon")));

        static void WriteCoat(int id, string client, string rigName)
        {
            var rig = Rig(client, rigName);
            var p = rig.BindWorld.Select(m => m.Translation).ToArray();
            bool female = id % 2 == 0;
            var cloth = new Shape();
            var skin = new Shape();
            // skirt, waist, chest, collar: rings up the spine, bound to the two nearest spine bones
            var spine = new[] { 2, 3, 12, 13, 14 };
            (int, int, float) Spine(float yy)
            {
                for (int i = 0; i + 1 < spine.Length; i++)
                {
                    float a = p[spine[i]].Y, b = p[spine[i + 1]].Y;
                    if (yy <= a) return (spine[i], spine[i], 1f);
                    if (yy < b) return (spine[i], spine[i + 1], 1f - (yy - a) / (b - a));
                }
                return (14, 14, 1f);
            }
            float hip = p[2].Y, neck = p[14].Y;
            var ys = new[] { hip - 0.36f, hip - 0.2f, hip - 0.05f, hip + 0.08f, hip + 0.2f, hip + 0.32f, p[13].Y, neck - 0.05f, neck, neck + 0.03f };
            var rx = female ? new[] { 0.23f, 0.21f, 0.19f, 0.14f, 0.145f, 0.17f, 0.16f, 0.1f, 0.062f, 0.06f } : new[] { 0.22f, 0.2f, 0.175f, 0.16f, 0.17f, 0.19f, 0.19f, 0.12f, 0.075f, 0.072f };
            cloth.Tube(ys.Length, 16, (k, f) => new Vector3(MathF.Cos(f * MathF.Tau) * rx[k], ys[k], p[12].Z + MathF.Sin(f * MathF.Tau) * rx[k] * 0.7f),
                k => k < 2 ? (2, 2, 1f) : Spine(ys[k]), false, false, 0.02f, 0.72f, 0.98f, 0.02f);
            // a tube along a bone chain
            void Limb(Shape s, int[] chain, float[] radius, float v0, float v1, Vector3? end = null)
            {
                var path = new List<(Vector3 At, int A, int B, float W, float R)>();
                for (int i = 0; i + 1 < chain.Length; i++)
                    for (int k = 0; k < 4; k++)
                    {
                        float t = k / 4f;
                        int before = i > 0 ? chain[i - 1] : chain[i];
                        // blend over the joint: half and half on it, all the own bone from a quarter on
                        path.Add((Vector3.Lerp(p[chain[i]], p[chain[i + 1]], t), before, chain[i], k == 0 ? 0.5f : 0f, radius[i] + (radius[i + 1] - radius[i]) * t));
                    }
                int last = chain[chain.Length - 1];
                path.Add((end ?? p[last], chain[chain.Length - 2], last, 0.5f, radius[radius.Length - 1]));
                s.Tube(path.Count, 8, (k, f) =>
                {
                    var dir = Vector3.Normalize(path[Math.Min(k + 1, path.Count - 1)].At - path[Math.Max(k - 1, 0)].At);
                    var side = Vector3.Normalize(Vector3.Cross(dir, Math.Abs(dir.Z) > 0.8f ? Vector3.UnitY : Vector3.UnitZ));
                    var other = Vector3.Cross(side, dir);
                    return path[k].At + (side * MathF.Cos(f * MathF.Tau) + other * MathF.Sin(f * MathF.Tau)) * path[k].R;
                }, k => (path[k].A, path[k].B, path[k].W), true, true, 0.02f, v0, 0.98f, v1);
            }
            foreach (int side in new[] { 0, 1 })
            {
                int leg = side == 0 ? 4 : 8, arm = side == 0 ? 17 : 22;
                Limb(cloth, new[] { leg, leg + 1, leg + 2 }, new[] { 0.085f, 0.06f, 0.045f }, 0.74f, 0.96f);
                Limb(cloth, new[] { arm, arm + 1, arm + 2 }, new[] { 0.062f, 0.05f, 0.045f }, 0.5f, 0.7f);
                // shoe: sole on the ground, toes ahead of the ankle
                var ankle = p[leg + 2]; var toe = p[leg + 3];
                cloth.Tube(4, 8, (k, f) =>
                {
                    float t = k / 3f, h = k == 0 ? 0.05f : 0.05f - 0.03f * t;
                    var c = new Vector3(ankle.X + (toe.X - ankle.X) * t, h, ankle.Z - 0.05f + (toe.Z - ankle.Z + 0.1f) * t);
                    return c + new Vector3(MathF.Cos(f * MathF.Tau) * 0.042f, MathF.Sin(f * MathF.Tau) * h, 0);
                }, k => k < 2 ? (leg + 2, leg + 2, 1f) : (leg + 3, leg + 3, 1f), true, true, 0.02f, 0.97f, 0.98f, 0.99f);
                // fist round the finger point
                var hand = p[arm + 2]; var fist = p[arm + 3];
                skin.Tube(5, 8, (k, f) =>
                {
                    float t = k / 4f, r = 0.02f + 0.026f * MathF.Sin(MathF.PI * MathF.Min(1f, t + 0.12f));
                    return Vector3.Lerp(hand, fist + (fist - hand) * 0.25f, t) + new Vector3(MathF.Cos(f * MathF.Tau) * r * 0.7f, 0, MathF.Sin(f * MathF.Tau) * r);
                }, k => k < 2 ? (arm + 2, arm + 2, 1f) : (arm + 3, arm + 3, 1f), true, true, 0.05f, 0.05f, 0.95f, 0.95f);
            }
            Func<float, float, (float, float, float, float)> Paint((float, float, float) c, (float, float, float) trim) => (u, v) =>
            {
                float k = 0.8f + 0.2f * Noise(MathF.Floor(u * 256), MathF.Floor(v * 256));
                if (v > 0.96f) return Shade((0.12f, 0.08f, 0.06f), k);
                if (v > 0.73f) return Shade((0.75f, 0.72f, 0.65f), k);
                bool front = v < 0.72f && MathF.Abs(u - 0.26f) < 0.012f, cuff = v > 0.67f && v < 0.7f;
                return Shade(front || cuff ? trim : c, k);
            };
            var paints = new[] { Paint((0.1f, 0.15f, 0.38f), (0.85f, 0.68f, 0.25f)), Paint((0.5f, 0.08f, 0.08f), (0.9f, 0.88f, 0.8f)) };
            var g = new GlbWriter { FiveBones = id == FiveBoneCoat };
            // joints as Blender leaves them: not in index order (the loader goes by name)
            int armature = g.Node("Armature");
            var nodes = new int[26];
            void Joint(int b, int parent)
            {
                Matrix4x4 local = rig.BindWorld[b];
                if (b > 0 && Matrix4x4.Invert(rig.BindWorld[rig.Parents[b]], out var inv)) local *= inv;
                nodes[b] = g.Node(b == 0 ? id + "_root" : "bone" + b, parent, local.Translation, Quaternion.CreateFromRotationMatrix(local));
                for (int c = 25; c > 0; c--) if (rig.Parents[c] == b) Joint(c, nodes[b]);
            }
            Joint(0, armature);
            var order = Enumerable.Range(0, 26).OrderBy(b => nodes[b]).ToArray();
            foreach (var s in new[] { cloth, skin }) for (int i = 0; i < s.Skin.Count; i++) { var w = s.Skin[i]; s.Skin[i] = (Array.IndexOf(order, w.A), Array.IndexOf(order, w.B), w.W); }
            int sk = g.Skin(order.Select(b => nodes[b]).ToArray(), order.Select(b => rig.BindWorld[b]).ToArray());
            var hands = PngWriter.Rgba(64, 64, (u, v) => Shade((0.85f, 0.64f, 0.5f), 0.9f + 0.1f * Noise(MathF.Floor(u * 32), MathF.Floor(v * 32))));
            int mesh = g.Mesh(id.ToString(), true, (cloth, g.Material("coat", PngWriter.Rgba(512, 512, paints[0]))), (skin, g.Material("hand_skin", hands)));
            g.Node(id.ToString(), armature, mesh: mesh, skin: sk);
            foreach (int b in new[] { 20, 25 })
            {
                Matrix4x4.Invert(rig.BindWorld[b], out var inv);
                g.Node(b == 20 ? "Bip01 R Finger0Nub" : "Bip01 L Finger0Nub", nodes[b], Vector3.Transform(Fist(client, rigName, b), inv));
            }
            Save(id, (id == FiveBoneCoat ? "test-five-bones-" : "test-coat-") + (female ? "f" : "m"), "", g, $"\"kind\": \"body\", \"slot\": \"BodyType\", \"pair\": {(female ? id - 1 : id + 1)}, \"sex\": \"{(female ? "female" : "male")}\", \"tris\": @TRIS, \"item_keys\": [], \"fallback_070_model\": {(female ? 3401002 : 3401001)}", 512, paints);
        }

        static Vector3 Fist(string client, string rig, int bone)
        {
            var gm = OpenVCO.Formats.Models.GmModel.Load(Path.Combine(client, "resource/MODELS/object/actor/main", rig + ".GM"));
            return gm.Labels.First(l => l.BoneIndex == bone && l.Name.EndsWith("Finger0Nub")).Position;
        }

        // ---- ship -------------------------------------------------------------------------------------------------

        static (float, float, float, float) Wood(float u, float v, (float, float, float) paint)
        {
            float k = 0.75f + 0.25f * Noise(MathF.Floor(u * 40), MathF.Floor(v * 64));
            if (MathF.Abs(v * 32f % 1f) < 0.12f) k *= 0.6f;
            return Shade(v > 0.6f ? paint : (0.42f, 0.28f, 0.16f), k);
        }

        static GlbWriter ShipGlb(string id, byte[] png)
        {
            var hull = new Shape();
            // 24 m, one closed tube from stern to stem: keel, bilge, wale, rail, deck
            float[] zs = { -11.6f, -11f, -8f, -4f, 0f, 4f, 7.5f, 10f, 11.6f, 12.2f };
            float[] half = { 1.5f, 1.9f, 2.5f, 2.9f, 3f, 2.8f, 2.2f, 1.3f, 0.35f, 0.08f };
            float[] sheer = { 3.4f, 3.3f, 2.6f, 2.1f, 1.9f, 2f, 2.3f, 2.7f, 3.1f, 3.3f };
            float[] keel = { -0.4f, -1.2f, -1.6f, -1.7f, -1.7f, -1.7f, -1.6f, -1.2f, -0.5f, 0.8f };
            var section = new[] { (0f, 0f), (0.6f, 0.12f), (0.95f, 0.45f), (1f, 0.75f), (0.96f, 1f), (0.85f, 0.8f), (0f, 0.8f), (-0.85f, 0.8f), (-0.96f, 1f), (-1f, 0.75f), (-0.95f, 0.45f), (-0.6f, 0.12f) };
            hull.Tube(zs.Length, section.Length, (k, f) =>
            {
                var (x, h) = section[(int)MathF.Round(f * section.Length) % section.Length];
                return new Vector3(x * half[k], keel[k] + (sheer[k] - keel[k]) * h, zs[k]);
            }, null, true, true, 0, 0, 1, 0.98f);
            var g = new GlbWriter();
            int m = g.Material("hull", png);
            int root = g.Node(id, mesh: g.Mesh(id, (hull, m)));
            string nn = id.Substring(5);
            int Group(string name, int parent, params (string, Vector3)[] points) { int e = g.Node(name, parent); foreach (var (n, at) in points) g.Node(n, e, at); return e; }
            g.Node("mast1", root, new Vector3(0, 1.6f, 6f));
            g.Node("mast2", root, new Vector3(0, 1.5f, -1f));
            g.Node("halo", root);
            g.Node("bumping", root, new Vector3(0, 1.5f, 12f));
            g.Node("statuary", root, new Vector3(0, 2.4f, 12f));
            g.Node("oar", root);
            Group("langhua", root, ("middle", new Vector3(0, 0, 11.4f)));
            Group("cannonl03", root, Enumerable.Range(0, 3).Select(i => ("d0" + i, new Vector3(-3f, 1.4f, -5f + 4 * i))).ToArray());
            Group("cannonr03", root, Enumerable.Range(0, 3).Select(i => ("d0" + i, new Vector3(3f, 1.4f, -5f + 4 * i))).ToArray());
            void Mast(int k, float z, float top, bool lateen)
            {
                string name = "2211" + k + nn;
                var pole = new Shape();
                pole.Tube(4, 6, (i, f) => new Vector3(MathF.Cos(f * MathF.Tau) * (0.2f - 0.035f * i), 1.2f + (top - 1.2f) * i / 3f, z + MathF.Sin(f * MathF.Tau) * (0.2f - 0.035f * i)), null, false, true, 0, 0.02f, 0.3f, 0.5f);
                int mast = g.Node(name, root, mesh: g.Mesh(name, (pole, m)));
                float y = top - 2.5f, foot = 4.2f;
                var yard = new Shape();
                string label = "rey" + k + "1_01";
                Vector3 a, b;
                if (lateen) { a = new Vector3(0.25f, 3.2f, z + 4.5f); b = new Vector3(0.25f, top + 0.6f, z - 3.2f); }
                else { a = new Vector3(-4f, y, z + 0.3f); b = new Vector3(4f, y, z + 0.3f); }
                yard.Tube(3, 5, (i, f) =>
                {
                    var side = lateen ? Vector3.UnitX : Vector3.UnitZ; var up = Vector3.Normalize(Vector3.Cross(b - a, side));
                    float r = i == 1 ? 0.12f : 0.07f;
                    return Vector3.Lerp(a, b, i / 2f) + (side * MathF.Cos(f * MathF.Tau) + up * MathF.Sin(f * MathF.Tau)) * r;
                }, null, true, true, 0, 0.02f, 0.3f, 0.5f);
                Group("geometry", mast, (label, new Vector3(0, y, z + 0.3f)));
                int yn = g.Node(name + "_" + label, mast, mesh: g.Mesh(name + "_" + label, (yard, m)));
                string num = k + "11";
                if (lateen) Group("sail" + k, yn, ("st" + num + "_1", b), ("st" + num + "_2", a), ("st" + num + "_3", new Vector3(0.25f, 3.4f, z - 4f)));
                else Group("sail" + k, yn, ("sf" + num + "_1", a), ("sf" + num + "_2", b), ("sf" + num + "_3", new Vector3(4f, foot, z + 0.4f)), ("sf" + num + "_4", new Vector3(-4f, foot, z + 0.4f)));
                Group("flag", mast, ("f" + k + "01_1", new Vector3(0, top - 0.9f, z)), ("f" + k + "01_2", new Vector3(0, top, z)), ("f" + k + "01_3", new Vector3(0, top, z - 1.8f)), ("f" + k + "01_4", new Vector3(0, top - 0.9f, z - 1.8f)));
                Group("vant", mast, ("v" + k + "1b", new Vector3(-2.7f, 2.2f, z - 1f)), ("v" + k + "1f", new Vector3(-2.7f, 2.2f, z + 0.6f)), ("v" + k + "1u", new Vector3(-0.1f, y - 0.4f, z)),
                    ("v" + k + "2b", new Vector3(2.7f, 2.2f, z - 1f)), ("v" + k + "2f", new Vector3(2.7f, 2.2f, z + 0.6f)), ("v" + k + "2u", new Vector3(0.1f, y - 0.4f, z)));
                g.Node("rb" + k + "01", mast, new Vector3(0, top - 0.6f, z));
                g.Node("re" + k + "01", mast, new Vector3(0, 3f, k == 1 ? 12f : 6f));
            }
            Mast(1, 6f, 11f, true);
            Mast(4, -1f, 14f, false);
            return g;
        }

        static void WriteShip()
        {
            var colours = new[] { (0.5f, 0.12f, 0.1f), (0.1f, 0.25f, 0.4f), (0.15f, 0.35f, 0.15f) };
            var paints = colours.Select(c => (Func<float, float, (float, float, float, float)>)((u, v) => Wood(u, v, c))).ToArray();
            var png = PngWriter.Rgba(512, 512, paints[0]);
            string id = Ship.ToString();
            Save(Ship, "test-galley", "ships", ShipGlb(id, png), "\"kind\": \"ship\", \"class\": \"small\", \"faction\": \"test\", \"region\": \"test\", \"level_band\": [8, 35], \"length\": 23.8, \"beam\": 6, \"height\": 14, \"tris\": @TRIS, \"masts\": 2, \"ShipSize\": 1.1, \"speeds\": [3,4,5], \"fallback_070_model\": 2011032", 512, paints);
            string dir = Path.Combine(_root, "ships", id + "_test-galley");
            // oars: one bone each, a rowing stroke of a second
            var o = new GlbWriter();
            var bank = new Shape();
            var joints = new List<int>(); var world = new List<Matrix4x4>();
            int root = o.Node("oars_root");
            joints.Add(root); world.Add(Matrix4x4.Identity);
            for (int i = 0; i < 12; i++)
            {
                float side = i < 6 ? 1f : -1f, z = -6f + 2f * (i % 6);
                var pivot = new Vector3(2.8f * side, 1.5f, z);
                int bone = joints.Count;
                joints.Add(o.Node("oar" + (i + 1), root, pivot));
                world.Add(Matrix4x4.CreateTranslation(pivot));
                bank.Tube(3, 4, (k, f) => pivot + new Vector3(side * (-0.8f + 2.7f * k), 0.25f - 0.75f * k, 0) + new Vector3(0, MathF.Sin(f * MathF.Tau) * (k == 2 ? 0.16f : 0.05f), MathF.Cos(f * MathF.Tau) * 0.05f), _ => (bone, bone, 1f), true, true, 0, 0.02f, 0.3f, 0.5f);
            }
            o.Node("oars", mesh: o.Mesh("oars", true, (bank, o.Material("oar", png))), skin: o.Skin(joints.ToArray(), world.ToArray()));
            var times = Enumerable.Range(0, 9).Select(i => i / 8f).ToArray();
            (int, Quaternion[]) Stroke(int j, bool pull) => (joints[j], times.Select(t => !pull ? Quaternion.Identity : Quaternion.CreateFromYawPitchRoll(0.45f * MathF.Sin(t * MathF.Tau) * (j <= 6 ? 1 : -1), 0, 0.2f * MathF.Cos(t * MathF.Tau) * (j <= 6 ? 1 : -1))).ToArray());
            o.Animation("walking0", times, Enumerable.Range(1, 12).Select(j => Stroke(j, true)).ToArray());
            o.Animation("turning0_r", times, Enumerable.Range(1, 12).Select(j => Stroke(j, j <= 6)).ToArray());
            o.Animation("turning0_l", times, Enumerable.Range(1, 12).Select(j => Stroke(j, j > 6)).ToArray());
            File.WriteAllBytes(Path.Combine(dir, id + "m.glb"), o.ToArray());
            var band = new Shape();
            foreach (float side in new[] { -1f, 1f })
                for (int i = 0; i < 4; i++)
                {
                    float z0 = 12f - 5f * i, z1 = z0 - 5f, x0 = side * MathF.Min(3.1f, 0.2f + 1.2f * i), x1 = side * MathF.Min(3.1f, 1.4f + 1.2f * i);
                    int a = band.Add(new Vector3(x0, 0.05f, z0), i / 4f, 1), b = band.Add(new Vector3(x1, 0.05f, z1), (i + 1) / 4f, 1), c = band.Add(new Vector3(x1 + side * 1.2f, 0.05f, z1), (i + 1) / 4f, 0), d = band.Add(new Vector3(x0 + side * 0.6f, 0.05f, z0), i / 4f, 0);
                    band.Quad(a, b, c, d);
                }
            var w = new GlbWriter();
            w.Node(id + "f", mesh: w.Mesh(id + "f", (band, w.Material("foam", PngWriter.Rgba(4, 4, (_, __) => (1, 1, 1, 1))))));
            File.WriteAllBytes(Path.Combine(dir, id + "f.glb"), w.ToArray());
            File.WriteAllText(Path.Combine(dir, id + ".ini"), "SHIP = 1\n[Hull]\nMODELTYPE = 8\nMODEL = object\\ship\\" + id + "\\" + id + "\n");
        }

        // ---- board ------------------------------------------------------------------------------------------------

        static void WriteBoard()
        {
            (float, float, float, float) Paint(float u, float v)
            {
                bool paper = u > 0.5f && MathF.Abs(u * 6f % 1f - 0.5f) < 0.35f && MathF.Abs(v * 3f % 1f - 0.5f) < 0.38f;
                return paper ? Shade((0.86f, 0.8f, 0.62f), v * 24f % 1f < 0.4f ? 0.6f : 1f) : Wood(u, v * 0.5f, (0.4f, 0.3f, 0.2f));
            }
            var s = new Shape();
            foreach (float x in new[] { -0.75f, 0.65f }) s.Box(new Vector3(x, 0, -0.05f), new Vector3(x + 0.1f, 2.1f, 0.05f), 0, 0, 0.12f, 1);
            s.Box(new Vector3(-0.65f, 0.9f, -0.02f), new Vector3(0.65f, 1.9f, 0.02f), 0.5f, 0, 1, 1);
            s.Box(new Vector3(-0.95f, 2.1f, -0.2f), new Vector3(0.95f, 2.16f, 0.2f), 0.14f, 0, 0.48f, 1);
            var g = new GlbWriter();
            g.Node(Board.ToString(), mesh: g.Mesh(Board.ToString(), (s, g.Material("board", PngWriter.Rgba(256, 256, Paint)))));
            Save(Board, "test-board", "props", g, "\"kind\": \"prop\", \"tris\": @TRIS, \"fallback_070_model\": 4000254", 256, Paint);
        }

        // ---- parasol ----------------------------------------------------------------------------------------------

        static void WriteParasol()
        {
            Func<float, float, (float, float, float, float)> Paint((float, float, float) silk) => (u, v) =>
                u > 0.9f ? Wood(u, v, (0.35f, 0.2f, 0.1f)) : Shade(MathF.Floor(u / 0.9f * 10f) % 2 == 0 ? silk : (0.9f, 0.86f, 0.74f), v > 0.5f ? 0.55f : 1f);
            var paints = new[] { Paint((0.7f, 0.2f, 0.25f)), Paint((0.2f, 0.4f, 0.6f)), Paint((0.3f, 0.5f, 0.25f)) };
            var s = new Shape();
            s.Tube(5, 6, (k, f) => new Vector3(MathF.Cos(f * MathF.Tau) * 0.012f, MathF.Sin(f * MathF.Tau) * 0.012f, -0.1f + 0.26f * k), null, true, true, 0.92f, 0, 0.99f, 1);
            // canopy: over the top from the tip to the rim, then back up inside
            var r = new[] { 0.01f, 0.2f, 0.36f, 0.47f, 0.465f, 0.35f, 0.19f, 0.012f };
            var z = new[] { 0.93f, 0.9f, 0.83f, 0.74f, 0.735f, 0.815f, 0.885f, 0.915f };
            s.Tube(8, 10, (k, f) => new Vector3(MathF.Cos(f * MathF.Tau) * r[k], MathF.Sin(f * MathF.Tau) * r[k], z[k]), null, false, false, 0, 0, 0.89f, 1);
            var g = new GlbWriter();
            g.Node(Parasol.ToString(), mesh: g.Mesh(Parasol.ToString(), (s, g.Material("parasol", PngWriter.Rgba(128, 128, paints[0])))));
            Save(Parasol, "test-parasol", "", g, "\"kind\": \"carried\", \"slot\": \"RightHand\", \"edge\": \"none\", \"tris\": @TRIS, \"fallback_070_model\": null", 128, paints);
        }

        // ---- damaged files ----------------------------------------------------------------------------------------

        static void WriteBroken()
        {
            void Folder(int id, string slug, string sub, byte[] glb, string json)
            {
                string dir = Path.Combine(_root, sub, id + "_" + slug);
                Directory.CreateDirectory(dir);
                string name = sub == "ships" ? id.ToString() : id + "_" + slug;
                if (glb != null) File.WriteAllBytes(Path.Combine(dir, name + ".glb"), glb);
                File.WriteAllText(Path.Combine(dir, name + ".json"), json);
            }
            // a sabre in centimetres, a hat file cut in half, a coat folder without its .glb, a ship without a texture
            Folder(BrokenSabre, "test-broken-scale", "", SabreGlb(PngWriter.Rgba(64, 64, SabrePaint), 100f).ToArray(), "{ \"id\": 4949902, \"kind\": \"weapon\", \"fallback_070_model\": 4000209 }");
            var hat = File.ReadAllBytes(Path.Combine(_root, Hat + "_test-hat", Hat + "_test-hat.glb"));
            Folder(BrokenHat, "test-broken-file", "", hat.Take(hat.Length / 2).ToArray(), "{ \"id\": 4989902, \"kind\": \"hat\", \"fallback_070_model\": 4000192 }");
            Folder(BrokenCoat, "test-broken-missing", "", null, "{ \"id\": 3499903, \"kind\": \"body\", \"fallback_070_model\": 3403189 }");
            var ship = ShipGlb(BrokenShip.ToString(), Array.Empty<byte>());
            Folder(BrokenShip, "test-broken-texture", "ships", ship.ToArray(), "{ \"id\": 2019902, \"kind\": \"ship\", \"fallback_070_model\": 2011032 }");
        }
    }
}
