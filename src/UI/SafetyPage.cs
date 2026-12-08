using M612Tuner.Model;

namespace M612Tuner.UI;

/// <summary>Backups, restore, factory reset, device info and what this program will never do.</summary>
internal sealed class SafetyPage : Page
{
    public override string Title => "Backup & safety";
    public override string Glyph => "\uEA18";

    /// <summary>Demo mode lists example backups instead of the real backup folder.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Demo { get; set; }

    private readonly Label _info = Theme.Label("Not connected.");
    private readonly ListBox _backups = Theme.List(560, 5 * 32 + 4, 32);
    private readonly Button _undoLast;

    public SafetyPage(Action backupNow, Action<string> restoreFile, Action undoLast, Action factoryReset)
    {
        Grid.Section("This mouse");
        Grid.Add(_info, 3);

        Grid.Section("Backups",
            "The first time this program sees the mouse it saves a full copy of all its settings (the \"original\" backup) before anything is written. " +
            "Restoring writes back only the settings that differ.");
        Grid.Add(_backups, 3);
        Grid.Add(Theme.Row(
            Theme.Button("Back up now", (_, _) => backupNow()),
            Theme.Button("Restore selected backup", (_, _) =>
            {
                if (_backups.SelectedItem is string name)
                    restoreFile(Path.Combine(BackupStore.Folder, name));
            }),
            Theme.Button("Open backups folder", (_, _) => System.Diagnostics.Process.Start("explorer.exe", BackupStore.Folder)),
            _undoLast = Theme.Button("Undo last apply", (_, _) => undoLast())), 3);

        Grid.Section("Factory reset", "Sends Redragon's own \"restore factory settings\" command, the same one their app's Restore button sends.");
        var reset = Theme.Button("Factory reset the mouse...", (_, _) => factoryReset());
        reset.Danger = true;
        Grid.Add(reset, 3);

        Grid.Section("What this program will never do");
        var never = Theme.Hint(
            "It needs no driver and no admin rights. It only ever sends the mouse: the session opener its own app sends on connect, read requests, " +
            "settings writes inside the settings layout Redragon's own software uses (checked packet by packet), and Redragon's factory reset. " +
            "Firmware-update mode, the chip's test mode, changing the USB ID or name, and serial-number writes cannot be sent: they are not in the program at all. " +
            "Every write is read back and compared. The parts of the settings memory whose purpose is unknown are never written. " +
            "Values whose meaning comes from a list (light effects, report rates, button types) are limited to the values Redragon's software uses; " +
            "only plain numbers (timings, counts, DPI, colours, brightness) go past their app's limits.");
        never.MaximumSize = new Size(720, 0);
        Grid.Add(never, 3);
        RefreshBackups();
        SetUndoAvailable(false);
    }

    public void SetInfo(string text) => _info.Text = text;

    public void SetUndoAvailable(bool available) => _undoLast.Enabled = available;

    public void RefreshBackups()
    {
        _backups.Items.Clear();
        if (Demo)
        {
            _backups.Items.AddRange(new object[] { "original-20260101-120000.m612bak", "before-apply-20260102-180512.m612bak", "before-apply-20260102-181040.m612bak" });
            _backups.SelectedIndex = 0;
            return;
        }
        foreach (var f in Directory.GetFiles(BackupStore.Folder, "*" + BackupStore.Extension).OrderByDescending(f => Path.GetFileName(f).StartsWith("original")).ThenByDescending(f => f))
            _backups.Items.Add(Path.GetFileName(f));
        if (_backups.Items.Count > 0) _backups.SelectedIndex = 0;
    }

    protected override void LoadValues() => RefreshBackups();
}

internal sealed class LogPage : Page
{
    public override string Title => "Log";
    public override string Glyph => "\uE8FD";

    private readonly TextBox _box = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Width = 760,
        Height = 430,
        BorderStyle = BorderStyle.None,
        Font = new Font("Consolas", 9f),
        WordWrap = false,
    };

    public CheckBox ShowPackets { get; } = Theme.Toggle("Also show the raw packets sent and received");

    public LogPage()
    {
        Grid.Section("Log", "What the program did, newest at the bottom.");
        Grid.Add(ShowPackets, 3);
        Grid.Add(new TextFrame(_box, 760), 3);
    }

    public void Write(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => Write(line)); return; }
        if (_box.TextLength > 400_000) _box.Clear();
        _box.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
    }

    protected override void LoadValues() { }
}
