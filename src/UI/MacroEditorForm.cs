using System.Diagnostics;
using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

/// <summary>Builds or records a macro: up to 70 key, modifier, media and mouse events, each with a wait after it.</summary>
internal sealed class MacroEditorForm : Form
{
    private readonly List<MacroEvent> _events;
    private readonly TextBox _name = new() { Width = 260, Font = Theme.Body, MaxLength = FlashLayout.MacroNameMax };
    private readonly ListBox _list = Theme.List(560, 300, 28);
    private readonly Label _count = Theme.Hint("");
    private readonly ComboBox _action = Theme.Combo(200);
    private readonly ComboBox _value = Theme.Combo(190);
    private readonly NumericUpDown _delay = Theme.Number(0, 65535, 10);
    private readonly RoundButton _record;
    private readonly Panel _clickPad = new() { Width = 560, Height = 54, BackColor = Theme.Field, Margin = new Padding(0, 6, 0, 0), Visible = false };
    private readonly Stopwatch _clock = new();
    private bool _recording;

    private static readonly string[] Actions =
    {
        "Key press (down + up)", "Key down", "Key up", "Modifier down", "Modifier up",
        "Mouse click (down + up)", "Mouse button down", "Mouse button up", "Media key press",
    };

    public string MacroName => _name.Text.Trim();
    public IReadOnlyList<MacroEvent> MacroEvents => _events;

    public MacroEditorForm(string name, IEnumerable<MacroEvent> events, string buttonName)
    {
        _events = events.ToList();
        Text = "Macro for " + buttonName;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Theme.DarkTitleBar(this);
        Font = Theme.Body;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(24, 20, 24, 20);
        KeyPreview = true;
        _name.Text = string.IsNullOrEmpty(name) ? buttonName : name;

        foreach (var a in Actions) _action.Items.Add(a);
        _action.SelectedIndexChanged += (_, _) => FillValues();
        _action.SelectedIndex = 0;
        _delay.Value = 30;

        _record = Theme.Button("Record keys and clicks", (_, _) => ToggleRecord());
        var add = Theme.Button("Add", (_, _) => AddFromPicker(), primary: true);

        var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Location = new Point(24, 20) };
        root.Controls.Add(Theme.Row(Theme.Label("Name"), new TextFrame(_name, 260), Theme.Hint("Plain letters, up to 30.")));
        var intro = Theme.Hint("Each step waits its delay before the next one. Redragon's app keeps delays at 10 ms or more; here any value 0-65535 ms is allowed.");
        intro.MaximumSize = new Size(560, 0);
        intro.Margin = new Padding(0, 6, 0, 8);
        root.Controls.Add(intro);
        root.Controls.Add(_list);
        root.Controls.Add(_count);
        root.Controls.Add(Theme.Row(
            Theme.Button("Remove", (_, _) => RemoveSelected()),
            Theme.Button("Move up", (_, _) => MoveStep(-1)),
            Theme.Button("Move down", (_, _) => MoveStep(1)),
            Theme.Button("Set delay of selected", (_, _) => SetDelay()),
            Theme.Button("Clear all", (_, _) => { _events.Clear(); Refill(); })));
        root.Controls.Add(Theme.Label("Add a step", Theme.Heading));
        root.Controls.Add(Theme.Row(_action, _value, Theme.Label("then wait (ms)"), _delay, add));
        root.Controls.Add(Theme.Row(_record, Theme.Hint("While recording, every key you press here is added with the real timing. Click the box below to record mouse buttons.")));
        _clickPad.Controls.Add(new Label { Text = "Click here with any mouse button to record it", ForeColor = Theme.Muted, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
        root.Controls.Add(_clickPad);
        var ok = Theme.Button("Save macro", (_, _) => { DialogResult = DialogResult.OK; }, primary: true);
        var cancel = Theme.Button("Cancel", (_, _) => { DialogResult = DialogResult.Cancel; });
        root.Controls.Add(Theme.Row(ok, cancel));
        Controls.Add(root);
        Theme.Apply(this);

        foreach (Control c in _clickPad.Controls)
        {
            c.MouseDown += (_, e) => RecordMouse(e.Button, KeyState.Down);
            c.MouseUp += (_, e) => RecordMouse(e.Button, KeyState.Up);
        }
        CancelButton = cancel;
        Refill();
    }

    private void FillValues()
    {
        _value.Items.Clear();
        int a = _action.SelectedIndex;
        if (a is 0 or 1 or 2) foreach (var k in KeyCatalog.Keys) _value.Items.Add(k.Name);
        else if (a is 3 or 4) foreach (var m in KeyCatalog.Modifiers) _value.Items.Add(m.Name);
        else if (a is 5 or 6 or 7) foreach (var m in KeyCatalog.MouseButtons) _value.Items.Add(m.Name);
        else foreach (var m in KeyCatalog.Media) _value.Items.Add(m.Name);
        _value.SelectedIndex = 0;
    }

    private void AddFromPicker()
    {
        int a = _action.SelectedIndex, v = Math.Max(0, _value.SelectedIndex);
        int delay = (int)_delay.Value;
        var add = new List<MacroEvent>();
        switch (a)
        {
            case 0 or 1 or 2:
            {
                byte code = KeyCatalog.Keys.ElementAt(v).Code;
                if (a != 2) add.Add(new MacroEvent(KeyState.Down, EventKind.Key, code, delay));
                if (a != 1) add.Add(new MacroEvent(KeyState.Up, EventKind.Key, code, delay));
                break;
            }
            case 3 or 4:
                add.Add(new MacroEvent(a == 3 ? KeyState.Down : KeyState.Up, EventKind.Modifier, KeyCatalog.Modifiers[v].Bit, delay));
                break;
            case 5 or 6 or 7:
            {
                byte bit = KeyCatalog.MouseButtons[v].Bit;
                if (a != 7) add.Add(new MacroEvent(KeyState.Down, EventKind.MouseButton, bit, delay));
                if (a != 6) add.Add(new MacroEvent(KeyState.Up, EventKind.MouseButton, bit, delay));
                break;
            }
            default:
            {
                ushort code = KeyCatalog.Media[v].Code;
                add.Add(new MacroEvent(KeyState.Down, EventKind.Media, code, delay));
                add.Add(new MacroEvent(KeyState.Up, EventKind.Media, code, delay));
                break;
            }
        }
        Insert(add);
    }

    private void Insert(IEnumerable<MacroEvent> add)
    {
        foreach (var e in add)
        {
            if (_events.Count >= FlashLayout.MacroMaxEvents)
            {
                MessageBox.Show(this, "A macro holds at most 70 steps.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                break;
            }
            _events.Add(e);
        }
        Refill();
        _list.SelectedIndex = _list.Items.Count - 1;
    }

    private void Refill()
    {
        _list.Items.Clear();
        for (int i = 0; i < _events.Count; i++)
            _list.Items.Add($"{i + 1,2}.  {_events[i].Describe()}   then wait {_events[i].DelayMs} ms");
        _count.Text = $"{_events.Count} of 70 steps" + (_events.Count == 1 ? "  (a macro needs at least 2 steps)" : "");
    }

    private void RemoveSelected()
    {
        int i = _list.SelectedIndex;
        if (i < 0) return;
        _events.RemoveAt(i);
        Refill();
        if (_list.Items.Count > 0) _list.SelectedIndex = Math.Min(i, _list.Items.Count - 1);
    }

    private void MoveStep(int by)
    {
        int i = _list.SelectedIndex, j = i + by;
        if (i < 0 || j < 0 || j >= _events.Count) return;
        (_events[i], _events[j]) = (_events[j], _events[i]);
        Refill();
        _list.SelectedIndex = j;
    }

    private void SetDelay()
    {
        int i = _list.SelectedIndex;
        if (i < 0) return;
        _events[i] = _events[i] with { DelayMs = (int)_delay.Value };
        Refill();
        _list.SelectedIndex = i;
    }

    private void ToggleRecord()
    {
        _recording = !_recording;
        _record.Text = _recording ? "Stop recording" : "Record keys and clicks";
        _record.Danger = _recording;
        _record.Invalidate();
        _clickPad.Visible = _recording;
        _clock.Restart();
        if (_recording) _list.Focus();
    }

    /// <summary>The previous step's wait becomes the time since it happened.</summary>
    private void StampPreviousDelay()
    {
        if (_events.Count > 0)
        {
            int ms = (int)Math.Clamp(_clock.ElapsedMilliseconds, 10, 65535);
            _events[^1] = _events[^1] with { DelayMs = ms };
        }
        _clock.Restart();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // While recording, Tab, arrows and Enter are keys to record, not dialog navigation.
        if (_recording && msg.Msg is 0x100 or 0x104)
        {
            OnKeyDown(new KeyEventArgs(keyData));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_recording)
        {
            RecordKey(e.KeyCode, KeyState.Down);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (_recording)
        {
            RecordKey(e.KeyCode, KeyState.Up);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        base.OnKeyUp(e);
    }

    private void RecordKey(Keys key, KeyState state)
    {
        byte mod = KeyCatalog.ModifierFromWinFormsKey(key);
        byte code = KeyCatalog.FromWinFormsKey(key);
        if (mod == 0 && code == 0) return;
        // Ignore key repeat: the same key going down twice in a row.
        if (_events.Count > 0)
        {
            var last = _events[^1];
            var kind = mod != 0 ? EventKind.Modifier : EventKind.Key;
            ushort c = mod != 0 ? mod : code;
            if (state == KeyState.Down && last.State == KeyState.Down && last.Kind == kind && last.Code == c) return;
        }
        StampPreviousDelay();
        Insert(new[] { mod != 0 ? new MacroEvent(state, EventKind.Modifier, mod, 10) : new MacroEvent(state, EventKind.Key, code, 10) });
    }

    private void RecordMouse(MouseButtons button, KeyState state)
    {
        if (!_recording) return;
        byte bit = button switch
        {
            MouseButtons.Left => 0x01, MouseButtons.Right => 0x02, MouseButtons.Middle => 0x04,
            MouseButtons.XButton1 => 0x08, MouseButtons.XButton2 => 0x10, _ => 0,
        };
        if (bit == 0) return;
        StampPreviousDelay();
        Insert(new[] { new MacroEvent(state, EventKind.MouseButton, bit, 10) });
    }
}
