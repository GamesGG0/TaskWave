using System.Diagnostics;

namespace TaskWave;

sealed class Visualizer : IDisposable
{
    public const int MaxDelayMs = 500;

    readonly Settings _settings;
    readonly bool _demo;
    readonly AudioCapture _audio = new();
    readonly SpectrumAnalyzer _spectrum = new();
    readonly Pulse _pulse = new();
    readonly Pitch _pitch = new();
    readonly Mood _mood = new();
    (int Sensitivity, (float, float, float) Weights)? _tuning;
    readonly List<OverlayWindow> _overlays = [];
    readonly Dictionary<IntPtr, OverlayWindow> _backs = [];
    readonly List<OverlayWindow> _drawn = [];
    readonly FramePacer _pacer;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly float[] _profile = new float[Background.Bands];
    float[] _wave = [];
    readonly WaveHistory _history;
    double _scroll;
    float _hue;
    long _demoSamples;
    double _lastFrame, _lastSync = -1, _quietSince;
    bool _asleep;

    public bool Paused { get; set; }
    public bool Interactive { get; set; }
    public AudioCapture Audio => _audio;

    public Visualizer(Settings settings, bool demo)
    {
        _settings = settings;
        _demo = demo;
        _history = demo ? new WaveHistory() : _audio.History;
        _pacer = new FramePacer(Frame);
        _audio.Sound = () => { if (_pacer.Idle) _pacer.Wake(); };
    }

    public void Refresh()
    {
        _lastSync = -1;
        _asleep = false;
        _quietSince = _clock.Elapsed.TotalSeconds;
        _pacer.Idle = false;
        _pacer.Wake();
    }

    bool Frame()
    {
        double now = _clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(now - _lastFrame, 0.1);

        bool sync = _lastSync < 0 || now - _lastSync > 0.2;
        if (sync) { _lastSync = now; SyncOverlays(); }

        double delay = Math.Clamp(_settings.DelayMs, 0, MaxDelayMs) / 1000.0;
        bool audible = true;
        if (_demo) DemoSignal.Fill(_spectrum.Samples, now - delay);
        else audible = _audio.Read(_spectrum.Samples, delay);
        if (audible && !Paused) { _quietSince = now; _asleep = false; }

        if (_settings.Priority) _asleep = false;
        Native.SetPriority(_settings.Priority, !_asleep || Interactive);
        _pacer.Fps = _settings.Fps >= 60 ? 60 : 30;
        _pacer.Idle = _asleep;
        if (_asleep) return false;
        _lastFrame = now;

        if (Paused) Array.Clear(_spectrum.Samples);
        _spectrum.Analyze();
        _spectrum.Weights = Emphasis.Of(_settings);
        var tuning = (_settings.SensitivityDb, _spectrum.Weights);
        bool retuned = _tuning is { } old && old != tuning;
        _tuning = tuning;
        var levels = _spectrum.Bands(_settings.Bars, _settings.SensitivityDb, _settings.Smoothing / 100f, dt);

        bool shown = _overlays.Any(o => o.Visible) || _backs.Values.Any(b => b.Visible);
        bool background = _settings.Background && shown;
        if (shown && (background || _settings.Glow > 0 || _settings.Punch > 0 || _settings.BassFlash != 0))
        {
            _spectrum.Profile(_profile, _settings.SensitivityDb);
            _pulse.Update(_spectrum, _profile, _settings.SensitivityDb, dt);
            if (background) _pulse.Layers(_spectrum, _settings.SensitivityDb, dt,
                Pulse.Sense(_settings.DrumSensitivity), Pulse.Sense(_settings.HatSensitivity), Pulse.Sense(_settings.BarSensitivity));
            if (retuned) _pulse.Reseed();
        }
        if (background)
        {
            if (Paused) Array.Clear(_pitch.Samples);
            else if (_demo) DemoSignal.Fill(_pitch.Samples, now - delay);
            else _audio.Read(_pitch.Samples, delay);
            _pitch.Analyze(_settings.SensitivityDb, dt);
            if (_settings.BackgroundMood) _mood.Update(_pitch, _profile, _pulse, dt);
            _hue = (_hue + dt * ColorWheel.Speed(_settings) * (0.5f + _pulse.Strength)) % 360;
        }

        var samples = _spectrum.Samples;
        if (_settings.Style == VisualStyle.Waveform)
        {
            int length = Math.Clamp(_settings.WaveSamples, 512, 16384) + Renderer.TriggerMargin;
            if (_wave.Length != length) _wave = new float[length];
            if (Paused) Array.Clear(_wave);
            else if (_demo) DemoSignal.Fill(_wave, now - delay);
            else _audio.Read(_wave, delay);
            samples = _wave;
        }

        if (_settings.Style == VisualStyle.Cinta) AdvanceTape(now, dt, delay);

        int opacity = _settings.Opacity;
        float flash = Math.Clamp(Math.Clamp(_settings.BassFlash, -300, 300) / 100f * _pulse.Flash * _spectrum.Weights.Low, -1, 1);
        float lift = MathF.Max(0, flash);
        float glow = Bloom.Amount(_settings, _pulse) + Math.Clamp(_settings.Glow, 0, 100) / 100f * 1.5f * lift;
        float punch = Math.Max(Math.Clamp(_settings.Punch, 0, 100) / 100f * Math.Clamp(_pulse.Strength * (0.75f + 0.5f * _pulse.Beat), 0, 1), 0.7f * lift);
        opacity += (int)((100 - opacity) * lift);
        _drawn.Clear();
        foreach (var overlay in _overlays)
        {
            var back = _backs.GetValueOrDefault(overlay.Taskbar);
            if (retuned)
            {
                overlay.Background.Reseed();
                back?.Background.Reseed();
            }
            if (background && back != null) DrawBackground(back, now, dt);
            DrawVisualizer(overlay, levels, samples, now, punch, flash, glow, opacity);
        }

        double linger = _settings.Style == VisualStyle.Cinta ? _settings.HistorySeconds + 1 : 2.5;
        if (now - _quietSince > linger) _asleep = true;
        return true;
    }

    OverlayWindow? Twin(OverlayWindow window)
    {
        foreach (var drawn in _drawn)
            if (drawn.SameLayout(window)) return drawn;
        return null;
    }

    void DrawBackground(OverlayWindow back, double now, float dt)
    {
        if (!back.Visible) return;
        if (Twin(back) is { } twin)
        {
            back.CopyFrom(twin, 100);
            return;
        }
        var scene = back.Background;
        scene.Mood = _settings.BackgroundMood ? _mood : null;
        scene.Step(back.TaskbarArea.Size, back.Scale, _settings, _pulse, _pitch, _profile, _hue, (float)now, dt);
        var full = scene.Draw(back.TaskbarArea, back.Spill, _settings);
        if (full != back.Surface || !back.Present(scene.Frame, 100))
            back.Render(g => { if (!full.IsEmpty) scene.Blit(g, full); }, 100);
        _drawn.Add(back);
    }

    void DrawVisualizer(OverlayWindow overlay, float[] levels, float[] samples, double now, float punch, float flash, float glow, int opacity)
    {
        if (!overlay.Visible) return;
        if (Twin(overlay) is { } twin)
        {
            overlay.CopyFrom(twin, opacity);
            return;
        }
        overlay.Render(g => overlay.Bloom.Draw(g, overlay.VisualArea, overlay.Spill, glow,
            v => Renderer.Draw(v, overlay.VisualArea.Size, _settings, levels, samples, _history, _scroll, (float)now, punch, flash),
            overlay.Pixels, overlay.Surface.Size), opacity);
        _drawn.Add(overlay);
    }

    void AdvanceTape(double now, float dt, double delay)
    {
        long total;
        lock (_history)
        {
            if (_demo)
            {
                long wanted = (long)(now * AudioCapture.SampleRate);
                _demoSamples = Math.Max(_demoSamples, wanted - AudioCapture.SampleRate);
                for (; _demoSamples < wanted; _demoSamples++)
                    _history.Add(DemoSignal.At((double)_demoSamples / AudioCapture.SampleRate));
                _history.MarkRealData();
            }
            else _history.PadSilence();
            total = _history.Blocks;
        }

        double target = total - (0.025 + delay) * WaveHistory.BlocksPerSecond;
        _scroll += dt * WaveHistory.BlocksPerSecond;
        if (Math.Abs(target - _scroll) > 0.15 * WaveHistory.BlocksPerSecond) _scroll = target;
        else _scroll += (target - _scroll) * 0.05;
    }

    void SyncOverlays()
    {
        var taskbars = Native.Taskbars(_settings.AllMonitors);
        for (int i = _overlays.Count - 1; i >= 0; i--)
            if (!taskbars.Contains(_overlays[i].Taskbar))
            {
                _overlays[i].Dispose();
                _overlays.RemoveAt(i);
            }

        foreach (var bar in taskbars)
            if (_overlays.All(o => o.Taskbar != bar))
            {
                _overlays.Add(new OverlayWindow(bar));
                _asleep = false;
            }

        bool split = _settings.Background;
        foreach (var bar in _backs.Keys.ToList())
            if (!split || !taskbars.Contains(bar))
            {
                _backs[bar].Dispose();
                _backs.Remove(bar);
            }

        foreach (var overlay in _overlays)
        {
            overlay.Part = split ? OverlayPart.Front : OverlayPart.All;
            if (split && !_backs.ContainsKey(overlay.Taskbar))
                _backs[overlay.Taskbar] = new OverlayWindow(overlay.Taskbar) { Part = OverlayPart.Back };
            Sync(overlay);
            if (_backs.TryGetValue(overlay.Taskbar, out var back)) { back.Above = overlay.Handle; Sync(back); }
        }
    }

    void Sync(OverlayWindow overlay)
    {
        var before = (overlay.Visible, overlay.Bounds);
        overlay.Sync(_settings);
        if (before != (overlay.Visible, overlay.Bounds)) { _asleep = false; _quietSince = _clock.Elapsed.TotalSeconds; }
    }

    public void Dispose()
    {
        _pacer.Dispose();
        foreach (var o in _overlays) o.Dispose();
        foreach (var o in _backs.Values) o.Dispose();
        _audio.Dispose();
    }
}
