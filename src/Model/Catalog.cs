namespace M612Tuner.Model;

/// <summary>DPI codes for the PMW3104 sensor (Redragon's driver_sensor.h, SENSOR_3104_DPI_n).</summary>
internal static class Sensor3104
{
    /// <summary>DPI 100..4000 in steps of 100. 100 (code 3) is in the vendor header but commented out.</summary>
    private static readonly int[] TableDpi = Enumerable.Range(1, 40).Select(i => i * 100).ToArray();
    private static readonly byte[] TableCode =
    {
        3, 5, 8, 11, 13, 16, 18, 21, 23, 26, 29, 31, 34, 37, 39, 42, 45, 47, 50, 52,
        55, 58, 60, 63, 66, 68, 71, 74, 76, 79, 82, 84, 87, 89, 92, 95, 97, 100, 103, 105,
    };

    /// <summary>Lowest and highest code this program writes (vendor app: 5..105).</summary>
    public const byte MinCode = 3;
    public const byte MaxCode = 105;

    /// <summary>DPIex values: 0x00 = native, 0x11 = doubled (the vendor uses it for 4200..8000).</summary>
    public const byte ExNative = 0x00;
    public const byte ExDouble = 0x11;

    public static int Multiplier(byte ex)
    {
        int m = 1;
        if ((ex & 0x22) != 0) m *= 2;
        if ((ex & 0x11) != 0) m *= 2;
        return m;
    }

    /// <summary>Approximate DPI for one code (exact for the vendor's table entries).</summary>
    public static int CodeToDpi(byte code)
    {
        int i = Array.IndexOf(TableCode, code);
        if (i >= 0) return TableDpi[i];
        return (int)Math.Round(code * 4000.0 / 105.0 / 10.0) * 10;
    }

    /// <summary>Closest code for a native DPI value.</summary>
    public static byte DpiToCode(int dpi)
    {
        int i = Array.IndexOf(TableDpi, dpi);
        if (i >= 0) return TableCode[i];
        return (byte)Math.Clamp((int)Math.Round(dpi * 105.0 / 4000.0), MinCode, MaxCode);
    }

    public static string Describe(byte code, byte ex) => $"{CodeToDpi(code) * Multiplier(ex)}";
}

/// <summary>Button function types (KeyFunMap.type) this program offers, with the vendor's codes.</summary>
internal static class ButtonTypes
{
    public const byte Disabled = 0;
    public const byte MouseClick = 1;     // param1 = button mask
    public const byte Dpi = 2;            // param1 1 cycle, 2 up, 3 down
    public const byte HScroll = 3;        // param1 1 left, 2 right
    public const byte RapidFire = 4;      // param1 interval ms, param2 count (0 = while held)
    public const byte Shortcut = 5;       // events live in the shortcut slot with the same number
    public const byte Macro = 6;          // param1 = macro slot (the button's own slot), param2 = repeat mode
    public const byte ReportRateSwitch = 7;
    public const byte DpiLock = 10;       // param1 = sensor code while held
    public const byte VScroll = 0x0B;     // param1 1 up, 2 down

    public static readonly (byte Type, string Name)[] Offered =
    {
        (MouseClick, "Mouse click (any combination)"),
        (RapidFire, "Rapid fire"),
        (Shortcut, "Key combo / media key"),
        (Macro, "Macro"),
        (Dpi, "DPI cycle / up / down"),
        (DpiLock, "DPI lock (sniper, while held)"),
        (VScroll, "Scroll up / down"),
        (HScroll, "Scroll left / right"),
        (ReportRateSwitch, "Report-rate switch"),
        (Disabled, "Disabled"),
    };

    public static bool IsOffered(byte type) => Offered.Any(o => o.Type == type);

    /// <summary>Macro repeat modes stored in param2.</summary>
    public const byte RepeatUntilPressedAgain = 253;
    public const byte RepeatWhileHeld = 254;
    public const byte RepeatUntilAnyKey = 255;
    public const byte RepeatMaxCount = 250;
}

/// <summary>The nine physical buttons of the M612RGB-PRO and the flash slot each one uses (vendor Config.ini KeyParam index).</summary>
internal static class PhysicalButtons
{
    public static readonly (int Slot, string Name)[] All =
    {
        (0, "Left button"),
        (1, "Right button"),
        (2, "Wheel click"),
        (3, "Side button (back)"),
        (4, "Side button (forward)"),
        (5, "Fire button (red)"),
        (10, "DPI + button"),
        (11, "DPI - button"),
        (8, "Top button (factory: report-rate switch)"),
    };

    public static string NameOf(int slot)
    {
        foreach (var b in All)
            if (b.Slot == slot) return b.Name;
        return $"Slot {slot} (no physical button on this model)";
    }
}

/// <summary>Option lists and limits. "Vendor" = what Redragon's app allows; the rest is what this program allows.</summary>
internal static class Limits
{
    public static readonly (byte Value, string Name)[] ReportRates = { (8, "125 Hz"), (4, "250 Hz"), (2, "500 Hz"), (1, "1000 Hz") };

    public static readonly (byte Value, string Name)[] LedBarModes =
    {
        (0, "Off"), (2, "Single colour"), (1, "Rainbow moving"), (3, "Rainbow fixed"), (4, "Neon"), (5, "Rainbow flicker"), (6, "Colourful fixed"),
    };

    public static readonly (byte Value, string Name)[] DpiLedModes = { (1, "Fixed"), (2, "Flicker / breathe") };

    public static readonly (byte Value, string Name)[] SleepTimes = { (3, "3"), (6, "6"), (12, "12"), (30, "30"), (60, "60"), (90, "90") };

    public const int DebounceMax = 100;           // vendor 0..20
    public const int FireIntervalMin = 1;         // vendor 10
    public const int FireCountMax = 255;          // vendor 3
    public const int StageCountMax = 8;           // vendor 5
    public const int LedOffTimeMax = 255;         // vendor list of 11 values, units of 10 s
    public const int LedBarLevelMax = 9;          // vendor 0..9 for speed and brightness
    public const int DpiLedSpeedMax = 10;         // vendor 1..5
}
