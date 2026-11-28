using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace WavCrusher.WavPack.IndexedFloat;

/// <summary>Builds the reversible integer carriers and the exact float rank packet for a WFB2 tile.</summary>
internal static class IndexedFloatTileEncoder
{
    private const int Frames = IndexedFloatTileDecoder.Frames;
    private const int LaneWords = IndexedFloatTileDecoder.LaneWords;
    private const int PcmBytes = IndexedFloatTileDecoder.PcmBytes;
    private const int Coefficients = IndexedFloatTileDecoder.Coefficients;
    private const uint Sign = IndexedFloatTileDecoder.Sign;
    private const int RankPrecision = 24;
    private const uint RankMass = 1u << RankPrecision;
    private const ulong InitialState = 1UL << 31;

    internal sealed record Packet(byte Peak, byte Mode, byte[] Ranks);

    public static Packet Encode(ReadOnlySpan<byte> source, int gain, Span<int> anchors, Span<int> corrections)
    {
        if (source.Length != PcmBytes || anchors.Length != LaneWords || corrections.Length != LaneWords ||
            anchors.Overlaps(corrections) || (gain != 0 && (gain <= 8388608 || gain >= 16777216)))
            throw new InvalidDataException("Invalid float tile encoder input.");

        int peak = 1;
        for (int i = 0; i < source.Length; i += 4)
        {
            int exponent = (int)((BinaryPrimitives.ReadUInt32LittleEndian(source[i..]) >> 23) & 255);
            if (exponent < 255) peak = Math.Max(peak, exponent);
        }
        double unit = Math.ScaleB(1.0, peak - 144);
        Span<int> head = stackalloc int[Frames * 2];
        for (int i = 0; i < head.Length; i++)
        {
            float value = BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(source[(i * 4)..]));
            head[i] = float.IsFinite(value) ? (int)Math.Round(value / unit) : 0;
        }

        byte[] plain = EncodePlain(source, head, unit);
        byte[]? fixedRanks = TryEncodeFixed(source, head, unit, gain);
        byte mode = 0;
        byte[] selected = plain;
        if (fixedRanks is not null && fixedRanks.Length < plain.Length)
        {
            selected = fixedRanks;
            mode = gain == 0 ? (byte)5 : (byte)4;
        }
        if (selected.Length >= PcmBytes)
        {
            anchors.Clear();
            corrections.Clear();
            return new Packet((byte)peak, 6, source.ToArray());
        }

        for (int at = 0; at < LaneWords; at += 2)
        {
            int left = head[at * 2], right = head[at * 2 + 1];
            anchors[at] = (left + right) >> 1;
            anchors[at + 1] = right - left;
        }
        for (int at = 0; at < LaneWords; at += 2)
        {
            int left = head[at * 2 + 2], right = head[at * 2 + 3], i = at / 2;
            corrections[at] = ((left + right) >> 1) - IndexedFloatTileDecoder.Interpolate(anchors, i, 0);
            corrections[at + 1] = right - left - IndexedFloatTileDecoder.Interpolate(anchors, i, 1);
        }
        return new Packet((byte)peak, mode, selected);
    }

    public static void PredictCorrections(ReadOnlySpan<int> anchors, ReadOnlySpan<int> corrections,
        ReadOnlySpan<short> coefficients, Span<int> innovations)
    {
        if (anchors.Length != LaneWords || corrections.Length != LaneWords || innovations.Length != LaneWords ||
            coefficients.Length != Coefficients || corrections.Overlaps(innovations) || anchors.Overlaps(innovations))
            throw new InvalidDataException("Invalid indexed float predictor buffers.");
        const int taps = Coefficients / 2;
        for (int i = 0; i < LaneWords; i++)
        {
            int channel = i & 1;
            int predicted = IndexedFloatTileDecoder.Predict(anchors, corrections,
                coefficients.Slice(channel * taps, taps), i / 2, channel);
            innovations[i] = corrections[i] - predicted;
        }
    }

    private static byte[] EncodePlain(ReadOnlySpan<byte> source, ReadOnlySpan<int> head, double unit)
    {
        using var stream = new MemoryStream(PcmBytes + 1024);
        var bits = new PlainWriter(stream);
        for (int i = 0; i < head.Length; i++)
        {
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(source[(i * 4)..]);
            int q = head[i];
            if (q == 0)
            {
                bool zero = (word & ~Sign) == 0;
                bits.Write(zero ? 0u : 1u, 1);
                bits.Write(zero ? word >> 31 : word, zero ? 1 : 32);
                continue;
            }
            var (first, count) = IndexedFloatTileDecoder.RankBin(Math.Abs(q), unit);
            uint rank = (word & ~Sign) - first;
            if (rank >= count) throw new InvalidDataException("Sample outside its integer head rank bin.");
            int width = BitOperations.Log2(count);
            uint split = (1u << (width + 1)) - count;
            if (rank < split) bits.Write(rank, width);
            else
            {
                uint shifted = rank + split;
                bits.Write(shifted >> 1, width);
                bits.Write(shifted, 1);
            }
        }
        bits.Flush();
        ReadOnlySpan<byte> raw = stream.GetBuffer().AsSpan(0, (int)stream.Length);
        byte[] compressed = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length)];
        bool useBrotli = BrotliEncoder.TryCompress(raw, compressed, out int length, quality: 5, window: 20) &&
            length < raw.Length;
        byte[] packet = new byte[1 + (useBrotli ? length : raw.Length)];
        packet[0] = useBrotli ? (byte)1 : (byte)0;
        (useBrotli ? compressed.AsSpan(0, length) : raw).CopyTo(packet.AsSpan(1));
        return packet;
    }

    private static byte[]? TryEncodeFixed(ReadOnlySpan<byte> source, ReadOnlySpan<int> head, double unit, int gain)
    {
        var image = gain != 0 ? new IndexedFloatTileDecoder.GainSpace(gain) : default;
        byte[] wire = new byte[Frames * 9 + 8];
        int pos = wire.Length;
        ulong state = InitialState;
        for (int i = head.Length - 1; i >= 0; i--)
        {
            uint word = BinaryPrimitives.ReadUInt32LittleEndian(source[(i * 4)..]);
            int q = head[i];
            if (q == 0)
            {
                if ((word & ~Sign) == 0)
                {
                    Push(wire, ref pos, ref state, word >> 31, 2);
                    Push(wire, ref pos, ref state, 0, 2);
                }
                else
                {
                    Push(wire, ref pos, ref state, word >> 16, 65536);
                    Push(wire, ref pos, ref state, word & 65535, 65536);
                    Push(wire, ref pos, ref state, 1, 2);
                }
                continue;
            }
            var (first, count) = IndexedFloatTileDecoder.RankBin(Math.Abs(q), unit);
            uint end = first + count;
            uint magnitude = word & ~Sign, rank;
            if (gain != 0 && first >= IndexedFloatTileDecoder.MinRestricted && end <= IndexedFloatTileDecoder.MaxRestricted)
            {
                uint start = image.Below(first), ordinal = image.Below(magnitude);
                count = image.Below(end) - start;
                if (ordinal < start || ordinal - start >= count || image.At(ordinal) != magnitude) return null;
                rank = ordinal - start;
            }
            else rank = magnitude - first;
            if (count > RankMass || rank >= count) return null;
            Push(wire, ref pos, ref state, rank, count);
        }
        pos -= 8;
        BinaryPrimitives.WriteUInt64LittleEndian(wire.AsSpan(pos), state);
        return wire.AsSpan(pos).ToArray();
    }

    private static void Push(Span<byte> data, ref int pos, ref ulong state, uint rank, uint count)
    {
        if (count == 1) return;
        uint q = RankMass / count, r = RankMass % count;
        uint freq = q + (rank < r ? 1u : 0u);
        uint start = rank * q + Math.Min(rank, r);
        ulong limit = ((InitialState >> RankPrecision) << 8) * freq;
        while (state >= limit)
        {
            if (pos <= 8) throw new InvalidDataException("Fixed rank packet overflow.");
            data[--pos] = (byte)state;
            state >>= 8;
        }
        state = ((state / freq) << RankPrecision) + state % freq + start;
    }

    private sealed class PlainWriter(Stream stream)
    {
        private ulong pending;
        private int used;

        public void Write(uint field, int width)
        {
            pending |= ((ulong)field & ((1UL << width) - 1)) << used;
            used += width;
            while (used >= 8)
            {
                stream.WriteByte((byte)pending);
                pending >>= 8;
                used -= 8;
            }
        }

        public void Flush()
        {
            if (used != 0) stream.WriteByte((byte)pending);
        }
    }
}
