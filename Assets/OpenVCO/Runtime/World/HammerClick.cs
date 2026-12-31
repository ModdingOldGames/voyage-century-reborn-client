using OpenVCO.Formats.Animation;

namespace OpenVCO.World
{
    /// <summary>The hammer of one captain's guns: heard once for each shot, and once when both hands draw it at one moment.</summary>
    internal sealed class HammerClick
    {
        const float Apart = .2f; // seconds
        int _once = -1;
        float _at = -1f;

        /// <summary>The right hand, asked every picture: the sound that begins now, or null. <paramref name="once"/> counts the figure's single movements.</summary>
        internal string Right(AnimationClip clip, float frame, int once, float now)
        {
            if (once == _once) return null;
            int at = OtherSide.Hammer(clip);
            if (at < 0 || frame < at || frame >= at + OtherSide.HammerLead) return null;
            _once = once;
            return Drawn(OtherSide.Cocking(clip), now);
        }

        /// <summary>The left hand's pistol, whose own movement shows the hammer.</summary>
        internal string Left(float now) => Drawn(OtherSide.HammerSound, now);

        string Drawn(string sound, float now)
        {
            if (_at >= 0f && now - _at < Apart) return null;
            _at = now;
            return sound;
        }
    }
}
