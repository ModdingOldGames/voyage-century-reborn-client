using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Reborn.Launcher.UI;

/// <summary>Windows scaling for the launcher's windows. They are laid out for 100 % and then grow with the scaling Windows
/// uses, layout and text together, but never past the screen: on a small screen with a large scaling the whole window stays
/// a little smaller instead, so every button can be reached. At 100 % nothing is changed.</summary>
internal sealed class Scaling
{
    /// <summary>1 at 100 %. Never less: the 100 % layout is the smallest one.</summary>
    public float Factor { get; }
    readonly float _fonts;

    /// <summary>For a form whose border style and 100 % client size are set.</summary>
    public Scaling(Form form)
    {
        form.AutoScaleMode = AutoScaleMode.None;    // scaled here, once
        var area = AreaForTests ?? Screen.FromPoint(Control.MousePosition).WorkingArea;
        float windows = form.DeviceDpi / 96f;
        Factor = FactorFor(windows, form.ClientSize, form.Size - form.ClientSize, area.Size);
        _fonts = Factor / windows;
    }

    /// <summary>The screen area a test pretends to have.</summary>
    internal static Rectangle? AreaForTests { get; set; }

    internal static float FactorFor(float windows, Size client, Size frame, Size area) =>
        Math.Max(1f, Math.Min(windows, Math.Min((area.Width - frame.Width) / (float)client.Width, (area.Height - frame.Height) / (float)client.Height)));

    /// <summary>A font for the scaled window. Windows already enlarges point sizes; this takes back what the screen has no room for.</summary>
    public Font Font(string family, float points, FontStyle style = FontStyle.Regular) => new(family, points * _fonts, style);

    /// <summary>Enlarges the finished 100 % layout.</summary>
    public void Apply(Form form)
    {
        if (Factor == 1f) return;
        form.Scale(new SizeF(Factor, Factor));
        ButtonsFitTheirText(form);
    }

    // a button that sizes itself had already grown with its text before the layout was enlarged
    void ButtonsFitTheirText(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is Button { AutoSize: true }) c.Size = new Size((int)(75 * Factor), (int)(23 * Factor));   // grows to its text
            ButtonsFitTheirText(c);
        }
    }

    /// <summary>The picture in another size. Magenta stays pure magenta (the launcher's transparent colour) with a clean edge.</summary>
    public static Bitmap Resize(Bitmap picture, Size size)
    {
        using var source = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(source))
        using (var clear = new ImageAttributes())
        {
            clear.SetColorKey(Color.Magenta, Color.Magenta);
            g.DrawImage(picture, new Rectangle(Point.Empty, source.Size), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, clear);
        }
        var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(result))
        using (var edges = new ImageAttributes())
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source, new Rectangle(Point.Empty, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
        }
        var data = result.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var pixels = new int[size.Width * size.Height];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (uint)pixels[i] >> 24 >= 128 ? pixels[i] | unchecked((int)0xFF000000) : unchecked((int)0xFFFF00FF);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        result.UnlockBits(data);
        return result;
    }
}
