namespace TaskWave;

sealed class Mood
{
    static readonly float[] Major = [6.35f, 2.23f, 3.48f, 2.33f, 4.38f, 4.09f, 2.52f, 5.19f, 2.39f, 3.66f, 2.29f, 2.88f];
    static readonly float[] Minor = [6.33f, 2.68f, 3.52f, 5.38f, 2.60f, 3.53f, 2.54f, 4.75f, 3.98f, 2.69f, 3.34f, 3.17f];

    static readonly (float L, float C, float H)[][] Scary =
    [
        [(0.5f, 0.17f, 25), (0.38f, 0.13f, 305), (0.62f, 0.15f, 135)],
        [(0.45f, 0.15f, 300), (0.48f, 0.17f, 15), (0.62f, 0.15f, 45)],
        [(0.55f, 0.15f, 140), (0.38f, 0.08f, 200), (0.52f, 0.18f, 25)],
    ];

    static readonly (float L, float C, float H)[][] Happy =
    [
        [(0.88f, 0.15f, 95), (0.78f, 0.13f, 350), (0.8f, 0.11f, 225)],
        [(0.82f, 0.11f, 55), (0.85f, 0.11f, 165), (0.78f, 0.11f, 305)],
        [(0.76f, 0.14f, 355), (0.9f, 0.14f, 105), (0.82f, 0.11f, 195)],
    ];

    const int Features = 14;
    readonly float[] _chroma = new float[12], _short = new float[Features], _long = new float[Features], _now = new float[Features];
    readonly Tone[] _shown = new Tone[3], _from = new Tone[3];
    Tone[]? _target;
    bool _hasShown, _hasFrom, _pending, _first = true;
    float _heard, _since = 100, _fade = 1, _decide = -1, _darkness = 0.5f, _noveltyMean, _noveltyVariance;
    int _scary, _happy;

    public float Darkness => _darkness;
    public int Sections { get; private set; }

    public void Update(Pitch pitch, float[] profile, Pulse pulse, float dt)
    {
        _fade = Math.Min(1, _fade + dt / 1.5f);
        _since += dt;
        if (_decide > 0 && (_decide -= dt) <= 0) Choose();
        if (pulse.Power < 0.04f) return;

        Span<float> chroma = stackalloc float[12];
        float total = 0, register = 0, keyed = 0;
        for (int k = 0; k < Pitch.Keys; k++)
        {
            float v = pitch.Key[k];
            chroma[(Pitch.FirstKey + k) % 12] += v;
            register += k * v;
            keyed += v;
        }
        for (int i = 0; i < 12; i++) total += chroma[i];
        float centroid = 0, weight = 0;
        for (int b = 0; b < profile.Length; b++) { centroid += b * profile[b]; weight += profile[b]; }
        centroid = weight > 0 ? centroid / weight / Math.Max(1, profile.Length - 1) : 0.5f;
        float low = keyed > 0.05f ? 1 - register / keyed / (Pitch.Keys - 1) : 0.5f;

        float slow = 1 - MathF.Exp(-dt / 1.2f);
        for (int i = 0; i < 12; i++)
        {
            float v = total > 0.01f ? chroma[i] / total : 1 / 12f;
            _chroma[i] += (v - _chroma[i]) * slow;
            _now[i] = v;
        }
        _now[12] = centroid * 3;
        _now[13] = MathF.Min(1, pulse.Power) * 2;

        bool seeding = _heard < 1;
        _heard += dt;
        float fast = 1 - MathF.Exp(-dt / 1.5f), lag = 1 - MathF.Exp(-dt / 10);
        float novelty = 0;
        for (int i = 0; i < Features; i++)
        {
            if (seeding) _short[i] = _long[i] = _now[i];
            _short[i] += (_now[i] - _short[i]) * fast;
            _long[i] += (_now[i] - _long[i]) * lag;
            novelty += MathF.Abs(_short[i] - _long[i]) * (i < 12 ? 1 : 1.5f);
        }

        float minor = Correlate(Minor) - Correlate(Major);
        float dark = Math.Clamp(0.5f + minor * 2.5f + (0.42f - centroid) * 1.2f + (low - 0.5f) * 0.8f, 0, 1);
        _darkness += (dark - _darkness) * (1 - MathF.Exp(-dt / 0.8f));

        float spread = MathF.Sqrt(MathF.Max(_noveltyVariance, 1e-4f));
        bool jump = _heard > 6 && novelty > _noveltyMean + 2.5f * spread && novelty > 0.25f;
        float learn = 1 - MathF.Exp(-dt / 20);
        float delta = MathF.Min(novelty, _noveltyMean + 2 * spread) - _noveltyMean;
        _noveltyMean += delta * learn;
        _noveltyVariance += (delta * delta - _noveltyVariance) * learn;

        if ((_first && _heard > 2) || (jump && _since > 8))
        {
            _first = false;
            _since = 0;
            _decide = 2.5f;
            Sections++;
        }
        if (_since < 2.5f)
            for (int i = 0; i < Features; i++) _long[i] = _short[i];
    }

    void Choose()
    {
        Tone[]? target = _darkness > 0.58f ? Build(Scary[_scary++ % Scary.Length])
            : _darkness < 0.42f ? Build(Happy[_happy++ % Happy.Length]) : null;
        _target = target;
        _pending = true;
        _fade = 0;
    }

    static Tone[] Build((float L, float C, float H)[] colors) =>
        [.. colors.Select(c => Oklab.FromLch(c.L, c.C, c.H, 1))];

    float Correlate(float[] profile)
    {
        float best = -1;
        for (int root = 0; root < 12; root++)
        {
            float meanA = 0, meanB = 0;
            for (int i = 0; i < 12; i++) { meanA += _chroma[(i + root) % 12]; meanB += profile[i]; }
            meanA /= 12; meanB /= 12;
            float top = 0, a2 = 0, b2 = 0;
            for (int i = 0; i < 12; i++)
            {
                float a = _chroma[(i + root) % 12] - meanA, b = profile[i] - meanB;
                top += a * b; a2 += a * a; b2 += b * b;
            }
            if (a2 > 1e-8f) best = MathF.Max(best, top / MathF.Sqrt(a2 * b2));
        }
        return best;
    }

    public void Apply(Color[] palette)
    {
        if (_pending)
        {
            _pending = false;
            _hasFrom = _hasShown;
            Array.Copy(_shown, _from, 3);
        }
        float t = _fade * _fade * (3 - 2 * _fade);
        for (int i = 0; i < 3; i++)
        {
            var basis = Oklab.ToTone(palette[i]);
            var from = _hasFrom ? _from[i] : basis;
            var to = _target?[i] ?? basis;
            var tone = new Tone(from.L + (to.L - from.L) * t, from.A + (to.A - from.A) * t, from.B + (to.B - from.B) * t, basis.Alpha);
            _shown[i] = tone;
            palette[i] = Oklab.ToColor(tone);
        }
        _hasShown = true;
    }
}
