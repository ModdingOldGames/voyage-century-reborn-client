using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>
    /// The command line of this run. In Editor play mode the Editor's own command line has none of the player's words, so a
    /// QA driver may put them in Temp/openvco-agent/args.txt ("-listport 3460 -account qa1 -autologin -agentdir ..."): an
    /// agent's own test server and account without a 20 GB player build. Temp is wiped when the Editor closes; the driver
    /// deletes the file when its run ends.
    /// </summary>
    public static class ClientArgs
    {
        public static string[] All
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                if (!Application.isEditor) return args;
                string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "args.txt");
                try
                {
                    return File.Exists(path)
                        ? args.Concat(File.ReadAllText(path).Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToArray()
                        : args;
                }
                catch (IOException) { return args; }
            }
        }
    }
}
