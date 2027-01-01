using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using OpenVCO.Game;
using OpenVCO.Rendering;

namespace OpenVCO.ClientChecks
{
    /// <summary>Entering a place: character packs still being read hold the loading picture up no longer than a moment
    /// (owner, 2027-01-01: "the new areas are loading pretty long").</summary>
    static class EntryWaitChecks
    {
        sealed class Pack { }

        public static void Run(Action<bool, string> check)
        {
            // sixteen packs of 0.7 s, as in the owner's Athens City: gone after the moment, not after 11 s
            float Gone(Func<float, int> must, Func<float, int> may)
            {
                var wait = new EntryWait();
                for (int frame = 0; frame < 3000; frame++) if (wait.Over(frame / 60f, must(frame / 60f), may(frame / 60f))) return frame / 60f;
                return 50f;
            }
            float packs = Gone(t => t < .2f ? 5 : 0, t => t < 11f ? 1 : 0);
            check(packs > 1.2f && packs < 1.5f, $"the loading picture goes {packs:0.00} s after the build although packs are still read");
            check(Gone(t => 0, t => 0) < .06f, "with everybody there it goes at once");
            check(Gone(t => t < 4f ? 1 : 0, t => 0) >= 4f, "it waits for the own captain");
            check(Gone(t => 0, t => t < .5f ? 1 : 0) is > .5f and < .6f, "a pack that comes within the moment is waited for");

            var started = new List<string>();
            var ends = new Dictionary<string, TaskCompletionSource<Pack>>();
            var queue = new LoadQueue<Pack>(id => { started.Add(id); return (ends[id] = new TaskCompletionSource<Pack>()).Task; }, () => 1);
            float far = 30f;
            var first = queue.Get("first", () => 50f);
            queue.Get("far", () => far);
            var gone = queue.Get("gone", () => float.PositiveInfinity);
            queue.Get("near", () => 5f);
            queue.Get("mine");
            check(started.Count == 1, "one pack at a time");
            ends["first"].SetResult(new Pack());
            check(started.Count == 2 && started[1] == "mine" && first.Result != null, "the own captain's pack comes next");
            far = 2f; // he has walked up
            ends["mine"].SetException(new IOException("broken"));
            check(started[2] == "far" && queue.Ready("mine") == null, "then the nearest of that moment; a broken one stops nobody");
            ends["far"].SetResult(new Pack());
            ends["near"].SetResult(new Pack());
            check(gone.IsCompleted && gone.Result == null && !started.Contains("gone") && queue.Waiting == 0, "a pack nobody waits for is not read");
            queue.Get("gone", () => 1f);
            check(started.Contains("gone"), "asked for again, it is");

            const string text = "{\"asset\":{\"version\":\"2.0\",\"generator\":\"a \\\"}] b\"},\"images\":[{\"bufferView\":0,\"name\":\"skin\"}, {\"bufferView\":1} ,{\"bufferView\":2}],"
                + "\"textures\":[{\"source\":1,\"sampler\":0},{\"source\":0},{\"source\":2}],\"materials\":[{\"normalTexture\":{\"index\":0},\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":1},\"metallicRoughnessTexture\":{\"index\":2}}},{\"name\":\"plain\"}]}";
            string slim = PackPictures.Without(text, out int left);
            check(left == 2 && slim.Contains("{\"bufferView\":0,\"name\":\"skin\"}") && !slim.Contains("\"bufferView\":1}") && !slim.Contains("\"bufferView\":2}") && slim.Contains("\"textures\":[{\"source\":1"), "only pictures that are never drawn are left out");
            check(PackPictures.Without(text.Replace("{\"source\":2}", "{\"extensions\":{}}"), out left) == text.Replace("{\"source\":2}", "{\"extensions\":{}}") && left == 0, "a model that names its pictures another way stays whole");

            var json = Encoding.UTF8.GetBytes(text.PadRight((text.Length + 3) / 4 * 4));
            var glb = new MemoryStream();
            void Put(uint v) => glb.Write(BitConverter.GetBytes(v), 0, 4);
            Put(0x46546C67); Put(2); Put((uint)(12 + 8 + json.Length + 8 + 4)); Put((uint)json.Length); Put(0x4E4F534A);
            glb.Write(json, 0, json.Length); Put(4); Put(0x004E4942); Put(0xABCD1234);
            glb.Position = 0;
            var head = PackPictures.Head(glb, out left);
            long rest = glb.Length - glb.Position;
            check(left == 2 && rest == 12 && head.Length % 4 == 0 && BitConverter.ToUInt32(head, 8) == head.Length + rest && BitConverter.ToUInt32(head, 12) == head.Length - 20, "the new head fits the rest of the file");
            check(PackPictures.Head(new MemoryStream(new byte[64]), out _) == null, "another kind of file is read as it is");

            // five who wait for the same pack are dressed one after another, each in a frame of its own
            var turn = new OnePerFrame();
            var dressed = new List<int>();
            int waiting = 5;
            for (int frame = 0; waiting > 0 && frame < 20; frame++)
                for (int i = waiting; i > 0; i--) if (turn.Take(frame)) { dressed.Add(frame); waiting--; }
            check(string.Join(",", dressed) == "0,1,2,3,4", "one person is dressed in a pack in each frame: " + string.Join(",", dressed));
        }
    }
}
