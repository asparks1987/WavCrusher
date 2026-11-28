using System.Buffers.Binary;
using System.Diagnostics;

namespace WavCrusher.WavPack.Playback;

public sealed record PcmFormat(int SampleRate, int Channels, int Bits, int ValidBits, bool IsFloat, uint ChannelMask)
{
    public int FrameBytes => Channels * (Bits / 8);
    public string Describe() => FormattableString.Invariant(
        $"{ValidBits}-bit {(IsFloat ? "float" : "PCM")} / {SampleRate / 1000d:0.###} kHz / {Channels} ch");
}

/// <summary>Reads the original PCM from disk or the pinned decoder's stdout. Never writes a WAV.</summary>
public sealed class PcmSource : IDisposable
{
    private const uint HybridOrDsd = 0x80000008;
    private readonly Stream audio;
    private readonly Process? decoder;
    private readonly Task<string>? diagnostics;
    private readonly CancellationTokenRegistration cancellation;
    private long remainingFrames;

    private PcmSource(Stream audio, Process? decoder, long offset, CancellationToken token)
    {
        this.audio = audio;
        this.decoder = decoder;
        diagnostics = decoder?.StandardError.ReadToEndAsync(token);
        cancellation = decoder is null ? default : token.Register(() => Kill(decoder));
        try
        {
            (Format, remainingFrames) = ReadHeader(audio);
            if (decoder is null && offset > 0)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, remainingFrames);

                audio.Seek(offset * Format.FrameBytes, SeekOrigin.Current);
                remainingFrames -= offset;
            }

            TotalFrames = checked(offset + remainingFrames);
        }
        catch (EndOfStreamException ex) when (decoder is not null)
        {
            cancellation.Dispose();
            token.ThrowIfCancellationRequested();
            var detail = diagnostics!.GetAwaiter().GetResult().Trim();
            throw new InvalidDataException(detail.Length == 0
                ? "WavPack ended before returning a complete audio header."
                : $"WavPack could not start playback: {detail}", ex);
        }
        catch
        {
            cancellation.Dispose();
            throw;
        }
    }

    public PcmFormat Format { get; }
    public long TotalFrames { get; }

    public static PcmSource Open(string path, string decoderPath, long offset, long? knownTotal, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        token.ThrowIfCancellationRequested();
        if (Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try { return new PcmSource(file, null, offset, token); }
            catch { file.Dispose(); throw; }
        }

        EnsurePureLosslessWavPack(path);
        var start = new ProcessStartInfo(decoderPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-q", "-w", "--no-threads" })
            start.ArgumentList.Add(argument);

        if (offset > 0)
        {
            if (knownTotal is not long total)
                throw new ArgumentException("The total frame count is required for WavPack seeking.", nameof(knownTotal));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, total);

            start.ArgumentList.Add(FormattableString.Invariant($"--skip={offset}"));
            start.ArgumentList.Add(FormattableString.Invariant($"--until=+{total - offset}"));
        }

        start.ArgumentList.Add(path);
        // WvUnpack spells stdout as a positional output after the input filename.
        start.ArgumentList.Add("-");
        var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start WavPack decoding.");
        try { return new PcmSource(process.StandardOutput.BaseStream, process, offset, token); }
        catch
        {
            Kill(process);
            process.Dispose();
            throw;
        }
    }

    public static void EnsurePureLosslessWavPack(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> header = stackalloc byte[32];
        // A WavPack file can begin with zero-sample metadata blocks.
        do
        {
            file.ReadExactly(header);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            if (!header[..4].SequenceEqual("wvpk"u8) || size < 24)
                throw new InvalidDataException("Expected a modern lossless WavPack file.");

            if (BinaryPrimitives.ReadUInt32LittleEndian(header[20..]) != 0)
                break;
            file.Seek(size - 24, SeekOrigin.Current);
        }
        while (file.Position < 1024 * 1024);

        if (BinaryPrimitives.ReadUInt32LittleEndian(header[20..]) == 0 ||
            (BinaryPrimitives.ReadUInt32LittleEndian(header[24..]) & HybridOrDsd) != 0)
            throw new InvalidDataException("Only pure-lossless PCM WavPack files are supported, not hybrid or DSD.");
    }

    public int ReadFrames(Span<byte> buffer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int frames = (int)Math.Min(remainingFrames, buffer.Length / Format.FrameBytes);
        if (frames == 0)
            return 0;

        audio.ReadExactly(buffer[..(frames * Format.FrameBytes)]);
        remainingFrames -= frames;
        return frames;
    }

    public void Complete(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (remainingFrames != 0)
            throw new InvalidDataException("The audio stream is incomplete.");
        if (decoder is null)
            return;

        audio.CopyTo(Stream.Null); // Drain padding before checking the decoder's final CRC/exit status.
        decoder.WaitForExitAsync(token).GetAwaiter().GetResult();
        if (decoder.ExitCode != 0)
            throw new InvalidDataException($"WavPack reported damaged audio: {diagnostics!.GetAwaiter().GetResult().Trim()}");
    }

    public void Dispose()
    {
        cancellation.Dispose();
        if (decoder is not null)
            Kill(decoder);
        audio.Dispose();
        decoder?.Dispose();
    }

    private static (PcmFormat Format, long Frames) ReadHeader(Stream stream)
    {
        Span<byte> riff = stackalloc byte[12];
        stream.ReadExactly(riff);
        bool rf64 = riff[..4].SequenceEqual("RF64"u8);
        if ((!rf64 && !riff[..4].SequenceEqual("RIFF"u8)) || !riff[8..].SequenceEqual("WAVE"u8))
            throw new InvalidDataException("Expected RIFF or RF64 WAV audio.");

        long largeDataSize = -1;
        PcmFormat? format = null;
        Span<byte> chunk = stackalloc byte[8];
        Span<byte> fields = stackalloc byte[40];
        for (long scanned = 0; scanned < 64 * 1024 * 1024;)
        {
            stream.ReadExactly(chunk);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            long consumed = 0;
            if (rf64 && chunk[..4].SequenceEqual("ds64"u8) && size >= 28)
            {
                stream.ReadExactly(fields[..28]);
                largeDataSize = BinaryPrimitives.ReadInt64LittleEndian(fields[8..]);
                consumed = 28;
            }
            else if (chunk[..4].SequenceEqual("fmt "u8) && size >= 16)
            {
                consumed = Math.Min(size, fields.Length);
                stream.ReadExactly(fields[..(int)consumed]);
                format = ParseFormat(fields[..(int)consumed]);
            }
            else if (chunk[..4].SequenceEqual("data"u8) && format is not null)
            {
                if (rf64 && size == uint.MaxValue)
                    size = largeDataSize;
                if (size <= 0 || size % format.FrameBytes != 0 ||
                    (stream.CanSeek && size > stream.Length - stream.Position))
                    throw new InvalidDataException("WAV audio length is missing or invalid.");
                return (format, size / format.FrameBytes);
            }

            var paddedSize = size + (size & 1);
            scanned += paddedSize + chunk.Length;
            if (scanned >= 64 * 1024 * 1024)
                break;
            Skip(stream, paddedSize - consumed);
        }

        throw new InvalidDataException("Could not find a supported WAV format and data chunk.");
    }

    private static PcmFormat ParseFormat(ReadOnlySpan<byte> fields)
    {
        int tag = BinaryPrimitives.ReadUInt16LittleEndian(fields);
        int channels = BinaryPrimitives.ReadUInt16LittleEndian(fields[2..]);
        int sampleRate = BinaryPrimitives.ReadInt32LittleEndian(fields[4..]);
        int alignment = BinaryPrimitives.ReadUInt16LittleEndian(fields[12..]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(fields[14..]);
        int validBits = bits;
        uint channelMask = channels == 1 ? 4u : 3u;
        if (tag == 0xFFFE && fields.Length >= 40 && BinaryPrimitives.ReadUInt16LittleEndian(fields[16..]) >= 22)
        {
            var subtype = new Guid(fields[24..40]);
            tag = subtype == PcmSubtype ? 1 : subtype == FloatSubtype ? 3 : 0;
            validBits = BinaryPrimitives.ReadUInt16LittleEndian(fields[18..]);
            uint storedMask = BinaryPrimitives.ReadUInt32LittleEndian(fields[20..]);
            channelMask = storedMask == 0 ? channelMask : storedMask;
        }

        if (tag is not (1 or 3) || channels is not (1 or 2) || sampleRate is < 1 or > 48000 ||
            bits is not (8 or 16 or 24 or 32) || (tag == 3 && (bits != 32 || validBits != 32)) ||
            validBits < 1 || validBits > bits || alignment != channels * (bits / 8))
            throw new InvalidDataException("Playback supports mono or stereo PCM through 32-bit at 48 kHz.");

        return new PcmFormat(sampleRate, channels, bits, validBits, tag == 3, channelMask);
    }

    public static Guid PcmSubtype { get; } = new("00000001-0000-0010-8000-00AA00389B71");
    public static Guid FloatSubtype { get; } = new("00000003-0000-0010-8000-00AA00389B71");

    private static void Skip(Stream stream, long bytes)
    {
        if (stream.CanSeek)
        {
            stream.Seek(bytes, SeekOrigin.Current);
            return;
        }

        Span<byte> scrap = stackalloc byte[4096];
        while (bytes > 0)
        {
            int count = (int)Math.Min(bytes, scrap.Length);
            stream.ReadExactly(scrap[..count]);
            bytes -= count;
        }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
