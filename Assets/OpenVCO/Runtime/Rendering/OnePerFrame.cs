namespace OpenVCO.Rendering
{
    /// <summary>Lets one piece of work through in each frame; the others ask again in the next one.</summary>
    public sealed class OnePerFrame
    {
        int _last = -1;
        public bool Take(int frame)
        {
            if (frame == _last) return false;
            _last = frame;
            return true;
        }
    }
}
