namespace M612Tuner.UI;

/// <summary>Colours, fonts and small factories so every page looks the same.</summary>
internal static class Theme
{
    public static readonly Color Back = Color.FromArgb(15, 17, 22);
    public static readonly Color Panel = Color.FromArgb(24, 27, 35);
    public static readonly Color CardBorder = Color.FromArgb(38, 43, 56);
    public static readonly Color Field = Color.FromArgb(34, 38, 49);
    public static readonly Color Border = Color.FromArgb(52, 58, 74);
    public static readonly Color Text = Color.FromArgb(230, 233, 240);
    public static readonly Color Muted = Color.FromArgb(136, 145, 163);
    public static readonly Color Accent = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentDark = Color.FromArgb(37, 99, 235);
    public static readonly Color Good = Color.FromArgb(52, 211, 153);
    public static readonly Color Warn = Color.FromArgb(251, 191, 36);
    public static readonly Color Bad = Color.FromArgb(239, 68, 68);

    public static readonly Font Body = new("Segoe UI", 9.75f);
    public static readonly Font Small = new("Segoe UI", 8.75f);
    public static readonly Font Strong = new("Segoe UI Semibold", 9.75f);
    public static readonly Font Heading = new("Segoe UI Semibold", 11.5f);
    public static readonly Font Title = new("Segoe UI Semibold", 15f);
    public static readonly Font Icons = new(IconFamily(), 12f);

    private static string IconFamily()
    {
        foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            if (FontFamily.Families.Any(f => f.Name == name))
                return name;
        return "Segoe UI Symbol";
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    /// <summary>Dark scroll bars (and dark drop-down lists) on Windows 10 1809+ and 11; ignored elsewhere.</summary>
    public static void DarkScrollBars(Control c)
    {
        void Set() { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } }
        if (c.IsHandleCreated) Set();
        else c.HandleCreated += (_, _) => Set();
    }

    /// <summary>Colours the native controls in a tree (text boxes, number boxes, lists) for the dark theme.</summary>
    public static void Apply(Control root)
    {
        if (root is ScrollableControl { AutoScroll: true } && root is not Form) DarkScrollBars(root);
        foreach (Control c in root.Controls)
        {
            if (c is ListBox or ComboBox or TextBox { Multiline: true } || c is ScrollableControl { AutoScroll: true }) DarkScrollBars(c);
            switch (c)
            {
                case TextBox or NumericUpDown or ComboBox or ListBox:
                    if (c.Parent is TextFrame) break;
                    c.BackColor = Field;
                    c.ForeColor = Text;
                    if (c is ComboBox cb) cb.FlatStyle = FlatStyle.Flat;
                    if (c is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
                    if (c is NumericUpDown nud) nud.BorderStyle = BorderStyle.FixedSingle;
                    if (c is ListBox lb && lb.DrawMode == DrawMode.Normal) lb.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case RadioButton:
                    c.ForeColor = Text;
                    break;
            }
            if (c.Controls.Count > 0 && c is not UpDownBase)
                Apply(c);
        }
    }

    public static Label Label(string text, Font? font = null, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        Font = font ?? Body,
        ForeColor = color ?? Text,
        Margin = new Padding(0, 7, 10, 2),
        UseMnemonic = false,
    };

    public static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Small,
        ForeColor = Muted,
        Margin = new Padding(6, 8, 0, 2),
        MaximumSize = new Size(380, 0),
        UseMnemonic = false,
    };

    public static RoundButton Button(string text, EventHandler onClick, bool primary = false)
    {
        var b = new RoundButton { Text = text, Primary = primary, AutoSize = true };
        b.Size = b.GetPreferredSize(Size.Empty);
        b.Click += onClick;
        return b;
    }

    public static FlatNumber Number(int min, int max, int increment = 1) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = increment,
        Width = 96,
        Font = Body,
        Margin = new Padding(0, 4, 10, 4),
        TextAlign = HorizontalAlignment.Right,
    };

    public static FlatCombo Combo(int width = 220)
    {
        var cb = new FlatCombo
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = width,
            Font = Body,
            Margin = new Padding(0, 4, 10, 4),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 24,
            MaxDropDownItems = 16,
        };
        cb.DrawItem += (s, e) =>
        {
            var combo = (ComboBox)s!;
            bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            var back = !combo.Enabled ? Panel : selected ? Accent : Field;
            using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0)
            {
                var r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, combo.Items[e.Index]?.ToString(), combo.Font, r, combo.Enabled ? Text : Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        };
        return cb;
    }

    /// <summary>
    /// A borderless list with rounded selection. Pass drawText false to paint the rows yourself
    /// (hook DrawItem); otherwise each row shows its item's text.
    /// </summary>
    public static ListBox List(int width, int height, int itemHeight, bool drawText = true)
    {
        var lb = new ListBox
        {
            Width = width,
            Height = height,
            Font = Body,
            IntegralHeight = false,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = itemHeight,
            BackColor = Field,
            ForeColor = Text,
            Margin = new Padding(0, 4, 20, 6),
        };
        if (drawText)
            lb.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                var list = (ListBox)s!;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using (var back = new SolidBrush(Field)) e.Graphics.FillRectangle(back, e.Bounds);
                if (selected)
                {
                    Draw.Smooth(e.Graphics);
                    using var path = Draw.Rounded(new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 2, e.Bounds.Width - 4, e.Bounds.Height - 4), 7);
                    using var fill = new SolidBrush(Draw.Mix(Field, Accent, 0.28));
                    e.Graphics.FillPath(fill, path);
                }
                var r = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, list.Items[e.Index]?.ToString(), list.Font, r, Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        return lb;
    }

    /// <summary>A tick box, for choosing several things at once.</summary>
    public static FlatCheck Check(string text) => new() { Text = text };

    /// <summary>One of a group of choices.</summary>
    public static FlatRadio Radio(string text, bool chosen = false) => new() { Text = text, Checked = chosen };

    /// <summary>An on/off switch, for a single setting.</summary>
    public static ToggleSwitch Toggle(string text) => new() { Text = text };

    public static FlatSlider Slider(int min, int max) => new() { Minimum = min, Maximum = max };

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var p = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        p.Controls.AddRange(controls);
        return p;
    }

    public static FlowLayoutPanel Column(params Control[] controls)
    {
        var p = Row(controls);
        p.FlowDirection = FlowDirection.TopDown;
        return p;
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Dark title bar on Windows 10 2004+ and 11.</summary>
    public static void DarkTitleBar(Form form)
    {
        form.HandleCreated += (_, _) =>
        {
            int on = 1;
            try
            {
                DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int));
                int caption = Back.R | (Back.G << 8) | (Back.B << 16); // DWMWA_CAPTION_COLOR (Windows 11)
                DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            }
            catch { }
        };
    }
}

/// <summary>Label / control / hint rows inside a card.</summary>
internal sealed class FormGrid : TableLayoutPanel
{
    public FormGrid()
    {
        ColumnCount = 3;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Margin = new Padding(0);
    }

    public void Add(Control c, int span = 1)
    {
        int row = RowCount++;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(c, 0, row);
        SetColumnSpan(c, span);
    }

    public void Field(string label, Control control, string? hint = null)
    {
        int row = RowCount++;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var l = Theme.Label(label);
        Controls.Add(l, 0, row);
        Controls.Add(control, 1, row);
        if (hint != null)
            Controls.Add(Theme.Hint(hint), 2, row);
    }
}
