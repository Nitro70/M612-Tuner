using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

internal sealed class ButtonsPage : Page
{
    public override string Title => "Buttons";
    public override string Glyph => "\uE962";

    private readonly ListBox _list = Theme.List(330, 9 * 46 + 4, 46, drawText: false);
    private readonly ToggleSwitch _showAll = Theme.Toggle("Show all 16 slots");
    private readonly ComboBox _function = Theme.Combo(260);
    private readonly Label _summary = Theme.Hint("");
    private readonly FlowLayoutPanel _editorHost = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
    private readonly List<int> _slots = new();

    // Sub-editors
    private readonly FlowLayoutPanel _clickPanel, _firePanel, _comboPanel, _macroPanel, _dpiPanel, _lockPanel, _vScrollPanel, _hScrollPanel, _plainPanel;
    private readonly CheckBox[] _clickBits = KeyCatalog.MouseButtons.Select(b => Theme.Check(b.Name)).ToArray();
    private readonly NumericUpDown _fireInterval = Theme.Number(Limits.FireIntervalMin, 255);
    private readonly NumericUpDown _fireCount = Theme.Number(0, Limits.FireCountMax);
    private readonly RadioButton _comboKeys = Theme.Radio("Keyboard keys", chosen: true);
    private readonly RadioButton _comboMedia = Theme.Radio("Media key");
    private readonly CheckBox[] _modBits = KeyCatalog.Modifiers.Select(m => Theme.Check(m.Name)).ToArray();
    private readonly ComboBox _key1 = Theme.Combo(170);
    private readonly ComboBox _key2 = Theme.Combo(170);
    private readonly ComboBox _media = Theme.Combo(220);
    private readonly TextBox _capture = new() { Width = 300, Font = Theme.Body, ReadOnly = true, Text = "Click here, then press a key combo", Margin = new Padding(0, 4, 8, 4) };
    private readonly Label _comboPreview = Theme.Hint("");
    private readonly Label _macroInfo = Theme.Label("");
    private readonly ComboBox _repeat = Theme.Combo(240);
    private readonly NumericUpDown _repeatCount = Theme.Number(1, ButtonTypes.RepeatMaxCount);
    private readonly ComboBox _dpiAction = Theme.Combo(160);
    private readonly NumericUpDown _lockDpi = Theme.Number(100, 4000, 50);
    private readonly Label _lockActual = Theme.Hint("");
    private readonly ComboBox _vScroll = Theme.Combo(140);
    private readonly ComboBox _hScroll = Theme.Combo(140);
    private readonly Label _plainHint = Theme.Hint("");

    private static readonly (byte Code, string Name)[] KeyChoices = new[] { ((byte)0, "(none)") }.Concat(KeyCatalog.Keys).ToArray();
    private static readonly string[] RepeatModes = { "Play once", "Repeat a number of times", "Repeat while held", "Repeat until pressed again", "Repeat until any key is pressed" };

    private int Slot => _list.SelectedIndex >= 0 && _list.SelectedIndex < _slots.Count ? _slots[_list.SelectedIndex] : -1;

    public ButtonsPage()
    {
        Grid.Section("Buttons",
            "Pick a button, then what it does. Beyond Redragon's app: rapid fire on any button from 1 ms with up to 255 shots per press, " +
            "several mouse buttons from one press, key combos with any modifiers and F13 to F24, and DPI lock at any DPI.");

        foreach (var f in ButtonTypes.Offered) _function.Items.Add(f.Name);
        _dpiAction.Items.AddRange(new object[] { "Cycle stages", "DPI up", "DPI down" });
        _vScroll.Items.AddRange(new object[] { "Scroll up", "Scroll down" });
        _hScroll.Items.AddRange(new object[] { "Scroll left", "Scroll right" });
        foreach (var k in KeyChoices) { _key1.Items.Add(k.Name); _key2.Items.Add(k.Name); }
        foreach (var m in KeyCatalog.Media) _media.Items.Add(m.Name);
        foreach (var r in RepeatModes) _repeat.Items.Add(r);

        _clickPanel = Stack(Theme.Hint("Ticking more than one presses them together (for example Left + Right)."), Theme.Row(_clickBits));
        _firePanel = Stack(
            Theme.Row(Caption("Time between shots (ms)"), _fireInterval),
            Theme.Row(Caption("Shots per press"), _fireCount, Theme.Hint("0 = keep firing while held")),
            Theme.Hint("Over USB the mouse sends 125 reports a second and each shot needs a press and a release, so it tops out near 62 shots a second at 8 ms or less."));
        var modRows = Stack(Theme.Row(_modBits.Take(4).ToArray()), Theme.Row(_modBits.Skip(4).ToArray()));
        _comboPanel = Stack(
            Theme.Row(_comboKeys, _comboMedia),
            modRows,
            Theme.Row(Caption("Key"), _key1, Theme.Label("then"), _key2),
            new TextFrame(_capture, 330),
            Theme.Row(Caption("Media key"), _media),
            _comboPreview);
        _macroPanel = Stack(
            _macroInfo,
            Theme.Button("Edit macro...", (_, _) => EditMacro()),
            Theme.Row(Caption("Repeat"), _repeat, _repeatCount),
            Theme.Hint("The macro is stored in the slot that belongs to this button."));
        _dpiPanel = Stack(Theme.Row(Caption("Action"), _dpiAction));
        _lockPanel = Stack(Theme.Row(Caption("DPI while held"), _lockDpi, _lockActual), Theme.Hint("Native sensor DPI, 100-4000."));
        _vScrollPanel = Stack(Theme.Row(Caption("Direction"), _vScroll));
        _hScrollPanel = Stack(Theme.Row(Caption("Direction"), _hScroll));
        _plainPanel = Stack(_plainHint);
        _editorHost.Controls.AddRange(new Control[] { _clickPanel, _firePanel, _comboPanel, _macroPanel, _dpiPanel, _lockPanel, _vScrollPanel, _hScrollPanel, _plainPanel });

        var right = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
        right.Controls.Add(Theme.Row(Caption("Function"), _function));
        right.Controls.Add(_summary);
        right.Controls.Add(_editorHost);

        var body = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        var left = Stack(_list, _showAll);
        body.Controls.Add(left);
        body.Controls.Add(right);
        Grid.Add(body, 3);

        _list.DrawItem += DrawButtonItem;
        _list.SelectedIndexChanged += (_, _) => ShowSlot();
        _showAll.CheckedChanged += (_, _) => FillList();
        _function.SelectedIndexChanged += (_, _) => FunctionPicked();
        foreach (var cb in _clickBits) cb.CheckedChanged += (_, _) => Commit();
        _fireInterval.ValueChanged += (_, _) => Commit();
        _fireCount.ValueChanged += (_, _) => Commit();
        _comboKeys.CheckedChanged += (_, _) => { UpdateComboEnabled(); Commit(); };
        foreach (var cb in _modBits) cb.CheckedChanged += (_, _) => Commit();
        _key1.SelectedIndexChanged += (_, _) => Commit();
        _key2.SelectedIndexChanged += (_, _) => Commit();
        _media.SelectedIndexChanged += (_, _) => Commit();
        _repeat.SelectedIndexChanged += (_, _) => { _repeatCount.Visible = _repeat.SelectedIndex == 1; Commit(); };
        _repeatCount.ValueChanged += (_, _) => Commit();
        _dpiAction.SelectedIndexChanged += (_, _) => Commit();
        _lockDpi.ValueChanged += (_, _) => Commit();
        _vScroll.SelectedIndexChanged += (_, _) => Commit();
        _hScroll.SelectedIndexChanged += (_, _) => Commit();
        _capture.KeyDown += CaptureKey;
        _capture.Enter += (_, _) => _capture.Text = "Press a key combo now...";
    }

    /// <summary>A label of fixed width, so the boxes in the editor on the right line up.</summary>
    private static Label Caption(string text)
    {
        var l = Theme.Label(text);
        l.AutoSize = false;
        l.Size = new Size(170, 30);
        l.TextAlign = ContentAlignment.MiddleLeft;
        l.Margin = new Padding(0, 2, 6, 2);
        return l;
    }

    private static FlowLayoutPanel Stack(params Control[] controls)
    {
        var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 4, 0, 4) };
        p.Controls.AddRange(controls);
        return p;
    }

    protected override void LoadValues()
    {
        FillList();
    }

    public void SelectSlotForPreview(int slot)
    {
        int i = _slots.IndexOf(slot);
        if (i >= 0) _list.SelectedIndex = i;
    }

    private void FillList()
    {
        int keep = Slot;
        _slots.Clear();
        _list.Items.Clear();
        IEnumerable<int> slots = _showAll.Checked ? Enumerable.Range(0, FlashLayout.KeySlots) : PhysicalButtons.All.Select(b => b.Slot);
        foreach (int s in slots)
        {
            _slots.Add(s);
            _list.Items.Add(s);
        }
        int idx = _slots.IndexOf(keep);
        _list.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private void RefreshListText()
    {
        int i = _list.SelectedIndex;
        if (i < 0) return;
        _list.Invalidate(_list.GetItemRectangle(i));
    }

    /// <summary>Two-line list rows: the button's name, then what it does now.</summary>
    private void DrawButtonItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _slots.Count) return;
        int slot = _slots[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics;
        using (var back = new SolidBrush(Theme.Field)) g.FillRectangle(back, e.Bounds);
        Draw.Smooth(g);
        var r = new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 2, e.Bounds.Width - 4, e.Bounds.Height - 4);
        if (selected)
        {
            using var path = Draw.Rounded(r, 8);
            using var fill = new SolidBrush(Draw.Mix(Theme.Field, Theme.Accent, 0.28));
            g.FillPath(fill, path);
            using var bar = new SolidBrush(Theme.Accent);
            g.FillRectangle(bar, r.X + 1, r.Y + 9, 3, r.Height - 18);
        }
        var flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var name = new Rectangle(e.Bounds.X + 14, e.Bounds.Y + 5, e.Bounds.Width - 22, 20);
        var what = new Rectangle(e.Bounds.X + 14, e.Bounds.Y + 24, e.Bounds.Width - 22, 18);
        TextRenderer.DrawText(g, PhysicalButtons.NameOf(slot), Theme.Strong, name, Theme.Text, flags);
        TextRenderer.DrawText(g, Describe.ButtonFunction(Img, slot), Theme.Small, what, selected ? Theme.Text : Theme.Muted, flags);
    }

    private void ShowSlot()
    {
        int slot = Slot;
        if (slot < 0) return;
        bool was = Loading;
        Loading = true;
        try
        {
            var (type, p1, p2) = Img.GetQuad(FlashLayout.KeyAddress(slot));
            if (!Img.QuadValid(FlashLayout.KeyAddress(slot))) type = ButtonTypes.Disabled;
            int fi = Array.FindIndex(ButtonTypes.Offered, o => o.Type == type);
            _function.SelectedIndex = fi;
            LoadEditor(type, p1, p2, slot);
            ShowEditor(type);
            _summary.Text = fi >= 0 ? "Now: " + Describe.ButtonFunction(Img, slot) : $"Now: an unusual function (type {type}). Pick a new one to replace it.";
        }
        finally { Loading = was; }
    }

    private void LoadEditor(byte type, byte p1, byte p2, int slot)
    {
        for (int i = 0; i < _clickBits.Length; i++)
            _clickBits[i].Checked = type == ButtonTypes.MouseClick && (p1 & KeyCatalog.MouseButtons[i].Bit) != 0;
        SetNumber(_fireInterval, type == ButtonTypes.RapidFire ? p1 : 10);
        SetNumber(_fireCount, type == ButtonTypes.RapidFire ? p2 : 0);
        _dpiAction.SelectedIndex = type == ButtonTypes.Dpi && p1 is >= 1 and <= 3 ? p1 - 1 : 0;
        SetNumber(_lockDpi, type == ButtonTypes.DpiLock ? Sensor3104.CodeToDpi(p1) : 400);
        _lockActual.Text = $"actual {Sensor3104.CodeToDpi(Sensor3104.DpiToCode((int)_lockDpi.Value))}";
        _vScroll.SelectedIndex = type == ButtonTypes.VScroll && p1 == 2 ? 1 : 0;
        _hScroll.SelectedIndex = type == ButtonTypes.HScroll && p1 == 2 ? 1 : 0;

        // Shortcut
        var events = Img.GetShortcut(slot);
        bool media = events.Count > 0 && events.All(e => e.Kind == EventKind.Media);
        _comboMedia.Checked = media;
        _comboKeys.Checked = !media;
        byte mods = 0;
        var keys = new List<byte>();
        foreach (var e in events.Where(e => e.State == KeyState.Down))
        {
            if (e.Kind == EventKind.Modifier) mods |= (byte)e.Code;
            else if (e.Kind == EventKind.Key && !keys.Contains((byte)e.Code)) keys.Add((byte)e.Code);
        }
        for (int i = 0; i < _modBits.Length; i++) _modBits[i].Checked = (mods & KeyCatalog.Modifiers[i].Bit) != 0;
        _key1.SelectedIndex = Math.Max(0, Array.FindIndex(KeyChoices, k => keys.Count > 0 && k.Code == keys[0]));
        _key2.SelectedIndex = Math.Max(0, Array.FindIndex(KeyChoices, k => keys.Count > 1 && k.Code == keys[1]));
        int mi = media ? Array.FindIndex(KeyCatalog.Media, m => m.Code == events[0].Code) : -1;
        _media.SelectedIndex = mi >= 0 ? mi : 0;
        bool fits = media ? events.Count == 2 : keys.Count <= 2 && events.All(e => e.Kind is EventKind.Modifier or EventKind.Key);
        _comboPreview.Text = events.Count == 0 || fits ? ""
            : "This combo has more steps than the boxes above show; changing anything here replaces it. Sends: " + Describe.Combo(events);
        UpdateComboEnabled();

        // Macro
        int macroSlot = slot;
        int count = Img.MacroEventCount(macroSlot);
        _macroInfo.Text = count > 0 ? $"Macro \"{Img.GetMacroName(macroSlot)}\": {count} events" : "No macro recorded for this button yet.";
        _repeat.SelectedIndex = p2 switch
        {
            ButtonTypes.RepeatWhileHeld => 2,
            ButtonTypes.RepeatUntilPressedAgain => 3,
            ButtonTypes.RepeatUntilAnyKey => 4,
            >= 2 and <= ButtonTypes.RepeatMaxCount when type == ButtonTypes.Macro => 1,
            _ => 0,
        };
        SetNumber(_repeatCount, type == ButtonTypes.Macro && p2 is >= 1 and <= ButtonTypes.RepeatMaxCount ? p2 : 2);
        _repeatCount.Visible = _repeat.SelectedIndex == 1;
    }

    private void ShowEditor(byte type)
    {
        _clickPanel.Visible = type == ButtonTypes.MouseClick;
        _firePanel.Visible = type == ButtonTypes.RapidFire;
        _comboPanel.Visible = type == ButtonTypes.Shortcut;
        _macroPanel.Visible = type == ButtonTypes.Macro;
        _dpiPanel.Visible = type == ButtonTypes.Dpi;
        _lockPanel.Visible = type == ButtonTypes.DpiLock;
        _vScrollPanel.Visible = type == ButtonTypes.VScroll;
        _hScrollPanel.Visible = type == ButtonTypes.HScroll;
        _plainPanel.Visible = type is ButtonTypes.ReportRateSwitch or ButtonTypes.Disabled;
        _plainHint.Text = type == ButtonTypes.ReportRateSwitch
            ? "Cycles the stored report rate (only matters on the 2.4 GHz receiver; the cable stays at 125 Hz)."
            : "The button does nothing.";
    }

    private void UpdateComboEnabled()
    {
        bool keys = _comboKeys.Checked;
        foreach (var cb in _modBits) cb.Enabled = keys;
        _key1.Enabled = _key2.Enabled = _capture.Enabled = keys;
        _media.Enabled = !keys;
    }

    private void FunctionPicked()
    {
        if (Loading || Slot < 0 || _function.SelectedIndex < 0) return;
        byte type = ButtonTypes.Offered[_function.SelectedIndex].Type;
        if (type == ButtonTypes.MouseClick && !_clickBits.Any(c => c.Checked))
        {
            Loading = true;
            _clickBits[0].Checked = true;
            Loading = false;
        }
        ShowEditor(type);
        Commit();
    }

    private void Commit()
    {
        if (Loading || Slot < 0 || _function.SelectedIndex < 0) return;
        int slot = Slot;
        byte type = ButtonTypes.Offered[_function.SelectedIndex].Type;
        byte p1 = 0, p2 = 0;
        switch (type)
        {
            case ButtonTypes.MouseClick:
                for (int i = 0; i < _clickBits.Length; i++)
                    if (_clickBits[i].Checked) p1 |= KeyCatalog.MouseButtons[i].Bit;
                break;
            case ButtonTypes.RapidFire:
                p1 = (byte)_fireInterval.Value;
                p2 = (byte)_fireCount.Value;
                break;
            case ButtonTypes.Shortcut:
                Img.SetShortcut(slot, BuildShortcut());
                _comboPreview.Text = "";
                break;
            case ButtonTypes.Macro:
                p1 = (byte)slot;
                p2 = _repeat.SelectedIndex switch
                {
                    1 => (byte)_repeatCount.Value,
                    2 => ButtonTypes.RepeatWhileHeld,
                    3 => ButtonTypes.RepeatUntilPressedAgain,
                    4 => ButtonTypes.RepeatUntilAnyKey,
                    _ => 1,
                };
                break;
            case ButtonTypes.Dpi:
                p1 = (byte)(_dpiAction.SelectedIndex + 1);
                break;
            case ButtonTypes.DpiLock:
                p1 = Sensor3104.DpiToCode((int)_lockDpi.Value);
                _lockActual.Text = $"actual {Sensor3104.CodeToDpi(p1)}";
                break;
            case ButtonTypes.VScroll:
                p1 = (byte)(_vScroll.SelectedIndex + 1);
                break;
            case ButtonTypes.HScroll:
                p1 = (byte)(_hScroll.SelectedIndex + 1);
                break;
        }
        Img.SetQuad(FlashLayout.KeyAddress(slot), type, p1, p2);
        _summary.Text = "Now: " + Describe.ButtonFunction(Img, slot);
        RefreshListText();
        Edited();
    }

    private List<MacroEvent> BuildShortcut()
    {
        var list = new List<MacroEvent>();
        if (_comboMedia.Checked)
        {
            ushort code = KeyCatalog.Media[Math.Max(0, _media.SelectedIndex)].Code;
            list.Add(new MacroEvent(KeyState.Down, EventKind.Media, code, 0));
            list.Add(new MacroEvent(KeyState.Up, EventKind.Media, code, 0));
            return list;
        }
        byte mods = 0;
        for (int i = 0; i < _modBits.Length; i++)
            if (_modBits[i].Checked) mods |= KeyCatalog.Modifiers[i].Bit;
        var keys = new[] { _key1, _key2 }.Select(c => KeyChoices[Math.Max(0, c.SelectedIndex)].Code).Where(k => k != 0).Distinct().ToList();
        if (mods != 0) list.Add(new MacroEvent(KeyState.Down, EventKind.Modifier, mods, 0));
        foreach (var k in keys) list.Add(new MacroEvent(KeyState.Down, EventKind.Key, k, 0));
        for (int i = keys.Count - 1; i >= 0; i--) list.Add(new MacroEvent(KeyState.Up, EventKind.Key, keys[i], 0));
        if (mods != 0) list.Add(new MacroEvent(KeyState.Up, EventKind.Modifier, mods, 0));
        return list.Count >= 2 ? list : new List<MacroEvent>();
    }

    private void CaptureKey(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
        byte mod = KeyCatalog.ModifierFromWinFormsKey(e.KeyCode);
        byte key = KeyCatalog.FromWinFormsKey(e.KeyCode);
        Loading = true;
        try
        {
            if (mod != 0)
            {
                for (int i = 0; i < _modBits.Length; i++)
                    if (KeyCatalog.Modifiers[i].Bit == mod) _modBits[i].Checked = true;
                return;
            }
            if (key == 0) return;
            _modBits[0].Checked |= e.Control;
            _modBits[1].Checked |= e.Shift;
            _modBits[2].Checked |= e.Alt;
            _key1.SelectedIndex = Array.FindIndex(KeyChoices, k => k.Code == key);
            _key2.SelectedIndex = 0;
        }
        finally
        {
            Loading = false;
        }
        Commit();
        _capture.Text = "Captured. Click here again to capture another.";
    }

    private void EditMacro()
    {
        int slot = Slot;
        if (slot < 0) return;
        using var dlg = new MacroEditorForm(Img.GetMacroName(slot), Img.GetMacro(slot), PhysicalButtons.NameOf(slot));
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        Img.SetMacro(slot, dlg.MacroName, dlg.MacroEvents);
        int count = Img.MacroEventCount(slot);
        _macroInfo.Text = count > 0 ? $"Macro \"{Img.GetMacroName(slot)}\": {count} events" : "No macro recorded for this button yet.";
        Commit();
    }
}
