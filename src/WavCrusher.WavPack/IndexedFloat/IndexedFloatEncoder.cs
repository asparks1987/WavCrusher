using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace WavCrusher.WavPack.IndexedFloat;

/// <summary>Writes verified experimental WFB2 archives for stereo float32 WAVs.</summary>
public sealed class IndexedFloatEncoder
{
    internal const int FramesPerTile = IndexedFloatTileDecoder.Frames;
    internal const int PcmBytesPerTile = IndexedFloatTileDecoder.PcmBytes;
    private const int LaneWords = IndexedFloatTileDecoder.LaneWords;
    private const int GroupTiles = 64;
    private const int WrapperLimit = 16 * 1024 * 1024;
    private readonly string encoderPath;
    private readonly string decoderPath;

    public IndexedFloatEncoder(string encoderPath, string decoderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encoderPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(decoderPath);
        this.encoderPath = Path.GetFullPath(encoderPath);
        this.decoderPath = Path.GetFullPath(decoderPath);
    }

    public sealed record Result(string SourcePath, string ArchivePath, long OriginalBytes, long ArchiveBytes,
        string OriginalSha256, string ArchiveSha256);

    /// <summary>Publishes a smaller archive only after byte-exact verification. Does not remove the source.</summary>
    public Task<Result> EncodeAsync(string sourcePath, string archivePath, IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        return Task.Run(() => Encode(sourcePath, archivePath, progress, cancellationToken), cancellationToken);
    }

    private Result Encode(string sourcePath, string archivePath, IProgress<string>? progress, CancellationToken token)
    {
        sourcePath = Path.GetFullPath(sourcePath);
        archivePath = Path.GetFullPath(archivePath);
        if (!Path.GetExtension(sourcePath).Equals(".wav", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(archivePath).Equals(".wfblab", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Indexed float preview requires a .wav source and a .wfblab output.");
        if (Path.Exists(archivePath)) throw new IOException("The preview archive destination already exists.");
        string directory = Path.GetDirectoryName(archivePath) ?? throw new IOException("Missing output folder.");
        CheckOutputDirectory(directory);
        token.ThrowIfCancellationRequested();

        using var input = File.OpenRead(sourcePath);
        Wave wave = ReadWave(input);
        string scratch = Path.Combine(directory, $".wavcrusher-float-{Guid.NewGuid():N}");
        if (Path.Exists(scratch)) throw new IOException("Cannot acquire a private staging folder.");
        Directory.CreateDirectory(scratch);
        string anchorPath = Path.Combine(scratch, "anchors.wv"), errorPath = Path.Combine(scratch, "corrections.wv");
        string payloadPath = Path.Combine(scratch, "groups.bin"), candidate = Path.Combine(scratch, "candidate.wfblab");
        try
        {
            progress?.Report("Hashing the source WAV");
            input.Position = 0;
            byte[] sourceHash = Hash(input, token);
            progress?.Report("Analyzing float ranks and predictors");
            int gain = IndexedFloatEncodingModel.FindGain(input, wave.DataStart, wave.Frames, token);
            short[] bank = IndexedFloatEncodingModel.Fit(input, wave.DataStart, wave.Frames, token);

            int tileCount = (int)((wave.Frames + FramesPerTile - 1) / FramesPerTile);
            var assignments = new byte[tileCount];
            var groups = WriteGroups(input, wave, gain, bank, assignments, anchorPath, errorPath, payloadPath, progress, token);
            byte[] predictors = IndexedFloatEncodingModel.Pack(bank, assignments);
            Assemble(candidate, payloadPath, wave, gain, predictors, groups, token);
            long size = new FileInfo(candidate).Length;
            if (size >= input.Length) throw new InvalidDataException("Indexed float preview did not shrink this WAV.");

            progress?.Report("Reconstructing and verifying the complete WAV");
            Verify(candidate, input.Length, sourceHash, token);
            byte[] packedHash;
            using (var built = File.OpenRead(candidate)) packedHash = Hash(built, token);
            token.ThrowIfCancellationRequested();
            CheckOutputDirectory(directory);
            File.Move(candidate, archivePath, overwrite: false);
            return new Result(sourcePath, archivePath, input.Length, size,
                Convert.ToHexString(sourceHash), Convert.ToHexString(packedHash));
        }
        finally
        {
            foreach (string file in new[] { anchorPath, errorPath, payloadPath, candidate })
            {
                try { File.Delete(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            try { Directory.Delete(scratch); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private Group[] WriteGroups(FileStream input, Wave wave, int gain, short[] bank, byte[] assignments,
        string anchorPath, string errorPath, string payloadPath, IProgress<string>? progress, CancellationToken token)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount), CancellationToken = token };
        var pcm = new byte[GroupTiles * PcmBytesPerTile];
        var anchors = new int[GroupTiles * LaneWords];
        var errors = new int[GroupTiles * LaneWords];
        var residual = new int[GroupTiles * LaneWords];
        var packets = new IndexedFloatTileEncoder.Packet[GroupTiles];
        var groups = new Group[(assignments.Length + GroupTiles - 1) / GroupTiles];
        input.Position = wave.DataStart;
        long remaining = wave.Frames * 8;
        using var payload = new FileStream(payloadPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var records = new BinaryWriter(payload, Encoding.UTF8, leaveOpen: true);
        for (int g = 0; g < groups.Length; g++)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(FormattableString.Invariant($"Encoding indexed group {g + 1}/{groups.Length}"));
            int first = g * GroupTiles, n = Math.Min(GroupTiles, assignments.Length - first);
            int read = (int)Math.Min(remaining, n * PcmBytesPerTile);
            input.ReadExactly(pcm.AsSpan(0, read));
            pcm.AsSpan(read, n * PcmBytesPerTile - read).Clear();
            remaining -= read;
            Parallel.For(0, n, options, i =>
            {
                int at = i * LaneWords;
                var a = anchors.AsSpan(at, LaneWords);
                var r = residual.AsSpan(at, LaneWords);
                packets[i] = IndexedFloatTileEncoder.Encode(pcm.AsSpan(i * PcmBytesPerTile, PcmBytesPerTile), gain, a, r);
                int selected = IndexedFloatEncodingModel.Choose(a, r, bank);
                assignments[first + i] = (byte)selected;
                IndexedFloatTileEncoder.PredictCorrections(a, r,
                    bank.AsSpan(selected * IndexedFloatTileDecoder.Coefficients, IndexedFloatTileDecoder.Coefficients),
                    errors.AsSpan(at, LaneWords));
            });
            Parallel.Invoke(options,
                () => IndexedFloatLaneEncoder.Encode(encoderPath, anchorPath, anchors.AsSpan(0, n * LaneWords), wave.Rate, token),
                () => IndexedFloatLaneEncoder.Encode(encoderPath, errorPath, errors.AsSpan(0, n * LaneWords), wave.Rate, token));

            long anchorBytes = CopyGroupLane(anchorPath, payload, token);
            long errorBytes = CopyGroupLane(errorPath, payload, token);
            long start = payload.Position;
            for (int i = 0; i < n; i++)
            {
                var p = packets[i];
                records.Write(p.Peak);
                records.Write(p.Mode);
                records.Write(p.Ranks.Length);
                records.Write(p.Ranks);
            }
            groups[g] = new Group(anchorBytes, errorBytes, payload.Position - start);
        }
        return groups;
    }

    private static long CopyGroupLane(string path, Stream payload, CancellationToken token)
    {
        long bytes;
        using (var lane = File.OpenRead(path))
        {
            bytes = lane.Length;
            Copy(lane, payload, token);
        }
        File.Delete(path);
        return bytes;
    }

    private static void Assemble(string path, string payloadPath, Wave wave, int gain, byte[] bank, Group[] groups, CancellationToken token)
    {
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var header = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        header.Write(0x32424657u);
        header.Write(wave.Rate);
        header.Write(wave.Frames);
        header.Write(gain);
        header.Write((byte)IndexedFloatEncodingModel.ModelCount);
        header.Write((byte)IndexedFloatEncodingModel.Shift);
        header.Write(GroupTiles);
        header.Write(wave.Prefix.Length);
        header.Write(wave.Suffix.Length);
        header.Write(bank.Length);
        header.Write(groups.Length);
        foreach (var g in groups)
        {
            header.Write(g.Anchors);
            header.Write(g.Errors);
            header.Write(g.Ranks);
            header.Write((byte)1);
            header.Write((byte)1);
        }
        header.Write(wave.Prefix);
        header.Write(wave.Suffix);
        header.Write(bank);
        using var payload = File.OpenRead(payloadPath);
        Copy(payload, output, token);
    }

    private void Verify(string candidate, long originalLength, byte[] sourceHash, CancellationToken token)
    {
        using var reader = IndexedFloatReader.Open(candidate, decoderPath, cancellationToken: token);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(reader.WavePrefix.Span);
        long restored = reader.WavePrefix.Length + reader.WaveSuffix.Length;
        var pcm = new byte[PcmBytesPerTile];
        for (int n; (n = reader.ReadFrames(pcm)) != 0;)
        {
            hash.AppendData(pcm.AsSpan(0, n * 8));
            restored += n * 8;
        }
        reader.Complete();
        hash.AppendData(reader.WaveSuffix.Span);
        if (restored != originalLength || !sourceHash.AsSpan().SequenceEqual(hash.GetHashAndReset()))
            throw new InvalidDataException("The preview archive did not restore the original WAV byte for byte.");
    }

    private static byte[] Hash(Stream stream, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[131072];
        for (int n; (n = stream.Read(buffer)) != 0;)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer.AsSpan(0, n));
        }
        return hash.GetHashAndReset();
    }

    private static void Copy(Stream input, Stream output, CancellationToken token)
    {
        var buffer = new byte[131072];
        for (int n; (n = input.Read(buffer)) != 0;)
        {
            token.ThrowIfCancellationRequested();
            output.Write(buffer, 0, n);
        }
    }

    private static void CheckOutputDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        if (!directory.Exists) throw new DirectoryNotFoundException("Choose an existing output folder.");
        for (DirectoryInfo? part = directory; part is not null; part = part.Parent)
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Preview output must not use a linked directory.");
    }

    private static Wave ReadWave(FileStream input)
    {
        if (input.Length < 44) throw new InvalidDataException("Incomplete WAV.");
        Span<byte> header = stackalloc byte[12];
        input.ReadExactly(header);
        long riffEnd = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) + 8L;
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8) || riffEnd > input.Length)
            throw new InvalidDataException("Indexed float preview supports RIFF WAV only.");
        int rate = 0;
        Span<byte> chunk = stackalloc byte[8];
        Span<byte> format = stackalloc byte[40];
        while (input.Position + chunk.Length <= riffEnd && input.Position < WrapperLimit)
        {
            input.ReadExactly(chunk);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            long start = input.Position;
            if (length > riffEnd - start) throw new InvalidDataException("Truncated WAV chunk.");
            if (chunk[..4].SequenceEqual("fmt "u8) && length >= 16)
            {
                input.ReadExactly(format[..(int)Math.Min(length, 40)]);
                int tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
                bool floating = tag == 3 || (tag == 65534 && length >= 40 &&
                    BinaryPrimitives.ReadInt16LittleEndian(format[18..]) == 32 &&
                    new Guid(format[24..]) == new Guid("00000003-0000-0010-8000-00AA00389B71"));
                rate = BinaryPrimitives.ReadInt32LittleEndian(format[4..]);
                if (!floating || BinaryPrimitives.ReadInt16LittleEndian(format[2..]) != 2 ||
                    BinaryPrimitives.ReadInt16LittleEndian(format[12..]) != 8 ||
                    BinaryPrimitives.ReadInt16LittleEndian(format[14..]) != 32 || rate is not (44100 or 48000))
                    throw new InvalidDataException("Expected stereo 32-bit float PCM at 44.1 or 48 kHz.");
            }
            else if (chunk[..4].SequenceEqual("data"u8) && rate != 0)
            {
                long suffixLength = input.Length - start - length;
                if (length == 0 || length % 8 != 0 || length / 8 > 25000000 || start > WrapperLimit || suffixLength > WrapperLimit)
                    throw new InvalidDataException("WAV exceeds the indexed preview bounds.");
                var prefix = new byte[(int)start];
                var suffix = new byte[(int)suffixLength];
                input.Position = 0;
                input.ReadExactly(prefix);
                input.Position = start + length;
                input.ReadExactly(suffix);
                return new Wave(rate, length / 8, start, prefix, suffix);
            }
            input.Position = start + length + (length & 1);
        }
        throw new InvalidDataException("Missing supported float PCM data.");
    }

    private sealed record Wave(int Rate, long Frames, long DataStart, byte[] Prefix, byte[] Suffix);
    private readonly record struct Group(long Anchors, long Errors, long Ranks);
}
