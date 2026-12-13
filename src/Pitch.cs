namespace TaskWave;

sealed class Pitch
{
    public const int FirstKey = 48, Keys = 48;
    const int Size = 4096, FirstBass = 28, BassNotes = 32;
    const float HzPerBin = (float)AudioCapture.SampleRate / Size;

    readonly float[] _samples = new float[Size];
    readonly float[] _re = new float[Size];
    readonly float[] _im = new float[Size];
    readonly float[] _mag = new float[Size / 2];
    readonly float[] _window = new float[Size];
    readonly float[] _db = new float[Keys];
    readonly int[] _edge = new int[Keys + 1];

    public float[] Samples => _samples;
    public float[] Key { get; } = new float[Keys];
    public float Bass { get; private set; }
    public float BassLevel { get; private set; }

    public Pitch()
    {
        for (int i = 0; i < Size; i++)
            _window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (Size - 1));
        for (int n = 0; n <= Keys; n++)
            _edge[n] = (int)MathF.Ceiling(Hz(n - 0.5f) / HzPerBin);
    }

    static float Hz(float key) => 440 * MathF.Pow(2, (FirstKey + key - 69) / 12f);

    public void Analyze(float gainDb, float dt)
    {
        for (int i = 0; i < Size; i++) { _re[i] = _samples[i] * _window[i]; _im[i] = 0; }
        SpectrumAnalyzer.Fft(_re, _im);
        for (int i = 0; i < _mag.Length; i++)
            _mag[i] = MathF.Sqrt(_re[i] * _re[i] + _im[i] * _im[i]) * 4f / Size;

        float loudest = float.NegativeInfinity;
        for (int n = 0; n < Keys; n++)
        {
            float peak = 0;
            for (int i = _edge[n]; i < _edge[n + 1]; i++) peak = MathF.Max(peak, _mag[i]);
            if (_edge[n] == _edge[n + 1])
            {
                float pos = Hz(n) / HzPerBin;
                int i = (int)pos;
                peak = _mag[i] + (_mag[i + 1] - _mag[i]) * (pos - i);
            }
            _db[n] = 20 * MathF.Log10(peak + 1e-9f) + gainDb;
            loudest = MathF.Max(loudest, _db[n]);
        }

        float attack = 1 - MathF.Exp(-dt / 0.02f), release = 1 - MathF.Exp(-dt / 0.25f);
        for (int n = 0; n < Keys; n++)
        {
            float left = n > 0 ? _db[n - 1] : float.NegativeInfinity;
            float right = n < Keys - 1 ? _db[n + 1] : float.NegativeInfinity;
            float around = ((n > 1 ? _db[n - 2] : _db[n]) + (n < Keys - 2 ? _db[n + 2] : _db[n])) / 2;
            bool tone = _db[n] >= left && _db[n] >= right && _db[n] - around > 3;
            float target = tone ? Math.Clamp((_db[n] - loudest + 18) / 18, 0, 1) * Math.Clamp((_db[n] + 60) / 24, 0, 1) : 0;
            Key[n] += (target - Key[n]) * (target > Key[n] ? attack : release);
        }

        int lo = (int)(38 / HzPerBin), hi = (int)(250 / HzPerBin), best = lo;
        float top = 0;
        for (int i = lo; i <= hi; i++)
        {
            float score = _mag[i] + 0.5f * _mag[2 * i] + 0.33f * _mag[3 * i];
            if (score > top) { top = score; best = i; }
        }
        float level = Math.Clamp((20 * MathF.Log10(top + 1e-9f) + gainDb + 50) / 40, 0, 1);
        if (level > 0.05f && best > lo && best < hi)
        {
            float a = MathF.Log(_mag[best - 1] + 1e-9f), b = MathF.Log(_mag[best] + 1e-9f), c = MathF.Log(_mag[best + 1] + 1e-9f);
            float shift = a - 2 * b + c < 0 ? Math.Clamp(0.5f * (a - c) / (a - 2 * b + c), -0.5f, 0.5f) : 0;
            float note = 69 + 12 * MathF.Log2((best + shift) * HzPerBin / 440);
            Bass = Math.Clamp((note - FirstBass) / (BassNotes - 1), 0, 1);
        }
        BassLevel += (level - BassLevel) * (level > BassLevel ? attack : release);
    }
}
