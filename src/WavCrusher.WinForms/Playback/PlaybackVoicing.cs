using System.Buffers.Binary;
using System.Runtime.InteropServices;
using WavCrusher.WavPack.Playback;

namespace WavCrusher.WinForms.Playback;

// Playback-only voicing. Run one instance per stream so the filters carry across decode blocks.
internal sealed class PlaybackVoicing
{
    private const double ExtraWidth = 0.07;
    private const double HeadroomGain = 0.89;
    private const double PeakCeiling = 0.98;

    private readonly PcmFormat input;
    private readonly Shelf shelf;
    private readonly double bassFollow;
    private readonly double gainRelease;
    private ShelfState leftState;
    private ShelfState rightState;
    private double bassSide;
    private double gain = HeadroomGain;

    public PlaybackVoicing(PcmFormat input)
    {
        this.input = input;
        OutputFormat = input with { Bits = 32, ValidBits = 32, IsFloat = true };
        shelf = Shelf.HighShelf(input.SampleRate, Math.Min(10_000, input.SampleRate * 0.42), 1.0);
        bassFollow = 1 - Math.Exp(-2 * Math.PI * 250 / input.SampleRate);
        gainRelease = 1 - Math.Exp(-1 / (0.025 * input.SampleRate));
    }

    public PcmFormat OutputFormat { get; }

    public void Process(ReadOnlySpan<byte> samples, Span<byte> output)
    {
        int sampleBytes = input.Bits / 8;
        int frameBytes = input.FrameBytes;
        bool stereo = input.Channels == 2;
        var rendered = MemoryMarshal.Cast<byte, float>(output);

        for (int read = 0, write = 0; read < samples.Length; read += frameBytes, write += input.Channels)
        {
            double left = ReadSample(samples[read..]);
            double right = stereo ? ReadSample(samples[(read + sampleBytes)..]) : 0;

            if (stereo)
            {
                // Add only to the stereo difference. Centered tracks remain centered.
                double side = (left - right) * 0.5;
                bassSide += bassFollow * (side - bassSide);
                double extraSide = ExtraWidth * (side - bassSide);
                left += extraSide;
                right -= extraSide;
            }

            left = leftState.Apply(shelf, left);
            if (stereo)
                right = rightState.Apply(shelf, right);

            double peak = Math.Max(Math.Abs(left), Math.Abs(right));
            double ceilingGain = peak * HeadroomGain > PeakCeiling ? PeakCeiling / peak : HeadroomGain;
            // Link the channels to keep the image steady. Recover gently after a loud peak.
            gain = Math.Min(ceilingGain, gain + (HeadroomGain - gain) * gainRelease);
            rendered[write] = (float)(left * gain);
            if (stereo)
                rendered[write + 1] = (float)(right * gain);
        }

        bassSide = ClearTinyValue(bassSide);
        leftState.ClearTinyValues();
        rightState.ClearTinyValues();
    }

    private double ReadSample(ReadOnlySpan<byte> sample)
    {
        if (input.IsFloat)
        {
            float value = BinaryPrimitives.ReadSingleLittleEndian(sample);
            return float.IsFinite(value) ? value : 0;
        }

        return input.Bits switch
        {
            8 => (sample[0] - 128) / 128d,
            16 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32_768d,
            24 => ((sample[0] | sample[1] << 8 | sample[2] << 16) << 8) / 2_147_483_648d,
            32 => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2_147_483_648d,
            _ => throw new InvalidDataException("Unsupported playback sample size.")
        };
    }

    private static double ClearTinyValue(double value) => Math.Abs(value) < 1e-24 ? 0 : value;

    private readonly record struct Shelf(double B0, double B1, double B2, double A1, double A2)
    {
        public static Shelf HighShelf(int rate, double frequency, double gainDb)
        {
            // Audio EQ Cookbook high shelf, unity slope, normalized by a0.
            double a = Math.Pow(10, gainDb / 40);
            double omega = 2 * Math.PI * frequency / rate;
            double cosine = Math.Cos(omega);
            double term = Math.Sqrt(2 * a) * Math.Sin(omega);
            double plus = a + 1;
            double minus = a - 1;
            double a0 = plus - minus * cosine + term;
            return new Shelf(
                a * (plus + minus * cosine + term) / a0,
                -2 * a * (minus + plus * cosine) / a0,
                a * (plus + minus * cosine - term) / a0,
                2 * (minus - plus * cosine) / a0,
                (plus - minus * cosine - term) / a0);
        }
    }

    private struct ShelfState
    {
        private double z1;
        private double z2;

        public double Apply(Shelf shelf, double sample)
        {
            double output = shelf.B0 * sample + z1;
            z1 = shelf.B1 * sample - shelf.A1 * output + z2;
            z2 = shelf.B2 * sample - shelf.A2 * output;
            return output;
        }

        public void ClearTinyValues()
        {
            z1 = ClearTinyValue(z1);
            z2 = ClearTinyValue(z2);
        }
    }
}
