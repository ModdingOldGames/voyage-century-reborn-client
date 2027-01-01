using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>The warning for low provisions is 0.70's own state icon, not the empty frame of before (player report, 2027-01-01).</summary>
    static class ProvisionsChecks
    {
        public static void Run(Action<bool, string> check)
        {
            check(Provisions.Low(true, 0, 0) && Provisions.Low(true, 1, 0) && Provisions.Low(true, 2, 0), "provisions: the icon warns at sea below three days, also with none left");
            check(!Provisions.Low(true, 3, 0) && !Provisions.Low(true, -1, 0) && !Provisions.Low(false, 0, 9), "provisions: no icon with enough aboard, before the server told, or ashore");
            check(Provisions.Low(true, 20, 10), "provisions: the icon comes early when the server says how many minutes are left");
            string client = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
            string ini = client == null ? null : Path.Combine(client, "resource", "ini", "window", "OBJSTATE.INI");
            if (ini == null || !File.Exists(ini)) { Console.WriteLine("skip  provisions icon of the install: VCO_CLIENT_PATH names no 0.70 install"); return; }
            string section = Regex.Match(File.ReadAllText(ini, System.Text.Encoding.Latin1), @"(?m)^\[" + Provisions.Icon + @"\][^\r\n]*\r?\n(?:(?!\[)[^\n]*\n)*").Value;
            string image = Regex.Match(section, @"(?m)^image\s*=\s*(\S+)").Groups[1].Value.Replace('\\', '/');
            string file = Path.Combine(client, "resource", "TEXTURES", image + ".tx");
            check(image.Length > 0 && File.Exists(file), "provisions: 0.70 has the icon, " + (image.Length > 0 ? image : "no image named"));
            if (!File.Exists(file)) return;
            byte[] tx = File.ReadAllBytes(file);
            int colours = Enumerable.Range(0, (tx.Length - 24) / 4).Select(i => BitConverter.ToInt32(tx, 24 + 4 * i)).Distinct().Count();
            check(colours > 200, "provisions: it is a picture, not an empty frame (" + colours + " colours)");
        }
    }
}
