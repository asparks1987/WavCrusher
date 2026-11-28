using System.Buffers.Binary;
using System.IO.Compression;

namespace WavCrusher.WavPack.IndexedFloat;

internal static class IndexedFloatEncodingModel
{
    public const int ModelCount = 16, Shift = 6;
    private const int Frames = IndexedFloatTileDecoder.Frames, Half = Frames / 2;
    private const int Taps = IndexedFloatTileDecoder.Coefficients / 2, Width = Taps + 1, Stats = Taps * Width;
    private const int Scale = 1 << 23, Samples = 64;

    public static int FindGain(FileStream input, long data, long frames, CancellationToken token)
    {
        const int min = Scale + Scale / 32, max = 2 * Scale - Scale / 32, needed = 640;
        if (frames < Frames * 24L) return 0;
        var checks = new List<int>(needed);
        var unique = new HashSet<int>();
        var held = new List<uint>(12 * Frames * 2);
        var bytes = new byte[IndexedFloatTileDecoder.PcmBytes];
        for (int sample = 0; sample < 24; sample++)
        {
            token.ThrowIfCancellationRequested();
            input.Position = data + 8 * ((frames - Frames) * (2 * sample + 1) / 48);
            input.ReadExactly(bytes);
            for (int i = 0; i < bytes.Length; i += 4)
            {
                uint word = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i)) & 0x7fffffffu;
                if ((word >> 23) is <= 1 or >= 254) continue;
                if ((sample & 1) != 0) held.Add(word);
                else if (checks.Count < needed && Mantissa(word) >= max && unique.Add(Mantissa(word)))
                    checks.Add(Mantissa(word));
            }
        }
        if (checks.Count != needed || held.Count < 4096) return 0;
        long[] target = checks.Select(m => (long)m << 23).ToArray();
        int best = 0;
        double bestScore = 0;
        for (int gain = min; gain <= max; gain++)
        {
            if ((gain & 0xffff) == 0) token.ThrowIfCancellationRequested();
            double inv = (double)Scale / gain;
            int i = 0;
            for (; i < needed; i++)
            {
                int y = checks[i];
                long error = Math.Abs((long)(int)(y * inv + 0.5) * gain - target[i]);
                if (error > Scale / 2 || (error == Scale / 2 && (y & 1) != 0)) break;
            }
            if (i != needed) continue;
            float factor = (float)gain / Scale;
            int high = 0;
            bool exact = true;
            foreach (uint word in held)
            {
                float value = BitConverter.UInt32BitsToSingle(word);
                uint inverse = BitConverter.SingleToUInt32Bits((float)((double)value / factor));
                if (Multiply(inverse, factor) != word && Multiply(inverse - 1, factor) != word && Multiply(inverse + 1, factor) != word)
                {
                    exact = false;
                    break;
                }
                if (Mantissa(word) >= gain) high++;
            }
            double score = high * Math.Log2(factor);
            if (exact && score > bestScore) { best = gain; bestScore = score; }
        }
        return best;

        static int Mantissa(uint word) => Scale | (int)(word & (Scale - 1));
        static uint Multiply(uint word, float gain) => BitConverter.SingleToUInt32Bits(BitConverter.UInt32BitsToSingle(word) * gain);
    }

    public static short[] Fit(FileStream input, long data, long frames, CancellationToken token)
    {
        int windows = (int)Math.Min(48, (frames + Frames - 1) / Frames);
        var stats = new double[windows * 2][];
        var bytes = new byte[IndexedFloatTileDecoder.PcmBytes];
        var anchors = new int[Frames];
        var corrections = new int[Frames];
        for (int w = 0; w < windows; w++)
        {
            token.ThrowIfCancellationRequested();
            long offset = Math.Max(0, frames - Frames) * (2 * w + 1) / (2 * windows);
            int n = (int)Math.Min(frames - offset, Frames) * 8;
            input.Position = data + offset * 8;
            input.ReadExactly(bytes.AsSpan(0, n));
            bytes.AsSpan(n).Clear();
            _ = IndexedFloatTileEncoder.Encode(bytes, 0, anchors, corrections);
            for (int channel = 0; channel < 2; channel++)
                stats[2 * w + channel] = Moment(anchors, corrections, channel);
        }
        var models = new short[ModelCount * 2 * Taps];
        for (int i = 1; i < ModelCount; i++)
            for (int c = 0; c < 2; c++)
                Solve(stats[2 * ((i - 1) * windows / (ModelCount - 1)) + c], models.AsSpan((2 * i + c) * Taps, Taps));

        for (int step = 0; step < 3; step++)
        {
            token.ThrowIfCancellationRequested();
            var pools = Enumerable.Range(0, ModelCount * 2).Select(_ => new double[Stats]).ToArray();
            for (int w = 0; w < windows; w++)
            {
                int slot = 0;
                double best = 0;
                for (int i = 1; i < ModelCount; i++)
                {
                    double score = Estimate(stats[2 * w], models.AsSpan(2 * i * Taps, Taps)) +
                        Estimate(stats[2 * w + 1], models.AsSpan((2 * i + 1) * Taps, Taps));
                    if (score < best) { best = score; slot = i; }
                }
                if (slot == 0) continue;
                for (int c = 0; c < 2; c++)
                    for (int k = 0; k < Stats; k++)
                        pools[2 * slot + c][k] += stats[2 * w + c][k];
            }
            for (int i = 2; i < pools.Length; i++) Solve(pools[i], models.AsSpan(i * Taps, Taps));
        }
        return models;
    }

    public static int Choose(ReadOnlySpan<int> anchors, ReadOnlySpan<int> corrections, ReadOnlySpan<short> book)
    {
        Span<int> f = stackalloc int[Samples * 2 * Taps];
        Span<int> y = stackalloc int[Samples * 2];
        double scale0 = 1, scale1 = 1;
        for (int i = 0; i < Samples; i++)
        {
            int at = (2 * i + 1) * Half / (Samples * 2);
            for (int c = 0; c < 2; c++)
            {
                int row = 2 * i + c;
                Features(anchors, corrections, at, c, f.Slice(row * Taps, Taps));
                y[row] = corrections[2 * at + c];
                double power = (double)y[row] * y[row];
                if (c == 0) scale0 += power;
                else scale1 += power;
            }
        }
        int selected = 0;
        double best = double.PositiveInfinity;
        for (int i = 0; i < ModelCount; i++)
        {
            double e0 = 0, e1 = 0;
            for (int row = 0; row < y.Length; row++)
            {
                long d = 0;
                int c = row & 1, coeff = (2 * i + c) * Taps, sample = row * Taps;
                for (int k = 0; k < Taps; k++) d += (long)book[coeff + k] * f[sample + k];
                double e = y[row] - Math.Clamp((d + 8192) >> 14, -1048576, 1048576);
                if (c == 0) e0 += e * e;
                else e1 += e * e;
            }
            double sum = e0 / scale0 + e1 / scale1;
            if (sum < best) { best = sum; selected = i; }
        }
        return selected;
    }

    public static byte[] Pack(short[] coefficients, byte[] assignments)
    {
        using var raw = new MemoryStream();
        using (var bank = new BinaryWriter(raw, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            for (int i = 0; i < coefficients.Length; i++)
            {
                if (i % (2 * Taps) == 12) continue;
                int value = coefficients[i] >> Shift;
                bank.Write7BitEncodedInt((value << 1) ^ (value >> 31));
            }
            bank.Write(assignments);
        }
        int length = (int)raw.Length;
        var data = raw.GetBuffer().AsSpan(0, length);
        var packed = new byte[BrotliEncoder.GetMaxCompressedLength(length)];
        bool zip = BrotliEncoder.TryCompress(data, packed, out int n, quality: 7, window: 18) && n < length;
        var result = new byte[5 + (zip ? n : length)];
        result[0] = zip ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(1), length);
        (zip ? packed.AsSpan(0, n) : data).CopyTo(result.AsSpan(5));
        return result;
    }

    private static double[] Moment(ReadOnlySpan<int> a, ReadOnlySpan<int> e, int c)
    {
        var stats = new double[Stats];
        Span<int> f = stackalloc int[Taps];
        double energy = 1;
        for (int i = 0; i < 128; i++)
        {
            int at = (2 * i + 1) * Half / 256, y = e[2 * at + c];
            Features(a, e, at, c, f);
            energy += (double)y * y;
            for (int k = 0; k < Taps; k++)
            {
                double x = f[k];
                int row = k * Width;
                for (int j = k; j < Taps; j++) stats[row + j] += x * f[j];
                stats[row + Taps] += x * y;
            }
        }
        for (int i = 0; i < stats.Length; i++) stats[i] /= energy;
        return stats;
    }

    private static double Estimate(double[] stats, ReadOnlySpan<short> fit)
    {
        double cost = 0;
        for (int i = 0; i < Taps; i++)
        {
            int row = i * Width;
            double a = fit[i];
            double p = a * stats[row + i] - 32768 * stats[row + Taps];
            for (int j = i + 1; j < Taps; j++) p += 2.0 * fit[j] * stats[row + j];
            cost += a * p;
        }
        return cost;
    }

    private static void Solve(double[] upper, Span<short> fit)
    {
        var a = (double[])upper.Clone();
        double trace = 0;
        for (int i = 0; i < Taps; i++) trace += a[i * Width + i];
        if (trace <= 0) return;
        double ridge = trace * 0.00005 / Taps + 1e-10;
        for (int i = 0; i < Taps; i++)
        {
            for (int j = 0; j < i; j++) a[i * Width + j] = a[j * Width + i];
            a[i * Width + i] += ridge;
        }
        for (int i = 0; i < Taps; i++)
        {
            int pivot = i;
            for (int k = i + 1; k < Taps; k++)
                if (Math.Abs(a[k * Width + i]) > Math.Abs(a[pivot * Width + i])) pivot = k;
            int row = i * Width, swap = pivot * Width;
            for (int j = i; j <= Taps; j++) (a[row + j], a[swap + j]) = (a[swap + j], a[row + j]);
            double div = a[row + i];
            for (int j = i; j <= Taps; j++) a[row + j] /= div;
            for (int k = 0; k < Taps; k++)
            {
                if (k == i) continue;
                int pos = k * Width;
                double m = a[pos + i];
                for (int j = i; j <= Taps; j++) a[pos + j] -= a[row + j] * m;
            }
        }
        for (int i = 0; i < Taps; i++)
            fit[i] = (short)((int)Math.Clamp(Math.Round(a[i * Width + Taps] * 256), -512, 511) << Shift);
    }

    private static void Features(ReadOnlySpan<int> a, ReadOnlySpan<int> e, int i, int c, Span<int> f)
    {
        int p = 2 * i, n = 0;
        for (int j = 1; j <= 8; j++) f[n++] = i >= j ? e[p - 2 * j + c] : 0;
        for (int j = 1; j <= 4; j++) f[n++] = i >= j ? e[p - 2 * j + 1 - c] : 0;
        f[n++] = c == 1 ? e[p] : 0;
        for (int j = -4; j < 4; j++) f[n++] = Slope(a, i + j, c);
        for (int j = -2; j < 2; j++) f[n++] = Slope(a, i + j, 1 - c);
    }

    private static int Slope(ReadOnlySpan<int> a, int i, int c) =>
        a[2 * Math.Clamp(i + 1, 0, Half - 1) + c] - a[2 * Math.Clamp(i, 0, Half - 1) + c];
}
