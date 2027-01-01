namespace OpenVCO.Game
{
    /// <summary>
    /// How long the loading picture stays once a place is built. It waits for the own captain, the shore water and everyone of
    /// the game's own look who was there; character packs still being read and people who arrive meanwhile get a moment
    /// longer, then they appear by themselves. (Athens City with the packs on a new world took 14.8 s, 2027-01-01.)
    /// </summary>
    public sealed class EntryWait
    {
        /// <summary>Seconds for those who may come later [ours; the owner asked for 1 to 1.5 s].</summary>
        public const float Moment = 1.2f;
        /// <summary>Frames drawn under the picture at the end: first use of materials and pictures happens there.</summary>
        public const int Warm = 3;

        float _since = -1f;
        int _frames;

        /// <summary>must: captain, shore, standard figures still missing; may: those who can follow.</summary>
        public bool Over(float now, int must, int may)
        {
            if (must > 0) { _since = -1f; _frames = 0; return false; }
            if (_since < 0f) _since = now;
            if (may > 0 && now - _since < Moment) { _frames = 0; return false; }
            return ++_frames >= Warm;
        }
    }
}
