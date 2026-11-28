using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WavCrusher.WavPack.IndexedFloat;

/// <summary>Reads experimental WFB2 stereo float archives without extracting files.</summary>
public sealed class IndexedFloatReader : IDisposable
{
    private const uint Magic = 0x32424657;
    private const int TileFrames = IndexedFloatTileDecoder.Frames;
    private const int FrameBytes = 8;
    private const int MaxRankBytes = IndexedFloatTileDecoder.PcmBytes + 1024;
    private const int CoefficientCount = IndexedFloatTileDecoder.Coefficients;
    private const int MaxWrapperBytes = 16 * 1024 * 1024;

    private readonly FileStream file;
    private readonly string decoderPath;
    private readonly CancellationTokenSource stop;
    private readonly Layout layout;
    private readonly byte[] pcm = new byte[IndexedFloatTileDecoder.PcmBytes];
    private GroupReader? current;
    private Task<GroupReader>? upcoming;
    private int groupIndex;
    private long tileEndFrame;
    private bool disposed;

    private IndexedFloatReader(FileStream file, string decoderPath, Layout layout,
        long startFrame, CancellationToken cancellationToken)
    {
        this.file = file;
        this.decoderPath = decoderPath;
        this.layout = layout;
        stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        PositionFrames = startFrame;
        tileEndFrame = startFrame;
        groupIndex = (int)(startFrame / TileFrames / layout.GroupTiles);
    }

    public int SampleRate => layout.Rate;
    public long TotalFrames => layout.Frames;
    public long PositionFrames { get; private set; }
    public ReadOnlyMemory<byte> WavePrefix => layout.Prefix;
    public ReadOnlyMemory<byte> WaveSuffix => layout.Suffix;

    /// <summary>Opens a read-only preview positioned at an exact stereo frame.</summary>
    public static IndexedFloatReader Open(string path, string decoderPath, long startFrame = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(decoderPath);
        ArgumentOutOfRangeException.ThrowIfNegative(startFrame);
        cancellationToken.ThrowIfCancellationRequested();
        var executable = Path.GetFullPath(decoderPath);
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            FileOptions.Asynchronous | FileOptions.RandomAccess);
        try
        {
            var layout = ReadLayout(file);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startFrame, layout.Frames);
            return new IndexedFloatReader(file, executable, layout, startFrame, cancellationToken);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Writes complete interleaved little-endian float32 stereo frames and returns the frame count.</summary>
    public int ReadFrames(Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        stop.Token.ThrowIfCancellationRequested();
        int total = 0;
        int capacity = destination.Length / FrameBytes;
        while (total < capacity && PositionFrames < TotalFrames)
        {
            if (PositionFrames == tileEndFrame)
            {
                EnsureGroup();
                int targetTile = (int)(PositionFrames / TileFrames);
                while (current!.NextTile < targetTile)
                    current.Advance(Span<byte>.Empty);
                current.Advance(pcm);
                tileEndFrame = Math.Min(TotalFrames, ((long)targetTile + 1) * TileFrames);
            }
            int n = (int)Math.Min(capacity - total, tileEndFrame - PositionFrames);
            int sourceOffset = (int)(PositionFrames % TileFrames) * FrameBytes;
            pcm.AsSpan(sourceOffset, n * FrameBytes).CopyTo(destination[(total * FrameBytes)..]);
            PositionFrames += n;
            total += n;
        }
        return total;
    }

    /// <summary>Confirms the remaining archive was consumed and the native lanes ended cleanly.</summary>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        stop.Token.ThrowIfCancellationRequested();
        if (PositionFrames != TotalFrames || current is null || groupIndex != layout.Groups.Length - 1)
            throw new InvalidDataException("The indexed stream was not consumed.");
        current.Complete();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stop.Cancel();
        try
        {
            current?.Dispose();
            if (upcoming is not null)
            {
                try { upcoming.GetAwaiter().GetResult().Dispose(); }
                catch (Exception ex) when (ex is OperationCanceledException or InvalidDataException or
                    IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        finally
        {
            file.Dispose();
            stop.Dispose();
        }
    }

    private void EnsureGroup()
    {
        if (current is null)
        {
            current = new GroupReader(this, groupIndex);
            Prefetch();
            return;
        }
        if (!current.Exhausted) return;
        current.Complete();
        current.Dispose();
        current = null;
        var next = upcoming ?? throw new InvalidDataException("Missing next group.");
        upcoming = null;
        current = next.GetAwaiter().GetResult();
        groupIndex++;
        Prefetch();
    }

    private void Prefetch()
    {
        int next = groupIndex + 1;
        if (next < layout.Groups.Length)
            upcoming = Task.Run(() => new GroupReader(this, next), stop.Token);
    }

    private static Layout ReadLayout(FileStream file)
    {
        using var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Unsupported experimental float format.");
        int rate = reader.ReadInt32();
        long frames = reader.ReadInt64();
        int gain = reader.ReadInt32(), models = reader.ReadByte(), shift = reader.ReadByte();
        int groupTiles = reader.ReadInt32();
        int prefixLength = reader.ReadInt32(), suffixLength = reader.ReadInt32(), bankLength = reader.ReadInt32();
        int groupCount = reader.ReadInt32();
        if (rate is not (44100 or 48000) || frames is <= 0 or > 25000000 ||
            (gain != 0 && (gain <= 8388608 || gain >= 16777216)) ||
            models is not (8 or 16) || shift is not (5 or 6) || groupTiles is not (64 or 256) ||
            prefixLength is < 44 or > MaxWrapperBytes || suffixLength is < 0 or > MaxWrapperBytes ||
            bankLength is < 5 or > 65536)
        {
            throw new InvalidDataException("Invalid experimental float header.");
        }
        int tiles = (int)((frames + TileFrames - 1) / TileFrames);
        if (groupCount != (tiles + groupTiles - 1) / groupTiles)
            throw new InvalidDataException("Inconsistent indexed group count.");

        long start = reader.BaseStream.Position + groupCount * 26L + prefixLength + suffixLength + bankLength;
        if (start > file.Length) throw new InvalidDataException("Truncated group directory.");
        var groups = new Group[groupCount];
        for (int i = 0; i < groups.Length; i++)
        {
            int count = Math.Min(groupTiles, tiles - i * groupTiles);
            long a = reader.ReadInt64(), e = reader.ReadInt64(), ranks = reader.ReadInt64();
            long laneLimit = count * (TileFrames / 2L) * 6 + 1048576;
            if (reader.ReadByte() != 1 || reader.ReadByte() != 1 ||
                a is < 32 || a > laneLimit || e is < 32 || e > laneLimit ||
                ranks < count * 7L || ranks > count * (MaxRankBytes + 6L))
            {
                throw new InvalidDataException("Invalid indexed lane lengths or format.");
            }
            groups[i] = new Group(i * groupTiles, count, start, a, e, ranks);
            start = checked(start + a + e + ranks);
            if (start > file.Length) throw new InvalidDataException("Indexed lane outside archive.");
        }
        if (start != file.Length) throw new InvalidDataException("Trailing or missing archive bytes.");

        byte[] prefix = ReadExact(reader, prefixLength), suffix = ReadExact(reader, suffixLength);
        ValidateWrapper(prefix, suffix.Length, rate, frames);
        short[] weights = ReadBank(ReadExact(reader, bankLength), models, shift, tiles);
        return new Layout(rate, frames, gain, groupTiles, groups, weights, prefix, suffix);
    }

    private static void ValidateWrapper(ReadOnlySpan<byte> prefix, int suffixLength, int rate, long frames)
    {
        if (!prefix[..4].SequenceEqual("RIFF"u8) || !prefix[8..12].SequenceEqual("WAVE"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(prefix[4..]) + 8L > prefix.Length + frames * FrameBytes + suffixLength)
            throw new InvalidDataException("Invalid preserved WAV wrapper.");
        bool format = false;
        for (int at = 12; at <= prefix.Length - 8;)
        {
            var kind = prefix.Slice(at, 4);
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(prefix[(at + 4)..]);
            at += 8;
            if (kind.SequenceEqual("data"u8) && at == prefix.Length && format && count == frames * FrameBytes)
                return;
            if (count > prefix.Length - at) break;
            if (kind.SequenceEqual("fmt "u8) && count >= 16)
            {
                var info = prefix.Slice(at, (int)count);
                int tag = BinaryPrimitives.ReadUInt16LittleEndian(info);
                bool isFloat = tag == 3 || (tag == 65534 && count >= 40 &&
                    BinaryPrimitives.ReadUInt16LittleEndian(info[18..]) == 32 &&
                    new Guid(info[24..40]) == new Guid("00000003-0000-0010-8000-00AA00389B71"));
                format = isFloat && BinaryPrimitives.ReadUInt16LittleEndian(info[2..]) == 2 &&
                    BinaryPrimitives.ReadInt32LittleEndian(info[4..]) == rate &&
                    BinaryPrimitives.ReadUInt16LittleEndian(info[12..]) == FrameBytes &&
                    BinaryPrimitives.ReadUInt16LittleEndian(info[14..]) == 32;
            }
            at += (int)count + ((int)count & 1);
        }
        throw new InvalidDataException("Preserved WAV does not match the indexed audio format.");
    }

    private static short[] ReadBank(byte[] packet, int models, int shift, int tiles)
    {
        int length = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(1));
        if (length < 0 || length > models * 49 * 3 + tiles)
            throw new InvalidDataException("Invalid predictor payload length.");
        var raw = new byte[length];
        if (packet[0] == 1)
        {
            if (!BrotliDecoder.TryDecompress(packet.AsSpan(5), raw, out int n) || n != raw.Length)
                throw new InvalidDataException("Predictor table could not be decompressed.");
        }
        else if (packet[0] == 0 && packet.Length == length + 5)
            packet.AsSpan(5).CopyTo(raw);
        else
            throw new InvalidDataException("Invalid predictor packet storage.");

        using var reader = new BinaryReader(new MemoryStream(raw, writable: false));
        var bank = new short[models * CoefficientCount];
        for (int i = 0; i < bank.Length; i++)
        {
            if (i % CoefficientCount == 12) continue;
            int n = reader.Read7BitEncodedInt();
            if (n is < 0 or > 2047) throw new InvalidDataException("Invalid predictor coefficient.");
            int decoded = ((n >> 1) ^ -(n & 1)) << shift;
            if (decoded is < short.MinValue or > short.MaxValue)
                throw new InvalidDataException("Predictor coefficient out of range.");
            bank[i] = (short)decoded;
        }
        var assignments = new short[tiles * CoefficientCount];
        for (int i = 0; i < tiles; i++)
        {
            int slot = reader.ReadByte();
            if (slot >= models) throw new InvalidDataException("Invalid block predictor assignment.");
            bank.AsSpan(slot * CoefficientCount, CoefficientCount).CopyTo(assignments.AsSpan(i * CoefficientCount));
        }
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Unused predictor payload bytes.");
        return assignments;
    }

    private static byte[] ReadExact(BinaryReader source, int count)
    {
        byte[] bytes = source.ReadBytes(count);
        if (bytes.Length != count) throw new EndOfStreamException("Incomplete experimental archive.");
        return bytes;
    }

    internal static void ReadAt(SafeFileHandle file, Span<byte> data, long offset)
    {
        while (!data.IsEmpty)
        {
            int count = RandomAccess.Read(file, data, offset);
            if (count == 0) throw new EndOfStreamException("Truncated indexed group.");
            data = data[count..];
            offset += count;
        }
    }

    private readonly record struct Group(int FirstTile, int Tiles, long Start, long AnchorBytes, long ErrorBytes, long RankBytes);

    private sealed record Layout(int Rate, long Frames, int Gain, int GroupTiles, Group[] Groups,
        short[] Weights, byte[] Prefix, byte[] Suffix);

    private sealed class GroupReader : IDisposable
    {
        private readonly IndexedFloatReader owner;
        private readonly IndexedFloatLane anchors;
        private readonly IndexedFloatLane errors;
        private readonly int lastTile;
        private readonly long rankEnd;
        private readonly byte[] rank = new byte[MaxRankBytes];
        private readonly int[] anchorWords = new int[IndexedFloatTileDecoder.LaneWords];
        private readonly int[] errorWords = new int[IndexedFloatTileDecoder.LaneWords];
        private long rankPosition;
        private bool complete;

        public GroupReader(IndexedFloatReader owner, int index)
        {
            this.owner = owner;
            Group entry = owner.layout.Groups[index];
            NextTile = entry.FirstTile;
            lastTile = NextTile + entry.Tiles;
            rankPosition = entry.Start + entry.AnchorBytes + entry.ErrorBytes;
            rankEnd = rankPosition + entry.RankBytes;
            int laneFrames = entry.Tiles * (TileFrames / 2);
            var handle = owner.file.SafeFileHandle;
            var token = owner.stop.Token;
            anchors = new IndexedFloatLane(handle, owner.decoderPath, entry.Start,
                entry.AnchorBytes, laneFrames, owner.SampleRate, token);
            try
            {
                errors = new IndexedFloatLane(handle, owner.decoderPath, entry.Start + entry.AnchorBytes,
                    entry.ErrorBytes, laneFrames, owner.SampleRate, token);
            }
            catch
            {
                anchors.Dispose();
                throw;
            }
        }

        public int NextTile { get; private set; }
        public bool Exhausted => NextTile == lastTile;

        public void Advance(Span<byte> output)
        {
            if (Exhausted) throw new EndOfStreamException("Indexed group already consumed.");
            owner.stop.Token.ThrowIfCancellationRequested();
            Span<byte> header = stackalloc byte[6];
            if (rankEnd - rankPosition < header.Length)
                throw new InvalidDataException("Truncated rank header.");
            var file = owner.file.SafeFileHandle;
            ReadAt(file, header, rankPosition);
            int peak = header[0], mode = header[1], length = BinaryPrimitives.ReadInt32LittleEndian(header[2..]);
            rankPosition += header.Length;
            if (peak is < 1 or > 254 || mode is not (0 or 4 or 5 or 6) ||
                (mode == 4 && owner.layout.Gain == 0) || length is < 1 or > MaxRankBytes || length > rankEnd - rankPosition)
                throw new InvalidDataException("Invalid indexed rank tile.");

            if (output.IsEmpty)
            {
                anchors.ReadTile(Span<int>.Empty);
                errors.ReadTile(Span<int>.Empty);
            }
            else
            {
                ReadAt(file, rank.AsSpan(0, length), rankPosition);
                anchors.ReadTile(anchorWords);
                errors.ReadTile(errorWords);
                IndexedFloatTileDecoder.Decode(anchorWords, errorWords,
                    owner.layout.Weights.AsSpan(NextTile * CoefficientCount, CoefficientCount),
                    peak, mode, owner.layout.Gain, rank.AsSpan(0, length), output);
            }
            rankPosition += length;
            NextTile++;
        }

        public void Complete()
        {
            if (complete) return;
            if (!Exhausted || rankPosition != rankEnd)
                throw new InvalidDataException("Unused indexed group data.");
            anchors.Complete();
            errors.Complete();
            complete = true;
        }

        public void Dispose()
        {
            try { anchors.Dispose(); }
            finally { errors.Dispose(); }
        }
    }
}
