namespace TaskWave;

sealed class PreciseTimer : IDisposable
{
    readonly IntPtr _handle;
    readonly bool _coarse;

    public PreciseTimer()
    {
        const uint HighResolution = 2, AllAccess = 0x1F0003;
        _handle = Native.CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess);
        if (_handle != IntPtr.Zero) return;
        _handle = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 0, AllAccess);
        _coarse = Native.timeBeginPeriod(1) == 0;
    }

    public void Wait(double seconds)
    {
        long due = -(long)(seconds * 10_000_000);
        if (due >= 0) return;
        if (_handle != IntPtr.Zero && Native.SetWaitableTimer(_handle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            Native.WaitForSingleObject(_handle, uint.MaxValue);
        else
            Thread.Sleep(TimeSpan.FromTicks(-due));
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) Native.CloseHandle(_handle);
        if (_coarse) Native.timeEndPeriod(1);
    }
}
