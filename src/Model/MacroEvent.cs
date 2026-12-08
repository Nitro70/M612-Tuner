namespace M612Tuner.Model;

internal enum KeyState : byte { Down = 0, Up = 1, None = 2 }

/// <summary>HID_CODE_TYPE in the vendor DLL.</summary>
internal enum EventKind : byte { Modifier = 0, Key = 1, Media = 2, Power = 3, MouseButton = 4, MoveXY = 5 }

/// <summary>
/// One entry of a shortcut or macro. On the mouse it is stored as a context byte
/// (0x80 = down, 0x40 = up, low nibble = kind), a 16-bit little-endian code and, in macros,
/// a 16-bit big-endian delay in ms that is waited after the entry.
/// </summary>
internal sealed record MacroEvent(KeyState State, EventKind Kind, ushort Code, int DelayMs)
{
    public static MacroEvent Decode(byte ctx, byte v0, byte v1, int delay)
    {
        var state = (ctx & 0xC0) switch { 0x80 => KeyState.Down, 0x40 => KeyState.Up, _ => KeyState.None };
        return new MacroEvent(state, (EventKind)(ctx & 0x0F), (ushort)(v0 | (v1 << 8)), delay);
    }

    public (byte Ctx, byte V0, byte V1) Encode()
    {
        byte ctx = (byte)((byte)Kind & 0x0F);
        if (State == KeyState.Down) ctx |= 0x80;
        else if (State == KeyState.Up) ctx |= 0x40;
        return (ctx, (byte)Code, (byte)(Code >> 8));
    }

    public string Describe()
    {
        string what = Kind switch
        {
            EventKind.Modifier => KeyCatalog.ModifierName((byte)Code),
            EventKind.Key => KeyCatalog.KeyName((byte)Code),
            EventKind.Media => KeyCatalog.MediaName(Code),
            EventKind.MouseButton => KeyCatalog.MouseButtonsName((byte)Code),
            EventKind.MoveXY => $"move x {(sbyte)(byte)Code}, y {(sbyte)(byte)(Code >> 8)}",
            _ => $"power 0x{Code:X2}",
        };
        string state = Kind == EventKind.MoveXY ? "" : State switch { KeyState.Down => "press ", KeyState.Up => "release ", _ => "" };
        return state + what;
    }
}

/// <summary>Names and codes for keys, modifiers, media keys and mouse buttons.</summary>
internal static class KeyCatalog
{
    public static readonly (byte Bit, string Name)[] Modifiers =
    {
        (0x01, "Left Ctrl"), (0x02, "Left Shift"), (0x04, "Left Alt"), (0x08, "Left Win"),
        (0x10, "Right Ctrl"), (0x20, "Right Shift"), (0x40, "Right Alt"), (0x80, "Right Win"),
    };

    public static readonly (ushort Code, string Name)[] Media =
    {
        (0x00CD, "Play / Pause"), (0x00B5, "Next track"), (0x00B6, "Previous track"), (0x00B7, "Stop"),
        (0x00E2, "Mute"), (0x00E9, "Volume up"), (0x00EA, "Volume down"), (0x0183, "Media player"),
        (0x018A, "Email"), (0x0192, "Calculator"), (0x0194, "My Computer"), (0x0223, "Browser home"),
        (0x0221, "Browser search"), (0x0224, "Browser back"), (0x0225, "Browser forward"),
        (0x0226, "Browser stop"), (0x0227, "Browser refresh"), (0x022A, "Browser favourites"),
    };

    public static readonly (byte Bit, string Name)[] MouseButtons =
    {
        (0x01, "Left"), (0x02, "Right"), (0x04, "Middle"), (0x08, "Back"), (0x10, "Forward"),
    };

    private static readonly Dictionary<byte, string> KeyNames = BuildKeyNames();

    private static Dictionary<byte, string> BuildKeyNames()
    {
        var d = new Dictionary<byte, string>();
        for (int i = 0; i < 26; i++) d[(byte)(0x04 + i)] = ((char)('A' + i)).ToString();
        for (int i = 1; i <= 9; i++) d[(byte)(0x1D + i)] = i.ToString();
        d[0x27] = "0";
        string[] misc = { "Enter", "Esc", "Backspace", "Tab", "Space", "-", "=", "[", "]", "\\", "#(non-US)", ";", "'", "`", ",", ".", "/", "Caps Lock" };
        for (int i = 0; i < misc.Length; i++) d[(byte)(0x28 + i)] = misc[i];
        for (int i = 1; i <= 12; i++) d[(byte)(0x39 + i)] = "F" + i;
        string[] nav = { "Print Screen", "Scroll Lock", "Pause", "Insert", "Home", "Page Up", "Delete", "End", "Page Down", "Right arrow", "Left arrow", "Down arrow", "Up arrow", "Num Lock", "Num /", "Num *", "Num -", "Num +", "Num Enter" };
        for (int i = 0; i < nav.Length; i++) d[(byte)(0x46 + i)] = nav[i];
        for (int i = 1; i <= 9; i++) d[(byte)(0x58 + i)] = "Num " + i;
        d[0x62] = "Num 0";
        d[0x63] = "Num .";
        d[0x64] = "\\(non-US)";
        d[0x65] = "Menu";
        for (int i = 13; i <= 24; i++) d[(byte)(0x68 + i - 13)] = "F" + i;
        return d;
    }

    public static IEnumerable<(byte Code, string Name)> Keys => KeyNames.OrderBy(k => k.Key).Select(k => (k.Key, k.Value));

    public static string KeyName(byte code) => KeyNames.TryGetValue(code, out var n) ? n : $"key 0x{code:X2}";

    public static string ModifierName(byte mask)
    {
        var parts = Modifiers.Where(m => (mask & m.Bit) != 0).Select(m => m.Name).ToList();
        return parts.Count == 0 ? "no modifier" : string.Join("+", parts);
    }

    public static string MediaName(ushort code)
    {
        foreach (var m in Media)
            if (m.Code == code) return m.Name;
        return $"media 0x{code:X4}";
    }

    public static string MouseButtonsName(byte mask)
    {
        var parts = MouseButtons.Where(m => (mask & m.Bit) != 0).Select(m => m.Name).ToList();
        return parts.Count == 0 ? "no button" : string.Join("+", parts) + " click";
    }

    /// <summary>HID keyboard usage for a WinForms key, or 0 when there is none.</summary>
    public static byte FromWinFormsKey(System.Windows.Forms.Keys key)
    {
        var k = key & System.Windows.Forms.Keys.KeyCode;
        if (k >= System.Windows.Forms.Keys.A && k <= System.Windows.Forms.Keys.Z) return (byte)(0x04 + (k - System.Windows.Forms.Keys.A));
        if (k >= System.Windows.Forms.Keys.D1 && k <= System.Windows.Forms.Keys.D9) return (byte)(0x1E + (k - System.Windows.Forms.Keys.D1));
        if (k == System.Windows.Forms.Keys.D0) return 0x27;
        if (k >= System.Windows.Forms.Keys.F1 && k <= System.Windows.Forms.Keys.F12) return (byte)(0x3A + (k - System.Windows.Forms.Keys.F1));
        if (k >= System.Windows.Forms.Keys.F13 && k <= System.Windows.Forms.Keys.F24) return (byte)(0x68 + (k - System.Windows.Forms.Keys.F13));
        if (k >= System.Windows.Forms.Keys.NumPad1 && k <= System.Windows.Forms.Keys.NumPad9) return (byte)(0x59 + (k - System.Windows.Forms.Keys.NumPad1));
        return k switch
        {
            System.Windows.Forms.Keys.NumPad0 => 0x62,
            System.Windows.Forms.Keys.Enter => 0x28,
            System.Windows.Forms.Keys.Escape => 0x29,
            System.Windows.Forms.Keys.Back => 0x2A,
            System.Windows.Forms.Keys.Tab => 0x2B,
            System.Windows.Forms.Keys.Space => 0x2C,
            System.Windows.Forms.Keys.OemMinus => 0x2D,
            System.Windows.Forms.Keys.Oemplus => 0x2E,
            System.Windows.Forms.Keys.OemOpenBrackets => 0x2F,
            System.Windows.Forms.Keys.OemCloseBrackets => 0x30,
            System.Windows.Forms.Keys.OemPipe => 0x31,
            System.Windows.Forms.Keys.OemSemicolon => 0x33,
            System.Windows.Forms.Keys.OemQuotes => 0x34,
            System.Windows.Forms.Keys.Oemtilde => 0x35,
            System.Windows.Forms.Keys.Oemcomma => 0x36,
            System.Windows.Forms.Keys.OemPeriod => 0x37,
            System.Windows.Forms.Keys.OemQuestion => 0x38,
            System.Windows.Forms.Keys.CapsLock => 0x39,
            System.Windows.Forms.Keys.PrintScreen => 0x46,
            System.Windows.Forms.Keys.Scroll => 0x47,
            System.Windows.Forms.Keys.Pause => 0x48,
            System.Windows.Forms.Keys.Insert => 0x49,
            System.Windows.Forms.Keys.Home => 0x4A,
            System.Windows.Forms.Keys.PageUp => 0x4B,
            System.Windows.Forms.Keys.Delete => 0x4C,
            System.Windows.Forms.Keys.End => 0x4D,
            System.Windows.Forms.Keys.PageDown => 0x4E,
            System.Windows.Forms.Keys.Right => 0x4F,
            System.Windows.Forms.Keys.Left => 0x50,
            System.Windows.Forms.Keys.Down => 0x51,
            System.Windows.Forms.Keys.Up => 0x52,
            System.Windows.Forms.Keys.NumLock => 0x53,
            System.Windows.Forms.Keys.Divide => 0x54,
            System.Windows.Forms.Keys.Multiply => 0x55,
            System.Windows.Forms.Keys.Subtract => 0x56,
            System.Windows.Forms.Keys.Add => 0x57,
            System.Windows.Forms.Keys.Decimal => 0x63,
            System.Windows.Forms.Keys.Apps => 0x65,
            _ => 0,
        };
    }

    /// <summary>Modifier bit for a WinForms key, or 0.</summary>
    public static byte ModifierFromWinFormsKey(System.Windows.Forms.Keys key) => (key & System.Windows.Forms.Keys.KeyCode) switch
    {
        System.Windows.Forms.Keys.LControlKey or System.Windows.Forms.Keys.ControlKey => 0x01,
        System.Windows.Forms.Keys.LShiftKey or System.Windows.Forms.Keys.ShiftKey => 0x02,
        System.Windows.Forms.Keys.LMenu or System.Windows.Forms.Keys.Menu => 0x04,
        System.Windows.Forms.Keys.LWin => 0x08,
        System.Windows.Forms.Keys.RControlKey => 0x10,
        System.Windows.Forms.Keys.RShiftKey => 0x20,
        System.Windows.Forms.Keys.RMenu => 0x40,
        System.Windows.Forms.Keys.RWin => 0x80,
        _ => 0,
    };
}
