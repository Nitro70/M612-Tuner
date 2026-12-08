using M612Tuner.Device;

namespace M612Tuner.Model;

/// <summary>
/// Settings backups on disk: "M612TUNR", format version, CID, MID, the 6912 data bytes, then one
/// byte per address saying whether it was read from the mouse.
/// </summary>
internal static class BackupStore
{
    private static readonly byte[] Magic = "M612TUNR"u8.ToArray();
    private const byte FormatVersion = 2; // 2 adds a SHA-256 of everything before it; 1 is still read
    public const string Extension = ".m612bak";

    public static string Folder
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "M612Tuner", "backups");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static void Save(string path, FlashImage image, DeviceIdentity id)
    {
        using var ms = new MemoryStream();
        ms.Write(Magic);
        ms.WriteByte(FormatVersion);
        ms.WriteByte(id.Cid);
        ms.WriteByte(id.Mid);
        ms.Write(image.Data);
        foreach (bool k in image.Known)
            ms.WriteByte(k ? (byte)1 : (byte)0);
        ms.Write(System.Security.Cryptography.SHA256.HashData(ms.ToArray()));
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, ms.ToArray());
        File.Move(tmp, path, overwrite: true);
    }

    public static FlashImage Load(string path, DeviceIdentity id)
    {
        var bytes = File.ReadAllBytes(path);
        int body = Magic.Length + 3 + FlashLayout.Size * 2;
        if (bytes.Length < body || !bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("This is not an M612 Tuner backup file.");
        byte version = bytes[Magic.Length];
        if (version == 1 && bytes.Length != body || version == 2 && bytes.Length != body + 32)
            throw new InvalidDataException("This backup file is cut short or damaged.");
        if (version > FormatVersion)
            throw new InvalidDataException("This backup was made by a newer version of M612 Tuner.");
        if (version == 2 && !System.Security.Cryptography.SHA256.HashData(bytes.AsSpan(0, body)).AsSpan().SequenceEqual(bytes.AsSpan(body)))
            throw new InvalidDataException("This backup file is damaged (its checksum does not match).");
        if (bytes[Magic.Length + 1] != id.Cid || bytes[Magic.Length + 2] != id.Mid)
            throw new InvalidDataException("This backup belongs to a different mouse model.");
        var image = new FlashImage();
        int dataAt = Magic.Length + 3;
        for (int i = 0; i < FlashLayout.Size; i++)
        {
            if (bytes[dataAt + FlashLayout.Size + i] != 0)
                image.Load(i, bytes.AsSpan(dataAt + i, 1));
        }
        return image;
    }

    /// <summary>The first full backup taken of this mouse, if any.</summary>
    public static string? FindOriginal() =>
        Directory.GetFiles(Folder, "original-*" + Extension).OrderBy(f => f).FirstOrDefault();

    public static string NewPath(string prefix)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string path = Path.Combine(Folder, $"{prefix}-{stamp}{Extension}");
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(Folder, $"{prefix}-{stamp}-{i}{Extension}");
        return path;
    }

    /// <summary>Keeps only the newest <paramref name="keep"/> automatic backups with this prefix.</summary>
    public static void Prune(string prefix, int keep)
    {
        foreach (var old in Directory.GetFiles(Folder, prefix + "-*" + Extension).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).Skip(keep))
        {
            try { File.Delete(old); } catch { }
        }
    }
}
