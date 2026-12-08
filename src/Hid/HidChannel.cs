using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace M612Tuner.Hid;

/// <summary>
/// An open read/write handle on one HID collection, with timed overlapped I/O.
/// Writes go through WriteFile (the interrupt OUT pipe), which is the only path the
/// mouse firmware accepts config packets on.
/// </summary>
internal sealed unsafe class HidChannel : IDisposable
{
    private readonly SafeFileHandle _handle;
    private readonly IntPtr _readEvent;
    private readonly IntPtr _writeEvent;
    private readonly int _inLength;
    private readonly int _outLength;

    public string Path { get; }

    private HidChannel(string path, SafeFileHandle handle, int inLength, int outLength)
    {
        Path = path;
        _handle = handle;
        _inLength = inLength;
        _outLength = outLength;
        _readEvent = HidNative.CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
        _writeEvent = HidNative.CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
        if (_readEvent == IntPtr.Zero || _writeEvent == IntPtr.Zero)
            throw HidNative.LastError("Could not create I/O events");
    }

    public static HidChannel Open(HidInterfaceInfo info)
    {
        var h = HidNative.CreateFile(info.Path, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
            HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING,
            HidNative.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (h.IsInvalid)
            throw HidNative.LastError("Could not open the mouse's settings channel");
        HidNative.HidD_SetNumInputBuffers(h, 64);
        return new HidChannel(info.Path, h, info.InputLength, info.OutputLength);
    }

    /// <summary>Drops any input reports already queued (stale replies, status pushes).</summary>
    public void Flush() => HidNative.HidD_FlushQueue(_handle);

    public void Write(ReadOnlySpan<byte> report, int timeoutMs = 1000)
    {
        if (report.Length != _outLength)
            throw new ArgumentException($"Report must be {_outLength} bytes, got {report.Length}.");
        var ov = new NativeOverlapped { EventHandle = _writeEvent };
        HidNative.ResetEvent(_writeEvent);
        fixed (byte* p = report)
        {
            if (!HidNative.WriteFile(_handle, p, report.Length, IntPtr.Zero, &ov))
            {
                int err = Marshal.GetLastWin32Error();
                if (err != HidNative.ERROR_IO_PENDING)
                    throw new System.ComponentModel.Win32Exception(err, "Sending to the mouse failed");
            }
            uint w = HidNative.WaitForSingleObject(_writeEvent, (uint)timeoutMs);
            if (w != HidNative.WAIT_OBJECT_0)
            {
                HidNative.CancelIoEx(_handle, &ov);
                HidNative.GetOverlappedResult(_handle, &ov, out _, true);
                throw new TimeoutException("The mouse did not accept the packet in time.");
            }
            if (!HidNative.GetOverlappedResult(_handle, &ov, out _, false))
                throw HidNative.LastError("Sending to the mouse failed");
        }
    }

    /// <summary>Reads one input report, or returns null when nothing arrives in time.</summary>
    public byte[]? Read(int timeoutMs)
    {
        var buffer = new byte[_inLength];
        var ov = new NativeOverlapped { EventHandle = _readEvent };
        HidNative.ResetEvent(_readEvent);
        fixed (byte* p = buffer)
        {
            if (!HidNative.ReadFile(_handle, p, buffer.Length, IntPtr.Zero, &ov))
            {
                int err = Marshal.GetLastWin32Error();
                if (err != HidNative.ERROR_IO_PENDING)
                    throw new System.ComponentModel.Win32Exception(err, "Reading from the mouse failed");
            }
            uint w = HidNative.WaitForSingleObject(_readEvent, (uint)Math.Max(1, timeoutMs));
            if (w != HidNative.WAIT_OBJECT_0)
            {
                HidNative.CancelIoEx(_handle, &ov);
                HidNative.GetOverlappedResult(_handle, &ov, out _, true);
                return null;
            }
            if (!HidNative.GetOverlappedResult(_handle, &ov, out int n, false))
                throw HidNative.LastError("Reading from the mouse failed");
            return n == buffer.Length ? buffer : buffer[..n];
        }
    }

    public void Dispose()
    {
        _handle.Dispose();
        HidNative.CloseHandle(_readEvent);
        HidNative.CloseHandle(_writeEvent);
    }
}
