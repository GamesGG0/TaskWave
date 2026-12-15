using System.Diagnostics;

namespace TaskWave;

sealed class WaveHistory
{
    const int BlockSize = 32;
    public const int MaxSeconds = 60;
    public const double BlocksPerSecond = (double)AudioCapture.SampleRate / BlockSize;
    const int Capacity = (MaxSeconds + 2) * AudioCapture.SampleRate / BlockSize;

    readonly float[] _min = new float[Capacity];
    readonly float[] _max = new float[Capacity];
    float _partialMin, _partialMax;
    int _partialCount;
    long _lastReal, _paddedUntil;

    public long Blocks { get; private set; }

    public void Add(float sample)
    {
        _partialMin = MathF.Min(_partialMin, sample);
        _partialMax = MathF.Max(_partialMax, sample);
        if (++_partialCount < BlockSize) return;

        int i = (int)(Blocks % Capacity);
        _min[i] = _partialMin;
        _max[i] = _partialMax;
        Blocks++;
        _partialMin = _partialMax = 0;
        _partialCount = 0;
    }

    public void PadSilence()
    {
        if (Stopwatch.GetElapsedTime(_lastReal).TotalSeconds < 0.1) return;
        double seconds = Math.Min(Stopwatch.GetElapsedTime(_paddedUntil).TotalSeconds, MaxSeconds);
        for (int n = (int)(seconds * AudioCapture.SampleRate); n > 0; n--) Add(0);
        _paddedUntil = Stopwatch.GetTimestamp();
    }

    public void MarkRealData() => _lastReal = _paddedUntil = Stopwatch.GetTimestamp();

    public void Columns(double end, double blocksPerColumn, Span<float> min, Span<float> max)
    {
        long last = (long)(end / blocksPerColumn) - 1;
        for (int x = 0; x < min.Length; x++)
        {
            long column = last - (min.Length - 1 - x);
            long from = (long)(column * blocksPerColumn);
            long to = Math.Max(from + 1, (long)((column + 1) * blocksPerColumn));
            float lo = 0, hi = 0;
            for (long b = Math.Max(from, Math.Max(0, Blocks - Capacity)); b < Math.Min(to, Blocks); b++)
            {
                int i = (int)(b % Capacity);
                lo = MathF.Min(lo, _min[i]);
                hi = MathF.Max(hi, _max[i]);
            }
            min[x] = lo;
            max[x] = hi;
        }
    }
}
