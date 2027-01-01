using System;
using System.Collections.Generic;

namespace OpenVCO.World
{
    /// <summary>
    /// Meshes that were given another bone for a while (a pack figure's weapon and hat sockets), and the bones they had.
    /// A pack that turns out not to fit takes its sockets away again: every mesh must have its own bones back first, or a
    /// weapon hangs on a hand that is no longer there (0.4.0: 23,000 errors in 90 s beside one such figure).
    /// </summary>
    public sealed class LentBones<TMesh, TBone> where TBone : class
    {
        readonly List<(TMesh mesh, TBone[] own)> _lent = new List<(TMesh, TBone[])>();
        readonly Action<TMesh, TBone[]> _set;

        public LentBones(Action<TMesh, TBone[]> set) => _set = set;

        /// <summary>Every place of the mesh that <paramref name="old"/> holds goes to <paramref name="other"/>.</summary>
        public void Lend(TMesh mesh, TBone[] own, Func<int, TBone, bool> old, TBone other)
        {
            var now = (TBone[])own.Clone();
            for (int i = 0; i < now.Length; i++) if (old(i, now[i])) now[i] = other;
            _lent.Add((mesh, own));
            _set(mesh, now);
        }

        /// <summary>All meshes as they were, the last change first.</summary>
        public void GiveBack()
        {
            for (int i = _lent.Count - 1; i >= 0; i--) _set(_lent[i].mesh, _lent[i].own);
            _lent.Clear();
        }

        /// <summary>Puts the skeleton's own bone wherever a bone is gone; says whether one was.</summary>
        public static bool Heal(TBone[] bones, IReadOnlyList<TBone> skeleton, Func<TBone, bool> there)
        {
            bool gone = false;
            for (int i = 0; i < bones.Length && i < skeleton.Count; i++)
                if (!there(bones[i])) { bones[i] = skeleton[i]; gone = true; }
            return gone;
        }
    }
}
