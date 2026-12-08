using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace M612Tuner.UI;

internal static class Draw
{
    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0)
        {
            p.AddRectangle(r);
            return p;
        }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}

/// <summary>A rounded panel with a title, used to group the settings on every page.</summary>
internal sealed class Card : Panel
{
    public FormGrid Grid { get; } = new();

    public Card(string title, string? subtitle)
    {
        DoubleBuffered = true;
        BackColor = Theme.Panel;
        Padding = new Padding(22, 16, 22, 18);
        Margin = new Padding(0, 0, 0, 14);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var stack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Top, BackColor = Theme.Panel };
        var head = Theme.Label(title, Theme.Heading);
        head.Margin = new Padding(0, 0, 0, subtitle == null ? 10 : 2);
        stack.Controls.Add(head);
        if (subtitle != null)
        {
            var sub = Theme.Hint(subtitle);
            sub.Margin = new Padding(0, 0, 0, 12);
            sub.MaximumSize = new Size(760, 0);
            stack.Controls.Add(sub);
        }
        Grid.BackColor = Theme.Panel;
        stack.Controls.Add(Grid);
        Controls.Add(stack);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Back);
        Draw.Smooth(e.Graphics);
        using var path = Draw.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12);
        using var fill = new SolidBrush(Theme.Panel);
        using var pen = new Pen(Theme.CardBorder);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>Cards stacked top to bottom, each as wide as the page. Section() starts a new card.</summary>
internal sealed class CardStack : FlowLayoutPanel
{
    private Card? _current;

    public CardStack()
    {
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Back;
        Margin = new Padding(0);
    }

    private Card Current => _current ??= NewCard("", null);

    private Card NewCard(string title, string? subtitle)
    {
        var card = new Card(title, subtitle);
        Controls.Add(card);
        _current = card;
        FitWidth();
        return card;
    }

    public void Section(string title, string? subtitle = null) => NewCard(title, subtitle);

    public void Field(string label, Control control, string? hint = null) => Current.Grid.Field(label, control, hint);

    public void Add(Control c, int span = 1) => Current.Grid.Add(c, span);

    /// <summary>Makes every card as wide as the scroll area.</summary>
    public void FitWidth(int? width = null)
    {
        int w = Math.Max(600, width ?? (Parent?.ClientSize.Width - Parent?.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth ?? 820));
        foreach (Control c in Controls)
        {
            c.MinimumSize = new Size(w, 0);
            c.MaximumSize = new Size(w, 0);
        }
    }
}

/// <summary>A pill on/off switch. It is a CheckBox underneath, so Checked and CheckedChanged work as usual.</summary>
internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        Height = 28;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
        Margin = new Padding(0, 2, 12, 2);
    }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        return new Size(46 + (string.IsNullOrEmpty(Text) ? 0 : 10 + t.Width), 28);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        var track = new RectangleF(1, (Height - 22) / 2f, 40, 22);
        Color on = Enabled ? Theme.Accent : Draw.Mix(Theme.Accent, Theme.Panel, 0.6);
        Color off = Enabled ? Theme.Field : Theme.Panel;
        using (var path = Draw.Rounded(track, 11))
        using (var b = new SolidBrush(Checked ? on : off))
        using (var pen = new Pen(Checked ? on : Theme.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        float kx = Checked ? track.Right - 19 : track.X + 3;
        using (var kb = new SolidBrush(Enabled ? Color.White : Theme.Muted))
            g.FillEllipse(kb, kx, track.Y + 3, 16, 16);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(52, 0, Width - 52, Height), Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A small square tick box in the theme colours (for picking several things at once).</summary>
internal sealed class FlatCheck : CheckBox
{
    public FlatCheck()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        Height = 26;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
        Margin = new Padding(0, 2, 14, 2);
    }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        return new Size(20 + (string.IsNullOrEmpty(Text) ? 0 : 8 + t.Width), 26);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        var box = new RectangleF(1, (Height - 18) / 2f, 18, 18);
        Color fill = Checked ? (Enabled ? Theme.Accent : Draw.Mix(Theme.Accent, Theme.Panel, 0.6)) : Theme.Field;
        using (var path = Draw.Rounded(box, 4))
        using (var b = new SolidBrush(fill))
        using (var pen = new Pen(Checked ? fill : Theme.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        if (Checked)
        {
            using var tick = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(tick, new[] { new PointF(box.X + 4.5f, box.Y + 9.5f), new PointF(box.X + 7.8f, box.Y + 12.8f), new PointF(box.X + 13.5f, box.Y + 5.5f) });
        }
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(26, 0, Width - 26, Height), Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A flat slider: track, filled part and a round thumb. Arrow keys and the mouse wheel step it.</summary>
internal sealed class FlatSlider : Control
{
    private int _min, _max = 10, _value;
    private bool _drag;

    public event EventHandler? ValueChanged;

    public FlatSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(240, 28);
        Cursor = Cursors.Hand;
        TabStop = true;
        Margin = new Padding(0, 2, 10, 2);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum { get => _min; set { _min = value; Value = _value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get => _max; set { _max = value; Value = _value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, _min, Math.Max(_min, _max));
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private RectangleF Track => new(9, Height / 2f - 2, Width - 18, 4);

    private void SetFromX(int x)
    {
        var t = Track;
        double f = Math.Clamp((x - t.X) / t.Width, 0, 1);
        Value = _min + (int)Math.Round(f * (_max - _min));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled) return;
        Focus();
        _drag = true;
        SetFromX(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag) SetFromX(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _drag = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Enabled && Focused) Value += Math.Sign(e.Delta);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Left or Keys.Down) Value--;
        if (e.KeyCode is Keys.Right or Keys.Up) Value++;
        if (e.KeyCode == Keys.Home) Value = _min;
        if (e.KeyCode == Keys.End) Value = _max;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        var t = Track;
        double f = _max > _min ? (_value - _min) / (double)(_max - _min) : 0;
        float x = t.X + (float)(f * t.Width);
        Color accent = Enabled ? Theme.Accent : Theme.Muted;
        using (var path = Draw.Rounded(t, 2))
        using (var b = new SolidBrush(Theme.Field))
            g.FillPath(b, path);
        using (var path = Draw.Rounded(new RectangleF(t.X, t.Y, Math.Max(4, x - t.X), t.Height), 2))
        using (var b = new SolidBrush(accent))
            g.FillPath(b, path);
        if (Focused)
            using (var halo = new SolidBrush(Color.FromArgb(60, accent)))
                g.FillEllipse(halo, x - 11, Height / 2f - 11, 22, 22);
        using (var kb = new SolidBrush(Enabled ? Color.White : Theme.Muted))
            g.FillEllipse(kb, x - 7, Height / 2f - 7, 14, 14);
    }
}

/// <summary>A rounded push button. Primary buttons use the accent colour.</summary>
internal sealed class RoundButton : Button
{
    private bool _hover, _down;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Danger { get; set; }

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
        Height = 34;
        Margin = new Padding(0, 4, 8, 4);
        Tag = "keep";
    }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        return new Size(t.Width + 32, 34);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (AutoSize) Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        Draw.Smooth(g);
        Color baseColor = Danger ? Theme.Bad : Primary ? Theme.Accent : Theme.Field;
        Color fill = !Enabled ? Theme.Field
            : _down ? Draw.Mix(baseColor, Color.Black, 0.15)
            : _hover ? Draw.Mix(baseColor, Color.White, 0.08)
            : baseColor;
        Color text = !Enabled ? Theme.Muted : (Primary || Danger) ? Color.White : Theme.Text;
        using (var path = Draw.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8))
        using (var b = new SolidBrush(fill))
        {
            g.FillPath(b, path);
            if (!Primary && !Danger || !Enabled)
                using (var pen = new Pen(Theme.Border))
                    g.DrawPath(pen, path);
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Accent, 1.5f))
                    g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>An entry in the side navigation: an icon, a label and an accent bar when selected.</summary>
internal sealed class NavItem : Control
{
    private bool _hover;
    private bool _selected;

    public string Glyph { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

    public NavItem(string glyph, string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Glyph = glyph;
        Text = text;
        Size = new Size(184, 42);
        Margin = new Padding(0, 0, 0, 4);
        Cursor = Cursors.Hand;
        Font = Theme.Body;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        if (_selected || _hover)
        {
            using var path = Draw.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), 8);
            using var b = new SolidBrush(_selected ? Theme.Field : Draw.Mix(Theme.Panel, Theme.Field, 0.5));
            g.FillPath(b, path);
        }
        if (_selected)
        {
            using var path = Draw.Rounded(new RectangleF(0, 10, 3, Height - 20), 1.5f);
            using var b = new SolidBrush(Theme.Accent);
            g.FillPath(b, path);
        }
        Color c = _selected ? Theme.Text : Theme.Muted;
        TextRenderer.DrawText(g, Glyph, Theme.Icons, new Rectangle(14, 0, 24, Height), _selected ? Theme.Accent : c, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(48, 0, Width - 52, Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A round colour dot that opens the colour picker.</summary>
internal sealed class ColorSwatch : Control
{
    private Color _color = Color.Red;
    private bool _hover;

    public event Action? ColorChanged;

    public ColorSwatch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(28, 28);
        Margin = new Padding(0, 2, 8, 2);
        Cursor = Cursors.Hand;
        Click += (_, _) =>
        {
            if (!Enabled) return;
            using var dlg = new ColorDialog { Color = _color, FullOpen = true, AnyColor = true };
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            {
                Value = dlg.Color;
                ColorChanged?.Invoke();
            }
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Value
    {
        get => _color;
        set { _color = Color.FromArgb(value.R, value.G, value.B); Invalidate(); }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        var c = Enabled ? _color : Draw.Mix(_color, Theme.Panel, 0.65);
        using (var b = new SolidBrush(c))
            g.FillEllipse(b, 3, 3, Width - 7, Height - 7);
        using (var pen = new Pen(_hover && Enabled ? Color.White : Theme.Border, _hover ? 2f : 1f))
            g.DrawEllipse(pen, 3, 3, Width - 7, Height - 7);
    }
}

/// <summary>Status text with a coloured dot in front (connection state, pending changes).</summary>
internal sealed class StatusDot : Control
{
    private Color _dot = Theme.Muted;

    public StatusDot()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = Theme.Body;
        Height = 24;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color DotColor { get => _dot; set { _dot = value; Invalidate(); } }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Width = 22 + TextRenderer.MeasureText(Text, Font).Width;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        using (var b = new SolidBrush(_dot))
            g.FillEllipse(b, 2, Height / 2f - 4, 8, 8);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(18, 0, Width - 18, Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A round option button in the theme colours.</summary>
internal sealed class FlatRadio : RadioButton
{
    public FlatRadio()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        Height = 26;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
        Margin = new Padding(0, 2, 18, 2);
    }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        return new Size(20 + (string.IsNullOrEmpty(Text) ? 0 : 8 + t.Width), 26);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        var ring = new RectangleF(1, (Height - 18) / 2f, 18, 18);
        Color accent = Enabled ? Theme.Accent : Draw.Mix(Theme.Accent, Theme.Panel, 0.6);
        using (var b = new SolidBrush(Theme.Field)) g.FillEllipse(b, ring);
        using (var pen = new Pen(Checked ? accent : Theme.Border, Checked ? 1.6f : 1f)) g.DrawEllipse(pen, ring);
        if (Checked)
            using (var dot = new SolidBrush(accent)) g.FillEllipse(dot, ring.X + 5, ring.Y + 5, 8, 8);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(26, 0, Width - 26, Height), Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// A number box in the theme: rounded border, and the native spin buttons swapped for two drawn
/// chevrons (click or hold them; the wheel and arrow keys still step the value).
/// </summary>
internal sealed class FlatNumber : NumericUpDown
{
    private readonly System.Windows.Forms.Timer _repeat = new() { Interval = 400 };
    private bool _up;

    public FlatNumber()
    {
        BorderStyle = BorderStyle.FixedSingle;
        foreach (Control c in Controls)
            if (c is not TextBox) c.Visible = false;
        _repeat.Tick += (_, _) => { _repeat.Interval = 60; Step(); };
    }

    private int StripLeft => Controls.OfType<TextBox>().FirstOrDefault()?.Right ?? Width - 18;

    private void Step()
    {
        if (_up) UpButton(); else DownButton();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || e.X < StripLeft) return;
        _up = e.Y < Height / 2;
        Controls.OfType<TextBox>().FirstOrDefault()?.Focus();
        Step();
        _repeat.Interval = 400;
        _repeat.Start();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _repeat.Stop();
    }

    protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
    protected override void OnLeave(EventArgs e) { base.OnLeave(e); _repeat.Stop(); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        using (var path = Draw.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 5))
        using (var fill = new SolidBrush(BackColor))
        using (var pen = new Pen(ContainsFocus ? Theme.Accent : Theme.Border))
        {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        float cx = StripLeft + (Width - 2 - StripLeft) / 2f;
        using var chevron = new Pen(Enabled ? Theme.Muted : Theme.Border, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float upY = Height * 0.34f, downY = Height * 0.66f;
        g.DrawLines(chevron, new[] { new PointF(cx - 3.5f, upY + 1.8f), new PointF(cx, upY - 1.8f), new PointF(cx + 3.5f, upY + 1.8f) });
        g.DrawLines(chevron, new[] { new PointF(cx - 3.5f, downY - 1.8f), new PointF(cx, downY + 1.8f), new PointF(cx + 3.5f, downY - 1.8f) });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _repeat.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// A drop-down list in the theme. The native combo paints first, then this draws the closed box
/// over it (rounded border, text, chevron); the open list is drawn by the DrawItem handler.
/// </summary>
internal sealed class FlatCombo : ComboBox
{
    private const int WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (!IsHandleCreated) return;
        if (m.Msg == WM_PAINT)
        {
            using var g = Graphics.FromHwnd(Handle);
            PaintBox(g);
        }
        else if ((m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT) && m.WParam != IntPtr.Zero)
        {
            using var g = Graphics.FromHdc(m.WParam);
            PaintBox(g);
        }
    }

    protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
    protected override void OnLeave(EventArgs e) { base.OnLeave(e); Invalidate(); }

    private void PaintBox(Graphics g)
    {
        var r = ClientRectangle;
        using (var outside = new SolidBrush(Parent?.BackColor ?? Theme.Panel)) g.FillRectangle(outside, r);
        Draw.Smooth(g);
        using (var path = Draw.Rounded(new RectangleF(0.5f, 0.5f, r.Width - 1.5f, r.Height - 1.5f), 5))
        using (var fill = new SolidBrush(Enabled ? Theme.Field : Theme.Panel))
        using (var pen = new Pen(Focused || DroppedDown ? Theme.Accent : Theme.Border))
        {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        string? text = SelectedIndex >= 0 ? GetItemText(SelectedItem) : "";
        TextRenderer.DrawText(g, text, Font, new Rectangle(10, 0, r.Width - 36, r.Height), Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        float cx = r.Width - 16, cy = r.Height / 2f;
        using var chevron = new Pen(Enabled ? Theme.Muted : Theme.Border, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(chevron, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
    }
}

/// <summary>A borderless text box inside a rounded frame.</summary>
internal sealed class TextFrame : Panel
{
    public TextBox Box { get; }

    public TextFrame(TextBox box, int width)
    {
        Box = box;
        DoubleBuffered = true;
        BackColor = Theme.Field;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = Theme.Field;
        box.ForeColor = Theme.Text;
        Margin = new Padding(0, 4, 10, 4);
        Width = width;
        if (box.Multiline)
        {
            Height = box.Height + 16;
            Padding = new Padding(10, 8, 4, 8);
            box.Dock = DockStyle.Fill;
        }
        else
        {
            Height = box.PreferredHeight + 14;
            Padding = new Padding(10, 7, 8, 0);
            box.Dock = DockStyle.Top;
        }
        Controls.Add(box);
        box.Enter += (_, _) => Invalidate();
        box.Leave += (_, _) => Invalidate();
        box.EnabledChanged += (_, _) => { box.BackColor = BackColor = box.Enabled ? Theme.Field : Theme.Panel; Invalidate(); };
        Click += (_, _) => box.Focus();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        Draw.Smooth(g);
        using var path = Draw.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6);
        using var fill = new SolidBrush(BackColor);
        using var pen = new Pen(Box.Focused ? Theme.Accent : Theme.Border);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }
}
