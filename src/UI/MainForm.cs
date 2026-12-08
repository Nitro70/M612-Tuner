using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

internal sealed class MainForm : Form
{
    private MouseDevice? _mouse;
    private Session? _session;
    private readonly Stack<FlashImage> _undo = new();
    private volatile bool _tracePackets;
    private bool _busy;

    private readonly DpiPage _dpi = new();
    private readonly ButtonsPage _buttons = new();
    private readonly LightingPage _lighting = new();
    private readonly PerformancePage _performance = new();
    private readonly SafetyPage _safety;
    private readonly LogPage _log = new();
    private readonly Page[] _pages;
    private readonly List<NavItem> _nav = new();

    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Back };
    private readonly StatusDot _status = new() { Text = "Looking for the mouse...", ForeColor = Theme.Muted };
    private readonly StatusDot _pending = new() { Text = "", ForeColor = Theme.Muted };
    private readonly Label _progress = Theme.Label("", Theme.Small, Theme.Muted);
    private readonly RoundButton _apply;
    private readonly RoundButton _discard;
    private readonly RoundButton _reconnect;

    /// <summary>When set, the window renders every page to PNG files in this folder and closes (testing aid; never shown on screen).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? ScreenshotDir { get; init; }

    /// <summary>Show example settings instead of connecting to a mouse (for screenshots and a look around). Nothing can be written.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Demo { get; init; }

    protected override bool ShowWithoutActivation => ScreenshotDir != null;

    public MainForm()
    {
        Text = "M612 Tuner";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        MinimumSize = new Size(1100, 740);
        Size = new Size(1220, 820);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath) ?? SystemIcons.Application;
        Theme.DarkTitleBar(this);

        _safety = new SafetyPage(BackupNow, RestoreFile, UndoLast, FactoryReset);
        _pages = new Page[] { _dpi, _buttons, _lighting, _performance, _safety, _log };

        // Header: name and model on the left, connection status and Reconnect on the right.
        var header = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Theme.Panel };
        var title = Theme.Label("M612 Tuner", Theme.Title);
        title.Location = new Point(24, 12);
        var model = Theme.Label("Settings editor for the Redragon M612RGB-PRO", Theme.Small, Theme.Muted);
        model.Location = new Point(26, 44);
        _reconnect = Theme.Button("Reconnect", async (_, _) => await ConnectAsync());
        header.Controls.AddRange(new Control[] { title, model, _status, _reconnect });
        void PlaceHeader()
        {
            _reconnect.Location = new Point(header.Width - _reconnect.Width - 24, (header.Height - _reconnect.Height) / 2);
            _status.Location = new Point(_reconnect.Left - _status.Width - 16, (header.Height - _status.Height) / 2);
        }
        header.Resize += (_, _) => PlaceHeader();
        _status.Resize += (_, _) => PlaceHeader();
        var headerLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.CardBorder };

        // Navigation
        var nav = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 212, BackColor = Theme.Panel, FlowDirection = FlowDirection.TopDown, Padding = new Padding(14, 16, 14, 10), WrapContents = false };
        foreach (var page in _pages)
        {
            var p = page;
            var item = new NavItem(p.Glyph, p.Title);
            item.Click += (_, _) => ShowPage(p);
            _nav.Add(item);
            nav.Controls.Add(item);
        }
        var navLine = new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Theme.CardBorder };

        // Footer: pending changes on the left, Discard and Apply on the right.
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 62, BackColor = Theme.Panel };
        var footerLine = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.CardBorder };
        _apply = Theme.Button("Apply to mouse", async (_, _) => await ApplyAsync(), primary: true);
        _discard = Theme.Button("Discard changes", (_, _) => Discard());
        footer.Controls.AddRange(new Control[] { _pending, _progress, _discard, _apply });
        footer.Resize += (_, _) =>
        {
            _apply.Location = new Point(footer.Width - _apply.Width - 24, (footer.Height - _apply.Height) / 2);
            _discard.Location = new Point(_apply.Left - _discard.Width - 10, _apply.Top);
            _pending.Location = new Point(24, (footer.Height - _pending.Height) / 2);
            _progress.Location = new Point(_pending.Right + 20, (footer.Height - _progress.Height) / 2 - 2);
        };
        _pending.Resize += (_, _) => _progress.Left = _pending.Right + 20;

        foreach (var page in _pages)
        {
            page.Visible = false;
            page.Changed += UpdatePending;
            _content.Controls.Add(page);
        }

        Controls.Add(_content);
        Controls.Add(navLine);
        Controls.Add(nav);
        Controls.Add(footerLine);
        Controls.Add(footer);
        Controls.Add(headerLine);
        Controls.Add(header);
        Theme.Apply(this);

        _log.ShowPackets.CheckedChanged += (_, _) => _tracePackets = _log.ShowPackets.Checked;
        ShowPage(_dpi);
        SetConnected(false);
        Shown += async (_, _) =>
        {
            if (Demo) LoadDemo();
            else await ConnectAsync();
            if (ScreenshotDir != null)
            {
                RenderPages(ScreenshotDir);
                Close();
            }
        };
        FormClosing += OnClosing;
    }

    private void LoadDemo()
    {
        _session = Session.Offline(DemoSettings.Image());
        _safety.Demo = true;
        _status.Text = "Demo: example settings, no mouse connected";
        _status.DotColor = Theme.Accent;
        _safety.SetInfo("Demo mode. These are example settings; nothing is read from or written to a mouse.");
        Rebind();
        SetConnected(true);
    }

    // ---- screenshots (testing aid) --------------------------------------------------------------

    private void RenderPages(string dir)
    {
        Directory.CreateDirectory(dir);
        void Save(Control c, string name)
        {
            Application.DoEvents();
            using var bmp = new Bitmap(c.Width, c.Height);
            c.DrawToBitmap(bmp, new Rectangle(Point.Empty, c.Size));
            // Keep only the client area: the off-screen render draws the frame in the old classic style.
            int side = (c.Width - c.ClientSize.Width) / 2;
            var client = new Rectangle(side, c.Height - c.ClientSize.Height - side, c.ClientSize.Width, c.ClientSize.Height);
            client.Intersect(new Rectangle(Point.Empty, bmp.Size));
            using var crop = bmp.Clone(client, bmp.PixelFormat);
            crop.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        int i = 1;
        foreach (var p in _pages)
        {
            ShowPage(p);
            Save(this, $"{i++:00}-{p.Title.ToLowerInvariant().Replace(" & ", "-").Replace(' ', '-')}");
        }
        ShowPage(_buttons);
        _buttons.SelectSlotForPreview(8);
        Save(this, "07-buttons-key-combo");
        _buttons.SelectSlotForPreview(5);
        Save(this, "08-buttons-rapid-fire");
        foreach (var (form, name) in new (Form, string)[]
        {
            (new KeepChangesForm(15, "Changed: DPI stage 2, Click debounce"), "09-keep-dialog"),
            (new MacroEditorForm("Demo", new[]
            {
                new MacroEvent(KeyState.Down, EventKind.Key, 0x04, 30), new MacroEvent(KeyState.Up, EventKind.Key, 0x04, 50),
                new MacroEvent(KeyState.Down, EventKind.MouseButton, 0x01, 20), new MacroEvent(KeyState.Up, EventKind.MouseButton, 0x01, 100),
            }, "Side button (back)"), "10-macro-editor"),
        })
        {
            using (form)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-5000, -5000);
                form.ShowInTaskbar = false;
                form.Opacity = 0;
                form.Show(this);
                Save(form, name);
                form.Hide();
            }
        }
    }

    // ---- plumbing -------------------------------------------------------------------------------

    private void ShowPage(Page page)
    {
        foreach (var p in _pages) p.Visible = p == page;
        for (int i = 0; i < _pages.Length; i++)
            _nav[i].Selected = _pages[i] == page;
    }

    private void Log(string line) => _log.Write(line);

    private void SetConnected(bool connected)
    {
        foreach (var p in _pages)
            if (p != _log && p != _safety) p.Enabled = connected;
        UpdatePending();
    }

    private void UpdatePending()
    {
        int n = _session?.PendingChanges().Count ?? 0;
        _pending.Text = _session == null ? "Not connected" : n == 0 ? "No unsaved changes" : $"{n} change{(n == 1 ? "" : "s")} not applied yet";
        _pending.DotColor = _session == null ? Theme.Muted : n == 0 ? Theme.Good : Theme.Warn;
        _apply.Enabled = n > 0 && !_busy && (_mouse?.WritesAllowed ?? false);
        _discard.Enabled = n > 0 && !_busy;
    }

    /// <summary>Checks that apply to every operation that writes to the mouse.</summary>
    private bool CanWrite()
    {
        if (_mouse == null || _session == null)
            return false;
        if (!_mouse.WritesAllowed)
        {
            MessageBox.Show(this, $"This mouse is open read-only: {_mouse.ReadOnlyReason}.", "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        if (MouseDevice.VendorAppRunning())
        {
            MessageBox.Show(this, "Redragon's Mouse Drive app is running. Close it first so the two programs do not talk to the mouse at the same time.", "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        return true;
    }

    private void PushUndo(FlashImage image)
    {
        _undo.Push(image);
        _safety.SetUndoAvailable(true);
    }

    private void Rebind()
    {
        if (_session == null) return;
        foreach (var p in _pages) p.Bind(_session.Working);
        UpdatePending();
    }

    private async Task<bool> RunDevice(string what, Action<Action<string, double>> work)
    {
        if (_busy) return false;
        _busy = true;
        UseWaitCursor = true;
        _content.Enabled = false;
        _reconnect.Enabled = false;
        _apply.Enabled = _discard.Enabled = false;
        _progress.Text = what + "...";
        try
        {
            await Task.Run(() => work((msg, frac) => BeginInvoke(() => _progress.Text = $"{msg}  {Math.Clamp(frac, 0, 1):P0}")));
            return true;
        }
        catch (Exception ex)
        {
            Log($"Problem while {what.ToLowerInvariant()}: {ex.Message}");
            MessageBox.Show(this, ex.Message + "\n\nIf the mouse was unplugged, plug it back in and press Reconnect.", "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        finally
        {
            _busy = false;
            UseWaitCursor = false;
            _content.Enabled = true;
            _reconnect.Enabled = true;
            _progress.Text = "";
            UpdatePending();
        }
    }

    // ---- connect --------------------------------------------------------------------------------

    private async Task ConnectAsync()
    {
        if (_session != null && _session.PendingChanges().Count > 0 &&
            MessageBox.Show(this, "Reconnecting re-reads the mouse and drops the changes you have not applied. Continue?", "M612 Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        var previousIdentity = _mouse?.Identity;
        _mouse?.Dispose();
        _mouse = null;
        _session = null;
        SetConnected(false);
        _status.Text = "Looking for the mouse...";
        _status.DotColor = Theme.Muted;
        string summary = "", shortStatus = "", info = "", backupNote = "";
        bool ok = await RunDevice("Connecting", progress =>
        {
            var mouse = MouseDevice.Connect(line => { if (_tracePackets) Log(line); });
            try
            {
                var ver = mouse.Version;
                var bat = mouse.ReadBattery();
                var session = new Session(mouse);
                session.ReadAll(progress);
                if (BackupStore.FindOriginal() == null)
                {
                    var all = session.ReadEverything(progress);
                    var path = BackupStore.NewPath("original");
                    BackupStore.Save(path, all, mouse.Identity);
                    backupNote = "Saved the original full backup before any change: " + path;
                }
                string fw = ver is { } v ? $"firmware {v.Major:X}.{v.Minor:X2}" : "firmware ?";
                string battery = bat is { } b ? $"battery {b.Percent}%{(b.Charging ? " (charging)" : "")}" : "";
                summary = $"Redragon M612RGB-PRO, {mouse.ConnectionName}, {fw}" + (battery == "" ? "" : ", " + battery);
                shortStatus = $"Connected  ·  {mouse.ConnectionName}  ·  {fw}" + (battery == "" ? "" : "  ·  " + battery);
                info = $"{summary}\nCID 0x{mouse.Identity.Cid:X2}, MID 0x{mouse.Identity.Mid:X2}, device type {mouse.Identity.DeviceType}. " +
                       $"Identity challenge {(mouse.Identity.ChallengeVerified ? "answered correctly" : "answered unexpectedly")}.\n" +
                       $"Settings channel: {mouse.Interface.Path}\n" +
                       (mouse.WritesAllowed ? "Writing is on (tested firmware)." : $"Read-only: {mouse.ReadOnlyReason}.");
                _mouse = mouse;
                _session = session;
            }
            catch
            {
                mouse.Dispose();
                throw;
            }
        });
        if (!ok || _session == null)
        {
            _status.Text = "Not connected. Plug the mouse in and press Reconnect.";
            _status.DotColor = Theme.Bad;
            return;
        }
        // Undo snapshots stay valid across a reconnect of the same model (for example after a cable wobble).
        if (previousIdentity is { } prev && (prev.Cid != _mouse!.Identity.Cid || prev.Mid != _mouse.Identity.Mid))
        {
            _undo.Clear();
            _safety.SetUndoAvailable(false);
        }
        _status.Text = shortStatus + (_mouse!.WritesAllowed ? "" : "  (read-only)");
        _status.DotColor = _mouse.WritesAllowed ? Theme.Good : Theme.Warn;
        _safety.SetInfo(info);
        _safety.RefreshBackups();
        Log("Connected: " + summary);
        if (backupNote != "") Log(backupNote);
        foreach (var p in Session.Validate(_session.Device)) Log("Note about the current settings: " + p);
        Rebind();
        SetConnected(true);
    }

    // ---- apply / undo ---------------------------------------------------------------------------

    private async Task ApplyAsync()
    {
        if (_session == null || !CanWrite()) return;
        var problems = Session.Validate(_session.Working);
        if (problems.Count > 0)
        {
            MessageBox.Show(this, "Not applied:\n\n- " + string.Join("\n- ", problems), "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var pending = _session.PendingChanges();
        if (pending.Count == 0) return;
        string changed = string.Join(", ", pending.Select(g => g.Label).Distinct());
        // The state before, kept in memory for undo and on disk in case the program or PC goes down mid-way.
        var before = _session.Device.Clone();
        try
        {
            BackupStore.Save(BackupStore.NewPath("before-apply"), before, _mouse!.Identity);
            BackupStore.Prune("before-apply", 30);
        }
        catch (Exception ex) { Log("Could not save the before-apply backup: " + ex.Message); }

        bool ok = await RunDevice("Applying", p => _session.Apply(p));
        if (!ok)
        {
            // Something went wrong mid-way: put the previous settings back, keep the edits as pending.
            PushUndo(before);
            if (await RunDevice("Re-reading the mouse", p => _session.ReadAllKeepingEdits(p)))
            {
                int back = 0;
                if (await RunDevice("Putting the previous settings back", p => back = _session.RestoreTo(before, p, keepEdits: true)))
                    Log($"Apply failed part way; the previous settings were put back ({back} group{(back == 1 ? "" : "s")}). Your edits are still pending.");
            }
            Rebind();
            return;
        }
        Log("Applied: " + changed);
        Rebind();
        using var dlg = new KeepChangesForm(15, "Changed: " + changed);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            PushUndo(before);
            Log("Kept.");
            return;
        }
        int n = 0;
        if (await RunDevice("Undoing", p => n = _session.RestoreTo(before, p)))
            Log($"Undone ({n} group{(n == 1 ? "" : "s")} put back).");
        else
        {
            PushUndo(before); // the revert did not finish: keep the way back
            Log("The undo did not finish. Use Backup & safety > Undo last apply once the mouse answers again.");
        }
        Rebind();
    }

    private void Discard()
    {
        _session?.DiscardEdits();
        Rebind();
    }

    private async void UndoLast()
    {
        if (_session == null || _undo.Count == 0 || !CanWrite()) return;
        var target = _undo.Peek();
        int n = 0;
        if (await RunDevice("Undoing the last apply", p => n = _session.RestoreTo(target, p)))
        {
            _undo.Pop(); // only once it really happened
            Log($"Undid the last apply ({n} group{(n == 1 ? "" : "s")}).");
        }
        _safety.SetUndoAvailable(_undo.Count > 0);
        Rebind();
    }

    // ---- backups --------------------------------------------------------------------------------

    private async void BackupNow()
    {
        if (_session == null || _mouse == null) return;
        string path = BackupStore.NewPath("backup");
        var id = _mouse.Identity;
        if (await RunDevice("Backing up", p => BackupStore.Save(path, _session.ReadEverything(p), id)))
        {
            Log("Saved backup: " + path);
            _safety.RefreshBackups();
        }
    }

    private async void RestoreFile(string path)
    {
        if (_session == null || _mouse == null || !CanWrite()) return;
        FlashImage target;
        try { target = BackupStore.Load(path, _mouse.Identity); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        int differ = Session.Diff(target, _session.Device).Count;
        if (differ == 0)
        {
            MessageBox.Show(this, "The mouse already matches this backup.", "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var notes = Session.Validate(target);
        string warn = notes.Count == 0 ? "" : "\n\nNote, the backup itself has:\n- " + string.Join("\n- ", notes);
        if (MessageBox.Show(this, $"Restore {Path.GetFileName(path)}?\n\n{differ} settings group(s) differ and will be written back. You can undo this afterwards.{warn}", "M612 Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        var before = _session.Device.Clone();
        PushUndo(before); // pushed first: a restore that fails half way can still be undone
        int n = 0;
        if (await RunDevice("Restoring", p => n = _session.RestoreTo(target, p)))
            Log($"Restored {Path.GetFileName(path)} ({n} group{(n == 1 ? "" : "s")}).");
        Rebind();
    }

    private async void FactoryReset()
    {
        if (_session == null || _mouse == null || !CanWrite()) return;
        if (_mouse.Interface.ProductId == 0xF5D5)
        {
            MessageBox.Show(this, "Factory reset only runs over the USB cable (over the receiver it might also clear the pairing). Plug the cable in and press Reconnect.", "M612 Tuner", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, "Reset the mouse to Redragon's factory settings?\n\nThis is the same command as the Restore button in Redragon's app. Your current settings stay in the backups, so you can restore them afterwards.", "M612 Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        string path = BackupStore.NewPath("before-reset");
        var id = _mouse.Identity;
        bool ok = await RunDevice("Factory reset", p =>
        {
            var all = _session.ReadEverything(p);
            BackupStore.Save(path, all, id);
            BeginInvoke(() => PushUndo(all));
            _mouse.FactoryReset();
            _session.ReadAll(p);
        });
        if (ok)
            Log("Factory reset done. Settings before the reset were saved to " + path + " (Undo last apply puts them back).");
        else
            await RunDevice("Re-reading the mouse", p => _session.ReadAll(p));
        _safety.RefreshBackups();
        Rebind();
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_busy)
        {
            e.Cancel = true;
            return;
        }
        if (_session != null && _session.PendingChanges().Count > 0 &&
            MessageBox.Show(this, "You have changes that were not applied to the mouse. Close anyway?", "M612 Tuner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        _mouse?.Dispose();
    }
}
