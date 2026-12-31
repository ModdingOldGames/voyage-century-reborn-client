using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using OpenVCO.Formats.Animation;
using OpenVCO.ItemModels;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>An animal of our own: mesh, skeleton and clips from one .glb (ItemModels/OwnRig), on a small animal made here.</summary>
    static class OwnRigChecks
    {
        /// <summary>A body with one leg. The skin names the leg before the root, and a holder stands above the root, as Blender writes it.</summary>
        static byte[] Animal(bool trot = true, bool twoRoots = false, params string[] names)
        {
            var bin = new MemoryStream();
            var views = new List<string>();
            var accessors = new List<string>();
            int Floats(string type, params float[] v)
            {
                int size = type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "MAT4" ? 16 : 4;
                views.Add("{\"buffer\":0,\"byteOffset\":" + bin.Length + ",\"byteLength\":" + v.Length * 4 + "}");
                foreach (float f in v) bin.Write(BitConverter.GetBytes(f), 0, 4);
                accessors.Add("{\"bufferView\":" + (views.Count - 1) + ",\"componentType\":5126,\"count\":" + v.Length / size + ",\"type\":\"" + type + "\"}");
                return accessors.Count - 1;
            }
            int Words(string type, params ushort[] v)
            {
                views.Add("{\"buffer\":0,\"byteOffset\":" + bin.Length + ",\"byteLength\":" + v.Length * 2 + "}");
                foreach (ushort u in v) bin.Write(BitConverter.GetBytes(u), 0, 2);
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                accessors.Add("{\"bufferView\":" + (views.Count - 1) + ",\"componentType\":5123,\"count\":" + v.Length / (type == "VEC4" ? 4 : 1) + ",\"type\":\"" + type + "\"}");
                return accessors.Count - 1;
            }
            // the back at 1 m, two metres long; the leg from 1 m down to the ground, its hoof 0.5 m before the middle (-Z in glTF)
            int pos = Floats("VEC3", 0, 1, -1, 0, 1, 1, 0.2f, 1, 0, 0, 1, -0.5f, 0, 0, -0.5f, 0.1f, 0, -0.5f);
            int uv = Floats("VEC2", new float[12]);
            int joints = Words("VEC4", 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            int weights = Floats("VEC4", Enumerable.Range(0, 24).Select(i => i % 4 == 0 ? 1f : 0f).ToArray());
            int index = Words("SCALAR", 0, 1, 2, 3, 4, 5);
            float[] Away(float y, float z) => new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -y, -z, 1 };
            int inverse = Floats("MAT4", Away(1, -0.5f).Concat(Away(1, 0)).Concat(twoRoots ? Away(0, 0) : new float[0]).ToArray());
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
            int picture = views.Count;
            views.Add("{\"buffer\":0,\"byteOffset\":" + bin.Length + ",\"byteLength\":" + png.Length + "}");
            bin.Write(png, 0, png.Length);
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            var clips = new List<string>();
            foreach (string name in names.Length > 0 ? names : new[] { "stand", "walk", "trot", "gallop", "stand_1", "Scene" })
            {
                if (name == "trot" && !trot) continue;
                int time = Floats("SCALAR", 0f, 0.5f, 1f);
                float a = name == "stand" ? 0f : 0.25f;
                int turn = Floats("VEC4", (float)Math.Sin(a / 2), 0, 0, (float)Math.Cos(a / 2), (float)Math.Sin(-a / 2), 0, 0, (float)Math.Cos(-a / 2), -(float)Math.Sin(a / 2), 0, 0, -(float)Math.Cos(a / 2));
                int rise = Floats("VEC3", 0, 1, 0, 0, 1.1f, 0, 0, 1, 0);
                clips.Add("{\"name\":\"" + name + "\",\"samplers\":[{\"input\":" + time + ",\"output\":" + turn + "},{\"input\":" + time + ",\"output\":" + rise + "}],\"channels\":[{\"sampler\":0,\"target\":{\"node\":2,\"path\":\"rotation\"}},{\"sampler\":1,\"target\":{\"node\":1,\"path\":\"translation\"}}]}");
            }
            string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0" + (twoRoots ? ",4" : "") + "]}],\"nodes\":["
                + "{\"name\":\"holder\",\"children\":[1,3]},{\"name\":\"hips\",\"translation\":[0,1,0],\"children\":[2]},{\"name\":\"back\",\"translation\":[0,0,-0.5]},{\"name\":\"4998193\",\"mesh\":0,\"skin\":0},{\"name\":\"stray\"}],"
                + "\"skins\":[{\"joints\":[2,1" + (twoRoots ? ",4" : "") + "],\"inverseBindMatrices\":" + inverse + "}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":" + pos + ",\"TEXCOORD_0\":" + uv + ",\"JOINTS_0\":" + joints + ",\"WEIGHTS_0\":" + weights + "},\"material\":0,\"indices\":" + index + "}]}],"
                + "\"materials\":[{\"name\":\"coat\",\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}}}],\"textures\":[{\"source\":0}],\"images\":[{\"mimeType\":\"image/png\",\"bufferView\":" + picture + "}],"
                + "\"animations\":[" + string.Join(",", clips) + "],\"accessors\":[" + string.Join(",", accessors) + "],\"bufferViews\":[" + string.Join(",", views) + "],\"buffers\":[{\"byteLength\":" + bin.Length + "}]}";
            var text = Encoding.UTF8.GetBytes(json + new string(' ', (4 - Encoding.UTF8.GetByteCount(json) % 4) % 4));
            var o = new MemoryStream();
            var w = new BinaryWriter(o);
            w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(28 + text.Length + bin.Length));
            w.Write((uint)text.Length); w.Write(0x4E4F534Au); w.Write(text);
            w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin.ToArray());
            return o.ToArray();
        }

        /// <summary>Donkey, mule and horse may each be a coat for a 0.70 body or an animal of our own; numbers and packs come from the file.</summary>
        static void Forms(Action<bool, string> check, string folder)
        {
            ItemModel Model(int id, string json, params string[] clips)
            {
                string dir = Path.Combine(folder, id + "_test");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, id + ".json"), "{\"id\":" + id + json + "}");
                File.WriteAllBytes(Path.Combine(dir, id + ".glb"), Animal(names: clips));
                return ItemModel.Load(ItemModelInfo.Read(dir));
            }
            const string own = ",\"rig\":\"own\",\"clips\":{\"walk\":{\"speed\":1.2}}";
            foreach (int id in new[] { 4998191, 4998192, 4998193 })
            {
                var coat = Model(id, ",\"body\":3205096");
                var body = PackBody.Of(coat, 0.94f, 0.5f);
                check(coat.Rig == null && !body.Own && body.Scale == 0.94f && body.Ahead == 0.5f && body.Behind == PackTrail.Behind, id + " as a coat keeps the numbers of the 0.70 body");
                var made = Model(id, own);
                body = PackBody.Of(made, 0.94f, 0.5f);
                check(made.Rig != null && body.Own && body.Scale == 1f && body.Ahead == 0f && Math.Abs(made.Rig.Speeds["walking0"] - 1.2f) < 1e-4f, id + " as an animal of our own is as large as it was made and stands over its origin");
                body = PackBody.Of(Model(id, own + ",\"walk\":{\"scale\":0.9,\"ahead\":0.1,\"behind\":2.6,\"in_line\":3.7,\"left\":1,\"let_pass\":2.4}"), 0.94f, 0.5f);
                check(body.Scale == 0.9f && body.Ahead == 0.1f && body.Behind == 2.6f && body.InLine == 3.7f && body.Left == 1f && body.LetPass == 2.4f, id + ": what its file says about size and way wins");
            }
            check(Array.TrueForAll(new[] { 4998191, 4998192, 4998193, 4998194, 4998199, 4998901, 4998999 }, ItemModelIds.IsCreature)
                && !Array.Exists(new[] { 4998190, 4998200, 4998111, 4998134, 4998211, 4998334, 4998834, 4998900, 4997999, 4999001, 3205096, 0 }, ItemModelIds.IsCreature), "a creature of ours is known by its number, the next one too; a pack is none");
            check(PackBody.Of(null, 1.08f, 0f).Scale == 1.08f, "without a model of ours the numbers of the 0.70 body hold");
            // one that never follows an owner: a hyena that fights, a camel that only rests
            var wild = Model(4998901, ",\"rig\":\"own\",\"clips\":{\"run\":{\"speed\":3.5},\"attack\":{\"sound\":46,\"at\":0.2,\"hit\":0.6},\"death\":{\"sounds\":[{\"sound\":198},{\"sound\":209,\"at\":0.9}]}}", "stand", "walk", "run", "attack", "attack_2", "wound", "death").Rig;
            check(wild.Clips.Clips.Select(c => c.Name).SequenceEqual(new[] { "standing0", "walking0", "running0", "attack0_1", "attack0_2", "wound0", "die0" })
                && wild.Clips.Find("running0").Loop && !wild.Clips.Find("attack0_1").Loop && !wild.Clips.Find("die0").Loop && wild.Speeds["running0"] == 3.5f, "one that fights: its clips get the names an enemy's actions play, without a trot");
            var bite = wild.Clips.Find("attack0_1");
            // when a blow lands (ActorAnimator.StrikeTimes takes the events that begin with "asub"), and its sound
            int Frame(AnimationClip c, string name) => c.Events.Where(e => e.Name.StartsWith(name)).Select(e => e.ClampedFrame(c) - c.StartFrame).DefaultIfEmpty(-1).Single();
            var bite2 = wild.Clips.Find("attack0_2");
            int Frames(float seconds) => (int)Math.Round(seconds * GlbModels.OarFps);
            check(Frame(bite, "t,46,s_head") == Frames(0.2f) && Frame(bite2, "t,") == -1, "a clip's sound comes at the second its file names");
            check(Frame(wild.Clips.Find("die0"), "t,198") == 0 && Frame(wild.Clips.Find("die0"), "t,209") == Frames(0.9f), "a clip can have several sounds");
            check(Frame(bite, "asub") == Frames(0.6f) && Frame(bite2, "asub") == Frames(OwnRig.UsualHit) && wild.Clips.Find("wound0").Events.Count == 0, "a blow lands when its file says, else after 0.35 s");
            var camel = Model(4998194, ",\"rig\":\"own\",\"packs\":4998400", "stand", "walk", "lie", "lie_down", "get_up");
            check(camel.Rig.Clips.Find("sitting0").Loop && camel.Rig.Clips.Find("sitdown0") is { Loop: false } && camel.Rig.Clips.Find("standup0") is { Loop: false } && PackSet.Of(camel.Info, false) == 4998400 && !PackSet.IsSet(4998900), "one that rests lies in the pose \"sit\"; the wild ones' numbers are no set of packs");
            var donkey = Model(4998191, own).Info;
            var mule = Model(4998192, own + ",\"packs\":4998300").Info;
            ItemModelInfo Pack(int id, int body) => Model(id, ",\"body\":" + body).Info;
            check(PackSet.Of(null, false) == 4998100 && PackSet.Of(null, true) == 4998200 && PackSet.Of(donkey, false) == 4998100 && PackSet.Of(mule, false) == 4998300, "an animal names its own set of packs, or takes the usual one");
            check(PackSet.Fits(donkey, Pack(4998111, 4998191)) && !PackSet.Fits(donkey, Pack(4998112, 4998192)) && PackSet.Fits(mule, Pack(4998311, 4998191)) && !PackSet.Fits(mule, Pack(4998113, 3205096)), "a pack fitted to another body is not hung on an animal of our own");
        }

        public static void Run(Action<bool, string> check, string folder)
        {
            string dir = Path.Combine(folder, "animal", "4998193_test");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "4998193.json"), "{\"id\":4998193,\"rig\":\"own\",\"clips\":{\"walk\":{\"speed\":1.6},\"trot\":{\"speed\":4},\"gallop\":{\"speed\":8}}}");
            ItemModel Load(byte[] glb) { File.WriteAllBytes(Path.Combine(dir, "4998193.glb"), glb); return ItemModel.Load(ItemModelInfo.Read(dir)); }
            string Fault(byte[] glb) { try { Load(glb); return ""; } catch (FormatException e) { return e.Message; } }

            var m = Load(Animal());
            var rig = m.Rig;
            check(rig != null && rig.Joints.SequenceEqual(new[] { "hips", "back" }) && rig.Skeleton.Parents.SequenceEqual(new[] { -1, 0 }), "an animal of our own: the root comes first, whatever the order in the skin");
            check(rig.Clips.Clips.Select(c => c.Name).SequenceEqual(new[] { "standing0", "walking0", "trotting0", "running0", "standing0_1" }), "its clips get the names the game plays, and a stray one is left out");
            check(m.Pieces.Count == 0 && m.Main.Buffers[0].BoneIndices[3 * 4] == 0 && m.Main.Buffers[0].BoneIndices[4 * 4] == 1, "each corner follows its own joint");
            // the hoof as the game skins it: at rest where it was modelled, facing +Z, and it swings in the walk
            Vector3 Hoof(float frame) => Vector3.Transform(m.Main.Buffers[0].Positions[4], rig.Skeleton.SkinMatrices(frame)[1]);
            var walk = rig.Clips.Find("walking0");
            check(Vector3.Distance(Hoof(0), new Vector3(0, 0, 0.5f)) < 1e-4f, "at rest the mesh stands as it was modelled, with its front to +Z");
            check(Vector3.Distance(Hoof(walk.StartFrame), Hoof(walk.EndFrame)) < 1e-4f && Math.Abs(Hoof(walk.StartFrame).Z - Hoof((walk.StartFrame + walk.EndFrame) / 2f).Z) > 0.4f, "the walk swings the leg and ends where it began");
            check(Math.Abs(rig.Skeleton.Evaluate((walk.StartFrame + walk.EndFrame) / 2f)[0].Translation.Y - 1.1f) < 1e-3f, "the root rises and falls with the clip");
            float most = 0f;
            for (float f = walk.StartFrame; f + 0.5f <= walk.EndFrame; f += 0.5f) most = Math.Max(most, Vector3.Distance(Hoof(f), Hoof(f + 0.5f)));
            check(most < 0.05f, "no key turns the long way round");
            foreach (var pair in rig.Speeds) StrideSpeed.Set(rig.Skeleton, pair.Key, pair.Value);
            check(rig.Speeds.Count == 3 && Math.Abs(StrideSpeed.Rate(rig.Skeleton, walk, 1.6f) - 1f) < 1e-4f && Math.Abs(StrideSpeed.Rate(rig.Skeleton, rig.Clips.Find("running0"), 6f) - 0.75f) < 1e-4f, "a clip plays at the real speed over the speed it was drawn for");
            Forms(check, Path.Combine(folder, "forms"));
            check(Fault(Animal(trot: false)).Contains("\"trot\""), "a missing clip is named");
            check(Fault(Animal(twoRoots: true)).Contains("2 roots"), "a skeleton in two parts is refused");
        }
    }
}
