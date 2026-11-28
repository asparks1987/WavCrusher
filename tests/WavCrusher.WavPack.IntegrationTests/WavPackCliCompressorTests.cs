using System.Security.Cryptography;
using System.Text;
using WavCrusher.Application.Archiving;
using WavCrusher.WavPack.Playback;

namespace WavCrusher.WavPack.IntegrationTests;

public sealed class WavPackCliCompressorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "WavCrusherCompressionTests", Guid.NewGuid().ToString("N"));

    public WavPackCliCompressorTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task CompressAsyncCreatesVerifiedWavPackFileWithoutChangingSource()
    {
        var repositoryRoot = FindRepositoryRoot();
        var sourceRoot = Path.Combine(_root, "source");
        var destinationRoot = Path.Combine(_root, "destination");
        Directory.CreateDirectory(sourceRoot);
        Directory.CreateDirectory(destinationRoot);

        var sourcePath = Path.Combine(sourceRoot, "tone.wav");
        var destinationPath = Path.Combine(destinationRoot, "tone.wv");
        CreateWave(sourcePath);
        var sourceHashBefore = Sha256(sourcePath);

        var compressor = new WavPackCliCompressor(
            Path.Combine(repositoryRoot, "third_party", "wavpack", "win-x64", "wavpack.exe"),
            Path.Combine(repositoryRoot, "third_party", "wavpack", "win-x64", "wvunpack.exe"));

        var result = await compressor.CompressAsync(
            new ArchiveRequest(Guid.NewGuid(), sourcePath, destinationPath),
            progress: null,
            CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("Verified", result.Status);
        Assert.True(File.Exists(destinationPath));
        Assert.Equal(sourceHashBefore, Sha256(sourcePath));
        Assert.Equal(result.SourceSha256, result.RestoredSha256);
        Assert.NotNull(result.ArchiveSha256);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadFrames_StreamsAndSeeksExact32Bit48KhzSamples(bool floating)
    {
        const int frames = 8192;
        const int frameBytes = 8;
        string sourcePath = Path.Combine(_root, "reference.wav");
        string archivePath = Path.Combine(_root, "reference.wv");
        string tools = Path.Combine(FindRepositoryRoot(), "third_party", "wavpack", "win-x64");
        string decoder = Path.Combine(tools, "wvunpack.exe");
        byte[] expected = Create32BitStereoWave(sourcePath, frames, floating);

        var result = await new WavPackCliCompressor(Path.Combine(tools, "wavpack.exe"), decoder)
            .CompressAsync(new ArchiveRequest(Guid.NewGuid(), sourcePath, archivePath), null, CancellationToken.None);
        Assert.True(result.Succeeded, result.Message);
        Assert.True(File.Exists(sourcePath));

        foreach (var (path, start) in new[] { (sourcePath, 0), (archivePath, 0), (archivePath, 13), (archivePath, frames - 97) })
        {
            using var stream = PcmSource.Open(path, decoder, start, frames, CancellationToken.None);
            Assert.Equal(48000, stream.Format.SampleRate);
            Assert.Equal(2, stream.Format.Channels);
            Assert.Equal(32, stream.Format.ValidBits);
            Assert.Equal(floating, stream.Format.IsFloat);
            Assert.Equal(frames, stream.TotalFrames);
            var bytes = new byte[(frames - start) * frameBytes];
            Assert.Equal(frames - start, stream.ReadFrames(bytes, CancellationToken.None));
            stream.Complete(CancellationToken.None);
            Assert.Equal(expected[(start * frameBytes)..], bytes);
        }
    }

    [Fact]
    public void Open_RejectsTruncatedWaveData()
    {
        string path = Path.Combine(_root, "truncated.wav");
        Create32BitStereoWave(path, 100, false);
        using (var file = File.OpenWrite(path))
            file.SetLength(file.Length - 3);

        Assert.Throws<InvalidDataException>(() => PcmSource.Open(path, "", 0, null, CancellationToken.None));
    }

    private static byte[] Create32BitStereoWave(string path, int frames, bool floating)
    {
        using var pcm = new MemoryStream();
        using (var samples = new BinaryWriter(pcm, Encoding.ASCII, leaveOpen: true))
        {
            var random = new Random(5427);
            for (int i = 0; i < frames * 2; i++)
            {
                if (floating)
                    samples.Write((float)(random.NextDouble() - 0.5));
                else
                    samples.Write(random.Next(int.MinValue, int.MaxValue));
            }
        }
        var payload = pcm.ToArray();
        using var writer = new BinaryWriter(File.Create(path), Encoding.ASCII, leaveOpen: false);
        writer.Write("RIFF"u8);
        writer.Write(36 + payload.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)(floating ? 3 : 1));
        writer.Write((short)2);
        writer.Write(48000);
        writer.Write(48000 * 8);
        writer.Write((short)8);
        writer.Write((short)32);
        writer.Write("data"u8);
        writer.Write(payload.Length);
        writer.Write(payload);
        return payload;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static void CreateWave(string path)
    {
        const int sampleRate = 8000;
        const int sampleCount = 8000;
        const short channels = 1;
        const short bitsPerSample = 16;
        var dataBytes = sampleCount * channels * (bitsPerSample / 8);

        using var stream = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: false);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * (bitsPerSample / 8));
        writer.Write((short)(channels * (bitsPerSample / 8)));
        writer.Write(bitsPerSample);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);

        for (var i = 0; i < sampleCount; i++)
        {
            writer.Write((short)(9000 * Math.Sin(2 * Math.PI * 440 * i / sampleRate)));
        }
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string FindRepositoryRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            if (File.Exists(Path.Combine(current, "WavCrusher.sln")))
            {
                return current;
            }

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Repository root could not be found.");
    }
}
