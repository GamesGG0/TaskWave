namespace TaskWave;

sealed class Pitch
{
    public const int FirstKey = 48, Keys = 48;
    const int Size = 4096, Half = Size / 2, FirstBass = 28, BassNotes = 32;
    const int Lowest = 24, Candidates = FirstKey + Keys - Lowest, Harmonics = 12, Checked = 6, Needed = 4, MostNotes = 8, Bands = 16, Ranked = 32;
    const float HzPerBin = (float)AudioCapture.SampleRate / Size, Bottom = 40, Top = 5500;
    const int TopBin = (int)(Top / HzPerBin), Bins = TopBin + 2;
    const float Loose = 0.0204f, Tight = 0.01f, Stretch = 0.0004f, FloorRank = 0.3f, Depth = 60, Prominence = 8, Ramp = 10;
    const float Confidence = 0.75f, Weakest = 0.45f, Share = 0.5f, Memory = 6, Pure = 0.8f, Alone = 0.1f, Decay = 60, Dim = 0.2f, FullAt = 0.8f;

    static readonly int KeyBin = (int)(Hz(-0.5f) / HzPerBin);

    readonly float[] _samples = new float[Size];
    readonly float[] _window = new float[Size];
    readonly float[] _re = new float[Half];
    readonly float[] _im = new float[Half];
    readonly float[] _cos = new float[Bins];
    readonly float[] _sin = new float[Bins];
    readonly float[] _mag = new float[Bins];
    readonly float[] _db = new float[Bins];
    readonly float[] _lastDb = new float[Bins];
    readonly float[] _hz = new float[Bins];
    readonly float[] _amp = new float[Bins];
    readonly float[] _floor = new float[Bins];
    readonly float[] _sure = new float[Bins];
    readonly float[] _value = new float[Bins];
    readonly int[] _stamp = new int[Bins];
    readonly int[] _bandOf = new int[Bins];
    readonly float[] _bandMix = new float[Bins];
    readonly int[] _bandFrom = new int[Bands], _bandTo = new int[Bands];
    readonly float[] _band = new float[Bands];
    readonly float[] _ranked = new float[Ranked];
    readonly float[] _f0 = new float[Candidates];
    readonly int[] _reach = new int[Candidates];
    readonly float[] _weight = new float[Candidates * Harmonics];
    readonly float[] _spread = new float[Harmonics];
    readonly int[] _hits = new int[Candidates * Harmonics];
    readonly float[] _score = new float[Candidates];
    readonly float[] _confidence = new float[Candidates];
    readonly bool[] _taken = new bool[Candidates];
    readonly bool[] _stale = new bool[Candidates];
    readonly float[] _picked = new float[Keys];
    float _reference, _total, _dt;
    int _round;
    bool _lone;

    public float[] Samples => _samples;
    public float[] Key { get; } = new float[Keys];
    public float Bass { get; private set; }
    public float BassLevel { get; private set; }

    public Pitch()
    {
        for (int i = 0; i < Size; i++)
            _window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (Size - 1));
        for (int k = 0; k < Bins; k++)
        {
            _cos[k] = MathF.Cos(2 * MathF.PI * k / Size);
            _sin[k] = MathF.Sin(2 * MathF.PI * k / Size);
        }
        for (int h = 0; h < Harmonics; h++) _spread[h] = MathF.Sqrt(1 + Stretch * (h + 1) * (h + 1));
        for (int c = 0; c < Candidates; c++)
        {
            _f0[c] = Hz(Lowest + c - FirstKey);
            for (int h = 1; h <= Harmonics; h++)
            {
                _weight[c * Harmonics + h - 1] = (_f0[c] + 52) / (h * _f0[c] + 320);
                if (h * _f0[c] <= Top) _reach[c] = h;
            }
        }
        float span = MathF.Log2(Top / Bottom);
        for (int b = 0; b < Bands; b++)
        {
            float center = Bottom * MathF.Pow(2, span * b / (Bands - 1)) / HzPerBin;
            _bandFrom[b] = Math.Max(1, Math.Min((int)(center / MathF.Sqrt(2)), (int)center - 3));
            _bandTo[b] = Math.Min(Bins, Math.Max((int)(center * MathF.Sqrt(2)), (int)center + 4));
        }
        for (int k = 0; k < Bins; k++)
        {
            float u = Math.Clamp(MathF.Log2(MathF.Max(k, 1) * HzPerBin / Bottom) / span * (Bands - 1), 0, Bands - 1.001f);
            _bandOf[k] = (int)u;
            _bandMix[k] = u - (int)u;
        }
    }

    static float Hz(float key) => 440 * MathF.Pow(2, (FirstKey + key - 69) / 12f);

    public void Analyze(float gainDb, float dt)
    {
        Array.Copy(_db, _lastDb, Bins);
        _dt = dt;
        for (int m = 0; m < Half; m++)
        {
            _re[m] = _samples[2 * m] * _window[2 * m];
            _im[m] = _samples[2 * m + 1] * _window[2 * m + 1];
        }
        SpectrumAnalyzer.Fft(_re, _im);
        for (int k = 0; k < Bins; k++)
        {
            int j = (Half - k) & (Half - 1);
            float sumRe = _re[k] + _re[j], sumIm = _im[k] - _im[j], diffRe = _re[k] - _re[j], diffIm = _im[k] + _im[j];
            float re = sumRe + _cos[k] * diffIm - _sin[k] * diffRe, im = sumIm - _cos[k] * diffRe - _sin[k] * diffIm;
            _mag[k] = MathF.Sqrt(re * re + im * im) * 2f / Size;
            _db[k] = 20 * MathF.Log10(_mag[k] + 1e-9f);
        }
        FindPeaks();

        Array.Clear(_taken);
        Array.Clear(_stale);
        Array.Clear(_picked);
        _lone = false;
        for (int c = 0; c < Candidates; c++) Match(c);
        float first = 0, keyTop = 0;
        for (int round = 0; round < MostNotes;)
        {
            int best = -1;
            for (int c = 0; c < Candidates; c++)
                if (!_taken[c] && _confidence[c] >= Confidence && _score[c] > (best < 0 ? 0 : _score[best])) best = c;
            if (best >= 0 && _stale[best])
            {
                _stale[best] = false;
                Match(best);
                continue;
            }
            if (best < 0 || _score[best] < first * Weakest || _score[best] < Share * _reference)
            {
                if (_lone) break;
                _lone = true;
                for (int c = 0; c < Candidates; c++)
                    if (!_taken[c]) { _stale[c] = false; Match(c); }
                continue;
            }
            round++;
            float top = _score[best];
            first = MathF.Max(first, top);
            _taken[best] = true;
            float loudest = Remove(best);
            int key = Lowest + best - FirstKey;
            if (key < 0) continue;
            _picked[key] = top * Math.Clamp((20 * MathF.Log10(loudest + 1e-9f) + gainDb + 60) / 24, 0, 1);
            keyTop = MathF.Max(keyTop, top);
        }
        _reference = MathF.Max(first, _reference * MathF.Exp(-dt / Memory));

        float attack = 1 - MathF.Exp(-dt / 0.02f), release = 1 - MathF.Exp(-dt / 0.25f);
        for (int n = 0; n < Keys; n++)
        {
            float target = keyTop > 0 ? Math.Clamp((_picked[n] / keyTop - Dim) / (FullAt - Dim), 0, 1) : 0;
            Key[n] += (target - Key[n]) * (target > Key[n] ? attack : release);
        }

        int lo = (int)(38 / HzPerBin), hi = (int)(250 / HzPerBin), deepest = lo;
        float most = 0;
        for (int i = lo; i <= hi; i++)
        {
            float score = _mag[i] + 0.5f * _mag[2 * i] + 0.33f * _mag[3 * i];
            if (score > most) { most = score; deepest = i; }
        }
        float level = Math.Clamp((20 * MathF.Log10(most + 1e-9f) + gainDb + 50) / 40, 0, 1);
        if (level > 0.05f && deepest > lo && deepest < hi)
        {
            float a = MathF.Log(_mag[deepest - 1] + 1e-9f), b = MathF.Log(_mag[deepest] + 1e-9f), c = MathF.Log(_mag[deepest + 1] + 1e-9f);
            float shift = a - 2 * b + c < 0 ? Math.Clamp(0.5f * (a - c) / (a - 2 * b + c), -0.5f, 0.5f) : 0;
            float note = 69 + 12 * MathF.Log2((deepest + shift) * HzPerBin / 440);
            Bass = Math.Clamp((note - FirstBass) / (BassNotes - 1), 0, 1);
        }
        BassLevel += (level - BassLevel) * (level > BassLevel ? attack : release);
    }

    void FindPeaks()
    {
        for (int b = 0; b < Bands; b++)
        {
            int from = _bandFrom[b], to = _bandTo[b], step = (to - from + Ranked - 1) / Ranked, n = 0;
            for (int k = from; k < to; k += step) _ranked[n++] = _db[k];
            var ranked = _ranked.AsSpan(0, n);
            ranked.Sort();
            _band[b] = ranked[(int)(n * FloorRank)];
        }
        float ceiling = float.NegativeInfinity;
        _total = 0;
        for (int k = KeyBin; k <= TopBin; k++)
        {
            ceiling = MathF.Max(ceiling, _db[k]);
            _total += _mag[k] * _mag[k];
        }
        for (int k = 2; k <= TopBin; k++)
        {
            _value[k] = 0;
            if (_mag[k] <= _mag[k - 1] || _mag[k] < _mag[k + 1]) continue;
            int band = _bandOf[k];
            float floor = MathF.Max(_band[band] + (_band[band + 1] - _band[band]) * _bandMix[k], ceiling - Depth);
            float a = _db[k - 1], b = _db[k], c = _db[k + 1], bend = a - 2 * b + c;
            float shift = bend < 0 ? Math.Clamp(0.5f * (a - c) / bend, -0.5f, 0.5f) : 0;
            float level = b - 0.25f * (a - c) * shift, sure = MathF.Min(1, (level - floor - Prominence) / Ramp);
            if (sure <= 0) continue;
            _floor[k] = floor;
            _hz[k] = (k + shift) * HzPerBin;
            _amp[k] = MathF.Exp(level * 0.115129255f);
            _sure[k] = sure;
            _value[k] = sure * MathF.Exp(level * 0.038376418f);
        }
    }

    void Match(int c)
    {
        float f0 = _f0[c], anchor = 0, sum = 0, sure = 0, weights = 0;
        int found = 0, at = c * Harmonics;
        bool keyed = Lowest + c >= FirstKey;
        Array.Fill(_hits, -1, at, Harmonics);
        _score[c] = 0;
        _confidence[c] = 0;
        for (int h = 1; h <= Harmonics; h++)
        {
            float center = h * (anchor > 0 ? anchor : f0);
            if (center > Top) break;
            float g = _weight[at + h - 1], tolerance = anchor > 0 ? Tight : Loose, best = 0;
            if (h <= Checked) weights += g;
            float lo = center * (1 - tolerance), hi = center * (1 + tolerance) * _spread[h - 1];
            int hit = -1;
            for (int k = Math.Max(2, (int)(lo / HzPerBin)); k <= Math.Min(TopBin, (int)(hi / HzPerBin) + 1); k++)
                if (_value[k] > best && _hz[k] >= lo && _hz[k] <= hi) { best = _value[k]; hit = k; }
            if (hit < 0)
            {
                if (h == 1 && keyed) return;
                continue;
            }
            _hits[at + h - 1] = hit;
            if (h == 1) anchor = _hz[hit];
            sum += g * best;
            if (h <= Checked) sure += g * _sure[hit];
            found++;
        }
        float confidence = found >= (keyed ? Math.Min(Needed, _reach[c]) : 2) && weights > 0 ? sure / weights : 0;
        if (keyed && _lone && confidence < Confidence && Lone(_hits[at])) confidence = _sure[_hits[at]];
        if (confidence <= 0) return;
        _confidence[c] = confidence;
        _score[c] = sum;
    }

    bool Lone(int k) =>
        _sure[k] >= Pure && _amp[k] * _amp[k] >= Alone * _total
        && _db[k] - MathF.Max(_lastDb[k - 1], MathF.Max(_lastDb[k], _lastDb[k + 1])) >= -Decay * _dt;

    float Remove(int c)
    {
        int at = c * Harmonics, reference = -1;
        float loudest = 0, steepest = 0, rolloff = 0;
        _round++;
        for (int h = 0; h < Harmonics; h++)
        {
            int k = _hits[at + h];
            if (k < 0) continue;
            loudest = MathF.Max(loudest, _amp[k]);
            if (reference < 0) { reference = h; continue; }
            if (h >= Checked) continue;
            float slope = MathF.Log(_amp[_hits[at + reference]] / _amp[k]) / MathF.Log((h + 1f) / (reference + 1));
            if (slope > steepest) (rolloff, steepest) = (steepest, slope);
            else if (slope > rolloff) rolloff = slope;
        }
        rolloff = Math.Clamp(rolloff > 0 ? rolloff : steepest > 0 ? steepest : 1, 0.3f, 3f);
        float origin = reference >= 0 ? _amp[_hits[at + reference]] : 0;
        for (int h = 0; h < Harmonics; h++)
        {
            int k = _hits[at + h];
            if (k < 0) continue;
            float own = h == reference ? _amp[k] : MathF.Min(_amp[k], origin * MathF.Pow((h + 1f) / (reference + 1), -rolloff));
            float left = MathF.Sqrt(MathF.Max(0, _amp[k] * _amp[k] - own * own));
            _amp[k] = left;
            _sure[k] = Math.Clamp((20 * MathF.Log10(left + 1e-9f) - _floor[k] - Prominence) / Ramp, 0, 1);
            _value[k] = _sure[k] * MathF.Cbrt(left);
            _stamp[k] = _round;
        }
        for (int other = 0; other < Candidates; other++)
        {
            if (_taken[other] || _stale[other] || _score[other] <= 0) continue;
            int from = other * Harmonics;
            for (int h = 0; h < Harmonics; h++)
            {
                int k = _hits[from + h];
                if (k >= 0 && _stamp[k] == _round) { _stale[other] = true; break; }
            }
        }
        return loudest;
    }
}
