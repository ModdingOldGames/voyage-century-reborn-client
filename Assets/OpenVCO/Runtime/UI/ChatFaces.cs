using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenVCO.UI
{
    /// <summary>
    /// The faces of the chat (0.70 window/FACE.INI, sections 0 to 32 on part10.tga, chosen in dlgChat's wndSelectFace). How 0.70 wrote one into a line
    /// is not known; ours is ":f1:" to ":f33:", plain letters that pass through every channel. The list draws the picture in its place.
    /// </summary>
    public static class ChatFaces
    {
        public const int Count = 33;
        /// <summary>FACE.INI "width": the room a face takes in a line; its picture is 20 x 20.</summary>
        public const int Room = 22;

        public struct Placed { public int Face, Line, X; }

        /// <param name="face">0 to 32, the section of FACE.INI</param>
        public static string Code(int face) => ":f" + (face + 1).ToString(CultureInfo.InvariantCulture) + ":";

        /// <summary>The face written at this place, and how many characters it takes; false when there is none.</summary>
        static bool At(string text, int i, out int face, out int length)
        {
            face = -1; length = 0;
            if (text[i] != ':' || i + 3 >= text.Length || text[i + 1] != 'f') return false;
            int end = text.IndexOf(':', i + 2);
            if (end < 0 || end - i > 4 || !int.TryParse(text.Substring(i + 2, end - i - 2), NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1 || n > Count) return false;
            face = n - 1; length = end - i + 1;
            return true;
        }

        public static bool Has(string text)
        {
            for (int i = 0; text != null && i < text.Length; i++) if (At(text, i, out _, out _)) return true;
            return false;
        }

        /// <summary>The words alone, for a balloon over the head.</summary>
        public static string Words(string text)
        {
            if (!Has(text)) return text;
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
                if (At(text, i, out _, out int length)) i += length - 1; else sb.Append(text[i]);
            return sb.ToString().Trim();
        }

        /// <summary>The line broken to <paramref name="width"/>, blanks where the faces go, and their places. Rich text tags take no room.</summary>
        public static string Lay(string rich, Func<char, int> advance, int width, List<Placed> places)
        {
            var sb = new StringBuilder(rich.Length + 16);
            int blank = Math.Max(1, advance(' ')), blanks = (Room + blank - 1) / blank;
            int x = 0, line = 0, word = 0, wordX = 0; // where the last word begins, in the text and on the line
            for (int i = 0; i < rich.Length; i++)
            {
                char c = rich[i];
                if (c == '\n') { sb.Append(c); x = 0; line++; word = sb.Length; wordX = 0; continue; }
                if (c == '<' && rich.IndexOf('>', i) is int close && close > i) { sb.Append(rich, i, close - i + 1); i = close; continue; }
                if (At(rich, i, out int face, out int length))
                {
                    int room = blanks * blank;
                    if (x > 0 && x + room > width) { sb.Append('\n'); x = 0; line++; }
                    places.Add(new Placed { Face = face, Line = line, X = x + (room - 20) / 2 });
                    sb.Append(' ', blanks);
                    x += room; word = sb.Length; wordX = x;
                    i += length - 1;
                    continue;
                }
                int wide = advance(c);
                if (c != ' ' && x > 0 && x + wide > width)
                {
                    if (wordX > 0) { sb.Insert(word, '\n'); word++; x -= wordX; } // the whole word goes down
                    else { sb.Append('\n'); word = sb.Length; x = 0; }
                    line++; wordX = 0;
                }
                sb.Append(c);
                x += wide;
                if (c == ' ') { word = sb.Length; wordX = x; }
            }
            return sb.ToString();
        }
    }

    /// <summary>The chat's input line: the channel in brackets, then what is typed. 0.70 puts the field at x 67 whatever the channel is called, so
    /// "[Private Chat]" and the typed text lay on each other (Cod 2026-12-28).</summary>
    public static class ChatInputRow
    {
        /// <summary>DlgChat.xml: lblCurrChatType at 29, inputword from 67 to 277.</summary>
        public const float Label = 29f, Field = 67f, End = 277f, Gap = 4f, Longest = 130f;

        /// <param name="caption">width of the channel's caption in pixels</param>
        public static (float LabelWidth, float FieldX, float FieldWidth) Place(float caption)
        {
            float label = Math.Min(caption, Longest), x = Math.Max(Field, Label + label + Gap);
            return (x - Gap - Label, x, End - x);
        }
    }

    /// <summary>Where the chat (left) and the shortcut bar (right) meet. At 1024x768 the bar's picture begins at x 298 with an empty strip
    /// beside its figurehead, and the chat reaches to 330: the bar lay over the face button and took its clicks (Codex, live tests 2).</summary>
    public static class ChatCorner
    {
        /// <summary>DlgChat.xml: dlgChat is 330 wide.</summary>
        public const float ChatRight = 330f;
        /// <summary>interface_main.ini: the bar's picture is 726 wide; its first cell begins 83 in.</summary>
        public const float BarWidth = 726f, BarFirstCell = 83f;

        /// <summary>How much of the bar's left side lets the mouse through to the chat, on a screen this wide (768 high).</summary>
        public static float BarGivesWay(float screenWidth) => Math.Min(BarFirstCell, Math.Max(0f, ChatRight - (screenWidth - BarWidth)));

        /// <summary>The window of the faces: beside the figurehead of the narrowest screen (4:3), not under it.</summary>
        public static float FacesLeft(float wanted, float width) => Math.Min(wanted, 1024f - BarWidth - width);
    }
}
