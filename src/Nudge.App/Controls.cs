using System.Drawing.Drawing2D;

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

/// <summary>A card with rounded corners and a thin border.</summary>
sealed class RoundedCard : FlowLayoutPanel
{
    public Color BorderColor { get; set; } = Color.Gray;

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
