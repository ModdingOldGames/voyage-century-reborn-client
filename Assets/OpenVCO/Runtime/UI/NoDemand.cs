using System.Text.RegularExpressions;

namespace OpenVCO.UI
{
    /// <summary>0.70's Suspend.ini writes the requirement of a special skill that has none as "Requirement:null" or "(Talent
    /// Required: Null)" (77 sections). Such a line says nothing and is left out.</summary>
    public static class NoDemand
    {
        static readonly Regex Empty = new Regex(@"[:\uff1a](?:\\1c\d+#)?[\s\u0003]*null[\s\u0003]*\)?[\s\u0003]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool IsEmpty(string item) => item != null && Empty.IsMatch(item);
    }
}
