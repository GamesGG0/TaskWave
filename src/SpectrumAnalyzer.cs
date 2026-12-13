namespace TaskWave;

sealed class SpectrumAnalyzer
{
    const int Size = 2048;
    const float MinHz = 40, MaxHz = 16000;
    const float HzPerBin = (float)AudioCapture.SampleRate / Size;

    readonly float[] _samples = new float[Size];
    readonly float[] _re = new float[Size];
    readonly float[] _im = new float[Size];
    readonly float[] _mag = new float[Size / 2];
    readonly float[] _window = new float[Size];
    float[] _levels = [];

    public SpectrumAnalyzer()
    {
        for (int i = 0; i < Size; i++)
            _window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (Size - 1));
    }

    public float[] Samples => _samples;
    public (float Low, float Mid, float High) Weights { get; set; } = (1, 1, 1);

    public void Analyze()
    {
        for (int i = 0; i < Size; i++) { _re[i] = _samples[i] * _window[i]; _im[i] = 0; }
        Fft(_re, _im);
        for (int i = 0; i < _mag.Length; i++)
            _mag[i] = MathF.Sqrt(_re[i] * _re[i] + _im[i] * _im[i]) * 4f / Size;
    }

    public float[] Bands(int count, float gainDb, float smoothing, float dt)
    {
        if (_levels.Length != count) _levels = new float[count];

        float attack = 1 - MathF.Exp(-dt / 0.005f);
        float release = 1 - MathF.Exp(-dt / (0.02f + smoothing * 0.45f));
        for (int b = 0; b < count; b++)
        {
            float target = Level(b, count, gainDb);
            _levels[b] += (target - _levels[b]) * (target > _levels[b] ? attack : release);
        }
        return _levels;
    }

    public void Profile(float[] dest, float gainDb)
    {
        for (int b = 0; b < dest.Length; b++) dest[b] = Level(b, dest.Length, gainDb);
    }

    public float EnergyDb(float loHz, float hiHz)
    {
        float sum = 0;
        for (int i = (int)(loHz / HzPerBin); i < Math.Min((int)MathF.Ceiling(hiHz / HzPerBin), _mag.Length); i++)
            sum += _mag[i] * _mag[i];
        return 10 * MathF.Log10(sum + 1e-12f);
    }

    public float Flatness(float loHz, float hiHz)
    {
        double logSum = 0, sum = 0;
        int from = (int)(loHz / HzPerBin), to = Math.Min((int)MathF.Ceiling(hiHz / HzPerBin), _mag.Length);
        for (int i = from; i < to; i++)
        {
            double power = (double)_mag[i] * _mag[i] + 1e-14;
            logSum += Math.Log(power);
            sum += power;
        }
        int count = Math.Max(1, to - from);
        return (float)(Math.Exp(logSum / count) / (sum / count));
    }

    float Level(int band, int count, float gainDb)
    {
        float lo = MinHz * MathF.Pow(MaxHz / MinHz, (float)band / count);
        float hi = MinHz * MathF.Pow(MaxHz / MinHz, (float)(band + 1) / count);
        float from = lo / HzPerBin, to = hi / HzPerBin;

        float peak = 0;
        if (to - from < 1)
        {
            float pos = (from + to) * 0.5f;
            int i = (int)pos;
            peak = _mag[i] + (_mag[i + 1] - _mag[i]) * (pos - i);
        }
        else
        {
            for (int i = (int)from; i < Math.Min((int)MathF.Ceiling(to), _mag.Length); i++)
                peak = MathF.Max(peak, _mag[i]);
        }

        float tilt = 3f * MathF.Log2(MathF.Sqrt(lo * hi) / 1000f);
        float db = 20 * MathF.Log10(peak + 1e-9f) + tilt + gainDb;
        return Math.Clamp((db + 60) / 55f * Emphasis.At(Weights, (band + 0.5f) / count), 0, 1);
    }

    internal static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            float angle = -2 * MathF.PI / len;
            float wr = MathF.Cos(angle), wi = MathF.Sin(angle);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float tr = re[b] * cr - im[b] * ci;
                    float ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                    (cr, ci) = (cr * wr - ci * wi, cr * wi + ci * wr);
                }
            }
        }
    }
}
