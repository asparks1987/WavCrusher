using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace WavCrusher.WavPack.IndexedFloat;

internal sealed class IndexedFloatLane : IDisposable
{
    private const int BufferBytes = 65536;
    private const uint HybridOrDsd = 0x80000008;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly Process child;
    private readonly CancellationTokenSource stop;
    private readonly CancellationTokenRegistration cancellation;
    private readonly Task<string> errors;
    private readonly Task feed;
    private readonly Stream decoded;
    private readonly byte[] tile = new byte[IndexedFloatTileDecoder.LaneWords * 3];
    private readonly int laneFrames, sampleRate;
    private bool primed, disposed;

    public IndexedFloatLane(SafeFileHandle archive, string decoderPath, long offset, long count,
        int frames, int rate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Span<byte> wavepack = stackalloc byte[32];
        IndexedFloatReader.ReadAt(archive, wavepack, offset);
        if (!wavepack[..4].SequenceEqual("wvpk"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(wavepack[4..]) + 8L > count ||
            (BinaryPrimitives.ReadUInt32LittleEndian(wavepack[24..]) & HybridOrDsd) != 0)
            throw new InvalidDataException("Not a pure-lossless WavPack lane.");

        var start = new ProcessStartInfo(decoderPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in new[] { "-q", "--no-threads", "-", "-o", "-" }) start.ArgumentList.Add(arg);
        child = Process.Start(start) ?? throw new InvalidOperationException("Could not start the WavPack decoder.");
        stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        cancellation = stop.Token.Register(() => Kill(child));
        decoded = child.StandardOutput.BaseStream;
        errors = child.StandardError.ReadToEndAsync(stop.Token);
        feed = FeedAsync(archive, offset, count, child.StandardInput.BaseStream, stop.Token);
        laneFrames = frames;
        sampleRate = rate;
    }

    public void ReadTile(Span<int> words)
    {
        if (!primed)
        {
            byte[] header = new byte[44];
            ReadExact(header);
            if (!header.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
                !header.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8) ||
                !header.AsSpan(36, 4).SequenceEqual("data"u8) ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16)) != 16 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(20)) != 1 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(22)) != 2 ||
                BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(24)) != sampleRate ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32)) != 6 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(34)) != 24 ||
                BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(40)) != laneFrames * 6)
                throw new InvalidDataException("Incorrect integer PCM lane header.");
            primed = true;
        }
        ReadExact(tile);
        for (int i = 0; i < words.Length; i++)
        {
            int p = i * 3;
            words[i] = ((tile[p] | tile[p + 1] << 8 | tile[p + 2] << 16) << 8) >> 8;
        }
    }

    public void Complete()
    {
        int n = decoded.ReadAsync(new byte[1].AsMemory(), stop.Token).AsTask().WaitAsync(Timeout, stop.Token).GetAwaiter().GetResult();
        if (n != 0) throw new InvalidDataException("Trailing integer PCM in indexed lane.");
        feed.WaitAsync(Timeout, stop.Token).GetAwaiter().GetResult();
        if (!child.WaitForExit((int)Timeout.TotalMilliseconds) || child.ExitCode != 0)
            throw new InvalidDataException("WavPack lane verification did not finish successfully.");
        _ = errors.GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stop.Cancel();
        cancellation.Dispose();
        try { feed.WaitAsync(Timeout).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or TimeoutException) { }
        finally
        {
            decoded.Dispose();
            child.Dispose();
            stop.Dispose();
        }
    }

    private void ReadExact(Memory<byte> buffer) =>
        decoded.ReadExactlyAsync(buffer, stop.Token).AsTask().WaitAsync(Timeout, stop.Token).GetAwaiter().GetResult();

    private static async Task FeedAsync(SafeFileHandle archive, long offset, long count,
        Stream stdin, CancellationToken token)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            while (count > 0)
            {
                int n = await RandomAccess.ReadAsync(archive,
                    buffer.AsMemory(0, (int)Math.Min(count, BufferBytes)), offset, token).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException("Incomplete compressed lane.");
                await stdin.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                count -= n;
                offset += n;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            await stdin.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
