namespace M612Tuner.Device;

/// <summary>
/// Where every setting lives in the mouse's 6912-byte settings memory. Taken from Redragon's
/// HIDUsb.dll (MouseConfigParser, ProtocolDataParser, BufferToShortcutKey, BufferToMacroKey and
/// the writer CS_ProtocolDataCompareUpdate). Every stored group ends in a checksum byte
/// 0x55 - sum(group); the firmware ignores a group whose checksum is wrong and uses its default.
/// </summary>
internal static class FlashLayout
{
    public const int Size = 0x1B00; // 6912

    // MouseConfig: each field is a [value, 0x55 - value] pair.
    public const int ReportRate = 0x00;
    public const int StageCount = 0x02;
    public const int CurrentStage = 0x04;
    public const int XSpindown = 0x06;
    public const int YSpindown = 0x08;
    public const int SilenceHeight = 0x0A;
    public const int Debounce = 0xA9;
    public const int MotionSync = 0xAB;
    public const int LedOffTime = 0xAD;
    public const int LinearCorrection = 0xAF;
    public const int Ripple = 0xB1;
    public const int MoveOffLed = 0xB3;
    public const int SensorSleepEnable = 0xB5;
    public const int SensorSleepTime = 0xB7;
    public const int PowerSaving = 0xB9;

    // DPI stages: 8 x [x, y, ex, chk]; colours: 8 x [r, g, b, chk].
    public const int DpiBase = 0x0C;
    public const int DpiColorBase = 0x2C;
    public const int StageMax = 8;

    // DPI indicator LED: four pairs.
    public const int DpiLedMode = 0x4C;
    public const int DpiLedBrightness = 0x4E;
    public const int DpiLedSpeed = 0x50;
    public const int DpiLedEnable = 0x52;

    // Buttons: 16 x [type, param1, param2, chk].
    public const int KeyBase = 0x60;
    public const int KeySlots = 16;

    // Light bar: [mode, r, g, b, speed, brightness, chk] then an enable pair.
    public const int LedBar = 0xA0;
    public const int LedBarLength = 7;
    public const int LedBarEnable = 0xA7;

    // Shortcut for button i: [count(2..6), (ctx, v0, v1) x count, chk] in a 0x20 slot.
    public const int ShortcutBase = 0x100;
    public const int ShortcutSlot = 0x20;
    public const int ShortcutMaxEvents = 6;

    // Macro i: [nameLen(1..30), name[30]] then [count(2..70), (ctx, v0, v1, delayHi, delayLo) x count, chk] in a 0x180 slot.
    public const int MacroBase = 0x300;
    public const int MacroSlot = 0x180;
    public const int MacroSlots = 16;
    public const int MacroNameMax = 30;
    public const int MacroCountOffset = 0x1F;
    public const int MacroMaxEvents = 70;

    public static int DpiAddress(int stage) => DpiBase + 4 * stage;
    public static int DpiColorAddress(int stage) => DpiColorBase + 4 * stage;
    public static int KeyAddress(int slot) => KeyBase + 4 * slot;
    public static int ShortcutAddress(int slot) => ShortcutBase + ShortcutSlot * slot;
    public static int MacroAddress(int slot) => MacroBase + MacroSlot * slot;

    /// <summary>
    /// Byte ranges the vendor's own writer touches, and so the only ranges this program will write.
    /// 0x54..0x5F and 0xBB..0xFF hold values whose meaning is unknown, so they are never written.
    /// </summary>
    private static readonly (int Start, int End)[] WritableZones =
    {
        (0x000, 0x054), // config pairs, DPI stages, DPI colours, DPI LED
        (0x060, 0x0BB), // buttons, light bar, config pairs at 0xA9..0xBA
        (0x100, 0x300), // shortcuts
        (0x300, Size),  // macros
    };

    public static bool IsWritable(int address, int length)
    {
        if (length <= 0 || address < 0 || address + length > Size)
            return false;
        foreach (var (start, end) in WritableZones)
            if (address >= start && address + length <= end)
                return true;
        return false;
    }

    /// <summary>Ranges read to build the working picture of the mouse (macro bodies are read on demand).</summary>
    public static IEnumerable<(int Address, int Length)> CoreReadRanges()
    {
        yield return (0x000, 0x0C0);
        yield return (ShortcutBase, ShortcutSlot * KeySlots);
        for (int i = 0; i < MacroSlots; i++)
            yield return (MacroAddress(i), 0x21); // name, event count and the checksum spot of an empty macro
    }
}
