using System.Drawing;
using System.Runtime.InteropServices;

namespace Reborn.Launcher.UI;

/// <summary>The original 0.70 launcher's pictures, read at run time from the player's own voyagecentury.exe (its bitmap
/// resources; the file is loaded as data only and never run). Nothing of it ships with Reborn. Null when it is missing or
/// does not have the expected pictures: the launcher then uses its plain look.</summary>
public sealed class LauncherArt : IDisposable
{
    public required Bitmap Background { get; init; }       // 831 x 713, magenta (255,0,255) is transparent
    public required Bitmap[] StartGame { get; init; }      // normal, hover, pressed, disabled (170 x 55)
    public required Bitmap[] Update { get; init; }
    public required Bitmap[] Options { get; init; }        // "Update Settings" (89 x 28)
    /// <summary>The same buttons reading "Options", which is what they open.</summary>
    public Bitmap[] OptionsLabelled => _options ??= [.. Exit.Select((b, i) => Relabel(b, "Options", disabled: i == 3))];
    Bitmap[]? _options;

    /// <summary>A small button with another text: the blank left part of the "Exit" button is drawn over its word and the
    /// text is set in the launcher's gold (grey when disabled) with its dark edge.</summary>
    internal static Bitmap Relabel(Bitmap exit, string text, bool disabled)
    {
        const int from = 26, to = 62;       // the columns of the word "Exit"; column 25 is blank in all four pictures
        var b = new Bitmap(exit);
        for (int y = 0; y < b.Height; y++)
        {
            var blank = exit.GetPixel(from - 1, y);
            for (int x = from; x < to; x++) b.SetPixel(x, y, blank);
        }
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        using var family = new FontFamily("Trebuchet MS");
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        path.AddString(text, family, (int)FontStyle.Bold, 13.5f, new RectangleF(0, 0, b.Width, b.Height - 1), format);
        using var edge = new Pen(Color.FromArgb(170, 30, 18, 8), 2.4f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        g.DrawPath(edge, path);
        using Brush fill = disabled ? new SolidBrush(Color.FromArgb(176, 176, 176))
            : new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 7, b.Width, 14), Color.FromArgb(246, 236, 130), Color.FromArgb(222, 168, 92), 90f);
        g.FillPath(fill, path);
        using var weight = new Pen(fill, 0.5f);     // as heavy as the original lettering
        g.DrawPath(weight, path);
        return b;
    }
    public required Bitmap[] Website { get; init; }        // "Official Website"
    public required Bitmap[] Exit { get; init; }
    public required Bitmap[] Cancel { get; init; }
    public required Bitmap ProgressEmpty { get; init; }    // 602 x 21
    public required Bitmap ProgressFull { get; init; }     // 598 x 21

    const uint LoadLibraryAsDatafile = 0x2, LoadLibraryAsImageResource = 0x20;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadImageW(IntPtr instance, IntPtr name, uint type, int cx, int cy, uint load);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

    public static LauncherArt? Load(string? voyagecenturyExe)
    {
        if (voyagecenturyExe == null || !File.Exists(voyagecenturyExe)) return null;
        IntPtr module = LoadLibraryExW(voyagecenturyExe, IntPtr.Zero, LoadLibraryAsDatafile | LoadLibraryAsImageResource);
        if (module == IntPtr.Zero) return null;
        var loaded = new List<Bitmap>();
        try
        {
            Bitmap Get(int id, int w, int h)
            {
                IntPtr hbm = LoadImageW(module, (IntPtr)id, 0 /* IMAGE_BITMAP */, 0, 0, 0x2000 /* LR_CREATEDIBSECTION */);
                if (hbm == IntPtr.Zero) throw new InvalidDataException("missing bitmap " + id);
                try
                {
                    using var image = Image.FromHbitmap(hbm);
                    if (image.Width != w || image.Height != h) throw new InvalidDataException("unexpected bitmap " + id);
                    var copy = new Bitmap(image); // detached from the GDI handle
                    loaded.Add(copy);
                    return copy;
                }
                finally { DeleteObject(hbm); }
            }
            Bitmap[] States(int first, int w, int h) => [Get(first, w, h), Get(first + 1, w, h), Get(first + 2, w, h), Get(first + 3, w, h)];
            return new LauncherArt
            {
                Background = Get(132, 831, 713),
                StartGame = States(145, 170, 55),
                Update = States(163, 170, 55),
                Options = States(167, 89, 28),
                Website = States(137, 89, 28),
                Exit = States(157, 89, 28),
                Cancel = States(171, 89, 28),
                ProgressEmpty = Get(161, 602, 21),
                ProgressFull = Get(162, 598, 21),
            };
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or ExternalException)
        {
            foreach (var b in loaded) b.Dispose();
            return null;
        }
        finally { FreeLibrary(module); }
    }

    public void Dispose()
    {
        foreach (var b in new[] { Background, ProgressEmpty, ProgressFull }.Concat(StartGame).Concat(Update).Concat(Options)
                     .Concat(Website).Concat(Exit).Concat(Cancel).Concat(_options ?? [])) b.Dispose();
    }
}
