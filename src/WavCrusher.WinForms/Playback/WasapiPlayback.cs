using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WavCrusher.WavPack.Playback;

namespace WavCrusher.WinForms.Playback;

internal sealed class PlaybackSession
{
    private const int BlockFrames = 2048;
    private const int SignalFrames = 256;

    private readonly object signalGate = new();
    private readonly byte[] signalWindow = new byte[SignalFrames * 8];
    private long signalTime;
    private long signalVersion;
    private int signalFrames;
    private long position;
    private int underruns;
    public volatile bool Paused;
    public volatile bool Muted;
    public volatile int Volume = 80;
    public volatile PlaybackInfo? Info;
    public long Position => Interlocked.Read(ref position);
    public int Underruns => Volatile.Read(ref underruns);

    public Task PlayAsync(string path, string decoder, long offset, long? total, CancellationToken token) =>
        Task.Factory.StartNew(() => Play(path, decoder, offset, total, token),
            token, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Play(string path, string decoder, long offset, long? total, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var source = PcmSource.Open(path, decoder, offset, total, linked.Token);
        var voicing = new PlaybackVoicing(source.Format);
        int blockBytes = BlockFrames * source.Format.FrameBytes;
        int outputFrameBytes = voicing.OutputFormat.FrameBytes;
        int bufferedBlocks = Math.Max(8, (source.Format.SampleRate + BlockFrames - 1) / BlockFrames);
        using var queue = new BlockingCollection<DecodedBlock>(boundedCapacity: bufferedBlocks);
        var recycled = new ConcurrentQueue<DecodedBlock>();
        var decode = Task.Factory.StartNew(() =>
        {
            try
            {
                while (true)
                {
                    if (!recycled.TryDequeue(out var block))
                        block = new DecodedBlock(new byte[blockBytes], new byte[BlockFrames * outputFrameBytes], 0);
                    int count = source.ReadFrames(block.Samples!, linked.Token) * source.Format.FrameBytes;
                    if (count == 0)
                        break;
                    voicing.Process(block.Samples.AsSpan(0, count), block.RenderSamples.AsSpan());
                    queue.Add(block with { Bytes = count }, linked.Token);
                }
                source.Complete(linked.Token);
            }
            finally
            {
                queue.CompleteAdding();
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        IntPtr audioScheduling = IntPtr.Zero;
        try
        {
            using var output = new WasapiOutput(voicing.OutputFormat);
            uint taskIndex = 0;
            audioScheduling = AvSetMmThreadCharacteristicsW("Audio", ref taskIndex);
            Interlocked.Exchange(ref position, offset);
            Info = new PlaybackInfo(source.Format, source.TotalFrames, output.MixDescription);
            long framesToPlay = source.TotalFrames - offset;
            int startThreshold = Math.Max(1, Math.Min(output.Capacity / 2, source.Format.SampleRate / 12));
            long submitted = 0;
            bool running = false;
            bool starving = false;
            int volume = -1;
            bool muted = false;
            DecodedBlock pending = default;
            int pendingOffset = 0;

            while (!token.IsCancellationRequested)
            {
                if (decode.IsFaulted)
                    decode.GetAwaiter().GetResult();

                if (volume != Volume || muted != Muted)
                {
                    volume = Volume;
                    muted = Muted;
                    output.SetVolume(volume, muted);
                }

                int padding = output.Padding;
                Interlocked.Exchange(ref position, offset + submitted - padding);
                if (queue.IsCompleted && pending.Samples is null && padding == 0)
                {
                    decode.GetAwaiter().GetResult();
                    return;
                }

                if (Paused)
                {
                    if (running)
                        output.Stop();
                    running = false;
                    Thread.Sleep(10);
                    continue;
                }

                // An empty endpoint is an underrun if there are still frames left to submit,
                // even when the decoder queue is healthy and only the render thread lagged.
                if (running && padding == 0 && submitted < framesToPlay)
                {
                    if (!starving)
                        Interlocked.Increment(ref underruns);
                    starving = true;
                }
                else
                {
                    starving = false;
                }

                int writable = output.Capacity - padding;
                while (writable > 0 && (pending.Samples is not null || queue.TryTake(out pending)))
                {
                    int frames = Math.Min(writable, (pending.Bytes - pendingOffset) / source.Format.FrameBytes);
                    int bytes = frames * source.Format.FrameBytes;
                    int outputOffset = pendingOffset / source.Format.FrameBytes * outputFrameBytes;
                    output.Write(pending.RenderSamples!, outputOffset, frames, frames * outputFrameBytes);
                    CaptureSignal(pending.Samples!, pendingOffset, frames, source.Format.FrameBytes);
                    submitted += frames;
                    writable -= frames;
                    pendingOffset += bytes;
                    if (pendingOffset == pending.Bytes)
                    {
                        recycled.Enqueue(pending);
                        pending = default;
                        pendingOffset = 0;
                    }
                }

                if (!running && (output.Capacity - writable >= startThreshold ||
                    (queue.IsCompleted && output.Capacity != writable)))
                {
                    output.Start();
                    running = true;
                }
                Thread.Sleep(5);
            }
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            if (audioScheduling != IntPtr.Zero)
                AvRevertMmThreadCharacteristics(audioScheduling);
            linked.Cancel();
            try { decode.GetAwaiter().GetResult(); }
            catch (Exception) when (decode.IsFaulted || decode.IsCanceled) { /* The render loop reports decode faults. */ }
        }
    }

    // Visualization is best effort: the audio thread never waits for the UI to read a sample.
    private void CaptureSignal(byte[] samples, int offset, int frames, int frameBytes)
    {
        long now = Stopwatch.GetTimestamp();
        if (now - signalTime < Stopwatch.Frequency / 24 || frameBytes > 8 || !Monitor.TryEnter(signalGate))
            return;

        try
        {
            signalFrames = Math.Min(frames, SignalFrames);
            samples.AsSpan(offset + (frames - signalFrames) * frameBytes, signalFrames * frameBytes).CopyTo(signalWindow);
            signalTime = now;
            signalVersion++;
        }
        finally
        {
            Monitor.Exit(signalGate);
        }
    }

    public bool TryReadSignal(Span<byte> destination, ref long version, out int frames)
    {
        lock (signalGate)
        {
            frames = signalFrames;
            if (frames == 0 || signalVersion == version)
                return false;
            signalWindow.CopyTo(destination);
            version = signalVersion;
            return true;
        }
    }

    private readonly record struct DecodedBlock(byte[]? Samples, byte[]? RenderSamples, int Bytes);

    [DllImport("avrt.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr AvSetMmThreadCharacteristicsW(string taskName, ref uint taskIndex);

    [DllImport("avrt.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr taskHandle);
}

internal sealed record PlaybackInfo(PcmFormat Format, long TotalFrames, string Output);

internal sealed class WasapiOutput : IDisposable
{
    private static readonly Guid EnumeratorId = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private readonly IAudioClient client;
    private IAudioRenderClient? render;
    private ISimpleAudioVolume? volume;
    private bool started;

    public WasapiOutput(PcmFormat source)
    {
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorId, true)!)!;
        try
        {
            enumerator.GetDefaultAudioEndpoint(0, 1, out var device);
            try
            {
                Guid id = typeof(IAudioClient).GUID;
                device.Activate(in id, 23, IntPtr.Zero, out var activated);
                client = (IAudioClient)activated;
            }
            finally { Marshal.ReleaseComObject(device); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }

        try
        {
            client.GetMixFormat(out var mixPointer);
            try
            {
                var mix = Marshal.PtrToStructure<WaveFormat>(mixPointer);
                int bits = mix.Tag == 0xFFFE && mix.Extra >= 22
                    ? Marshal.ReadInt16(mixPointer, 18)
                    : mix.Bits;
                bool floating = mix.Tag == 3 || (mix.Tag == 0xFFFE && mix.Extra >= 22 &&
                    Marshal.PtrToStructure<Guid>(IntPtr.Add(mixPointer, 24)) == PcmSource.FloatSubtype);
                MixDescription = FormattableString.Invariant(
                    $"Windows shared mix: {bits}-bit {(floating ? "float" : "PCM")} / {mix.Rate / 1000d:0.###} kHz / {mix.Channels} ch");
            }
            finally { Marshal.FreeCoTaskMem(mixPointer); }

            var format = new WaveFormatExtensible
            {
                Header = new WaveFormat
                {
                    Tag = 0xFFFE, Channels = (ushort)source.Channels, Rate = (uint)source.SampleRate,
                    AverageBytes = (uint)(source.SampleRate * source.FrameBytes),
                    Alignment = (ushort)source.FrameBytes, Bits = (ushort)source.Bits, Extra = 22
                },
                ValidBits = (ushort)source.ValidBits,
                Mask = source.ChannelMask,
                Subtype = source.IsFloat ? PcmSource.FloatSubtype : PcmSource.PcmSubtype
            };

            // Shared mode, with Windows sample-rate conversion and channel mixing if necessary.
            client.Initialize(0, 0x88000000u, 3_000_000, 0, in format, IntPtr.Zero);
            client.GetBufferSize(out var frames);
            Capacity = checked((int)frames);
            var renderId = typeof(IAudioRenderClient).GUID;
            client.GetService(in renderId, out var renderService);
            render = (IAudioRenderClient)renderService;
            var volumeId = typeof(ISimpleAudioVolume).GUID;
            client.GetService(in volumeId, out var volumeService);
            volume = (ISimpleAudioVolume)volumeService;
        }
        catch { Dispose(); throw; }
    }

    public int Capacity { get; }
    public string MixDescription { get; }
    public int Padding { get { client.GetCurrentPadding(out var frames); return (int)frames; } }

    public void SetVolume(int percent, bool mute)
    {
        volume!.SetMasterVolume(percent / 100f, IntPtr.Zero);
        volume.SetMute(mute, IntPtr.Zero);
    }

    public void Start() { client.Start(); started = true; }
    public void Stop() { client.Stop(); started = false; }

    public void Write(byte[] samples, int offset, int frames, int bytes)
    {
        render!.GetBuffer((uint)frames, out var destination);
        Marshal.Copy(samples, offset, destination, bytes);
        render.ReleaseBuffer((uint)frames, 0);
    }

    public void Dispose()
    {
        if (started)
        {
            try { Stop(); }
            catch (COMException) { /* An unplugged device can already be gone. */ }
        }
        if (volume is not null)
            Marshal.ReleaseComObject(volume);
        if (render is not null)
            Marshal.ReleaseComObject(render);
        Marshal.ReleaseComObject(client);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag;
        public ushort Channels;
        public uint Rate;
        public uint AverageBytes;
        public ushort Alignment;
        public ushort Bits;
        public ushort Extra;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatExtensible
    {
        public WaveFormat Header;
        public ushort ValidBits;
        public uint Mask;
        public Guid Subtype;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(in Guid iid, uint context, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(int mode, uint flags, long buffer, long period, in WaveFormatExtensible format, IntPtr session);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        void IsFormatSupported(int mode, IntPtr format, out IntPtr closestFormat);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioRenderClient
    {
        void GetBuffer(uint frames, out IntPtr data);
        void ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, IntPtr context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
    }
}
