using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TaskWave;

sealed class AudioCapture : IDisposable
{
    public const int SampleRate = 48000;

    public WaveHistory History { get; } = new();
    public Action? Sound { get; set; }

    readonly float[] _ring = new float[1 << 16];
    long _written, _lastDataTicks, _lastSoundTicks;
    readonly object _lock = new();
    readonly Thread _thread;
    volatile bool _running = true;

    public AudioCapture()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "audio", Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public bool Read(float[] dest, double delay)
    {
        lock (_lock)
        {
            double age = Stopwatch.GetElapsedTime(_lastDataTicks).TotalSeconds;
            if (age > 0.2 + delay)
            {
                Array.Clear(dest);
                return false;
            }
            long end = _written - (long)Math.Clamp((delay - age) * SampleRate, 0, _ring.Length - dest.Length);
            float peak = 0;
            for (int i = 0; i < dest.Length; i++)
            {
                long index = end - dest.Length + i;
                dest[i] = index < 0 ? 0 : _ring[(int)(index & (_ring.Length - 1))];
                peak = MathF.Max(peak, MathF.Abs(dest[i]));
            }
            return peak > 0.0001f || Stopwatch.GetElapsedTime(_lastSoundTicks).TotalSeconds < delay;
        }
    }

    public long Written { get { lock (_lock) return _written; } }

    public int Copy(long from, Span<float> dest, out long written, out long ticks)
    {
        lock (_lock)
        {
            (written, ticks) = (_written, _lastDataTicks);
            int count = (int)Math.Clamp(_written - from, 0, dest.Length);
            for (int i = 0; i < count; i++)
            {
                long index = from + i;
                dest[i] = index < 0 || index < _written - _ring.Length ? 0 : _ring[(int)(index & (_ring.Length - 1))];
            }
            return count;
        }
    }

    void Run()
    {
        while (_running)
        {
            try { CaptureDefaultDevice(); }
            catch (Exception e) { Debug.WriteLine(e); }
            if (_running) Thread.Sleep(500);
        }
    }

    void CaptureDefaultDevice()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        IntPtr format = IntPtr.Zero;
        using var ready = new AutoResetEvent(false);
        using var timer = new PreciseTimer();
        try
        {
            device = DefaultDevice(enumerator);
            string id = DeviceId(device);

            var wf = new WaveFormatEx
            {
                FormatTag = 3, Channels = 2, SamplesPerSec = SampleRate,
                BitsPerSample = 32, BlockAlign = 8, AvgBytesPerSec = SampleRate * 8,
            };
            format = Marshal.AllocHGlobal(Marshal.SizeOf<WaveFormatEx>());
            Marshal.StructureToPtr(wf, format, false);

            const int Loopback = 0x00020000;
            const int EventCallback = 0x00040000;
            const int AutoConvert = unchecked((int)0x80000000);
            const int SrcQuality = 0x08000000;
            client = Activate(device);
            bool events = client.Initialize(0, Loopback | EventCallback | AutoConvert | SrcQuality, 2_000_000, 0, format, IntPtr.Zero) == 0
                && client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()) == 0;
            if (!events)
            {
                Marshal.ReleaseComObject(client);
                client = Activate(device);
                Check(client.Initialize(0, Loopback | AutoConvert | SrcQuality, 2_000_000, 0, format, IntPtr.Zero));
            }

            var iid = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref iid, out object c));
            capture = (IAudioCaptureClient)c;
            Check(client.Start());

            var buffer = new float[SampleRate * 2];
            long lastDeviceCheck = Stopwatch.GetTimestamp();
            while (_running)
            {
                if (events) ready.WaitOne(20);
                else timer.Wait(0.003);
                Check(capture.GetNextPacketSize(out int packet));
                while (packet > 0)
                {
                    Check(capture.GetBuffer(out IntPtr data, out int frames, out int flags, out _, out _));
                    int n = Math.Min(frames, buffer.Length / 2);
                    if ((flags & 2) != 0) Array.Clear(buffer, 0, n * 2);
                    else Marshal.Copy(data, buffer, 0, n * 2);
                    Check(capture.ReleaseBuffer(frames));
                    Push(buffer, n);
                    Check(capture.GetNextPacketSize(out packet));
                }

                if (Stopwatch.GetElapsedTime(lastDeviceCheck).TotalSeconds > 1.5)
                {
                    lastDeviceCheck = Stopwatch.GetTimestamp();
                    var current = DefaultDevice(enumerator);
                    bool changed = DeviceId(current) != id;
                    Marshal.ReleaseComObject(current);
                    if (changed) break;
                }
            }
            client.Stop();
        }
        finally
        {
            if (format != IntPtr.Zero) Marshal.FreeHGlobal(format);
            if (capture != null) Marshal.ReleaseComObject(capture);
            if (client != null) Marshal.ReleaseComObject(client);
            if (device != null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    void Push(float[] interleaved, int frames)
    {
        float peak = 0;
        lock (_lock)
        lock (History)
        {
            long now = Stopwatch.GetTimestamp();
            double gap = Stopwatch.GetElapsedTime(_lastDataTicks, now).TotalSeconds - (double)frames / SampleRate;
            if (gap > 0.05)
                for (long n = (long)Math.Min(gap * SampleRate, _ring.Length); n > 0; n--)
                    _ring[(int)(_written++ & (_ring.Length - 1))] = 0;

            History.PadSilence();
            for (int i = 0; i < frames; i++)
            {
                float mono = (interleaved[i * 2] + interleaved[i * 2 + 1]) * 0.5f;
                _ring[(int)(_written++ & (_ring.Length - 1))] = mono;
                History.Add(mono);
                peak = MathF.Max(peak, MathF.Abs(mono));
            }
            History.MarkRealData();
            _lastDataTicks = now;
            if (peak > 0.0001f) _lastSoundTicks = now;
        }
        if (peak > 0.0001f) Sound?.Invoke();
    }

    static IAudioClient Activate(IMMDevice device)
    {
        var iid = typeof(IAudioClient).GUID;
        Check(device.Activate(ref iid, 23, IntPtr.Zero, out object o));
        return (IAudioClient)o;
    }

    static IMMDevice DefaultDevice(IMMDeviceEnumerator e)
    {
        Check(e.GetDefaultAudioEndpoint(0, 0, out IMMDevice d));
        return d;
    }

    static string DeviceId(IMMDevice d)
    {
        Check(d.GetId(out string id));
        return id;
    }

    static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    public void Dispose()
    {
        _running = false;
        _thread.Join(1000);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormatEx
    {
        public short FormatTag, Channels;
        public int SamplesPerSec, AvgBytesPerSec;
        public short BlockAlign, BitsPerSample, Size;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out int frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out int frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpcPosition);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }
}
