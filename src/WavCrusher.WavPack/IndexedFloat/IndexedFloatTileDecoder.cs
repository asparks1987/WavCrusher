using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace WavCrusher.WavPack.IndexedFloat;

/// <summary>Reconstructs a tile of WFB2 experimental stereo float PCM.</summary>
internal static class IndexedFloatTileDecoder
{
    public const int Frames = 4096;
    public const int PcmBytes = Frames * 8;
    public const int LaneWords = Frames;
    public const int Coefficients = 50;

    private const int HalfFrames = Frames / 2;
    private const int CoefficientsPerChannel = Coefficients / 2;
    private const int HeadLimit = 1 << 18;
    private const int PredictionLimit = 1 << 20;
    internal const uint Sign = 0x80000000u;
    internal const uint MinRestricted = 2u << 23;
    internal const uint MaxRestricted = 254u << 23;
    private const uint SignificandUnit = 1u << 23;
    private static ReadOnlySpan<short> Interpolation => [10360, -3278, 1766, -1063, 643, -365, 175, -46];

    public static void Decode(ReadOnlySpan<int> anchors, ReadOnlySpan<int> innovation, ReadOnlySpan<short> coefficients,
        int peak, int mode, int gain, ReadOnlySpan<byte> packet, Span<byte> output)
    {
        if (anchors.Length != LaneWords || innovation.Length != LaneWords ||
            coefficients.Length != Coefficients || output.Length < PcmBytes ||
            peak is < 1 or > 254 || mode is not (0 or 4 or 5 or 6) ||
            packet.Length is < 1 or > PcmBytes + 1024)
        {
            throw new InvalidDataException("Invalid experimental float tile.");
        }

        if (mode == 6)
        {
            if (packet.Length != PcmBytes) throw new InvalidDataException("Incorrect raw float tile size.");
            packet.CopyTo(output);
            return;
        }

        Span<int> corrections = stackalloc int[LaneWords];
        Span<int> head = stackalloc int[Frames * 2];
        for (int i = 0; i < LaneWords; i++)
        {
            if (anchors[i] is < -8388608 or > 8388607 || innovation[i] is < -8388608 or > 8388607)
                throw new InvalidDataException("Invalid 24-bit carrier sample.");
        }
        ReconstructHead(anchors, innovation, coefficients, corrections, head);
        double unit = Math.ScaleB(1.0, peak - 144);
        if (mode == 0)
            RestorePlain(head, unit, packet, output);
        else
            RestoreFixed(head, unit, packet, output, mode == 4 ? new GainSpace(gain) : default, mode == 4);
    }

    private static void ReconstructHead(ReadOnlySpan<int> anchors, ReadOnlySpan<int> innovation,
        ReadOnlySpan<short> coefficients, Span<int> corrections, Span<int> head)
    {
        for (int i = 0; i < HalfFrames; i++)
        {
            int at = i * 2;
            for (int channel = 0; channel < 2; channel++)
            {
                var taps = coefficients.Slice(channel * CoefficientsPerChannel, CoefficientsPerChannel);
                corrections[at + channel] =
                    innovation[at + channel] + Predict(anchors, corrections, taps, i, channel);
            }
            SetPair(head[(at * 2)..], anchors[at], anchors[at + 1]);
            SetPair(head[(at * 2 + 2)..], Interpolate(anchors, i, 0) + corrections[at],
                Interpolate(anchors, i, 1) + corrections[at + 1]);
        }
    }

    private static int Anchor(ReadOnlySpan<int> anchors, int i, int channel) =>
        anchors[2 * Math.Clamp(i, 0, HalfFrames - 1) + channel];

    private static int Slope(ReadOnlySpan<int> anchors, int i, int channel) =>
        Anchor(anchors, i + 1, channel) - Anchor(anchors, i, channel);

    internal static int Predict(ReadOnlySpan<int> anchors, ReadOnlySpan<int> corrections,
        ReadOnlySpan<short> taps, int i, int channel)
    {
        int at = i * 2, other = 1 - channel, k = 0;
        long dot = 0;
        for (int lag = 1; lag <= 8; lag++, k++)
            if (i >= lag) dot += (long)taps[k] * corrections[at - 2 * lag + channel];
        for (int lag = 1; lag <= 4; lag++, k++)
            if (i >= lag) dot += (long)taps[k] * corrections[at - 2 * lag + other];
        if (channel == 1) dot += (long)taps[k] * corrections[at];
        k++;
        for (int offset = -4; offset < 4; offset++)
            dot += (long)taps[k++] * Slope(anchors, i + offset, channel);
        for (int offset = -2; offset < 2; offset++)
            dot += (long)taps[k++] * Slope(anchors, i + offset, other);
        return (int)Math.Clamp((dot + 8192) >> 14, -PredictionLimit, PredictionLimit);
    }

    internal static int Interpolate(ReadOnlySpan<int> anchors, int i, int channel)
    {
        long dot = 0;
        var weights = Interpolation;
        for (int k = 0; k < weights.Length; k++)
            dot += (long)weights[k] * (Anchor(anchors, i - k, channel) + Anchor(anchors, i + 1 + k, channel));
        return (int)((dot + 8192) >> 14);
    }

    private static void SetPair(Span<int> head, int mid, int side)
    {
        int left = mid - (side >> 1), right = left + side;
        if (left is < -HeadLimit or > HeadLimit || right is < -HeadLimit or > HeadLimit)
            throw new InvalidDataException("Integer head sample is out of range.");
        head[0] = left;
        head[1] = right;
    }

    private static void RestorePlain(ReadOnlySpan<int> head, double unit, ReadOnlySpan<byte> packet, Span<byte> output)
    {
        byte[]? scratch = null;
        try
        {
            var raw = packet[1..];
            if (packet[0] == 1)
            {
                scratch = ArrayPool<byte>.Shared.Rent(Frames * 9);
                if (!BrotliDecoder.TryDecompress(raw, scratch.AsSpan(0, Frames * 9), out int length))
                    throw new InvalidDataException("Invalid plain rank payload.");
                raw = scratch.AsSpan(0, length);
            }
            else if (packet[0] != 0)
                throw new InvalidDataException("Unknown plain rank storage mode.");

            var bits = new PlainBits(raw);
            for (int i = 0; i < head.Length; i++)
            {
                int q = head[i];
                uint word;
                if (q == 0)
                    word = bits.Read(1) == 0 ? bits.Read(1) << 31 : bits.Read(32);
                else
                {
                    var (first, count) = RankBin(Math.Abs(q), unit);
                    int width = BitOperations.Log2(count);
                    uint split = (1u << (width + 1)) - count;
                    uint p = bits.Read(width);
                    uint rank = p < split ? p : ((p << 1) | bits.Read(1)) - split;
                    word = (first + rank) | (q < 0 ? Sign : 0);
                }
                BinaryPrimitives.WriteUInt32LittleEndian(output[(4 * i)..], word);
            }
            bits.Complete();
        }
        finally
        {
            if (scratch is not null) ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    private static void RestoreFixed(ReadOnlySpan<int> head, double unit, ReadOnlySpan<byte> packet, Span<byte> output,
        GainSpace gain, bool shaped)
    {
        var ranks = new FixedRanks(packet);
        for (int i = 0; i < head.Length; i++)
        {
            int q = head[i];
            uint word;
            if (q == 0)
                word = ranks.Read(2) == 0 ? ranks.Read(2) << 31 : ranks.Read(65536) | (ranks.Read(65536) << 16);
            else
            {
                var (first, count) = RankBin(Math.Abs(q), unit);
                uint end = first + count;
                uint magnitude;
                if (shaped && first >= MinRestricted && end <= MaxRestricted)
                {
                    uint start = gain.Below(first);
                    magnitude = gain.At(start + ranks.Read(gain.Below(end) - start));
                }
                else magnitude = first + ranks.Read(count);
                word = magnitude | (q < 0 ? Sign : 0);
            }
            BinaryPrimitives.WriteUInt32LittleEndian(output[(4 * i)..], word);
        }
        ranks.Complete();
    }

    internal static (uint First, uint Count) RankBin(int magnitude, double unit)
    {
        double low = (magnitude - 0.5) * unit, high = (magnitude + 0.5) * unit;
        bool excludeTie = (magnitude & 1) != 0;
        float a = (float)low, b = (float)high;
        if (a < low || (a == low && excludeTie)) a = MathF.BitIncrement(a);
        if (b > high || (b == high && excludeTie)) b = MathF.BitDecrement(b);
        uint first = BitConverter.SingleToUInt32Bits(a), last = BitConverter.SingleToUInt32Bits(b);
        if (first == 0 || first > last || last >= 0x7f800000u)
            throw new InvalidDataException("Invalid float rank bin.");
        return (first, last - first + 1);
    }

    private ref struct PlainBits(ReadOnlySpan<byte> value)
    {
        private readonly ReadOnlySpan<byte> bytes = value;
        private int next, available;
        private ulong pending;

        public uint Read(int width)
        {
            while (available < width)
            {
                if (next == bytes.Length) throw new InvalidDataException("Truncated plain rank stream.");
                pending |= (ulong)bytes[next++] << available;
                available += 8;
            }
            uint result = (uint)(pending & ((1UL << width) - 1));
            pending >>= width;
            available -= width;
            return result;
        }

        public readonly void Complete()
        {
            if (next != bytes.Length || pending != 0)
                throw new InvalidDataException("Unused plain rank data.");
        }
    }

    private ref struct FixedRanks
    {
        private const int Precision = 24;
        private const uint Mass = 1u << Precision;
        private const ulong Initial = 1UL << 31;
        private readonly ReadOnlySpan<byte> bytes;
        private int next;
        private ulong state;

        public FixedRanks(ReadOnlySpan<byte> value)
        {
            if (value.Length < 8) throw new InvalidDataException("Truncated fixed-state header.");
            bytes = value;
            next = 8;
            state = BinaryPrimitives.ReadUInt64LittleEndian(value);
            if (state < Initial || state >= Initial << 8)
                throw new InvalidDataException("Invalid fixed-state header.");
        }

        public uint Read(uint count)
        {
            if (count is 0 or > Mass) throw new InvalidDataException("Invalid fixed-state alphabet.");
            if (count == 1) return 0;
            uint q = Mass / count, remainder = Mass % count;
            uint index = (uint)(state & (Mass - 1));
            uint split = (q + 1) * remainder;
            uint rank = index < split ? index / (q + 1) : remainder + (index - split) / q;
            uint start = q * rank + Math.Min(rank, remainder);
            uint frequency = q + (rank < remainder ? 1u : 0u);
            state = frequency * (state >> Precision) + (index - start);
            while (state < Initial)
            {
                if (next == bytes.Length) throw new InvalidDataException("Truncated fixed-state rank stream.");
                state = (state << 8) | bytes[next++];
            }
            return rank;
        }

        public readonly void Complete()
        {
            if (next != bytes.Length || state != Initial)
                throw new InvalidDataException("Unused fixed-state rank data.");
        }
    }

    internal readonly struct GainSpace
    {
        private readonly uint gain, lower, perExponent;

        public GainSpace(int value)
        {
            if (value <= SignificandUnit || value >= SignificandUnit * 2)
                throw new InvalidDataException("Invalid gain significand.");
            gain = (uint)value;
            lower = gain - SignificandUnit;
            perExponent = Prefix(2 * SignificandUnit, gain);
        }

        public uint Below(uint word) =>
            checked((word >> 23) * perExponent + Prefix(SignificandUnit | (word & (SignificandUnit - 1)), gain));

        public uint At(uint rank)
        {
            uint exponent = rank / perExponent;
            uint r = rank - exponent * perExponent;
            if (r < lower) return (exponent << 23) | r;
            ulong product = (ulong)(SignificandUnit + r - lower) * gain;
            uint magnitude = (uint)(product >> 23), fraction = (uint)(product & (SignificandUnit - 1));
            if (fraction > SignificandUnit / 2 || (fraction == SignificandUnit / 2 && (magnitude & 1) != 0)) magnitude++;
            return (exponent << 23) | (magnitude - SignificandUnit);
        }

        private static uint Prefix(uint magnitude, uint gain)
        {
            if (magnitude < gain) return magnitude - SignificandUnit;
            ulong threshold = ((ulong)magnitude << 23) - SignificandUnit / 2 - ((magnitude & 1) == 0 ? 1u : 0u);
            return (uint)((long)gain - 2 * SignificandUnit + (long)(threshold / gain) + 1);
        }
    }
}
