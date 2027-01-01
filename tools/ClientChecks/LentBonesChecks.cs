using System;
using System.IO;
using System.Linq;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>A pack that does not fit leaves the figure as it was: no weapon and no hat keeps a bone that is taken away
    /// (owner's log of 0.4.0, 2027-01-01: 22,972 errors after "3490026_handless was fitted to other game data").</summary>
    static class LentBonesChecks
    {
        sealed class Bone { public bool There = true; }
        sealed class Mesh { public Bone[] Bones; }

        public static void Run(Action<bool, string> check, string runtime)
        {
            var skeleton = Enumerable.Range(0, 26).Select(_ => new Bone()).ToArray();
            var weapon = new Mesh { Bones = (Bone[])skeleton.Clone() };
            var hat = new Mesh { Bones = (Bone[])skeleton.Clone() };
            var lent = new LentBones<Mesh, Bone>((m, b) => m.Bones = b);
            Bone hand = new Bone(), second = new Bone(), head = new Bone();
            lent.Lend(weapon, weapon.Bones, (i, _) => i == 19, hand);
            lent.Lend(weapon, weapon.Bones, (i, _) => i == 24, second);
            lent.Lend(hat, hat.Bones, (_, b) => b == skeleton[15], head);
            check(weapon.Bones[19] == hand && weapon.Bones[24] == second && hat.Bones[15] == head && hat.Bones.Count(b => b == head) == 1, "a pack figure's weapon and hat follow its sockets");
            lent.GiveBack();
            hand.There = second.There = head.There = false;
            check(weapon.Bones.SequenceEqual(skeleton) && hat.Bones.SequenceEqual(skeleton), "a pack that does not fit gives weapon and hat their own bones back");

            var broken = (Bone[])skeleton.Clone();
            broken[19] = hand;
            check(LentBones<Mesh, Bone>.Heal(broken, skeleton, b => b != null && b.There) && broken.SequenceEqual(skeleton)
                && !LentBones<Mesh, Bone>.Heal(broken, skeleton, b => b != null && b.There), "a bone that is gone is replaced by the skeleton's own, once");

            string avatar = File.ReadAllText(Path.Combine(runtime, "World", "PackAvatar.cs"));
            int undo = avatar.IndexOf("void Undo(", StringComparison.Ordinal), back = avatar.IndexOf("_lent.GiveBack()", StringComparison.Ordinal), gone = avatar.IndexOf("foreach (var go in _added)", Math.Max(0, undo), StringComparison.Ordinal);
            check(undo > 0 && back > undo && gone > back, "the bones are given back before the sockets are destroyed");
            check(!avatar.Contains("weapon.bones = ") && !avatar.Contains("hat.bones = "), "no mesh of the figure changes its bones unnoticed");
        }
    }
}
