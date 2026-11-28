using System.Buffers.Binary;
using System.Diagnostics;

namespace WavCrusher.WavPack.IndexedFloat;

internal static class IndexedFloatLaneEncoder
{
    public static void Encode(string executable, string output, ReadOnlySpan<int> samples, int rate, CancellationToken token)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in new[] { "-q", "-h", "-x1", "--threads=1", "-m", "-v", "-z0", "--no-overwrite", "-", output })
            start.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(start) ?? throw new IOException("Could not start the WavPack encoder.");
        using var canceled = token.Register(() => Kill(process));
        Task<string> errors = process.StandardError.ReadToEndAsync(token);
        Task<string> display = process.StandardOutput.ReadToEndAsync(token);
        try
        {
            using (var outputWave = process.StandardInput.BaseStream)
            {
                Span<byte> header = stackalloc byte[44];
                WriteHeader(header, rate, samples.Length * 3);
                outputWave.Write(header);
                var buffer = new byte[49152];
                while (!samples.IsEmpty)
                {
                    token.ThrowIfCancellationRequested();
                    int n = Math.Min(samples.Length, buffer.Length / 3);
                    for (int i = 0; i < n; i++)
                    {
                        int v = samples[i];
                        if (v is < -8388608 or > 8388607) throw new InvalidDataException("Integer carrier overflow.");
                        int at = i * 3;
                        buffer[at] = (byte)v;
                        buffer[at + 1] = (byte)(v >> 8);
                        buffer[at + 2] = (byte)(v >> 16);
                    }
                    outputWave.Write(buffer, 0, n * 3);
                    samples = samples[n..];
                }
            }
            if (!process.WaitForExit(30000)) throw new IOException("The WavPack encoder timed out.");
            token.ThrowIfCancellationRequested();
            _ = display.GetAwaiter().GetResult();
            string diagnostic = errors.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw new InvalidDataException("WavPack could not encode and verify the integer lane: " + diagnostic);
        }
        catch
        {
            Kill(process);
            token.ThrowIfCancellationRequested();
            throw;
        }
    }

    private static void WriteHeader(Span<byte> bytes, int rate, int data)
    {
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], data + 36);
        "WAVEfmt "u8.CopyTo(bytes[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[20..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[22..], 2);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[28..], rate * 6);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[32..], 6);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[34..], 24);
        "data"u8.CopyTo(bytes[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[40..], data);
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
