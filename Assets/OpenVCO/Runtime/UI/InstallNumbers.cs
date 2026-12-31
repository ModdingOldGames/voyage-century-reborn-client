using System.Text.RegularExpressions;

namespace OpenVCO.UI
{
    /// <summary>Numbers written wrongly in the install's texts, put right when the text is read (without Unity, for tools/ClientChecks).</summary>
    public static class InstallNumbers
    {
        /// <summary>"about 1,0000 audience" (finding_relic.ini, Athens Amphitheatre) is 10,000: the comma stands before three digits.</summary>
        public static string Fix(string text) => Regex.Replace(text ?? "", @"(?<![\d.,])(\d{1,3}),(\d)(\d{3})(?![\d,])", "$1$2,$3");
    }
}
