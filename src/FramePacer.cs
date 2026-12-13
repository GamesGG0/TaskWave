using System.Buffers.Binary;
using System.Diagnostics;

namespace TaskWave;

sealed class FramePacer : NativeWindow, IDisposable
{
    const int WM_FRAME = 0x8001;

    readonly Func<bool> _frame;
    readonly IntPtr _window;
    readonly Thread _thread;
    readonly AutoResetEvent _wake = new(false);
    readonly byte[] _timing = new byte[292];
    volatile bool _running = true;
    volatile float _drawSeconds = 0.002f;
    int _pending;

    public volatile bool Idle;
    public volatile int Fps = 60;

    public FramePacer(Func<bool> frame)
    {
        _frame = frame;
        CreateHandle(new CreateParams { Parent = Native.HWND_MESSAGE });
        _window = Handle;
        _thread = new Thread(Run) { IsBackground = true, Name = "frames", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Wake() => _wake.Set();

    void Run()
    {
        using var timer = new PreciseTimer();
        long last = 0;
        while (_running)
        {
            if (Idle) _wake.WaitOne(100);
            else
            {
                last = Next(last);
                timer.Wait((last - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency);
            }
            if (_running && Interlocked.Exchange(ref _pending, 1) == 0 && !Native.PostMessage(_window, WM_FRAME, IntPtr.Zero, IntPtr.Zero))
                Volatile.Write(ref _pending, 0);
        }
    }

    long Next(long last)
    {
        double frequency = Stopwatch.Frequency;
        long now = Stopwatch.GetTimestamp();
        double frame = frequency / Math.Max(1, Fps);
        if (!VBlank(out long vblank, out long refresh))
            return (long)Math.Max(now, last + frame);

        int every = Math.Max(1, (int)Math.Round(frame / refresh));
        double lead = Math.Min(Math.Max(_drawSeconds * 1.5 + 0.0015, 0.002) * frequency, refresh * 0.5);
        double earliest = Math.Max(now + 0.0005 * frequency, last + (every - 0.5) * refresh);
        double k = Math.Ceiling((earliest + lead - vblank) / refresh);
        return (long)(vblank + k * refresh - lead);
    }

    bool VBlank(out long vblank, out long refresh)
    {
        BinaryPrimitives.WriteInt32LittleEndian(_timing, _timing.Length);
        bool ok = Native.DwmGetCompositionTimingInfo(IntPtr.Zero, _timing) == 0;
        refresh = BinaryPrimitives.ReadInt64LittleEndian(_timing.AsSpan(12));
        vblank = BinaryPrimitives.ReadInt64LittleEndian(_timing.AsSpan(28));
        return ok && Stopwatch.Frequency / (double)Math.Max(1, refresh) is > 20 and < 1000;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg != WM_FRAME) { base.WndProc(ref m); return; }
        Volatile.Write(ref _pending, 0);
        long start = Stopwatch.GetTimestamp();
        if (_frame()) _drawSeconds += ((float)Stopwatch.GetElapsedTime(start).TotalSeconds - _drawSeconds) * 0.1f;
    }

    public void Dispose()
    {
        _running = false;
        _wake.Set();
        bool stopped = _thread.Join(500);
        DestroyHandle();
        if (stopped) _wake.Dispose();
    }
}
