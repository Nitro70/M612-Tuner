using System.Diagnostics;
using System.Security.Cryptography;
using M612Tuner.Hid;

namespace M612Tuner.Device;

internal sealed record DeviceIdentity(byte Cid, byte Mid, byte DeviceType, bool ChallengeVerified);

/// <summary>
/// Talks to a Redragon M612RGB-PRO through its vendor HID collection. All traffic goes through
/// <see cref="Protocol.Build"/>, which refuses anything off the safe command list, and every flash
/// write is checked against <see cref="FlashLayout.IsWritable"/> packet by packet.
/// </summary>
internal sealed class MouseDevice : IDisposable
{
    public const ushort VendorId = 0x3554;
    /// <summary>Wired mouse, its alternate wired PID, and the 2.4 GHz receiver.</summary>
    public static readonly ushort[] ProductIds = { 0xF55E, 0xF55F, 0xF5D5 };
    public const byte ExpectedCid = 0x17; // "Redragon M612RGB-PRO" CID=23 in the vendor Config.ini
    public const byte ExpectedMid = 0x08;

    private readonly HidChannel _channel;
    private readonly object _io = new();

    public HidInterfaceInfo Interface { get; }
    public DeviceIdentity Identity { get; private set; } = new(0, 0, 0, false);
    public bool IsSupportedModel => Identity.Cid == ExpectedCid && Identity.Mid == ExpectedMid;

    /// <summary>Firmware versions the settings layout was confirmed on. Anything else is opened read-only.</summary>
    public static readonly (int Major, int Minor)[] TestedFirmware = { (3, 0x13) };

    public (int Major, int Minor)? Version { get; private set; }

    /// <summary>True only for an M612RGB-PRO that answered the identity challenge correctly and runs tested firmware.</summary>
    public bool WritesAllowed => IsSupportedModel && Identity.ChallengeVerified && Version is { } v && TestedFirmware.Contains(v);

    /// <summary>Why writing is off, in plain words, or null when it is on.</summary>
    public string? ReadOnlyReason =>
        WritesAllowed ? null
        : !Identity.ChallengeVerified ? "the mouse did not answer the identity check the expected way"
        : Version is null ? "the firmware version could not be read"
        : $"firmware {Version.Value.Major:X}.{Version.Value.Minor:X2} has not been tested (tested: 3.13)";
    public string ConnectionName => Interface.ProductId == 0xF5D5 ? "2.4 GHz receiver" : "USB cable";

    /// <summary>Called with every packet sent and received, for the log window.</summary>
    public Action<string>? Trace { get; set; }

    private MouseDevice(HidInterfaceInfo info, HidChannel channel)
    {
        Interface = info;
        _channel = channel;
    }

    public static List<HidInterfaceInfo> FindSettingsChannels()
    {
        return HidEnumerator.List(VendorId)
            .Where(i => ProductIds.Contains(i.ProductId) && i.UsagePage == 0xFF02 && i.OutputLength == Protocol.PacketSize && i.InputLength == Protocol.PacketSize)
            .OrderBy(i => Array.IndexOf(ProductIds, i.ProductId))
            .ToList();
    }

    /// <summary>Opens the first settings channel that answers the session opener with an M612RGB-PRO identity.</summary>
    public static MouseDevice Connect(Action<string>? trace = null)
    {
        var channels = FindSettingsChannels();
        if (channels.Count == 0)
            throw new InvalidOperationException("No Redragon M612 settings channel found. Is the mouse plugged in (cable or receiver)?");
        Exception? last = null;
        foreach (var info in channels)
        {
            HidChannel? ch = null;
            try
            {
                ch = HidChannel.Open(info);
                var dev = new MouseDevice(info, ch) { Trace = trace };
                dev.OpenSession();
                if (dev.IsSupportedModel)
                {
                    dev.Version = dev.ReadVersion();
                    return dev;
                }
                last = new InvalidOperationException($"Device answered as CID 0x{dev.Identity.Cid:X2} / MID 0x{dev.Identity.Mid:X2}, which is not an M612RGB-PRO.");
                dev.Dispose();
            }
            catch (Exception ex)
            {
                ch?.Dispose();
                last = ex;
            }
        }
        throw last ?? new InvalidOperationException("The mouse did not answer.");
    }

    public static bool VendorAppRunning() =>
        Process.GetProcesses().Any(p =>
        {
            try { return p.ProcessName.StartsWith("Mouse Drive", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        });

    /// <summary>
    /// Sends the vendor's per-connect session packet (08 01 with a random 4-byte challenge). The mouse
    /// answers with a 4-byte response plus its CID, MID and device type. The response is checked
    /// against the recovered challenge map to be sure the right firmware is answering.
    /// </summary>
    public void OpenSession()
    {
        var challenge = RandomNumberGenerator.GetBytes(4);
        var reply = Transact(Protocol.CmdEncryption, 0, 8, challenge, -1);
        var d = reply.AsSpan(6, 8);
        byte cid = d[4], mid = d[5], type = d[6];
        byte c0 = challenge[0], c1 = challenge[1], c2 = challenge[2], c3 = challenge[3];
        bool ok = d[0] == (byte)(cid + c0 + c1) && d[1] == (byte)(mid + 2 * c1 + c2)
               && d[2] == (byte)(3 * c2 + c3) && d[3] == (byte)(c0 + 4 * c3);
        Identity = new DeviceIdentity(cid, mid, type, ok);
    }

    public (int Major, int Minor)? ReadVersion()
    {
        // Status queries carry length 0; the mouse fills in the length (a non-zero length gets status 1).
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var r = Transact(Protocol.CmdReadVersion, 0, 0, ReadOnlySpan<byte>.Empty, -1, allowBusy: true);
            if (r[2] == 0 && (r[6] | r[7]) != 0)
                return (r[6], r[7]);
            Thread.Sleep(30);
        }
        return null;
    }

    public (int Percent, bool Charging, int MilliVolts)? ReadBattery()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var r = Transact(Protocol.CmdBattery, 0, 0, ReadOnlySpan<byte>.Empty, -1, allowBusy: true);
            if (r[2] == 0 && r[6] <= 100)
                return (r[6], r[7] != 0, (r[8] << 8) | r[9]);
            Thread.Sleep(30);
        }
        return null;
    }

    /// <summary>Reads any range of settings memory, 10 bytes per packet.</summary>
    public byte[] ReadFlash(int address, int length, Action<int>? progress = null)
    {
        if (address < 0 || address + length > FlashLayout.Size)
            throw new ArgumentOutOfRangeException(nameof(address));
        var result = new byte[length];
        for (int off = 0; off < length; off += Protocol.MaxData)
        {
            int n = Math.Min(Protocol.MaxData, length - off);
            byte[]? r = null;
            for (int attempt = 0; attempt < 3 && r == null; attempt++)
            {
                try
                {
                    var reply = Transact(Protocol.CmdReadFlash, address + off, n, ReadOnlySpan<byte>.Empty, address + off);
                    if (reply[5] == n)
                        r = reply;
                }
                catch (TimeoutException) when (attempt < 2) { }
            }
            if (r == null)
                throw new IOException($"Could not read settings memory at 0x{address + off:X4}.");
            Array.Copy(r, 6, result, off, n);
            progress?.Invoke(off + n);
        }
        return result;
    }

    /// <summary>
    /// Writes one stored group to settings memory exactly the way the vendor's writer does:
    /// 10-byte packets, consecutive addresses. Refuses any packet outside the known layout.
    /// </summary>
    public void WriteFlash(int address, ReadOnlySpan<byte> data)
    {
        if (!WritesAllowed)
            throw new InvalidOperationException("Writing is off for this mouse: " + ReadOnlyReason + ".");
        for (int off = 0; off < data.Length; off += Protocol.MaxData)
        {
            int n = Math.Min(Protocol.MaxData, data.Length - off);
            if (!FlashLayout.IsWritable(address + off, n))
                throw new InvalidOperationException($"Refusing to write 0x{address + off:X4} (+{n}): outside the known settings layout.");
        }
        for (int off = 0; off < data.Length; off += Protocol.MaxData)
        {
            int n = Math.Min(Protocol.MaxData, data.Length - off);
            Transact(Protocol.CmdWriteFlash, address + off, n, data.Slice(off, n), address + off);
        }
    }

    /// <summary>
    /// The vendor app's "restore factory settings" command. Cable only: over the receiver it might also
    /// clear the pairing, and pairing commands are deliberately not in this program.
    /// </summary>
    public void FactoryReset()
    {
        if (!WritesAllowed)
            throw new InvalidOperationException("Writing is off for this mouse: " + ReadOnlyReason + ".");
        if (Interface.ProductId == 0xF5D5)
            throw new InvalidOperationException("Factory reset only runs over the USB cable. Plug the cable in and press Reconnect.");
        var reply = Transact(Protocol.CmdClearSetting, 0, 0, ReadOnlySpan<byte>.Empty, -1, timeoutMs: 3000, allowBusy: true);
        Trace?.Invoke($"Factory reset answered with status {reply[2]}");
        // Wait until the mouse answers normally again instead of guessing a delay.
        var until = Environment.TickCount64 + 5000;
        while (Environment.TickCount64 < until)
        {
            try
            {
                if (ReadVersion() != null)
                    return;
            }
            catch (TimeoutException) { }
            Thread.Sleep(200);
        }
        throw new TimeoutException("The mouse did not answer after the factory reset. Unplug it, plug it back in and press Reconnect.");
    }

    private byte[] Transact(byte cmd, int address, int length, ReadOnlySpan<byte> data, int replyAddress, int timeoutMs = 600, bool allowBusy = false)
    {
        var packet = Protocol.Build(cmd, address, length, data);
        lock (_io)
        {
            _channel.Flush();
            Trace?.Invoke("> " + Protocol.Hex(packet));
            _channel.Write(packet);
            var deadline = Environment.TickCount64 + timeoutMs;
            while (true)
            {
                long left = deadline - Environment.TickCount64;
                if (left <= 0)
                    throw new TimeoutException($"No reply from the mouse to command 0x{cmd:X2}.");
                var reply = _channel.Read((int)left);
                if (reply == null)
                    continue;
                Trace?.Invoke("< " + Protocol.Hex(reply));
                if (!Protocol.IsReplyTo(reply, cmd, replyAddress))
                    continue; // stray status push or a stale reply
                if (Protocol.Checksum(reply.AsSpan(0, 16)) != reply[16])
                    throw new IOException("Reply from the mouse failed its checksum.");
                if (!allowBusy && cmd != Protocol.CmdEncryption && reply[2] != 0)
                    throw new IOException($"The mouse rejected command 0x{cmd:X2} (status {reply[2]}).");
                return reply;
            }
        }
    }

    public void Dispose() => _channel.Dispose();
}
