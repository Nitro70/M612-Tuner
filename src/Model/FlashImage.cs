using M612Tuner.Device;

namespace M612Tuner.Model;

/// <summary>
/// A copy of the mouse's settings memory. Bytes that were never read stay 0xFF and are marked
/// unknown. All edits go through the typed setters, which always rewrite the group checksum, so a
/// group in this image is either the mouse's own bytes or a well-formed group we built.
/// </summary>
internal sealed class FlashImage
{
    public byte[] Data { get; }
    public bool[] Known { get; }

    public FlashImage()
    {
        Data = Enumerable.Repeat((byte)0xFF, FlashLayout.Size).ToArray();
        Known = new bool[FlashLayout.Size];
    }

    private FlashImage(byte[] data, bool[] known)
    {
        Data = data;
        Known = known;
    }

    public FlashImage Clone() => new((byte[])Data.Clone(), (bool[])Known.Clone());

    public void Load(int address, ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(Data.AsSpan(address));
        Array.Fill(Known, true, address, bytes.Length);
    }

    public bool IsKnown(int address, int length)
    {
        for (int i = 0; i < length; i++)
            if (!Known[address + i])
                return false;
        return true;
    }

    // ---- checksum helpers -------------------------------------------------------------------

    public static byte Sum55(ReadOnlySpan<byte> bytes) => Protocol.Checksum(bytes);

    public bool GroupValid(int address, int bodyLength) =>
        Data[address + bodyLength] == Sum55(Data.AsSpan(address, bodyLength));

    // ---- pair fields ([v, 0x55 - v]) -----------------------------------------------------------

    public bool PairValid(int address) => GroupValid(address, 1);

    /// <summary>The stored value, or the firmware's default when the pair is not valid.</summary>
    public byte GetPair(int address, byte fallback) => PairValid(address) ? Data[address] : fallback;

    public void SetPair(int address, byte value)
    {
        Data[address] = value;
        Data[address + 1] = (byte)(0x55 - value);
    }

    // ---- 3-byte groups with a checksum (DPI stage, DPI colour, button) --------------------------

    public bool QuadValid(int address) => GroupValid(address, 3);

    public (byte A, byte B, byte C) GetQuad(int address) => (Data[address], Data[address + 1], Data[address + 2]);

    public void SetQuad(int address, byte a, byte b, byte c)
    {
        Data[address] = a;
        Data[address + 1] = b;
        Data[address + 2] = c;
        Data[address + 3] = Sum55(Data.AsSpan(address, 3));
    }

    // ---- light bar ------------------------------------------------------------------------------

    public bool LedBarValid => GroupValid(FlashLayout.LedBar, 6);

    public void SetLedBar(byte mode, byte r, byte g, byte b, byte speed, byte brightness)
    {
        var a = FlashLayout.LedBar;
        Data[a] = mode; Data[a + 1] = r; Data[a + 2] = g; Data[a + 3] = b; Data[a + 4] = speed; Data[a + 5] = brightness;
        Data[a + 6] = Sum55(Data.AsSpan(a, 6));
    }

    // ---- shortcuts and macros -------------------------------------------------------------------

    public static int ShortcutLength(int count) => count * 3 + 2;

    public List<MacroEvent> GetShortcut(int slot)
    {
        int a = FlashLayout.ShortcutAddress(slot);
        int count = Data[a];
        var list = new List<MacroEvent>();
        if (count < 2 || count > FlashLayout.ShortcutMaxEvents || !GroupValid(a, count * 3 + 1))
            return list;
        for (int i = 0; i < count; i++)
        {
            int e = a + 1 + 3 * i;
            list.Add(MacroEvent.Decode(Data[e], Data[e + 1], Data[e + 2], 0));
        }
        return list;
    }

    /// <summary>Writes a shortcut group. Fewer than two events clears the slot the way the vendor does ([00, FF]).</summary>
    public void SetShortcut(int slot, IReadOnlyList<MacroEvent> events)
    {
        int a = FlashLayout.ShortcutAddress(slot);
        if (events.Count > FlashLayout.ShortcutMaxEvents)
            throw new ArgumentException("A shortcut holds at most 6 key events.");
        Array.Fill(Data, (byte)0xFF, a, FlashLayout.ShortcutSlot);
        if (events.Count < 2)
        {
            Data[a] = 0;
            Data[a + 1] = 0xFF;
            return;
        }
        Data[a] = (byte)events.Count;
        for (int i = 0; i < events.Count; i++)
        {
            var (c, v0, v1) = events[i].Encode();
            int e = a + 1 + 3 * i;
            Data[e] = c; Data[e + 1] = v0; Data[e + 2] = v1;
        }
        int body = events.Count * 3 + 1;
        Data[a + body] = Sum55(Data.AsSpan(a, body));
    }

    /// <summary>Length of the stored shortcut group as the vendor writer would send it.</summary>
    public int ShortcutGroupLength(int slot)
    {
        int count = Data[FlashLayout.ShortcutAddress(slot)];
        return count is >= 2 and <= FlashLayout.ShortcutMaxEvents ? ShortcutLength(count) : 2;
    }

    /// <summary>
    /// The bytes to write for a shortcut slot: the stored group when it is valid, otherwise the vendor's
    /// empty record [00 FF]. Null when the slot was never read.
    /// </summary>
    public byte[]? CanonicalShortcut(int slot)
    {
        int a = FlashLayout.ShortcutAddress(slot);
        int count = Data[a];
        if (count is >= 2 and <= FlashLayout.ShortcutMaxEvents && IsKnown(a, ShortcutLength(count)) && GroupValid(a, count * 3 + 1))
            return Data.AsSpan(a, ShortcutLength(count)).ToArray();
        return IsKnown(a, 1) ? new byte[] { 0x00, 0xFF } : null;
    }

    /// <summary>
    /// The bytes to write for a macro slot: the stored group when it is a valid macro, otherwise the
    /// vendor's empty record (name length 0, count 0, checksum 0x55). The firmware only commits a macro
    /// write that forms a valid group, so erased bytes (FF) can never be written back as they are.
    /// Null when the slot was not read far enough to know.
    /// </summary>
    public byte[]? CanonicalMacro(int slot)
    {
        int a = FlashLayout.MacroAddress(slot);
        if (!IsKnown(a, 0x21))
            return null;
        int count = MacroEventCount(slot);
        if (count > 0)
        {
            int len = count * 5 + 0x21;
            if (!IsKnown(a, len))
                return null;
            if (GroupValid(a + FlashLayout.MacroCountOffset, count * 5 + 1))
                return Data.AsSpan(a, len).ToArray();
        }
        else if (Data[a + FlashLayout.MacroCountOffset] == 0 && GroupValid(a + FlashLayout.MacroCountOffset, 1))
        {
            return Data.AsSpan(a, 0x21).ToArray(); // already a valid empty record (maybe with a name)
        }
        var empty = Enumerable.Repeat((byte)0xFF, 0x21).ToArray();
        empty[0] = 0;
        empty[FlashLayout.MacroCountOffset] = 0;
        empty[0x20] = 0x55;
        return empty;
    }

    public int MacroEventCount(int slot)
    {
        int a = FlashLayout.MacroAddress(slot);
        int count = Data[a + FlashLayout.MacroCountOffset];
        return count is >= 2 and <= FlashLayout.MacroMaxEvents ? count : 0;
    }

    public int MacroGroupLength(int slot) => MacroEventCount(slot) * 5 + 0x21;

    public string GetMacroName(int slot)
    {
        int a = FlashLayout.MacroAddress(slot);
        int n = Data[a];
        if (n < 1 || n > FlashLayout.MacroNameMax)
            return "";
        return System.Text.Encoding.ASCII.GetString(Data, a + 1, n);
    }

    /// <summary>Events of a macro, or an empty list when the slot is empty or its body was never read or is damaged.</summary>
    public List<MacroEvent> GetMacro(int slot)
    {
        int a = FlashLayout.MacroAddress(slot);
        int count = MacroEventCount(slot);
        var list = new List<MacroEvent>();
        if (count == 0 || !IsKnown(a, count * 5 + 0x21) || !GroupValid(a + FlashLayout.MacroCountOffset, count * 5 + 1))
            return list;
        for (int i = 0; i < count; i++)
        {
            int e = a + 0x20 + 5 * i;
            list.Add(MacroEvent.Decode(Data[e], Data[e + 1], Data[e + 2], (Data[e + 3] << 8) | Data[e + 4]));
        }
        return list;
    }

    public void SetMacro(int slot, string name, IReadOnlyList<MacroEvent> events)
    {
        if (events.Count > FlashLayout.MacroMaxEvents)
            throw new ArgumentException("A macro holds at most 70 events.");
        int a = FlashLayout.MacroAddress(slot);
        Array.Fill(Data, (byte)0xFF, a, FlashLayout.MacroSlot);
        Array.Fill(Known, true, a, FlashLayout.MacroSlot);
        var ascii = new string(name.Where(ch => ch >= 0x20 && ch < 0x7F).Take(FlashLayout.MacroNameMax).ToArray());
        Data[a] = (byte)ascii.Length;
        System.Text.Encoding.ASCII.GetBytes(ascii, 0, ascii.Length, Data, a + 1);
        int count = events.Count >= 2 ? events.Count : 0;
        Data[a + FlashLayout.MacroCountOffset] = (byte)count;
        for (int i = 0; i < count; i++)
        {
            var (c, v0, v1) = events[i].Encode();
            int e = a + 0x20 + 5 * i;
            int delay = Math.Clamp(events[i].DelayMs, 0, 0xFFFF);
            Data[e] = c; Data[e + 1] = v0; Data[e + 2] = v1;
            Data[e + 3] = (byte)(delay >> 8); Data[e + 4] = (byte)delay;
        }
        int body = count * 5 + 1;
        Data[a + FlashLayout.MacroCountOffset + body] = Sum55(Data.AsSpan(a + FlashLayout.MacroCountOffset, body));
    }
}
