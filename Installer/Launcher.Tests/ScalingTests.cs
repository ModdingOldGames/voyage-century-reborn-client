using System.Drawing;
using Reborn.Launcher.UI;
using Xunit;

public class ScalingTests
{
    static readonly Size Frame = new(16, 39);

    [Theory]
    [InlineData(1f, 1366, 728, 1f)]
    [InlineData(1.25f, 1920, 1040, 1.25f)]
    [InlineData(1.5f, 1920, 1008, 1.5f)]
    [InlineData(2f, 3840, 2064, 2f)]
    [InlineData(1f, 800, 500, 1f)]          // never below the 100 % layout
    public void GrowsWithWindows(float windows, int width, int height, float factor) =>
        Assert.Equal(factor, Scaling.FactorFor(windows, new Size(560, 470), Frame, new Size(width, height)));

    /// <summary>1366 x 768 at 150 % (the taskbar takes 72 lines): each window with a title bar stays on the screen.</summary>
    [Theory]
    [InlineData(560, 470)]      // options
    [InlineData(860, 560)]      // setup
    [InlineData(720, 470)]      // launcher, plain look
    [InlineData(480, 120)]      // updating
    public void StaysOnASmallScreen(int width, int height)
    {
        float f = Scaling.FactorFor(1.5f, new Size(width, height), Frame, new Size(1366, 696));
        Assert.InRange(f, 1.1f, 1.5f);
        Assert.True(width * f + Frame.Width <= 1366.01f && height * f + Frame.Height <= 696.01f);
    }

    [Fact]
    public void ResizedPicturesKeepACleanTransparentEdge()
    {
        using var picture = new Bitmap(20, 20);
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 20; x++) picture.SetPixel(x, y, x < 10 ? Color.Magenta : Color.FromArgb(40, 80, 20));
        using var large = Scaling.Resize(picture, new Size(31, 31));
        for (int y = 0; y < 31; y++)
            for (int x = 0; x < 31; x++)
            {
                var c = large.GetPixel(x, y);
                Assert.True(c.ToArgb() == Color.Magenta.ToArgb() || (c.A == 255 && c.R < 60 && c.B < 40), x + "," + y + " " + c);
            }
        Assert.Equal(Color.Magenta.ToArgb(), large.GetPixel(2, 15).ToArgb());
    }
}
