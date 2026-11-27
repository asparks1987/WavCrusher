namespace WavCrusher.Domain;

/// <summary>
/// Built-in pure-lossless WavPack profiles. Dangerous codec options are not configurable.
/// </summary>
public sealed record ArchiveProfile(string Id, string Codec, IReadOnlyList<string> EncoderArguments)
{
    public static ArchiveProfile PureLosslessHighCompressionV1 { get; } = new(
        "wavpack-pure-lossless-hh-x6-v1",
        "WavPack",
        new[] { "-hh", "-x6", "-m", "-v", "-t", "-z0", "--no-overwrite" });

    public static ArchiveProfile PureLosslessPlaybackV1 { get; } = new(
        "wavpack-pure-lossless-h-x1-playback-v1",
        "WavPack",
        Array.AsReadOnly(new[]
        {
            "-h", "-x1", "-m", "-v", "-t", "-z0", "--no-overwrite",
            FormattableString.Invariant($"--threads={Math.Min(4, Environment.ProcessorCount)}")
        }));
}
