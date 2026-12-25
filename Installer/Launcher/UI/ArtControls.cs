using System.Drawing;
using System.Windows.Forms;

namespace Reborn.Launcher.UI;

/// <summary>A button drawn with the 0.70 launcher's four pictures: normal, hover, pressed, disabled.</summary>
public sealed class ArtButton : Control
{
    readonly Bitmap[] _states;
    readonly Bitmap?[] _scaled = new Bitmap?[4];   // the pictures in this button's size, with larger Windows scaling
    bool _hover, _down;

    public ArtButton(Bitmap[] states, string text)
    {
        _states = states;
        Text = text;            // read by screen readers; the picture carries the visible text
        AccessibleRole = AccessibleRole.PushButton;
        Size = states[0].Size;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        // a click is a left press and release on the button (raised below, not by WinForms' screen hit test)
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        TabStop = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int i = !Enabled ? 3 : _down && _hover ? 2 : _hover || Focused ? 1 : 0;
        if (Size == _states[i].Size) { e.Graphics.DrawImageUnscaled(_states[i], 0, 0); return; }
        if (_scaled[i]?.Size != Size) { _scaled[i]?.Dispose(); _scaled[i] = Scaling.Resize(_states[i], Size); }
        e.Graphics.DrawImageUnscaled(_scaled[i]!, 0, 0);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool click = _down && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        _down = false;
        Invalidate();
        base.OnMouseUp(e);
        if (click) OnClick(e);
    }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty); base.OnKeyDown(e); }
}

/// <summary>The 0.70 launcher's progress bar: the empty bar, filled from the left with the gold bar.</summary>
public sealed class ArtProgress : Control
{
    readonly Bitmap _empty, _full;
    Bitmap? _scaledEmpty, _scaledFull;
    double _value;

    public ArtProgress(Bitmap empty, Bitmap full)
    {
        _empty = empty; _full = full;
        Size = full.Size;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    /// <summary>0..1.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double Value { get => _value; set { _value = Math.Clamp(value, 0, 1); Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Height != _full.Height)     // larger Windows scaling
        {
            if (_scaledFull?.Size != Size)
            {
                _scaledFull?.Dispose(); _scaledEmpty?.Dispose();
                _scaledFull = Scaling.Resize(_full, Size);
                _scaledEmpty = Scaling.Resize(_empty, new Size((int)Math.Round(_empty.Width * (Width / (double)_full.Width)), Height));
            }
            e.Graphics.DrawImageUnscaled(_scaledEmpty!, 0, 0);
            e.Graphics.SetClip(new Rectangle(0, 0, (int)Math.Round(Width * _value), Height));
            e.Graphics.DrawImageUnscaled(_scaledFull, 0, 0);
            return;
        }
        e.Graphics.DrawImage(_empty, new Rectangle(0, 0, Width, Height), new Rectangle(0, 0, Width, Height), GraphicsUnit.Pixel);
        int w = (int)Math.Round(_full.Width * _value);
        if (w > 0) e.Graphics.DrawImage(_full, new Rectangle(0, 0, w, Height), new Rectangle(0, 0, w, Height), GraphicsUnit.Pixel);
    }
}
