using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner;

/// <summary>Offline checks: encoders against packets captured from Redragon's own app, and the safety guards.</summary>
internal static class SelfTest
{
    // First 0xBD bytes of this mouse's settings memory, read 2026-04-22 (flash_dump.bin in the RE repo).
    private const string RealConfig =
        "01 54 05 50 02 53 00 55 00 55 01 54 0d 0d 00 3b 1a 1a 00 21 42 42 00 d1 4f 4f 00 b7 69 69 11 72 " +
        "69 69 11 72 69 69 11 72 69 69 11 72 ff 00 00 56 00 00 ff 56 00 ff 00 56 00 ff ff 57 ff 00 ff 57 " +
        "ff 00 ff 57 ff 00 ff 57 ff 00 ff 57 02 53 80 d5 03 52 01 54 ff 00 ff 57 00 55 80 d5 03 52 00 55 " +
        "01 01 00 53 01 02 00 52 01 04 00 50 01 08 00 4c 01 10 00 44 04 01 00 50 00 00 00 55 00 00 00 55 " +
        "05 00 00 50 05 00 00 50 05 00 00 50 00 00 00 55 00 00 00 55 00 00 00 55 00 00 00 55 00 00 00 55 " +
        "01 00 ff 00 09 04 48 01 54 02 53 01 54 03 52 00 55 00 55 00 55 00 55 06 4f 00 55 0a 4b";

    /// <summary>This mouse's real settings (config area and the three key combos), for offline tests.</summary>
    public static FlashImage RealImage()
    {
        var img = new FlashImage();
        img.Load(0, Hex(RealConfig));
        img.Load(FlashLayout.ShortcutAddress(8), Hex("02 82 b6 00 42 b6 00 23"));
        img.Load(FlashLayout.ShortcutAddress(9), Hex("02 82 cd 00 42 cd 00 f5"));
        img.Load(FlashLayout.ShortcutAddress(10), Hex("02 82 b5 00 42 b5 00 25"));
        return img;
    }

    private static byte[] Hex(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(h => Convert.ToByte(h, 16)).ToArray();

    public static int Run(Action<string> say)
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            say((ok ? "pass  " : "FAIL  ") + what);
            if (!ok) failures++;
        }


        // 1. Packets byte-identical to captures of the vendor app.
        Check(Protocol.Build(7, 0x74, 4, Hex("04 0a 00 47"))[16] == 0x79, "fire-button write packet checksum matches vendor capture");
        Check(Protocol.Hex(Protocol.Build(7, 0xA0, 7, Hex("01 ff 00 ff 07 09 46"))) == "08 07 00 00 a0 07 01 ff 00 ff 07 09 46 00 00 00 4a", "light-bar write packet matches vendor capture");
        Check(Protocol.Build(8, 0x4C, 8, ReadOnlySpan<byte>.Empty)[16] == 0xF1, "DPI-light read packet matches vendor capture");
        Check(Protocol.Build(9, 0, 0, ReadOnlySpan<byte>.Empty)[16] == 0x44, "factory-reset packet matches vendor DLL (chk 0x44)");
        Check(Protocol.Build(1, 0, 8, Hex("5d 8c 11 3b"))[16] == 0x0F, "session-opener packet matches vendor capture");

        // 2. Dangerous commands cannot be built.
        foreach (byte bad in new byte[] { 0x02, 0x05, 0x0B, 0x0C, 0x0D, 0x0F, 0x10, 0x11, 0x14, 0x16, 0xF0 })
        {
            bool refused;
            try { Protocol.Build(bad, 0, 0, ReadOnlySpan<byte>.Empty); refused = false; }
            catch (InvalidOperationException) { refused = true; }
            Check(refused, $"command 0x{bad:X2} is refused");
        }

        bool Refused(Action a) { try { a(); return false; } catch (Exception) { return true; } }
        Check(Refused(() => Protocol.Build(7, 0x54, 2, new byte[2])) && Refused(() => Protocol.Build(7, 0xBB, 2, new byte[2])) && Refused(() => Protocol.Build(7, 0x1AFF, 2, new byte[2])),
            "the packet builder itself refuses writes outside the layout");
        Check(Refused(() => Protocol.Build(7, 0x00, 3, new byte[2])) && Refused(() => Protocol.Build(8, 0, 11, ReadOnlySpan<byte>.Empty)) && Refused(() => Protocol.Build(8, 0x1AFC, 10, ReadOnlySpan<byte>.Empty)),
            "length must match the data and stay within 10 bytes and the memory");
        Check(Refused(() => Protocol.Build(9, 0, 1, new byte[1])) && Refused(() => Protocol.Build(9, 0x10, 0, ReadOnlySpan<byte>.Empty)), "the factory reset packet takes no arguments");

        // 3. Write zones.
        Check(FlashLayout.IsWritable(0x00, 2) && FlashLayout.IsWritable(0x4C, 8) && FlashLayout.IsWritable(0xA0, 7) && FlashLayout.IsWritable(0xB9, 2), "known config groups are writable");
        Check(!FlashLayout.IsWritable(0x54, 2) && !FlashLayout.IsWritable(0x52, 4) && !FlashLayout.IsWritable(0xBB, 2) && !FlashLayout.IsWritable(0xBE, 2) && !FlashLayout.IsWritable(0xF0, 4), "unknown areas are not writable");
        Check(FlashLayout.IsWritable(0x300, 10) && FlashLayout.IsWritable(0x1AF6, 10) && !FlashLayout.IsWritable(0x1AF7, 10) && !FlashLayout.IsWritable(0x1B00, 1), "macro area bounds");

        // 4. Parsing real settings.
        var img = RealImage();
        Check(img.GetShortcut(10).Count == 2 && img.GetShortcut(10)[0].Kind == EventKind.Media && img.GetShortcut(10)[0].Code == 0xB5, "DPI+ button decodes as Next track");
        Check(img.GetPair(FlashLayout.StageCount, 6) == 5 && img.GetPair(FlashLayout.CurrentStage, 2) == 2, "stage count 5, active stage 3");
        Check(img.GetPair(FlashLayout.Debounce, 8) == 2, "debounce reads 2 ms");
        var (x, y, ex) = img.GetQuad(FlashLayout.DpiAddress(4));
        Check(Sensor3104.CodeToDpi(x) * Sensor3104.Multiplier(ex) == 8000 && x == y, "stage 5 decodes to 8000 DPI");
        Check(Sensor3104.CodeToDpi(13) == 500 && Sensor3104.DpiToCode(800) == 21 && Sensor3104.DpiToCode(4000) == 105, "DPI table");
        var (t, p1, p2) = img.GetQuad(FlashLayout.KeyAddress(5));
        Check(t == ButtonTypes.RapidFire && p1 == 1 && p2 == 0, "fire button: rapid fire 1 ms while held");
        Check(img.LedBarValid && img.GetPair(FlashLayout.LedBarEnable, 0) == 1, "light bar group valid");
        Check(Session.Validate(img).Count == 0, "real settings pass validation");
        Check(Session.Diff(img.Clone(), img).Count == 0, "no changes when nothing was edited");

        // 5. Encoders produce the vendor's exact bytes.
        var e = img.Clone();
        e.SetLedBar(1, 0xFF, 0x00, 0xFF, 7, 9);
        Check(Protocol.Hex(e.Data.AsSpan(FlashLayout.LedBar, 7)) == "01 ff 00 ff 07 09 46", "light-bar group bytes");
        e.SetShortcut(8, new[] { new MacroEvent(KeyState.Down, EventKind.Media, 0xB6, 0), new MacroEvent(KeyState.Up, EventKind.Media, 0xB6, 0) });
        Check(Protocol.Hex(e.Data.AsSpan(FlashLayout.ShortcutAddress(8), 8)) == "02 82 b6 00 42 b6 00 23", "media-key shortcut bytes match vendor capture");
        e.SetShortcut(9, Array.Empty<MacroEvent>());
        Check(Protocol.Hex(e.Data.AsSpan(FlashLayout.ShortcutAddress(9), 2)) == "00 ff", "cleared shortcut is [00 ff] like the vendor writes");
        e.SetPair(FlashLayout.Debounce, 4);
        Check(e.Data[0xA9] == 4 && e.Data[0xAA] == 0x51, "pair encoding");
        e.SetQuad(FlashLayout.KeyAddress(5), ButtonTypes.RapidFire, 10, 0);
        Check(Protocol.Hex(e.Data.AsSpan(FlashLayout.KeyAddress(5), 4)) == "04 0a 00 47", "fire-button group bytes match vendor capture");

        // 6. Macros round-trip.
        var macro = new List<MacroEvent>
        {
            new(KeyState.Down, EventKind.Key, 0x04, 30),
            new(KeyState.Up, EventKind.Key, 0x04, 1000),
            new(KeyState.Down, EventKind.MouseButton, 0x01, 15),
            new(KeyState.Up, EventKind.MouseButton, 0x01, 65535),
        };
        e.SetMacro(3, "Test macro", macro);
        Check(e.GetMacroName(3) == "Test macro" && e.GetMacro(3).SequenceEqual(macro), "macro encode/decode round trip");
        Check(e.MacroGroupLength(3) == 4 * 5 + 0x21, "macro group length");
        int ma = FlashLayout.MacroAddress(3);
        Check(e.GroupValid(ma + FlashLayout.MacroCountOffset, 4 * 5 + 1), "macro checksum valid");

        // 6b. Erased slots are written as the vendor's empty record (the firmware ignores an invalid macro write).
        var erased = new FlashImage();
        erased.Load(FlashLayout.MacroAddress(7), Enumerable.Repeat((byte)0xFF, 0x21).ToArray());
        erased.Load(FlashLayout.ShortcutAddress(7), Enumerable.Repeat((byte)0xFF, 0x20).ToArray());
        Check(Protocol.Hex(erased.CanonicalMacro(7)!) == "00 " + string.Join(" ", Enumerable.Repeat("ff", 30)) + " 00 55", "erased macro slot becomes the vendor's empty record");
        Check(Protocol.Hex(erased.CanonicalShortcut(7)!) == "00 ff", "erased key-combo slot becomes [00 ff]");
        var cleared = new FlashImage();
        cleared.Load(FlashLayout.MacroAddress(7), erased.CanonicalMacro(7)!);
        cleared.Load(FlashLayout.ShortcutAddress(7), new byte[] { 0x00, 0xFF });
        Check(Session.Diff(erased, cleared).Count == 0 && Session.Diff(cleared, erased).Count == 0, "erased and empty slots count as the same");
        var withMacro = erased.Clone();
        withMacro.SetMacro(7, "x", macro);
        var undoMacro = Session.Diff(erased, withMacro);
        Check(undoMacro.Count == 1 && undoMacro[0].Bytes.Length == 0x21 && undoMacro[0].Bytes[0x20] == 0x55, "undoing a new macro writes the empty record");
        var unknown = new FlashImage();
        Check(unknown.CanonicalMacro(3) == null && Session.Diff(unknown, withMacro).Count == 0, "never writes a macro slot that was not read");

        // 6c. Backup files: v2 carries a SHA-256, damage is caught.
        var id = new DeviceIdentity(0x17, 0x08, 2, true);
        var tmp = Path.Combine(Path.GetTempPath(), $"m612-selftest-{Environment.ProcessId}.m612bak");
        try
        {
            BackupStore.Save(tmp, img, id);
            var back = BackupStore.Load(tmp, id);
            Check(back.Data.AsSpan().SequenceEqual(img.Data) && back.Known.AsSpan().SequenceEqual(img.Known), "backup save and load round trip");
            var raw = File.ReadAllBytes(tmp);
            raw[0x50] ^= 0x01;
            File.WriteAllBytes(tmp, raw);
            Check(Refused(() => BackupStore.Load(tmp, id)), "a damaged backup is refused");
            Check(Refused(() => { File.WriteAllBytes(tmp, raw[..^40]); BackupStore.Load(tmp, id); }), "a cut-short backup is refused");
        }
        finally { File.Delete(tmp); }

        // 7. Diff contents and order.
        var changes = Session.Diff(e, img);
        Check(changes.Count > 0 && changes[0].Label.StartsWith("Macro"), "macros are written before the buttons that use them");
        Check(changes.All(g => FlashLayout.IsWritable(g.Address, Math.Min(10, g.Bytes.Length))), "every changed group is in a writable zone");
        var shrink = img.Clone();
        shrink.SetPair(FlashLayout.StageCount, 2);
        Check(Session.Validate(shrink).Count == 1, "active stage past the end is caught");
        shrink.SetPair(FlashLayout.CurrentStage, 1);
        var order = Session.Diff(shrink, img);
        Check(order.Count == 2 && order[0].Address == FlashLayout.CurrentStage, "active stage moves before the stage count shrinks");
        var moveLeft = img.Clone();
        moveLeft.SetQuad(FlashLayout.KeyAddress(0), ButtonTypes.Disabled, 0, 0);
        moveLeft.SetQuad(FlashLayout.KeyAddress(3), ButtonTypes.MouseClick, 0x01, 0);
        var moveOrder = Session.Diff(moveLeft, img);
        Check(moveOrder.Count == 2 && moveOrder[0].Address == FlashLayout.KeyAddress(3), "the button that gains left click is written before the one that loses it");
        var noLeft = img.Clone();
        noLeft.SetQuad(FlashLayout.KeyAddress(0), ButtonTypes.Disabled, 0, 0);
        Check(Session.Validate(noLeft).Any(p => p.Contains("left-click")), "losing every left click is caught");

        say(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
