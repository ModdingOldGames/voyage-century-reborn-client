using System.Collections.Generic;
using OpenVCO.Formats.Ini;

namespace OpenVCO.World
{
    /// <summary>
    /// resource/ini/ActGroup.ini: the wire action id (placement Action, 0x11/0x12 PlayAction) indexes [prior], giving an
    /// action code (e.g. 14 -> 111); the code looks up a clip name in the section of the entity's ActionSet ([0] .. [13]),
    /// e.g. [0] 111 = running0, 307 = attack0_1, 101 = death0, 304 = wound0.
    /// </summary>
    public static class ActGroup
    {
        static Dictionary<int, string> _prior;
        static readonly Dictionary<int, Dictionary<string, string>> Sets = new Dictionary<int, Dictionary<string, string>>();

        static void Ensure()
        {
            if (_prior != null) return;
            _prior = new Dictionary<int, string>();
            var ini = VcoIni.Load("ini/ActGroup.ini");
            if (ini == null) return;
            foreach (IniSection s in ini.Sections)
            {
                if (s.Name.Equals("prior", System.StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var e in s.Entries)
                        if (e.Value != null && int.TryParse(e.Key, out int id)) _prior[id] = e.Value.Trim();
                }
                else if (int.TryParse(s.Name, out int set))
                {
                    var map = new Dictionary<string, string>();
                    foreach (var e in s.Entries) if (e.Value != null) map[e.Key.Trim()] = e.Value.Trim();
                    Sets[set] = map;
                }
            }
        }

        /// <summary>Action code ("111") of a wire action id, or null.</summary>
        public static string Code(int action)
        {
            Ensure();
            return _prior.TryGetValue(action, out string c) ? c : null;
        }

        /// <summary>Clip name for an action code in an action set (falls back to set 0).</summary>
        public static string ClipForCode(string code, int actionSet = 0)
        {
            Ensure();
            if (code == null) return null;
            if (Sets.TryGetValue(actionSet, out var map) && map.TryGetValue(code, out string clip)) return clip;
            if (Sets.TryGetValue(0, out map) && map.TryGetValue(code, out clip)) return clip;
            return null;
        }

        public static string Clip(int action, int actionSet = 0) => ClipForCode(Code(action), actionSet);

        /// <summary>Action code of an action set 0 clip name (wave0_1 -> 216), or null.</summary>
        public static string CodeOfClip(string clip)
        {
            Ensure();
            if (clip == null || !Sets.TryGetValue(0, out var map)) return null;
            foreach (var kv in map) if (string.Equals(kv.Value, clip, System.StringComparison.OrdinalIgnoreCase)) return kv.Key;
            return null;
        }
    }
}
