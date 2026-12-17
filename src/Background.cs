using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace TaskWave;

sealed class Background : IDisposable
{
    public const int Bands = 32;
    const int GlowColumns = 48, MaxStreaks = 10, MaxRipples = 3;
    const int Drums = 0, Bass = 1, Keys = 2, Hats = 3, Notes = 4;
    static readonly float[] Kernel = [1 / 16f, 4 / 16f, 6 / 16f, 4 / 16f, 1 / 16f];

    readonly Random _random = new();
    readonly List<Streak> _streaks = [];
    readonly List<Ripple> _ripples = [];
    readonly float[] _glow = new float[GlowColumns];
    readonly float[] _glowFrequency = new float[GlowColumns];
    readonly Color[] _glowColor = new Color[GlowColumns];
    readonly Tone[] _glowTone = new Tone[GlowColumns];
    readonly int[] _edgePixels = new int[GlowColumns], _flashPixels = new int[GlowColumns * 2];
    readonly Palette _palette = new();
    Cell[] _live = [], _spark = [], _fast = [], _slow = [];
    float[] _axis = [], _keyLevel = [], _emission = [], _blurred = [];
    int[] _noteFrom = [], _noteTo = [];
    int[] _frame = [], _glowPixels = [], _spillPixels = [], _edgeRow = [], _streakRow = [], _rowEven = [], _rowOdd = [];
    int[] _shade = [], _haloPixels = [], _halo = [];
    int _columns, _rows, _tile = 16, _width;
    (int Columns, bool Mirror, int Position) _layout;
    (int Width, int Tile, int Alpha, bool Checker, int Level) _floor;
    (float Low, float Mid, float High) _emphasis = (1, 1, 1);
    float _drums = 1, _bassGain = 1, _keys = 1, _hats = 1, _static = 1, _bars = 1, _drumSense = 1, _bassSense = 1, _keySense = 1, _hatSense = 1;
    float _dim, _flash, _kickLift, _bright = 1, _scale = 1, _reach, _power, _beat, _strength, _bass, _bassHold, _bassFlash, _sinceBurst;
    float _high, _highAverage, _treble, _lift = 1, _noise;
    bool _fromLeft = true;
    Bitmap? _frameMap;

    record struct Ripple(float Age, float Strength);
    struct Streak { public float X, Speed, Strength; public int Direction; public bool Thin; }
    struct Cell { public float Heat; public int Source; }

    public Mood? Mood { get; set; }

    public void Reseed() => _highAverage = 0;

    public void Step(Size area, float scale, Settings s, Pulse pulse, Pitch pitch, float[] profile, float hue, float time, float dt)
    {
        _palette.Update(s, hue, time, Mood);
        _emphasis = Emphasis.Of(s);
        _scale = scale;
        _width = area.Width;
        _tile = Math.Max(3, (int)MathF.Round(Math.Clamp(s.TileSize, 4, 48) * scale));
        int columns = Math.Max(1, (area.Width + _tile - 1) / _tile);
        int rows = Math.Max(1, (area.Height + _tile - 1) / _tile);
        if (columns != _columns || rows != _rows)
        {
            (_columns, _rows) = (columns, rows);
            _live = new Cell[columns * rows];
            _spark = new Cell[columns * rows];
            _fast = new Cell[columns * rows];
            _slow = new Cell[columns * rows];
            _shade = new int[columns * rows];
            _haloPixels = new int[columns * rows];
            _emission = new float[columns * rows * 3];
            _blurred = new float[columns * rows * 3];
        }
        Layout(s);
        StepTreble(profile, dt);
        _noise = Math.Clamp(pulse.Noise * Pulse.Sense(s.StaticSensitivity), 0, 1);
        (_drumSense, _bassSense, _keySense, _hatSense) =
            (Pulse.Sense(s.DrumSensitivity), Pulse.Sense(s.BassSensitivity), Pulse.Sense(s.PianoSensitivity), Pulse.Sense(s.HatSensitivity));

        float spark = MathF.Exp(-dt / 0.018f), fast = MathF.Exp(-dt / 0.1f), slow = MathF.Exp(-dt / 0.3f);
        for (int i = 0; i < _live.Length; i++)
        {
            _live[i].Heat = 0;
            _spark[i].Heat *= spark;
            _fast[i].Heat *= fast;
            _slow[i].Heat *= slow;
        }

        static float Gain(int v) => Math.Clamp(v, 0, 300) / 100f;
        (_drums, _bassGain, _keys, _hats, _static, _bars) =
            (Gain(s.DrumTiles), Gain(s.BassTiles), Gain(s.PianoTiles), Gain(s.HatTiles), Gain(s.StaticTiles), Gain(s.BarStrength));
        if (s.BackgroundTiles)
        {
            StepDrums(pulse, dt);
            StepBass(pulse, pitch, dt);
            StepKeys(pitch);
            StepStatic(pulse, dt);
        }
        else _ripples.Clear();

        if (s.BackgroundBars) StepStreaks(s, pulse, dt);
        else _streaks.Clear();

        StepGlow(pulse, profile, dt);
        _strength = Bloom.Sensitive(s, pulse.Strength);
        float amount = Math.Clamp(s.BassFlash, -300, 300) / 100f;
        _kickLift = MathF.Max(0, amount);
        _flash = MathF.Min(3, _kickLift * pulse.Flash * _emphasis.Low);
        _dim = MathF.Min(1, MathF.Max(0, -amount) * pulse.Flash * _emphasis.Low);
    }

    void Layout(Settings s)
    {
        bool mirror = Mirrored(s);
        var key = (_columns, mirror, mirror ? s.MirrorPosition : 0);
        if (key == _layout && _axis.Length == _columns) return;
        _layout = key;
        float Frequency(float x) => mirror ? Renderer.FrequencyAt(x, s) : x;

        _axis = new float[_columns];
        _noteFrom = new int[_columns];
        _noteTo = new int[_columns];
        _keyLevel = new float[_columns];
        float step = 0;
        for (int c = 0; c < _columns; c++)
        {
            float a = Frequency((float)c / _columns), b = Frequency((c + 1f) / _columns);
            _axis[c] = Frequency((c + 0.5f) / _columns);
            _noteFrom[c] = Math.Min((int)MathF.Round(MathF.Min(a, b) * Pitch.Keys), Pitch.Keys - 1);
            _noteTo[c] = Math.Clamp((int)MathF.Round(MathF.Max(a, b) * Pitch.Keys) - 1, _noteFrom[c], Pitch.Keys - 1);
            step = MathF.Max(step, MathF.Abs(b - a));
        }
        _reach = MathF.Max(0.04f, 1.6f * step);
        for (int c = 0; c < GlowColumns; c++) _glowFrequency[c] = Frequency((c + 0.5f) / GlowColumns);
    }

    static bool Mirrored(Settings s) => s.Mirror && s.Style is VisualStyle.Barras or VisualStyle.Montaña;

    void StepTreble(float[] profile, float dt)
    {
        int from = profile.Length * 2 / 3;
        float high = 0;
        for (int b = from; b < profile.Length; b++) high += profile[b];
        high /= profile.Length - from;
        _high += (high - _high) * (1 - MathF.Exp(-dt / (high > _high ? 0.03f : 0.25f)));
        if (_highAverage <= 0) _highAverage = high > 0.02f ? high : 0;
        else if (_high > 0.02f) _highAverage += (_high - _highAverage) * (1 - MathF.Exp(-dt / 4));
        float treble = _high < 0.02f ? 0
            : 0.45f * Math.Clamp((_high - 0.15f) / 0.5f, 0, 1) + 0.55f * Math.Clamp(0.5f + (_high - _highAverage) / 0.2f, 0, 1);
        _treble += (treble - _treble) * (1 - MathF.Exp(-dt / (treble > _treble ? 0.05f : 0.3f)));
        _lift = 0.25f + 0.75f * _treble * _treble;
    }

    static float Loud(Pulse pulse, float sensitivity) => Math.Clamp((pulse.Strength - 0.75f + 0.12f * MathF.Log2(sensitivity)) / 0.15f, 0, 1);

    void StepDrums(Pulse pulse, float dt)
    {
        if (pulse.DrumKick > 0)
        {
            if (_ripples.Count >= MaxRipples) _ripples.RemoveAt(0);
            _ripples.Add(new Ripple(0, (0.6f + 0.5f * _kickLift) * pulse.DrumKick * _emphasis.Low));
        }

        float cx = (_columns - 1) / 2f, cy = (_rows - 1) / 2f;
        float speed = MathF.Max(700 * _scale / _tile, _columns / 0.9f), width = MathF.Max(1.5f, 30 * _scale / _tile);
        foreach (var ripple in _ripples)
        {
            float radius = ripple.Age * speed, fade = ripple.Strength * MathF.Exp(-ripple.Age / 0.35f);
            for (int c = 0; c < _columns; c++)
                for (int r = 0; r < _rows; r++)
                {
                    float d = (MathF.Sqrt((c - cx) * (c - cx) + (r - cy) * (r - cy)) - radius) / width;
                    float v = _drums * fade * MathF.Exp(-d * d);
                    Light(_live, c, r, v, Drums);
                    Light(_fast, c, r, 0.25f * v, Drums);
                }
        }
        float loud = Loud(pulse, _drumSense);
        if (pulse.DrumSnare > 0 && loud > 0) Scatter(_fast, 0.18f * pulse.DrumSnare * loud * _emphasis.Mid * MathF.Min(1, _drums), (0.8f + 0.2f * pulse.DrumSnare) * _drums, Drums);

        for (int i = _ripples.Count - 1; i >= 0; i--)
        {
            var ripple = _ripples[i] with { Age = _ripples[i].Age + dt };
            if (ripple.Age > 1) _ripples.RemoveAt(i);
            else _ripples[i] = ripple;
        }
    }

    void StepBass(Pulse pulse, Pitch pitch, float dt)
    {
        _bassHold = pulse.Kick > 0 ? 0.15f : _bassHold - dt;
        if (_bassHold <= 0) _bass += (pitch.Bass - _bass) * (1 - MathF.Exp(-dt / 0.04f));
        _bassFlash = MathF.Max(_bassFlash * MathF.Exp(-dt / 0.15f), MathF.Min(1, pulse.Kick * _bassSense));
        float level = MathF.Min(1, pitch.BassLevel * _bassSense), light = (0.3f * level + 0.4f * _bassFlash) * _emphasis.Low * _bassGain;
        for (int c = 0; c < _columns; c++)
        {
            float distance = MathF.Abs(_axis[c] - _bass) / _reach;
            if (light > 0.02f)
            {
                float near = Math.Clamp(1 - distance / 6, 0, 1);
                Light(_live, c, 0, light * (0.12f + 0.88f * near * near), Bass);
            }
            if (level < 0.02f || distance >= 1) continue;
            for (int r = 0; r < _rows; r++)
            {
                float v = 0.45f * _bassGain * _emphasis.Low * (1 - distance) * Math.Clamp(level * _rows * 1.15f - r, 0, 1);
                Light(_live, c, r, v, Bass);
                Light(_slow, c, r, 0.5f * v, Bass);
            }
        }
    }

    void StepKeys(Pitch pitch)
    {
        for (int c = 0; c < _columns; c++)
        {
            int note = _noteFrom[c];
            for (int n = note + 1; n <= _noteTo[c]; n++)
                if (pitch.Key[n] > pitch.Key[note]) note = n;
            float level = MathF.Min(1, pitch.Key[note] * _keySense), tilt = (0.7f + 0.6f * note / (Pitch.Keys - 1)) * _emphasis.Mid * _keys;
            bool struck = level - _keyLevel[c] > 0.2f;
            _keyLevel[c] = level;
            for (int r = 0; r < _rows; r++)
            {
                Light(_live, c, r, 0.6f * tilt * level * (1 - 0.35f * r / Math.Max(1, _rows - 1)), Notes + note);
                if (struck) Light(_fast, c, r, tilt, Notes + note);
            }
        }
    }

    void StepStatic(Pulse pulse, float dt)
    {
        float loud = Loud(pulse, _hatSense);
        if (pulse.HatHit > 0 && loud > 0) Scatter(_fast, 0.12f * pulse.HatHit * loud * _emphasis.High * MathF.Min(1, _hats), (0.75f + 0.25f * pulse.HatHit) * _hats, Hats);
        int count = _static <= 0 ? 0 : (int)(_columns * _rows * 3f * dt * _noise * _noise * MathF.Min(1, _static) + _random.NextSingle());
        for (int n = 0; n < count; n++)
        {
            int source = _random.Next(2) == 0 ? Drums : Hats;
            Light(_fast, _random.Next(_columns), _random.Next(_rows), (0.4f + 0.5f * _noise) * (0.7f + 0.3f * _random.NextSingle()) * _static, source);
        }
    }

    void Scatter(Cell[] layer, float fraction, float level, int source)
    {
        int count = (int)(_columns * _rows * fraction + _random.NextSingle());
        for (int n = 0; n < count; n++)
            Light(layer, _random.Next(_columns), _random.Next(_rows), level * (0.75f + 0.25f * _random.NextSingle()), source);
    }

    void Light(Cell[] layer, int c, int r, float level, int source)
    {
        ref var cell = ref layer[r * _columns + c];
        if (level > cell.Heat) cell = new Cell { Heat = level, Source = source };
    }

    void StepStreaks(Settings s, Pulse pulse, float dt)
    {
        _sinceBurst += dt;
        float burst = MathF.Max(pulse.BarSnare, pulse.BarHat);
        if (burst > 0 && _bars > 0 && _sinceBurst >= 0.05f)
        {
            _sinceBurst = 0;
            bool mirror = Mirrored(s), outward = s.MirrorPosition >= 50, thin = pulse.BarSnare <= 0;
            float travel = mirror && outward ? _width / 2f : _width;
            var streak = new Streak { Speed = travel / (0.22f - 0.1f * burst), Strength = burst * _bars * (thin ? _emphasis.High : _emphasis.Mid), Thin = thin };
            if (!mirror)
            {
                Launch(streak with { X = _fromLeft ? 0 : _width, Direction = _fromLeft ? 1 : -1 });
                _fromLeft = !_fromLeft;
            }
            else
            {
                Launch(streak with { X = outward ? _width / 2f : 0, Direction = outward ? -1 : 1 });
                Launch(streak with { X = outward ? _width / 2f : _width, Direction = outward ? 1 : -1 });
            }
        }

        for (int i = _streaks.Count - 1; i >= 0; i--)
        {
            var streak = _streaks[i];
            float from = streak.X;
            streak.X += streak.Direction * streak.Speed * dt;
            streak.Strength *= MathF.Exp(-dt / 0.6f);
            if (s.BackgroundTiles) HeatTiles(from, streak.X, (streak.Thin ? 0.3f : 0.5f) * streak.Strength, streak.Thin ? Hats : Drums);
            float trail = Trail(streak);
            if (streak.X < -trail || streak.X > _width + trail) _streaks.RemoveAt(i);
            else _streaks[i] = streak;
        }
    }

    void Launch(Streak streak)
    {
        if (_streaks.Count >= MaxStreaks) _streaks.RemoveAt(0);
        _streaks.Add(streak);
    }

    void HeatTiles(float from, float to, float heat, int source)
    {
        int first = Math.Max(0, (int)MathF.Floor(MathF.Min(from, to) / _tile));
        int last = Math.Min(_columns - 1, (int)MathF.Floor(MathF.Max(from, to) / _tile));
        for (int c = first; c <= last; c++)
        {
            float t = Math.Clamp(((c + 0.5f) * _tile - from) / (to - from), 0, 1);
            for (int r = 0; r < _rows; r++) Light(_spark, c, r, heat * (0.15f + 0.85f * t * t), source);
        }
    }

    float Trail(in Streak streak) => streak.Thin
        ? MathF.Max(_tile * 2, MathF.Min(streak.Speed * 0.012f, _width * 0.1f))
        : MathF.Max(_tile * 3, MathF.Min(streak.Speed * 0.02f, _width * 0.16f));

    void StepGlow(Pulse pulse, float[] profile, float dt)
    {
        float settle = 1 - MathF.Exp(-dt / 0.12f), drift = 1 - MathF.Exp(-dt / 0.6f);
        for (int c = 0; c < GlowColumns; c++)
        {
            float f = _glowFrequency[c] * (profile.Length - 1);
            int i = Math.Min((int)f, profile.Length - 2);
            float target = (profile[i] + (profile[i + 1] - profile[i]) * (f - i)) * (0.55f + 0.9f * _glowFrequency[c]);
            _glow[c] += (target - _glow[c]) * (1 - MathF.Exp(-dt / (target > _glow[c] ? 0.04f : 0.3f)));

            var blend = new Blend();
            int from = c * _columns / GlowColumns, to = Math.Max(from + 1, (c + 1) * _columns / GlowColumns);
            for (int x = from; x < to; x++)
                for (int row = 0; row < _rows; row++)
                {
                    int k = row * _columns + x;
                    Gather(_live[k]);
                    Gather(_spark[k]);
                    Gather(_fast[k]);
                    Gather(_slow[k]);
                }

            bool lit = blend.Weight > 0.15f;
            var color = lit ? Oklab.ToColor(blend.Result()) : _palette.Of(Notes + (int)(_glowFrequency[c] * (Pitch.Keys - 1)));
            _glowColor[c] = _glowColor[c].A == 0 ? color : Renderer.Mix(_glowColor[c], color, lit ? settle : drift);
            _glowTone[c] = Oklab.ToTone(_glowColor[c]);

            void Gather(in Cell cell)
            {
                if (cell.Heat >= 0.05f && !IsLight(cell.Source)) blend.Add(_palette.ToneOf(cell.Source), cell.Source == Bass ? 0.2f * cell.Heat : cell.Heat);
            }
        }
        _power = pulse.Power;
        _beat = pulse.Beat;
    }

    public int[] Frame => _frame;

    public Rectangle Draw(Rectangle area, int spill, Settings s)
    {
        if (area.Width <= 0 || area.Height <= 0 || _axis.Length != _columns) return Rectangle.Empty;
        int top = s.BackgroundGlow ? Math.Clamp(spill, 0, area.Y) : 0;
        _bright = Math.Clamp(s.BackgroundBrightness, 25, 200) / 100f * (1 - 0.85f * _dim);
        var full = Rectangle.FromLTRB(area.Left, area.Top - top, area.Right, area.Bottom);
        int w = full.Width, h = area.Height;
        if (_frame.Length != w * full.Height || _edgeRow.Length != w)
        {
            _frame = new int[w * full.Height];
            _edgeRow = new int[w];
            _streakRow = new int[w];
        }

        DrawFloor(s, w, h, top);
        if (s.BackgroundTiles)
        {
            ShadeTiles(h);
            DrawHalo(w, h, top);
            DrawTiles(w, h, top, s.BackgroundLines);
        }
        if (s.BackgroundBars) DrawStreaks(w, h, top);
        if (_flash > 0.01f) DrawFlash(w, h, top);
        if (s.BackgroundGlow) DrawGlow(w, h, top);
        return full;
    }

    public void Blit(Graphics g, Rectangle full)
    {
        if (_frameMap?.Size != full.Size)
        {
            _frameMap?.Dispose();
            _frameMap = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppPArgb);
        }
        Pixel.Blit(g, _frameMap, _frame, full);
    }

    void DrawFloor(Settings s, int w, int h, int top)
    {
        int alpha = Math.Clamp(s.BackgroundOpacity, 0, 100) * 255 / 100, level = (int)(_treble * 5);
        var key = (w, _tile, alpha, s.BackgroundTiles, level);
        if (key != _floor || _rowEven.Length != w)
        {
            _floor = key;
            _rowEven = new int[w];
            _rowOdd = new int[w];
            int dark = Pixel.Premultiply(Color.FromArgb(alpha, 1, 1, 3), 1);
            int light = s.BackgroundTiles ? Pixel.Premultiply(Color.FromArgb(alpha, 4 + level, 4 + level, 7 + level), 1) : dark;
            for (int x = 0; x < w; x++)
            {
                bool even = x / _tile % 2 == 0;
                _rowEven[x] = even ? light : dark;
                _rowOdd[x] = even ? dark : light;
            }
        }
        for (int y = 0; y < h; y++)
            ((h - 1 - y) / _tile % 2 == 0 ? _rowEven : _rowOdd).CopyTo(_frame, (top + y) * w);
    }

    void ShadeTiles(int h)
    {
        for (int r = 0; r < _rows; r++)
        {
            float y = 1 - (r + 0.5f) * _tile / h;
            for (int c = 0; c < _columns; c++)
                _shade[r * _columns + c] = TileColor(r * _columns + c, (c + 0.5f) / _columns, y, ((_rows - 1 - r) * _columns + c) * 3);
        }
    }

    int TileColor(int i, float x, float y, int emission)
    {
        if (MathF.Max(MathF.Max(_live[i].Heat, _spark[i].Heat), MathF.Max(_fast[i].Heat, _slow[i].Heat)) < 0.02f)
        {
            _emission[emission] = _emission[emission + 1] = _emission[emission + 2] = 0;
            return 0;
        }
        Span<Cell> cells = [_live[i], _spark[i], _fast[i], _slow[i]];
        for (int p = 0; p < cells.Length; p++)
            for (int q = p + 1; q < cells.Length; q++)
                if (cells[q].Heat > 0 && cells[q].Source == cells[p].Source)
                {
                    cells[p].Heat = MathF.Max(cells[p].Heat, cells[q].Heat);
                    cells[q].Heat = 0;
                }

        var blend = new Blend();
        Tone flash = default;
        float flashes = 0, strongest = 0;
        foreach (var cell in cells)
        {
            if (cell.Heat < 0.02f) continue;
            float k = cell.Heat * (cell.Source == Bass ? 0.5f + 0.5f * _lift : cell.Source == Drums ? MathF.Max(_lift, MathF.Min(1.5f, _kickLift)) : _lift);
            if (!IsLight(cell.Source)) blend.Add(_palette.Tone(cell.Source, x, y, cell.Heat), k);
            else
            {
                flashes += k;
                if (k > strongest) (strongest, flash) = (k, _palette.Tone(cell.Source, x, y, cell.Heat));
            }
        }
        float weight = blend.Weight + flashes;
        if (weight < 0.01f)
        {
            _emission[emission] = _emission[emission + 1] = _emission[emission + 2] = 0;
            return 0;
        }

        Tone tone;
        if (blend.Weight > 0)
        {
            float white = 0.75f * flashes / weight, hot = Math.Clamp((blend.Weight - 0.9f) * 0.4f, 0, 0.4f);
            tone = blend.Result().Lighten(white, 1 - 0.8f * white).Lighten(hot, 1 - 0.3f * hot);
        }
        else
        {
            var local = _glowTone[Math.Min(GlowColumns - 1, (int)(x * GlowColumns))];
            tone = new Tone(local.L + (flash.L - local.L) * 0.3f, local.A + (flash.A - local.A) * 0.3f,
                local.B + (flash.B - local.B) * 0.3f, local.Alpha + (flash.Alpha - local.Alpha) * 0.3f).Lighten(0.5f, 0.45f);
        }
        if (_bright > 1) tone = tone.Lighten((_bright - 1) * 0.35f, 1 - 0.3f * (_bright - 1));
        var (r, g, b) = Oklab.ToLinear(tone);
        float alpha = Math.Clamp(tone.Alpha, 0, 1), raw = 1 - MathF.Exp(-1.6f * weight);
        float level = MathF.Pow(Math.Clamp((raw - 0.12f) / 0.6f, 0, 1), 1.7f), light = level * level * level * alpha * _bright;
        if (level <= 0)
        {
            _emission[emission] = _emission[emission + 1] = _emission[emission + 2] = 0;
            return 0;
        }
        _emission[emission] = r * light;
        _emission[emission + 1] = g * light;
        _emission[emission + 2] = b * light;
        int a = (int)(MathF.Min(1, level * _bright) * alpha * 255);
        return (a << 24) | (Oklab.Encode(r) * a / 255 << 16) | (Oklab.Encode(g) * a / 255 << 8) | Oklab.Encode(b) * a / 255;
    }

    static bool IsLight(int source) => source is Drums or Hats;

    void DrawHalo(int w, int h, int top)
    {
        if (!_emission.AsSpan().ContainsAnyExcept(0f)) return;
        Spread(_emission, _blurred, 1, 0);
        Spread(_blurred, _emission, 1, 0);
        Spread(_emission, _blurred, 0, 1);
        float amount = (0.25f + 0.35f * _lift) * _bright;
        for (int k = 0; k < _haloPixels.Length; k++)
        {
            int r = Oklab.Encode(_blurred[k * 3] * amount), g = Oklab.Encode(_blurred[k * 3 + 1] * amount), b = Oklab.Encode(_blurred[k * 3 + 2] * amount);
            int a = Math.Max(r, Math.Max(g, b));
            _haloPixels[k] = a == 0 ? 0 : (a << 24) | (r << 16) | (g << 8) | b;
        }
        int hw = _columns * _tile, hh = _rows * _tile;
        if (hw == w && hh == h)
        {
            Pixel.Upscale(_haloPixels, _columns, _rows, _frame.AsSpan(top * w, w * h), w, h, Pixel.Mode.Screen);
            return;
        }
        if (_halo.Length < hw * hh) _halo = new int[hw * hh];
        Pixel.Upscale(_haloPixels, _columns, _rows, _halo, hw, hh);
        for (int y = 0; y < h; y++) Pixel.Screen(_frame.AsSpan((top + y) * w, w), _halo.AsSpan((hh - h + y) * hw, w));
    }

    void Spread(float[] from, float[] to, int dx, int dy)
    {
        int stride = _columns * 3;
        if (dy != 0)
        {
            for (int r = 0; r < _rows; r++)
            {
                int Row(int t) => Math.Clamp(r + t, 0, _rows - 1) * stride;
                Taps(from, Row(-2), Row(-1), Row(0), Row(1), Row(2), to, r * stride, stride);
            }
            return;
        }
        for (int r = 0; r < _rows; r++)
        {
            int row = r * stride;
            int inner = _columns >= 5 ? 2 : _columns;
            for (int c = 0; c < _columns; c++)
            {
                if (c == inner && c < _columns - 2)
                {
                    int start = row + c * 3, count = (_columns - 4) * 3;
                    Taps(from, start - 6, start - 3, start, start + 3, start + 6, to, start, count);
                    c = _columns - 3;
                    continue;
                }
                int Column(int t) => row + Math.Clamp(c + t, 0, _columns - 1) * 3;
                Taps(from, Column(-2), Column(-1), Column(0), Column(1), Column(2), to, row + c * 3, 3);
            }
        }
    }

    static void Taps(float[] from, int a, int b, int c, int d, int e, float[] to, int at, int count)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref float source = ref MemoryMarshal.GetArrayDataReference(from);
            ref float target = ref MemoryMarshal.GetArrayDataReference(to);
            var outer = Vector128.Create(Kernel[0]);
            var near = Vector128.Create(Kernel[1]);
            var center = Vector128.Create(Kernel[2]);
            for (; i <= count - 4; i += 4)
            {
                var sum = (Vector128.LoadUnsafe(ref source, (nuint)(a + i)) + Vector128.LoadUnsafe(ref source, (nuint)(e + i))) * outer
                    + (Vector128.LoadUnsafe(ref source, (nuint)(b + i)) + Vector128.LoadUnsafe(ref source, (nuint)(d + i))) * near
                    + Vector128.LoadUnsafe(ref source, (nuint)(c + i)) * center;
                sum.StoreUnsafe(ref target, (nuint)(at + i));
            }
        }
        for (; i < count; i++)
            to[at + i] = (from[a + i] + from[e + i]) * Kernel[0] + (from[b + i] + from[d + i]) * Kernel[1] + from[c + i] * Kernel[2];
    }

    void DrawTiles(int w, int h, int top, bool lines)
    {
        int inset = lines && _tile >= 6 ? 1 : 0, size = _tile - inset * 2;
        for (int r = 0; r < _rows; r++)
        {
            int bottom = top + h - r * _tile - inset, upper = Math.Max(top, bottom - size);
            if (bottom <= upper) continue;
            for (int c = 0; c < _columns; c++)
            {
                int color = _shade[r * _columns + c];
                if (color == 0) continue;
                int left = c * _tile + inset, right = Math.Min(w, left + size);
                for (int py = upper; py < bottom; py++)
                    for (int i = py * w + left, end = py * w + right; i < end; i++) _frame[i] = Pixel.Over(color, _frame[i]);
            }
        }
    }

    void DrawStreaks(int w, int h, int top)
    {
        foreach (var streak in _streaks)
        {
            var color = _palette.Glint(streak.Thin ? Hats : Drums, Math.Clamp(streak.X / w, 0, 1), 0.5f, streak.Strength);
            var core = Renderer.Mix(color, Color.FromArgb(color.A, Color.White), 0.5f);
            float peak = MathF.Min(1, 0.85f * MathF.Min(1, streak.Strength) * (0.35f + 0.65f * _lift) * _bright), trail = Trail(streak);
            float half = (streak.Thin ? MathF.Max(1, MathF.Round(2 * _scale)) : MathF.Max(2, _tile * 0.4f)) / 2;
            float back = streak.Direction > 0 ? streak.X - trail : streak.X - half;
            float ahead = streak.Direction > 0 ? streak.X + half : streak.X + trail;
            int from = Math.Max(0, (int)MathF.Floor(back)), to = Math.Min(w, (int)MathF.Ceiling(ahead));
            if (to <= from) continue;
            var row = _streakRow.AsSpan(from, to - from);
            for (int x = from; x < to; x++)
            {
                float d = x + 0.5f - streak.X, u = -d * streak.Direction / trail, fade = (1 - u) * (1 - u);
                row[x - from] = MathF.Abs(d) <= half ? Pixel.Premultiply(core, peak)
                    : u > 0 && u < 1 ? Pixel.Premultiply(color, peak * fade * fade) : 0;
            }
            for (int y = top; y < top + h; y++) Pixel.Screen(_frame.AsSpan(y * w + from, to - from), row);
        }
    }

    void DrawFlash(int w, int h, int top)
    {
        for (int c = 0; c < GlowColumns; c++)
        {
            var color = Oklab.ToColor(Oklab.ToTone(_palette.Glow(_glowColor[c], (c + 0.5f) / GlowColumns, 0.5f, 1)).Lighten(0.35f, 0.8f));
            _flashPixels[c] = Pixel.Premultiply(color, MathF.Min(0.6f, 0.22f * _flash * _bright));
            _flashPixels[GlowColumns + c] = Pixel.Premultiply(color, MathF.Min(0.9f, 0.55f * _flash * _bright));
        }
        Pixel.Upscale(_flashPixels, GlowColumns, 2, _frame.AsSpan(w * top, w * h), w, h, Pixel.Mode.Screen);
    }

    void DrawGlow(int w, int h, int top)
    {
        int rows = Math.Clamp(h / 8, 4, 12), spill = top > 0 ? Math.Clamp(top / 8, 2, 25) : 0;
        if (_glowPixels.Length != GlowColumns * rows) _glowPixels = new int[GlowColumns * rows];
        if (_spillPixels.Length != GlowColumns * spill) _spillPixels = new int[GlowColumns * spill];
        float boost = (0.15f + 1.1f * _strength + 0.5f * _power + (0.15f + 0.25f * _strength) * _beat + 1.2f * _flash) * _lift * _bright;
        float curve = 2.5f - 1.5f * _strength, reach = (0.5f + 1.2f * _strength + 0.4f * _beat) * (0.4f + 0.6f * _lift) * _bright + 0.6f * _flash;
        for (int c = 0; c < GlowColumns; c++)
        {
            float x = (c + 0.5f) / GlowColumns, level = _glow[c];
            for (int r = 0; r < rows; r++)
            {
                float y = (float)r / (rows - 1);
                _glowPixels[r * GlowColumns + c] = Pixel.Premultiply(_palette.Glow(_glowColor[c], x, y, level),
                    MathF.Min(0.35f, 0.8f * level * boost * MathF.Pow(y, curve)));
            }
            for (int r = 0; r < spill; r++)
                _spillPixels[r * GlowColumns + c] = Pixel.Premultiply(_palette.Glow(_glowColor[c], x, 0, level),
                    MathF.Min(0.8f, level * reach * MathF.Pow((float)r / (spill - 1), curve)));
            _edgePixels[c] = Pixel.Premultiply(_palette.Glow(_glowColor[c], x, 0, level),
                (level * (0.3f + 0.9f * _strength) + 0.2f * _beat) * _lift * _bright + 0.8f * _flash);
        }

        if (spill > 0) Pixel.Upscale(_spillPixels, GlowColumns, spill, _frame, w, top);
        Pixel.Upscale(_glowPixels, GlowColumns, rows, _frame.AsSpan(w * top, w * h), w, h, Pixel.Mode.Screen);
        Pixel.Upscale(_edgePixels, GlowColumns, 1, _edgeRow, w, 1);
        int edge = Math.Min(h, Math.Max(1, (int)MathF.Round(_scale)));
        for (int y = top; y < top + edge; y++) Pixel.Screen(_frame.AsSpan(y * w, w), _edgeRow);
    }

    public void Dispose() => _frameMap?.Dispose();

    sealed class Palette
    {
        readonly Color[] _roles = new Color[4], _notes = new Color[12];
        readonly Tone[] _roleTones = new Tone[4], _noteTones = new Tone[12];
        Renderer.LevelPalette _levels;
        ColorMode _mode;
        Color _c1, _c2, _c3;
        float _time;
        bool _visualizer;

        public void Update(Settings s, float hue, float time, Mood? mood)
        {
            _visualizer = s.BackgroundColors == BackgroundColorMode.Visualizer;
            _mode = s.Colors;
            _time = time;
            _c1 = Settings.Parse(s.Color1);
            _c2 = Settings.Parse(s.Color2);
            _c3 = Settings.Parse(s.Color3);
            _levels = new Renderer.LevelPalette(s);
            ColorWheel.Fill(s, hue, time, _roles, _notes, mood);
            for (int i = 0; i < _roles.Length; i++) _roleTones[i] = Oklab.ToTone(_roles[i]);
            for (int i = 0; i < _notes.Length; i++) _noteTones[i] = Oklab.ToTone(_notes[i]);
        }

        public Color Of(int source) => source >= Notes ? _notes[(source - Notes) % _notes.Length] : _roles[source];

        public Tone ToneOf(int source) => source >= Notes ? _noteTones[(source - Notes) % _noteTones.Length] : _roleTones[source];

        public Tone Tone(int source, float x, float y, float level) => _visualizer ? Oklab.ToTone(At(x, y, level)) : ToneOf(source);

        public Color Glint(int part, float x, float y, float level) => Oklab.ToColor(Tone(part, x, y, level).Lighten(0.55f, 0.35f));

        public Color Glow(Color spill, float x, float y, float level) => _visualizer ? At(x, y, level) : spill;

        Color At(float x, float y, float level) => _mode switch
        {
            ColorMode.Solido => _c1,
            ColorMode.GradienteHorizontal => Gradient(x),
            ColorMode.GradienteVertical => Gradient(1 - y),
            ColorMode.Arcoiris => Renderer.FromHue(x * 360 + _time * 40),
            _ => Renderer.LevelColor(_levels, Math.Clamp(level, 0, 1)),
        };

        Color Gradient(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t < 0.5f ? Renderer.Mix(_c1, _c2, t * 2) : Renderer.Mix(_c2, _c3, (t - 0.5f) * 2);
        }
    }
}
