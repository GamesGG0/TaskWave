namespace TaskWave;

sealed class Pulse
{
    public float Power { get; private set; }
    public float Strength { get; private set; }
    public float Kick { get; private set; }
    public float Snare { get; private set; }
    public float Hat { get; private set; }
    public float Shimmer { get; private set; }
    public float Noise { get; private set; }
    public float Beat { get; private set; }
    public float Flash { get; private set; }
    public float DrumKick { get; private set; }
    public float DrumSnare { get; private set; }
    public float HatHit { get; private set; }
    public float BarSnare { get; private set; }
    public float BarHat { get; private set; }

    readonly Onset _kick = new(40, 150, -50, 0.15);
    readonly Onset _snare = new(1500, 5000, -54, 0.1);
    readonly Onset _hat = new(7000, 16000, -56, 0.06);
    readonly Onset _drumKick = new(40, 150, -50, 0.15);
    readonly Onset _drumSnare = new(1500, 5000, -54, 0.1);
    readonly Onset _hatHit = new(7000, 16000, -56, 0.06);
    readonly Onset _barSnare = new(1500, 5000, -54, 0.1);
    readonly Onset _barHat = new(7000, 16000, -56, 0.06);
    double _time;
    float _recent, _average;

    public void Reseed() => _average = _recent;

    public static float Sense(int value) => MathF.Pow(Math.Clamp(value, 0, 300) / 100f, 2);

    public void Layers(SpectrumAnalyzer spectrum, float gainDb, float dt, float drums, float hats, float bars)
    {
        bool tonal = Tonal(spectrum);
        DrumKick = drums > 0 ? _drumKick.Detect(spectrum, gainDb, dt, _time, drums) : 0;
        DrumSnare = drums > 0 && !tonal ? _drumSnare.Detect(spectrum, gainDb, dt, _time, drums) : 0;
        HatHit = hats > 0 ? _hatHit.Detect(spectrum, gainDb, dt, _time, hats) : 0;
        BarSnare = bars > 0 && !tonal ? _barSnare.Detect(spectrum, gainDb, dt, _time, bars) : 0;
        BarHat = bars > 0 ? _barHat.Detect(spectrum, gainDb, dt, _time, bars) : 0;
    }

    static bool Tonal(SpectrumAnalyzer spectrum)
    {
        float low = spectrum.EnergyDb(40, 150), mid = spectrum.EnergyDb(1500, 5000), high = spectrum.EnergyDb(7000, 16000);
        return spectrum.Flatness(1500, 5000) < 0.3f || mid < high - 10 || mid < low - 35;
    }

    public void Update(SpectrumAnalyzer spectrum, float[] profile, float gainDb, float dt)
    {
        _time += dt;
        Kick = _kick.Detect(spectrum, gainDb, dt, _time);
        Snare = _snare.Detect(spectrum, gainDb, dt, _time);
        Hat = _hat.Detect(spectrum, gainDb, dt, _time);

        if (Snare > 0 && Tonal(spectrum)) Snare = 0;
        float high = spectrum.EnergyDb(7000, 16000);

        float shimmer = Math.Clamp((high + gainDb + 55) / 35, 0, 1);
        Shimmer += (shimmer - Shimmer) * (1 - MathF.Exp(-dt / 0.08f));
        float hiss = Math.Clamp((spectrum.Flatness(2000, 16000) - 0.33f) / 0.2f, 0, 1)
            * Math.Clamp((spectrum.EnergyDb(2000, 16000) + gainDb + 45) / 20, 0, 1);
        Noise += (hiss - Noise) * (1 - MathF.Exp(-dt / (hiss > Noise ? 0.5f : 0.25f)));

        float sum = 0, weights = 0;
        for (int b = 0; b < profile.Length; b++)
        {
            float weight = 0.5f + (float)b / (profile.Length - 1);
            sum += weight * profile[b] * profile[b];
            weights += weight;
        }
        float loud = MathF.Sqrt(sum / weights);
        Power += (loud - Power) * (1 - MathF.Exp(-dt / (loud > Power ? 0.03f : 0.35f)));
        _recent += (Power - _recent) * (1 - MathF.Exp(-dt / 0.6f));
        if (Power > 0.05f) _average += (Power - _average) * (1 - MathF.Exp(-dt / MathF.Min(12, 0.5f + 0.25f * (float)_time)));
        Strength = 0.5f * Math.Clamp((_recent - 0.2f) / 0.25f, 0, 1) + 0.5f * Math.Clamp(0.5f + (_recent - _average) / 0.08f, 0, 1);
        Beat = MathF.Max(Beat * MathF.Exp(-dt / 0.2f), Kick);
        Flash = MathF.Max(Flash * MathF.Exp(-dt / 0.12f), Kick);
    }

    sealed class Onset(float loHz, float hiHz, float floorDb, double gap)
    {
        float _low = float.NaN, _typical = 2;
        bool _armed = true;
        double _last = double.NegativeInfinity;

        public float Detect(SpectrumAnalyzer spectrum, float gainDb, float dt, double time, float sensitivity = 1)
        {
            float floor = floorDb - 6 * MathF.Log2(sensitivity);
            float db = MathF.Max(spectrum.EnergyDb(loHz, hiHz) + gainDb, floor - 12);
            if (float.IsNaN(_low)) _low = db;
            float rise = db - _low;
            float threshold = MathF.Max(6, 2.5f * _typical) / MathF.Sqrt(sensitivity);
            bool hit = _armed && rise > threshold && db > floor && time - _last > gap;

            if (_armed && !hit) _typical += (MathF.Max(rise, 0) - _typical) * (1 - MathF.Exp(-dt));
            if (hit) _armed = false;
            else if (rise < threshold * 0.5f) _armed = true;
            _low += (db - _low) * (1 - MathF.Exp(-dt / (db < _low ? 0.05f : 0.15f)));

            if (!hit) return 0;
            _last = time;
            return Math.Clamp((rise - threshold) / 12 + 0.4f, 0, 1);
        }
    }
}
