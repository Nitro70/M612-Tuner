using System.Runtime.InteropServices;
using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [STAThread]
    private static int Main(string[] args)
    {
        bool demo = args.Contains("--demo");
        if (args.Length >= 2 && args[0] == "--screenshot")
        {
            // Builds the real window off-screen and invisible, renders each page to PNG, then exits.
            ApplicationConfiguration.Initialize();
            var form = new UI.MainForm
            {
                ScreenshotDir = args[1],
                Demo = demo,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-6000, -6000),
                ShowInTaskbar = false,
                Opacity = 0,
            };
            Application.Run(form);
            return 0;
        }
        if (args.Length > 0 && args[0].StartsWith("--", StringComparison.Ordinal) && !demo)
            return RunCommandLine(args);

        ApplicationConfiguration.Initialize();
        Application.Run(new UI.MainForm { Demo = demo });
        return 0;
    }

    /// <summary>
    /// Command-line modes, for checking the program without opening a window:
    ///   --selftest            offline checks of the packet and settings encoders
    ///   --dump                read the mouse (read-only) and print its settings
    ///   --roundtrip-test      change the light-bar speed by one step, check it, put it back, check again
    /// Add --out FILE to write the report to a file.
    /// </summary>
    private static int RunCommandLine(string[] args)
    {
        AttachConsole(-1);
        string? outFile = null;
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--out") outFile = args[i + 1];
        var lines = new List<string>();
        void Say(string s) { lines.Add(s); Console.WriteLine(s); }
        int code;
        try
        {
            code = args[0] switch
            {
                "--selftest" => SelfTest.Run(Say),
                "--ui-selftest" => UI.UiSelfTest.Run(Say, SelfTest.RealImage()),
                "--dump" => Dump(Say, args.Contains("--trace")),
                "--roundtrip-test" => RoundTrip(Say, args.Contains("--trace"), args.Contains("--full")),
                "--backup" => Backup(Say),
                _ => Usage(Say),
            };
        }
        catch (Exception ex)
        {
            Say("FAILED: " + ex.Message);
            code = 1;
        }
        if (outFile != null)
            File.WriteAllLines(outFile, lines);
        return code;
    }

    private static int Usage(Action<string> say)
    {
        say("Usage: M612Tuner.exe [--selftest | --dump | --roundtrip-test] [--trace] [--out FILE]");
        return 2;
    }

    private static int Dump(Action<string> say, bool trace)
    {
        using var mouse = MouseDevice.Connect(trace ? say : null);
        say($"Connected over {mouse.ConnectionName}: CID 0x{mouse.Identity.Cid:X2}, MID 0x{mouse.Identity.Mid:X2}, type {mouse.Identity.DeviceType}, challenge {(mouse.Identity.ChallengeVerified ? "verified" : "NOT verified")}");
        var v = mouse.ReadVersion();
        say(v is { } ver ? $"Firmware {ver.Major:X}.{ver.Minor:X2}" : "Firmware version: no answer");
        var bat = mouse.ReadBattery();
        if (bat is { } b) say($"Battery {b.Percent}%{(b.Charging ? " charging" : "")}, {b.MilliVolts} mV");
        var session = new Session(mouse);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        session.ReadAll();
        say($"Read settings in {sw.ElapsedMilliseconds} ms");
        say(Describe.Summary(session.Device));
        var problems = Session.Validate(session.Device);
        foreach (var p in problems) say("Note: " + p);
        var original = BackupStore.FindOriginal();
        if (original != null)
        {
            var diff = Session.Diff(BackupStore.Load(original, mouse.Identity), session.Device);
            say($"Compared with the original backup ({Path.GetFileName(original)}): " +
                (diff.Count == 0 ? "identical" : $"{diff.Count} group(s) differ: " + string.Join(", ", diff.Select(g => g.Label))));
        }
        return 0;
    }

    private static int Backup(Action<string> say)
    {
        using var mouse = MouseDevice.Connect();
        var session = new Session(mouse);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var all = session.ReadEverything();
        string prefix = BackupStore.FindOriginal() == null ? "original" : "backup";
        string path = BackupStore.NewPath(prefix);
        BackupStore.Save(path, all, mouse.Identity);
        var check = BackupStore.Load(path, mouse.Identity);
        bool same = check.Data.AsSpan().SequenceEqual(all.Data);
        say($"Saved full backup ({FlashLayout.Size} bytes, {sw.ElapsedMilliseconds} ms) to {path}; reload check {(same ? "OK" : "FAILED")}");
        return same ? 0 : 1;
    }

    private static int RoundTrip(Action<string> say, bool trace, bool full)
    {
        if (MouseDevice.VendorAppRunning())
            throw new InvalidOperationException("Close Redragon's Mouse Drive app first.");
        using var mouse = MouseDevice.Connect(trace ? say : null);
        var session = new Session(mouse);
        session.ReadAll();
        var lb = FlashLayout.LedBar;
        var d = session.Device.Data;
        if (!session.Device.LedBarValid)
            throw new InvalidOperationException("Light bar group is not valid on the mouse; not testing on it.");
        byte speed = d[lb + 4];
        byte newSpeed = (byte)(speed >= Limits.LedBarLevelMax ? speed - 1 : speed + 1);
        say($"Light-bar speed is {speed}; writing {newSpeed}");
        var w = session.Working;
        w.SetLedBar(d[lb], d[lb + 1], d[lb + 2], d[lb + 3], newSpeed, d[lb + 5]);
        int expected = 1;
        if (full)
        {
            // Only slots no physical button uses (7) and an unused DPI stage (8), plus debounce.
            const int spare = 7;
            if (PhysicalButtons.All.Any(b => b.Slot == spare)) throw new InvalidOperationException("slot 7 is a physical button");
            w.SetPair(FlashLayout.Debounce, (byte)(w.GetPair(FlashLayout.Debounce, 8) == 3 ? 4 : 3));
            var (cr, cg, cb) = w.GetQuad(FlashLayout.DpiColorAddress(7));
            w.SetQuad(FlashLayout.DpiColorAddress(7), (byte)(cr ^ 0x40), cg, cb);
            w.SetShortcut(spare, new[]
            {
                new MacroEvent(KeyState.Down, EventKind.Modifier, 0x01, 0), new MacroEvent(KeyState.Down, EventKind.Key, 0x06, 0),
                new MacroEvent(KeyState.Up, EventKind.Key, 0x06, 0), new MacroEvent(KeyState.Up, EventKind.Modifier, 0x01, 0),
            });
            var ev = new List<MacroEvent>();
            for (int i = 0; i < 10; i++)
            {
                ev.Add(new MacroEvent(KeyState.Down, EventKind.Key, (byte)(0x04 + i), 15 + i));
                ev.Add(new MacroEvent(KeyState.Up, EventKind.Key, (byte)(0x04 + i), 300 + i));
            }
            w.SetMacro(spare, "Roundtrip test", ev);
            w.SetQuad(FlashLayout.KeyAddress(spare), ButtonTypes.RapidFire, 3, 2);
            expected = 6;
        }
        var pending = session.PendingChanges();
        say("Pending groups: " + string.Join(", ", pending.Select(g => $"{g.Label} @0x{g.Address:X3} ({g.Bytes.Length} bytes)")));
        if (pending.Count != expected)
            throw new InvalidOperationException($"Expected {expected} changed groups, got {pending.Count}.");
        var before = session.Device.Clone();
        session.Apply();
        say($"Written and read back: speed now {session.Device.Data[lb + 4]}");
        if (full)
        {
            var fresh = new Session(mouse);
            fresh.ReadAll();
            say($"Fresh read: macro slot 7 \"{fresh.Device.GetMacroName(7)}\" with {fresh.Device.GetMacro(7).Count} events, key combo slot 7: {string.Join(", ", fresh.Device.GetShortcut(7).Select(e => e.Describe()))}");
            if (fresh.Device.GetMacro(7).Count != 20 || fresh.Device.GetShortcut(7).Count != 4)
                throw new InvalidOperationException("The fresh read does not show the written macro / key combo.");
        }
        int n = session.RestoreTo(before);
        say($"Put back {n} group(s): speed now {session.Device.Data[lb + 4]}");
        session.ReadAll();
        bool ok = session.Device.Data[lb + 4] == speed && session.PendingChanges().Count == 0 && Session.Diff(before, session.Device).Count == 0;
        say(ok ? "ROUNDTRIP OK: mouse is back exactly as it was" : "ROUNDTRIP MISMATCH");
        return ok ? 0 : 1;
    }
}
