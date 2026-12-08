namespace M612Tuner.UI;

/// <summary>
/// "Keep these settings?" with a countdown, like Windows' display settings. If nobody answers
/// (for example because the new settings made the mouse hard to use) the change is undone.
/// Enter keeps, Esc or the timer reverts.
/// </summary>
internal sealed class KeepChangesForm : Form
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly Label _countdown;
    private int _left;

    public KeepChangesForm(int seconds, string whatChanged)
    {
        _left = seconds;
        Text = "Keep these settings?";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Theme.DarkTitleBar(this);
        Font = Theme.Body;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ControlBox = false;
        TopMost = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(22);

        var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Location = new Point(22, 22) };
        root.Controls.Add(Theme.Label("The mouse has the new settings. Try it out.", Theme.Heading));
        var detail = Theme.Hint(whatChanged);
        detail.MaximumSize = new Size(460, 0);
        root.Controls.Add(detail);
        _countdown = Theme.Label("", Theme.Body, Theme.Warn);
        root.Controls.Add(_countdown);
        root.Controls.Add(Theme.Hint("If you cannot click, press Enter to keep them, or just wait and they are undone."));
        var keep = Theme.Button("Keep", (_, _) => { DialogResult = DialogResult.OK; }, primary: true);
        var revert = Theme.Button("Undo now", (_, _) => { DialogResult = DialogResult.Cancel; });
        root.Controls.Add(Theme.Row(keep, revert));
        Controls.Add(root);
        AcceptButton = keep;
        CancelButton = revert;
        Tick();
        _timer.Tick += (_, _) => Tick();
        Shown += (_, _) => { _timer.Start(); keep.Focus(); };
        FormClosed += (_, _) => _timer.Dispose();
    }

    private void Tick()
    {
        if (_left <= 0)
        {
            _timer.Stop();
            DialogResult = DialogResult.Cancel;
            return;
        }
        _countdown.Text = $"Undoing automatically in {_left} s";
        _left--;
    }
}
