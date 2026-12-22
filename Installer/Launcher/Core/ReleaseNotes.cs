using System.Text.RegularExpressions;

namespace Reborn.Launcher.Core;

public enum NoteStyle { Title, Heading, Text, Bullet }

/// <summary>A GitHub release body (Markdown) as plain lines: headings, bullets and text; links, emphasis, code marks,
/// pictures and HTML are reduced to their text.</summary>
public static partial class ReleaseNotes
{
    public static List<(NoteStyle Style, string Text)> Render(string markdown)
    {
        var lines = new List<(NoteStyle, string)>();
        bool fence = false;
        foreach (string raw in (markdown ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.TrimStart().StartsWith("```")) { fence = !fence; continue; }
            if (fence) { lines.Add((NoteStyle.Text, "    " + line)); continue; }
            string t = line.Trim();
            if (t.Length == 0) { if (lines.Count > 0 && lines[^1].Item2.Length > 0) lines.Add((NoteStyle.Text, "")); continue; }
            if (HorizontalRule().IsMatch(t)) continue;
            var h = Heading().Match(t);
            if (h.Success) { lines.Add((NoteStyle.Heading, Inline(h.Groups[1].Value))); continue; }
            var b = Bullet().Match(line);
            if (b.Success)
            {
                int depth = b.Groups[1].Value.Replace("\t", "  ").Length / 2;
                lines.Add((NoteStyle.Bullet, new string(' ', depth * 3) + "\u2022 " + Inline(b.Groups[2].Value)));
                continue;
            }
            lines.Add((NoteStyle.Text, Inline(t.TrimStart('>').Trim())));
        }
        while (lines.Count > 0 && lines[^1].Item2.Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    static string Inline(string s)
    {
        s = Picture().Replace(s, "$1");
        s = Link().Replace(s, "$1");
        s = Html().Replace(s, "");
        s = s.Replace("**", "").Replace("__", "").Replace("`", "");
        s = Emphasis().Replace(s, "$1");
        return s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Trim();
    }

    [GeneratedRegex(@"^#{1,6}\s+(.*?)\s*#*$")] private static partial Regex Heading();
    [GeneratedRegex(@"^(\s*)(?:[-*+]|\d+[.)])\s+(.*)$")] private static partial Regex Bullet();
    [GeneratedRegex(@"^(?:-{3,}|\*{3,}|_{3,})$")] private static partial Regex HorizontalRule();
    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")] private static partial Regex Picture();
    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")] private static partial Regex Link();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex Html();
    [GeneratedRegex(@"(?<![\w*])\*([^*\s][^*]*)\*(?![\w*])")] private static partial Regex Emphasis();
}
