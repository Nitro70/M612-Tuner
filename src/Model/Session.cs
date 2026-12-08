using M612Tuner.Device;

namespace M612Tuner.Model;

/// <summary>One stored group that differs and will be written: where, what, and a plain name for the log.</summary>
internal sealed record WriteGroup(int Address, byte[] Bytes, string Label, int Order);

/// <summary>
/// Holds the mouse's settings as last read (<see cref="Device"/>) and the user's edits
/// (<see cref="Working"/>). Applying writes only the groups that differ, then reads each one back.
/// </summary>
internal sealed class Session
{
    private readonly MouseDevice? _device;

    public FlashImage Device { get; private set; } = new();
    public FlashImage Working { get; private set; } = new();
    /// <summary>The connected mouse. A demo session has none and refuses every device operation.</summary>
    public MouseDevice Mouse => _device ?? throw new InvalidOperationException("No mouse is connected (demo mode).");

    public Session(MouseDevice mouse) => _device = mouse;

    private Session(FlashImage image)
    {
        Device = image;
        Working = image.Clone();
    }

    /// <summary>A session over example settings with no mouse behind it (demo mode and screenshots).</summary>
    public static Session Offline(FlashImage image) => new(image);

    /// <summary>Reads every group this program understands, including the full body of each stored macro.</summary>
    public void ReadAll(Action<string, double>? progress = null)
    {
        var image = new FlashImage();
        var ranges = FlashLayout.CoreReadRanges().ToList();
        int total = ranges.Sum(r => r.Length), done = 0;
        foreach (var (address, length) in ranges)
        {
            var bytes = Mouse.ReadFlash(address, length, n => progress?.Invoke("Reading settings", (done + n) / (double)total));
            image.Load(address, bytes);
            done += length;
        }
        for (int slot = 0; slot < FlashLayout.MacroSlots; slot++)
        {
            int count = image.MacroEventCount(slot);
            if (count == 0)
                continue;
            int a = FlashLayout.MacroAddress(slot);
            progress?.Invoke($"Reading macro {slot + 1}", slot / (double)FlashLayout.MacroSlots);
            image.Load(a + 0x21, Mouse.ReadFlash(a + 0x21, count * 5));
        }
        Device = image;
        Working = image.Clone();
    }

    /// <summary>Reads the whole 6912-byte settings memory (used for the one-time safety backup).</summary>
    public FlashImage ReadEverything(Action<string, double>? progress = null)
    {
        var image = new FlashImage();
        var bytes = Mouse.ReadFlash(0, FlashLayout.Size, n => progress?.Invoke("Backing up the whole settings memory", n / (double)FlashLayout.Size));
        image.Load(0, bytes);
        return image;
    }

    public void DiscardEdits() => Working = Device.Clone();

    // ---- groups -----------------------------------------------------------------------------

    private static readonly (int Address, string Label)[] PairGroups =
    {
        (FlashLayout.ReportRate, "Report rate"),
        (FlashLayout.StageCount, "Number of DPI stages"),
        (FlashLayout.CurrentStage, "Active DPI stage"),
        (FlashLayout.XSpindown, "X spindown"),
        (FlashLayout.YSpindown, "Y spindown"),
        (FlashLayout.SilenceHeight, "Lift-off distance"),
        (FlashLayout.DpiLedMode, "DPI light mode"),
        (FlashLayout.DpiLedBrightness, "DPI light brightness"),
        (FlashLayout.DpiLedSpeed, "DPI light speed"),
        (FlashLayout.DpiLedEnable, "DPI light on/off"),
        (FlashLayout.LedBarEnable, "Light bar on/off"),
        (FlashLayout.Debounce, "Click debounce"),
        (FlashLayout.MotionSync, "Motion sync"),
        (FlashLayout.LedOffTime, "Lights-off timer"),
        (FlashLayout.LinearCorrection, "Angle snapping"),
        (FlashLayout.Ripple, "Ripple control"),
        (FlashLayout.MoveOffLed, "Lights off while moving"),
        (FlashLayout.SensorSleepEnable, "Custom sensor sleep"),
        (FlashLayout.SensorSleepTime, "Sensor sleep time"),
        (FlashLayout.PowerSaving, "Sensor power mode"),
    };

    private static IEnumerable<(int Address, int Length, string Label, int Order)> FixedGroups()
    {
        foreach (var (a, label) in PairGroups)
            yield return (a, 2, label, a == FlashLayout.StageCount || a == FlashLayout.CurrentStage ? 20 : 30);
        for (int i = 0; i < FlashLayout.StageMax; i++)
        {
            yield return (FlashLayout.DpiAddress(i), 4, $"DPI stage {i + 1}", 10);
            yield return (FlashLayout.DpiColorAddress(i), 4, $"DPI stage {i + 1} colour", 30);
        }
        yield return (FlashLayout.LedBar, FlashLayout.LedBarLength, "Light bar", 30);
        for (int i = 0; i < FlashLayout.KeySlots; i++)
            yield return (FlashLayout.KeyAddress(i), 4, "Button: " + PhysicalButtons.NameOf(i), 50);
    }

    /// <summary>Every group whose bytes in <paramref name="target"/> differ from <paramref name="baseline"/>, in a safe write order.</summary>
    public static List<WriteGroup> Diff(FlashImage target, FlashImage baseline)
    {
        var list = new List<WriteGroup>();
        void Consider(int address, int length, string label, int order)
        {
            if (!target.IsKnown(address, length))
                return; // never write bytes we did not read or build
            var want = target.Data.AsSpan(address, length);
            bool same = baseline.IsKnown(address, length) && want.SequenceEqual(baseline.Data.AsSpan(address, length));
            if (!same)
                list.Add(new WriteGroup(address, want.ToArray(), label, order));
        }

        void ConsiderRecord(int address, byte[]? want, byte[]? have, string label, int order)
        {
            if (want == null)
                return; // never write bytes we did not read or build
            if (have != null && want.AsSpan().SequenceEqual(have))
                return;
            list.Add(new WriteGroup(address, want, label, order));
        }

        foreach (var (a, len, label, order) in FixedGroups())
            Consider(a, len, label, order);
        for (int i = 0; i < FlashLayout.KeySlots; i++)
            ConsiderRecord(FlashLayout.ShortcutAddress(i), target.CanonicalShortcut(i), baseline.CanonicalShortcut(i), "Key combo for " + PhysicalButtons.NameOf(i), 5);
        for (int i = 0; i < FlashLayout.MacroSlots; i++)
            ConsiderRecord(FlashLayout.MacroAddress(i), target.CanonicalMacro(i), baseline.CanonicalMacro(i), "Macro for " + PhysicalButtons.NameOf(i), 0);

        // When the stage count shrinks, move the active stage first so it never points past the end.
        int newCount = target.GetPair(FlashLayout.StageCount, 6), oldCount = baseline.GetPair(FlashLayout.StageCount, 6);
        return list
            .OrderBy(g => g.Order)
            .ThenBy(g => g.Address == FlashLayout.CurrentStage && newCount < oldCount ? 0 : g.Address == FlashLayout.StageCount ? 1 : 2)
            // A button that gains a left click goes first, so a write that fails half way never leaves none.
            .ThenBy(g => g.Order == 50 && g.Bytes.Length == 4 && g.Bytes[0] == ButtonTypes.MouseClick && (g.Bytes[1] & 1) != 0 ? 0 : 1)
            .ToList();
    }

    public List<WriteGroup> PendingChanges() => Diff(Working, Device);

    /// <summary>
    /// Checks the edits for anything that would leave the mouse awkward to use. Returns a list of
    /// problems; empty means fine. Mirrors and extends the vendor app's own checks.
    /// </summary>
    public static List<string> Validate(FlashImage img)
    {
        var problems = new List<string>();
        bool leftClick = PhysicalButtons.All.Any(b =>
        {
            var (type, p1, _) = img.GetQuad(FlashLayout.KeyAddress(b.Slot));
            return img.QuadValid(FlashLayout.KeyAddress(b.Slot)) && type == ButtonTypes.MouseClick && (p1 & 0x01) != 0;
        });
        if (!leftClick)
            problems.Add("No button would left-click. At least one button must keep a left click (the Redragon app enforces the same rule).");
        foreach (var (slot, name) in PhysicalButtons.All)
        {
            int ka = FlashLayout.KeyAddress(slot);
            if (!img.QuadValid(ka)) continue;
            var (t, p1, _) = img.GetQuad(ka);
            if (t == ButtonTypes.Shortcut && img.GetShortcut(slot).Count < 2)
                problems.Add($"{name} is set to a key combo but has no keys picked.");
            if (t == ButtonTypes.Macro && (p1 >= FlashLayout.MacroSlots || img.MacroEventCount(p1) == 0))
                problems.Add($"{name} is set to a macro but the macro is empty.");
        }
        int count = img.GetPair(FlashLayout.StageCount, 6);
        if (count < 1 || count > FlashLayout.StageMax)
            problems.Add("The number of DPI stages must be 1 to 8.");
        if (img.GetPair(FlashLayout.CurrentStage, 2) >= count)
            problems.Add("The active DPI stage is past the last stage.");
        for (int i = 0; i < count; i++)
        {
            var (x, y, ex) = img.GetQuad(FlashLayout.DpiAddress(i));
            if (x < Sensor3104.MinCode || x > Sensor3104.MaxCode || y < Sensor3104.MinCode || y > Sensor3104.MaxCode)
                problems.Add($"DPI stage {i + 1} is outside the sensor's range.");
            if (ex != Sensor3104.ExNative && ex != Sensor3104.ExDouble)
                problems.Add($"DPI stage {i + 1} has an unknown multiplier.");
        }
        return problems;
    }

    /// <summary>Writes the given groups, then reads each one back and compares. Updates <see cref="Device"/> with what the mouse now holds.</summary>
    public void Write(IReadOnlyList<WriteGroup> groups, Action<string, double>? progress = null)
    {
        // Until a group is read back, what the mouse holds there is unknown. Marking it so means a later
        // Diff sees it as different, so nothing can wrongly claim the mouse already matches.
        void Forget(IEnumerable<WriteGroup> gs)
        {
            foreach (var g in gs)
                Array.Fill(Device.Known, false, g.Address, g.Bytes.Length);
        }
        int attempted = 0;
        try
        {
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                progress?.Invoke("Writing " + g.Label, i / (double)groups.Count);
                attempted = i + 1;
                Mouse.WriteFlash(g.Address, g.Bytes);
            }
        }
        catch
        {
            Forget(groups.Take(attempted));
            throw;
        }
        var failed = new List<string>();
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            progress?.Invoke("Checking " + g.Label, i / (double)groups.Count);
            byte[] back;
            try
            {
                back = Mouse.ReadFlash(g.Address, g.Bytes.Length);
            }
            catch
            {
                Forget(groups.Skip(i));
                throw;
            }
            Device.Load(g.Address, back);
            if (!back.AsSpan().SequenceEqual(g.Bytes))
                failed.Add(g.Label);
        }
        if (failed.Count > 0)
            throw new IOException("The mouse did not keep: " + string.Join(", ", failed) + ". Use Restore if anything looks wrong.");
    }

    /// <summary>Applies the user's edits. Take <c>Device.Clone()</c> first if you need to undo.</summary>
    public void Apply(Action<string, double>? progress = null)
    {
        Write(PendingChanges(), progress);
        Working = Device.Clone();
    }

    /// <summary>Makes the mouse match <paramref name="target"/> for every group the target knows.</summary>
    public int RestoreTo(FlashImage target, Action<string, double>? progress = null, bool keepEdits = false)
    {
        var groups = Diff(target, Device);
        Write(groups, progress);
        if (!keepEdits)
            Working = Device.Clone();
        return groups.Count;
    }

    /// <summary>Re-reads the mouse but keeps the user's edits, so anything not applied still shows as pending.</summary>
    public void ReadAllKeepingEdits(Action<string, double>? progress = null)
    {
        var edits = Working;
        ReadAll(progress);
        Working = edits;
    }
}
