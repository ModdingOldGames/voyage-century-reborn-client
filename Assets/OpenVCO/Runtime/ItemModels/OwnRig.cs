using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Animation;

namespace OpenVCO.ItemModels
{
    /// <summary>
    /// An animal wholly of our own ("rig": "own" in its .json): one skinned .glb with its own skeleton and its clips in the same
    /// file (stand, walk, trot, gallop; if wanted stand_1 to stand_3, wound, death). It becomes the skeleton and the clips a
    /// 0.70 rig has, so everything that moves a creature moves it too. Bones keep their length: a clip turns the joints and moves
    /// the first one. "clips": {"walk": {"speed": 1.6}} gives the speed over ground at which the hooves of the clip as drawn stand
    /// still. Free of Unity types.
    /// </summary>
    public sealed class OwnRig
    {
        public Skeleton Skeleton;
        public AniFile Clips;
        /// <summary>The names of the joints in the order of the skeleton's bones, the root first.</summary>
        public string[] Joints;
        /// <summary>m/s by the clip's name in the game; a clip without one is measured.</summary>
        public readonly Dictionary<string, float> Speeds = new Dictionary<string, float>();

        static readonly (string File, string Game)[] Names = { ("stand", "standing0"), ("walk", "walking0"), ("trot", "trotting0"), ("run", "running0"), ("gallop", "running0"), ("wound", "wound0"), ("death", "die0"),
            ("attack", "attack0_1"), ("attack_2", "attack0_2"), // one that fights: its blows by turns (EntityView.PlayAction)
            ("lie", "sitting0"), // resting on the ground: the pose "sit" of a person of a stop
            ("lie_down", "sitdown0"), ("get_up", "standup0"), // with these two it rests by itself after standing a while (World/CreatureIdle)
            ("stand_1", "standing0_1"), ("stand_2", "lookaround0"), ("stand_3", "nod0_2") }; // what a beast does now and then while it waits (World/CreatureIdle)
        /// <summary>A blow whose file does not say when it lands (s), and the event that marks it: ActorAnimator.StrikeTimes finds it
        /// by its beginning, and it has no sound of its own.</summary>
        public const float UsualHit = 0.35f;
        const string Strike = "asub_own";

        static readonly string[] Loops = { "stand", "walk", "trot", "run", "gallop", "lie" };

        /// <summary>Donkey, mule and horse walk behind an owner, at his pace; every other creature stands, strolls or fights.</summary>
        public static bool Follows(int id) => id >= 4998191 && id <= 4998193;

        /// <summary>The clips a creature cannot do without.</summary>
        public static string[] Needed(int id) => Follows(id) ? new[] { "stand", "walk", "trot", "gallop" } : new[] { "stand", "walk" };

        public static bool IsLoop(string clip) => Array.IndexOf(Loops, clip.ToLowerInvariant()) >= 0;

        public static bool Is(ItemModelInfo info) => info.Json["rig"].Text("") == "own";

        /// <summary>The bone of that name, or -1.</summary>
        public int Bone(string joint) => Array.FindIndex(Joints, j => j.Equals(joint, StringComparison.OrdinalIgnoreCase));

        /// <summary>The name the game plays a clip of the file by; null for one it does not know.</summary>
        public static string GameName(string clip)
        {
            foreach (var (file, game) in Names) if (clip.Equals(file, StringComparison.OrdinalIgnoreCase)) return game;
            return null;
        }

        /// <summary>The joints of the skin, the root first: only the first bone of a skeleton can move.</summary>
        public static List<GlbNode> JointsOf(GlbFile glb)
        {
            if (glb.Json["skins"].Count != 1) throw new FormatException($"an animal has one skin, not {glb.Json["skins"].Count}");
            var joints = GlbModels.SkinJoints(glb);
            if (joints.Count < 2 || joints.Count > 255) throw new FormatException($"{joints.Count} joints: 2 to 255 can be used");
            var roots = joints.Where(j => j.Parent < 0 || glb.Up(glb.Nodes[j.Parent], a => joints.Contains(a)) == null).ToList();
            if (roots.Count != 1) throw new FormatException("the skeleton has " + roots.Count + " roots: " + string.Join(", ", roots.Select(r => r.Name)));
            joints.Remove(roots[0]);
            joints.Insert(0, roots[0]);
            return joints;
        }

        public static OwnRig Read(GlbFile glb, JsonValue json)
        {
            var joints = JointsOf(glb);
            var parents = joints.Select(j => { var p = j.Parent >= 0 ? glb.Up(glb.Nodes[j.Parent], a => joints.Contains(a)) : null; return p != null ? joints.IndexOf(p) : -1; }).ToArray();
            var frames = new List<Matrix4x4[]> { GlbModels.Locals(glb.Nodes.Select(n => n.World).ToArray(), joints, parents) }; // 0: the bind pose
            var rig = new OwnRig { Clips = new AniFile(), Joints = joints.Select(j => j.Name).ToArray() };
            foreach (var a in glb.Json["animations"].Items())
            {
                string name = GlbFile.CleanName(a["name"].Text("")), game = GameName(name);
                if (game == null || rig.Clips.Find(game) != null) continue;
                int start = frames.Count;
                GlbModels.Sample(glb, a, joints, parents, frames);
                var clip = new AnimationClip { Name = game, StartFrame = start, EndFrame = frames.Count - 1, Loop = IsLoop(name) };
                rig.Clips.Clips.Add(clip);
                var told = json["clips"][name.ToLowerInvariant()];
                int At(float seconds) => Math.Min(clip.EndFrame, start + (int)Math.Round(Math.Max(0f, seconds) * GlbModels.OarFps));
                // "hit": seconds after its start at which a blow lands; its number and flinch wait for it (World/SkillHits)
                bool blow = game.StartsWith("attack", StringComparison.Ordinal);
                float hit = blow ? told["hit"].Float(UsualHit) : 0f;
                if (blow) clip.Events.Add(new AnimationEvent { Name = Strike, Frame = At(hit) });
                // "sound": a number of the installed Soundeffect.ini, "at" seconds after the clip's start (a blow's: when it lands);
                // several of them stand in a list, "sounds"
                foreach (var s in told["sounds"].Items().Prepend(told))
                    if (s["sound"].Int() > 0) clip.Events.Add(new AnimationEvent { Name = "t," + s["sound"].Int() + ",s_head", Frame = At(s["at"].Float(hit)) });
                float speed = told["speed"].Float();
                if (speed > 0f) rig.Speeds[game] = speed;
            }
            foreach (string need in Needed(json["id"].Int())) if (rig.Clips.Find(GameName(need)) == null) throw new FormatException("the clip \"" + need + "\" is missing");
            var an = new AnFile { FrameCount = frames.Count, BoneCount = joints.Count, FramesPerSecond = GlbModels.OarFps, Parents = parents };
            an.StartPositions = frames[0].Select(m => m.Translation).ToArray();
            an.RootPositions = frames.Select(f => f[0].Translation).ToArray();
            an.Rotations = new Quaternion[joints.Count][];
            for (int b = 0; b < joints.Count; b++)
            {
                var turns = an.Rotations[b] = new Quaternion[frames.Count];
                for (int f = 0; f < frames.Count; f++)
                {
                    turns[f] = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(frames[f][b]));
                    if (f > 0 && Quaternion.Dot(turns[f], turns[f - 1]) < 0f) turns[f] = Quaternion.Negate(turns[f]); // the short way round
                }
            }
            rig.Skeleton = new Skeleton(an, null);
            return rig;
        }

        /// <summary>How far a clip carries a joint away from where rigid bones can put it (m): the modeller moved or stretched it.</summary>
        public static float Lost(GlbFile glb)
        {
            var joints = JointsOf(glb);
            float most = 0f;
            foreach (var a in glb.Json["animations"].Items())
                foreach (var c in a["channels"].Items())
                {
                    int at = joints.FindIndex(j => j.Index == c["target"]["node"].Int(-1));
                    string path = c["target"]["path"].Text("");
                    if (at < 0 || (path != "scale" && (path != "translation" || at == 0))) continue;
                    var v = glb.Floats(a["samplers"][c["sampler"].Int(-1)]["output"].Int(-1), 3);
                    Matrix4x4.Decompose(joints[at].Local, out var scale, out _, out var place);
                    var rest = path == "scale" ? scale : place;
                    bool cubic = a["samplers"][c["sampler"].Int(-1)]["interpolation"].Text("LINEAR") == "CUBICSPLINE";
                    for (int i = 0; i + 2 < v.Length; i += 3)
                        if (!cubic || i / 3 % 3 == 1) most = Math.Max(most, Vector3.Distance(new Vector3(v[i], v[i + 1], v[i + 2]), rest));
                }
            return most;
        }
    }

    /// <summary>Which twelve packs belong to an animal: 4998100 (the zebra's body: donkey and mule) or 4998200 (the horse), or the set
    /// the animal's .json names under "packs", so that a donkey or a mule of our own can have packs of its own.</summary>
    public static class PackSet
    {
        public const int Zebra = 4998100, Horse = 4998200;

        public static int Of(ItemModelInfo animal, bool horse)
        {
            int set = animal == null ? 0 : animal.Json["packs"].Int();
            return IsSet(set) ? set : horse ? Horse : Zebra;
        }

        /// <summary>4998900 is none: from 4998901 on stand the wild creatures (ItemModelIds.IsCreature).</summary>
        public static bool IsSet(int set) => set >= Zebra && set <= 4998800 && set % 100 == 0;

        /// <summary>A pack hangs on the animal of our own it was fitted to ("body"), or on one that names its set.</summary>
        public static bool Fits(ItemModelInfo animal, ItemModelInfo pack)
            => pack.Json["body"].Int() == animal.Id || (IsSet(animal.Json["packs"].Int()) && pack.Id / 100 * 100 == animal.Json["packs"].Int());
    }
}
