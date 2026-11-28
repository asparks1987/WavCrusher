using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace WavCrusher.WinForms.Playback;

internal sealed record TrackEvidence(long OriginalBytes, long CompressedBytes, string OriginalSha256, string ArchiveSha256);

internal sealed record LibraryTrack(string Path, string Title, string Artist, string Album, TrackEvidence? Evidence)
{
    public static LibraryTrack Import(string path)
    {
        var tags = System.IO.Path.GetExtension(path).Equals(".wv", StringComparison.OrdinalIgnoreCase)
            ? ReadWavPackTags(path)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        return new LibraryTrack(path, tags.GetValueOrDefault("Title", System.IO.Path.GetFileNameWithoutExtension(path)),
            tags.GetValueOrDefault("Artist", ""), tags.GetValueOrDefault("Album", ""), null);
    }

    private static Dictionary<string, string> ReadWavPackTags(string path)
    {
        var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Span<byte> footer = stackalloc byte[32];
        if (file.Length < footer.Length)
            return tags;

        file.Seek(-footer.Length, SeekOrigin.End);
        file.ReadExactly(footer);
        if (!footer[..8].SequenceEqual("APETAGEX"u8) && file.Length >= 128 + footer.Length)
        {
            file.Seek(-128, SeekOrigin.End);
            file.ReadExactly(footer);
            if (!footer[..3].SequenceEqual("TAG"u8))
                return tags;
            file.Seek(-128 - footer.Length, SeekOrigin.End);
            file.ReadExactly(footer);
        }
        if (!footer[..8].SequenceEqual("APETAGEX"u8))
            return tags;

        int size = BinaryPrimitives.ReadInt32LittleEndian(footer[12..]);
        int items = BinaryPrimitives.ReadInt32LittleEndian(footer[16..]);
        if (size < footer.Length || size > 1024 * 1024 || items is < 1 or > 2048 || size > file.Position)
            return tags;

        file.Seek(-size, SeekOrigin.Current);
        var payload = new byte[size - footer.Length];
        file.ReadExactly(payload);
        int offset = 0;
        for (int item = 0; item < items && offset <= payload.Length - 9; item++)
        {
            int bytes = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset));
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(offset + 4));
            offset += 8;
            int separator = Array.IndexOf(payload, (byte)0, offset);
            if (separator < offset || separator - offset > 255 || bytes < 0 || bytes > payload.Length - separator - 1)
                break;
            string key = Encoding.ASCII.GetString(payload, offset, separator - offset);
            offset = separator + 1;
            if ((flags & 6) == 0 && bytes <= 4096 &&
                (key.Equals("Title", StringComparison.OrdinalIgnoreCase) ||
                 key.Equals("Artist", StringComparison.OrdinalIgnoreCase) ||
                 key.Equals("Album", StringComparison.OrdinalIgnoreCase)))
            {
                string value = Encoding.UTF8.GetString(payload, offset, bytes).Split('\0', 2)[0].Trim();
                if (value.Length > 0)
                    tags[key] = value;
            }
            offset += bytes;
        }
        return tags;
    }
}

internal sealed record SavedPlaylist(string Name, string[] Tracks);

internal sealed class MusicLibrary
{
    private static readonly string LibraryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WavCrusher", "library-v1.json");

    public List<LibraryTrack> Tracks { get; init; } = [];
    public List<SavedPlaylist> Playlists { get; init; } = [];
    public List<string> IgnoredInboxPaths { get; init; } = [];

    public static MusicLibrary Load()
    {
        if (!File.Exists(LibraryPath))
            return new MusicLibrary();

        using var file = File.OpenRead(LibraryPath);
        return JsonSerializer.Deserialize<MusicLibrary>(file) ?? throw new InvalidDataException("The library is empty or invalid.");
    }

    public void Save()
    {
        var root = Path.GetDirectoryName(LibraryPath)!;
        Directory.CreateDirectory(root);
        var temporary = Path.Combine(root, $"library-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(file, this);
            File.Move(temporary, LibraryPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
