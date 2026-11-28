using System.Diagnostics;
using System.Runtime.InteropServices;
using WavCrusher.WavPack.IndexedFloat;

namespace WavCrusher.WinForms;

internal static class IndexedFloatPreviewAudio
{
    private const int FrameBytes = 8;

    public readonly record struct Result(long Frames, int Underruns);

    public static Task<Result> PlayAsync(string path, string decoder, long start, IProgress<long>? progress,
        CancellationToken token, long? frameLimit = null, bool muted = false, Action<ReadOnlyMemory<byte>>? inspect = null)
    {
        var completion = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(Play(path, decoder, start, progress, frameLimit, muted, inspect, token)); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { completion.SetCanceled(token); }
            catch (Exception e) { completion.SetException(e); }
        }) { IsBackground = true, Name = "WavCrusher indexed preview audio" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static Result Play(string path, string decoder, long start, IProgress<long>? progress,
        long? frameLimit, bool muted, Action<ReadOnlyMemory<byte>>? inspect, CancellationToken token)
    {
        using var source = IndexedFloatReader.Open(path, decoder, start, token);
        using var render = new Renderer(source.SampleRate);
        long end = Math.Min(source.TotalFrames, start + (frameLimit ?? source.TotalFrames));
        if (end <= start) throw new InvalidDataException("Empty playback window.");
        var pcm = new byte[render.Capacity * FrameBytes];
        int underruns = 0;
        bool starved = false;
        Fill(render.Capacity);
        token.ThrowIfCancellationRequested();
        render.Start();
        var clock = Stopwatch.StartNew();
        long lastUpdate = -100;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int pending = render.Pending;
            long now = clock.ElapsedMilliseconds;
            if (now - lastUpdate >= 100)
            {
                progress?.Report(source.PositionFrames - pending);
                lastUpdate = now;
            }
            if (pending == 0 && source.PositionFrames == end) break;
            if (pending == 0)
            {
                if (!starved) underruns++;
                starved = true;
            }
            else starved = false;
            Fill(render.Capacity - pending);
            if (token.WaitHandle.WaitOne(4)) token.ThrowIfCancellationRequested();
        }
        if (end == source.TotalFrames) source.Complete();
        progress?.Report(end);
        return new Result(end - start, underruns);

        void Fill(int available)
        {
            int n = (int)Math.Min(available, end - source.PositionFrames);
            if (n == 0) return;
            if (source.ReadFrames(pcm.AsSpan(0, n * FrameBytes)) != n)
                throw new EndOfStreamException("Indexed playback ended before the declared length.");
            inspect?.Invoke(pcm.AsMemory(0, n * FrameBytes));
            token.ThrowIfCancellationRequested();
            render.Write(pcm, n, muted);
        }
    }

    private sealed class Renderer : IDisposable
    {
        private readonly IDeviceEnumerator? enumerator;
        private readonly IAudioDevice? device;
        private readonly IAudioClient? client;
        private readonly IRenderClient? renderer;
        private bool started;

        public Renderer(int rate)
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), throwOnError: true)
                ?? throw new InvalidOperationException("Windows audio device enumeration is unavailable.");
            try
            {
                enumerator = (IDeviceEnumerator)(Activator.CreateInstance(enumeratorType)
                    ?? throw new InvalidOperationException("Could not find the Windows audio device enumerator."));
                Check(enumerator.GetDefaultAudioEndpoint(0, 1, out device));
                var iid = typeof(IAudioClient).GUID;
                Check(device.Activate(ref iid, 23, IntPtr.Zero, out object result));
                client = (IAudioClient)result;
                var wave = new FloatWave
                {
                    Tag = 65534, Channels = 2, Rate = rate, BytesPerSecond = rate * FrameBytes,
                    Align = FrameBytes, Bits = 32, Extra = 22, Valid = 32, ChannelsMask = 3,
                    Format = new Guid("00000003-0000-0010-8000-00AA00389B71")
                };
                IntPtr buffer = Marshal.AllocCoTaskMem(Marshal.SizeOf<FloatWave>());
                try
                {
                    Marshal.StructureToPtr(wave, buffer, false);
                    const uint AutoConvertPcm = 0x80000000, BetterResampling = 0x08000000;
                    Check(client.Initialize(0, AutoConvertPcm | BetterResampling, 2500000, 0, buffer, IntPtr.Zero));
                }
                finally { Marshal.FreeCoTaskMem(buffer); }
                Check(client.GetBufferSize(out uint frames));
                if (frames == 0 || frames > 2 * rate) throw new InvalidDataException("Unexpected Windows audio buffer size.");
                Capacity = (int)frames;
                iid = typeof(IRenderClient).GUID;
                Check(client.GetService(ref iid, out result));
                renderer = (IRenderClient)result;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int Capacity { get; }

        public int Pending
        {
            get { Check(client!.GetCurrentPadding(out uint frames)); return (int)frames; }
        }

        public void Start()
        {
            Check(client!.Start());
            started = true;
        }

        public void Write(byte[] bytes, int frames, bool muted)
        {
            Check(renderer!.GetBuffer((uint)frames, out IntPtr data));
            bool copied = false;
            try
            {
                Marshal.Copy(bytes, 0, data, frames * FrameBytes);
                copied = true;
            }
            finally
            {
                const uint Silent = 2;
                Check(renderer.ReleaseBuffer((uint)frames, muted || !copied ? Silent : 0));
            }
        }

        public void Dispose()
        {
            if (started && client is not null) _ = client.Stop();
            Release(renderer);
            Release(client);
            Release(device);
            Release(enumerator);
        }

        private static void Release(object? value)
        {
            if (value is not null) _ = Marshal.ReleaseComObject(value);
        }

        private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct FloatWave
    {
        public ushort Tag, Channels;
        public int Rate, BytesPerSecond;
        public ushort Align, Bits, Extra, Valid;
        public uint ChannelsMask;
        public Guid Format;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IntPtr collection);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IAudioDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object value);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int share, uint flags, long duration, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int mode, IntPtr format, out IntPtr alternate);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object value);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }
}
