namespace M612Tuner.Device;

/// <summary>
/// The 17-byte config packet used on the mouse's vendor HID collection (MI_01 Col05, usage page 0xFF02):
/// <c>08 CMD STATUS ADDR_HI ADDR_LO LEN DATA[10] CHK</c>, CHK = 0x55 - sum(bytes 0..15).
/// Layout and checksum rules were read out of Redragon's own HIDUsb.dll (ProtocolDataParser,
/// CS_ProtocolDataCompareUpdate) and confirmed live against the mouse.
/// </summary>
internal static class Protocol
{
    public const byte ReportId = 0x08;
    public const int PacketSize = 17;
    public const int MaxData = 10;

    // Command IDs (DriverLib.UsbCommandID). Only the ones listed in SafeCommands can ever be sent.
    public const byte CmdEncryption = 0x01;   // session opener / identity challenge (read-only)
    public const byte CmdDeviceOnline = 0x03; // read
    public const byte CmdBattery = 0x04;      // read
    public const byte CmdWriteFlash = 0x07;   // config write, address-checked
    public const byte CmdReadFlash = 0x08;    // read
    public const byte CmdClearSetting = 0x09; // the vendor app's own "restore factory settings"
    public const byte CmdGetConfig = 0x0E;    // read
    public const byte CmdReadVersion = 0x12;  // read

    /// <summary>
    /// Every command this program is able to send. Firmware update mode (0x0D), MTK mode (0x11),
    /// VID/PID (0x0B), USB descriptor string (0x0C), CID/MID writes (0xF0), pairing and profile
    /// switching are deliberately absent, so no code path can reach them.
    /// </summary>
    public static readonly IReadOnlySet<byte> SafeCommands = new HashSet<byte>
    {
        CmdEncryption, CmdDeviceOnline, CmdBattery, CmdWriteFlash, CmdReadFlash, CmdClearSetting, CmdGetConfig, CmdReadVersion,
    };

    public static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        int sum = 0;
        foreach (byte b in bytes)
            sum += b;
        return (byte)(0x55 - sum);
    }

    public static byte[] Build(byte cmd, int address, int length, ReadOnlySpan<byte> data)
    {
        if (!SafeCommands.Contains(cmd))
            throw new InvalidOperationException($"Command 0x{cmd:X2} is not on the safe list and will not be sent.");
        if (data.Length > MaxData)
            throw new ArgumentException("At most 10 data bytes fit in one packet.");
        if (address is < 0 or > 0xFFFF)
            throw new ArgumentOutOfRangeException(nameof(address));
        if (length is < 0 or > MaxData)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (cmd == CmdWriteFlash && (length != data.Length || !FlashLayout.IsWritable(address, length)))
            throw new InvalidOperationException($"Refusing to build a write to 0x{address:X4} (+{length}): outside the known settings layout.");
        if (cmd == CmdClearSetting && (address != 0 || length != 0 || !data.IsEmpty))
            throw new InvalidOperationException("The factory reset packet takes no arguments.");
        if (cmd == CmdReadFlash && (length == 0 || address + length > FlashLayout.Size))
            throw new ArgumentOutOfRangeException(nameof(length));
        var p = new byte[PacketSize];
        p[0] = ReportId;
        p[1] = cmd;
        p[2] = 0;
        p[3] = (byte)(address >> 8);
        p[4] = (byte)address;
        p[5] = (byte)length;
        data.CopyTo(p.AsSpan(6));
        p[16] = Checksum(p.AsSpan(0, 16));
        return p;
    }

    public static bool IsReplyTo(byte[] reply, byte cmd, int address)
    {
        if (reply.Length < PacketSize || reply[0] != ReportId || reply[1] != cmd)
            return false;
        return address < 0 || ((reply[3] << 8) | reply[4]) == address;
    }

    public static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant() switch
    {
        var s => string.Join(' ', Enumerable.Range(0, s.Length / 2).Select(i => s.Substring(i * 2, 2))),
    };
}
