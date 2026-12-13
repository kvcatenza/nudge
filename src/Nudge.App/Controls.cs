using System.Drawing.Drawing2D;
using Krypton.Toolkit;

namespace Nudge.App;

static class Shapes
{
    public static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

static class Ui
{
    static readonly KryptonManager Manager = new();

    public static void SetPalette(bool dark)
    {
        var env = Environment.GetEnvironmentVariable("NUDGE_PALETTE");
        if (env != null && Enum.TryParse<PaletteMode>(env, out var forced)) { Manager.GlobalPaletteMode = forced; return; }
        Manager.GlobalPaletteMode = dark ? PaletteMode.Microsoft365BlackDarkMode : PaletteMode.Microsoft365White;
    }

    /// <summary>Give every Krypton control the same large font, soft rounded fields and a quiet border.</summary>
    public static void Skin(Control root, bool dark)
    {
        var f = Body(11.5f);
        var fieldBack = dark ? Color.FromArgb(43, 43, 49) : Color.White;
        var fieldEdge = dark ? Color.FromArgb(96, 96, 108) : Color.FromArgb(184, 188, 198);
        var focusEdge = Color.FromArgb(59, 130, 246);
        var text = dark ? Color.FromArgb(236, 236, 240) : Color.FromArgb(28, 30, 36);
        var btnBack = dark ? Color.FromArgb(62, 62, 70) : Color.FromArgb(236, 238, 243);
        void Box(dynamic b, dynamic o)
        {
            b.Color1 = fieldBack;
            o.Color1 = fieldEdge; o.Width = 1; o.Rounding = 6; o.DrawBorders = PaletteDrawBorders.All;
        }
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case KryptonTextBox t:
                    t.StateCommon.Content.Font = f; t.StateCommon.Content.Color1 = text; Box(t.StateCommon.Back, t.StateCommon.Border);
                    t.StateActive.Border.Color1 = fieldEdge; break;
                case KryptonNumericUpDown n:
                    n.StateCommon.Content.Font = f; n.StateCommon.Content.Color1 = text; Box(n.StateCommon.Back, n.StateCommon.Border);
                    n.StateActive.Border.Color1 = fieldEdge; break;
                case KryptonComboBox b:
                    b.StateCommon.ComboBox.Content.Font = f; b.StateCommon.ComboBox.Content.Color1 = text;
                    Box(b.StateCommon.ComboBox.Back, b.StateCommon.ComboBox.Border);
                    b.StateActive.ComboBox.Border.Color1 = fieldEdge; break;
                case KryptonCheckBox k:
                    k.StateCommon.ShortText.Font = f; k.StateCommon.ShortText.Color1 = text;
                    break;
                case KryptonButton bt:
                    bt.StateCommon.Content.ShortText.Font = f; bt.StateCommon.Content.ShortText.Color1 = text;
                    bt.StateCommon.Back.Color1 = bt.StateCommon.Back.Color2 = btnBack;
                    bt.StateCommon.Border.Color1 = bt.StateCommon.Border.Color2 = fieldEdge;
                    bt.StateCommon.Border.Width = 1; bt.StateCommon.Border.Rounding = 8;
                    // size the button to its text at the new font (Krypton measured it at the old one)
                    bt.AutoSize = false;
                    var sz = TextRenderer.MeasureText(bt.Values.Text, f);
                    bt.Size = new Size(sz.Width + 34, Math.Max(36, sz.Height + 14));
                    break;
                case KryptonListBox l:
                    l.StateCommon.Item.Content.ShortText.Font = f; l.StateCommon.Item.Content.ShortText.Color1 = text;
                    Box(l.StateCommon.Back, l.StateCommon.Border); break;
                case KryptonDateTimePicker d:
                    d.StateCommon.Content.Font = f; d.StateCommon.Content.Color1 = text; Box(d.StateCommon.Back, d.StateCommon.Border); break;
            }
            if (c.HasChildren) Skin(c, dark);
        }
    }
    static readonly bool HasVariable = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text");
    static readonly bool HasDisplay = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Display");
    public static Font Body(float pt, FontStyle s = FontStyle.Regular) =>
        new(HasVariable ? "Segoe UI Variable Text" : "Segoe UI", pt, s);
    public static Font Display(float pt, FontStyle s = FontStyle.Regular) =>
        new(HasDisplay ? "Segoe UI Variable Display" : "Segoe UI", pt, s);
}

/// <summary>A small dot that breathes while something is running: the one moving thing on screen.</summary>
sealed class PulseDot : Control
{
    readonly System.Windows.Forms.Timer _t = new() { Interval = 50 };
    double _phase;
    bool _active;
    public Color Live { get; set; } = Color.FromArgb(14, 159, 110);
    public Color Idle { get; set; } = Color.FromArgb(140, 146, 156);

    public PulseDot()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(26, 26);
        _t.Tick += (_, _) => { _phase += 0.12; Invalidate(); };
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            // Respect the Windows "show animations" setting.
            if (value && SystemInformation.UIEffectsEnabled) _t.Start(); else _t.Stop();
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);
        var c = _active ? Live : Idle;
        int cx = Width / 2, cy = Height / 2;
        if (_active)
        {
            double k = (Math.Sin(_phase) + 1) / 2;           // 0..1
            int r = (int)(8 + 5 * k);
            using var halo = new SolidBrush(Color.FromArgb((int)(70 * (1 - k)) + 20, c));
            g.FillEllipse(halo, cx - r, cy - r, r * 2, r * 2);
        }
        using var b = new SolidBrush(c);
        g.FillEllipse(b, cx - 6, cy - 6, 12, 12);
    }

    protected override void Dispose(bool disposing) { if (disposing) _t.Dispose(); base.Dispose(disposing); }
}

/// <summary>A card with rounded corners and a thin border.</summary>
sealed class RoundedCard : FlowLayoutPanel
{
    bool _on;
    public Color BorderColor { get; set; } = Color.Gray;
    public Color AccentColor { get; set; } = Color.FromArgb(14, 159, 110);
    /// <summary>Shows a coloured edge when the feature on this card is running.</summary>
    public bool AccentOn { get => _on; set { if (_on != value) { _on = value; Invalidate(); } } }

    public RoundedCard() { DoubleBuffered = true; ResizeRedraw = true; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Shapes.Round(r, 12);
        using var fill = new SolidBrush(BackColor);
        using var pen = new Pen(BorderColor, 1f);
        g.FillPath(fill, path);
        if (_on)
        {
            using var clip = new Region(path);
            var old = g.Clip;
            g.SetClip(path, CombineMode.Replace);
            using var bar = new SolidBrush(AccentColor);
            g.FillRectangle(bar, 0, 0, 5, Height);
            g.Clip = old;
        }
        g.DrawPath(pen, path);
    }
}

/// <summary>A switch: a pill with a sliding knob, the word ON or OFF, and a focus ring.</summary>
sealed class SwitchButton : Button
{
    public SwitchButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        TabStop = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);

        bool on = Text == "ON";
        bool counting = Text.EndsWith('…');
        var pill = new Rectangle(1, 1, Width - 3, Height - 3);
        using (var path = Shapes.Round(pill, pill.Height / 2))
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(FlatAppearance.BorderColor, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        int knobD = pill.Height - 10;
        int knobX = on ? pill.Right - knobD - 5 : pill.X + 5;
        using (var knob = new SolidBrush(on ? Color.White : ForeColor))
            g.FillEllipse(knob, knobX, pill.Y + 5, knobD, knobD);

        var textRect = on
            ? new Rectangle(pill.X + 8, pill.Y, pill.Width - knobD - 18, pill.Height)
            : new Rectangle(pill.X + knobD + 10, pill.Y, pill.Width - knobD - 18, pill.Height);
        if (counting) textRect = pill;
        using var f = new Font("Segoe UI", 12.5f, FontStyle.Bold);
        TextRenderer.DrawText(g, Text, f, textRect, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        if (Focused && ShowFocusCues)
        {
            using var ring = new Pen(Color.FromArgb(0, 120, 215), 2f);
            using var path = Shapes.Round(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2);
            g.DrawPath(ring, path);
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); Invalidate(); }
}











