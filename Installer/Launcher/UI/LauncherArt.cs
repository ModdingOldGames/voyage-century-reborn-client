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
                     .Concat(Website).Concat(Exit).Concat(Cancel)) b.Dispose();
    }
}
