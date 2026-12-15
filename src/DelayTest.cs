using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TaskWave;

sealed class DelayTest : Form
{
    public const int Rate = AudioCapture.SampleRate, Clicks = 16, Warmup = 3;
    public const double Lead = 0.6, Gap = 0.75, Anticipation = 0.02;
    const int Spacing = (int)(Gap * Rate);
    const double Length = Lead + Clicks * Gap + 0.8;

    static readonly Color Idle = Color.FromArgb(36, 36, 44), Lit = Color.FromArgb(70, 130, 255);

    readonly AudioCapture _audio;
    readonly int _fps;
    readonly Label _message = new() { AutoSize = true, MinimumSize = new Size(380, 66), MaximumSize = new Size(380, 0), Margin = new Padding(0, 0, 0, 8) };
    readonly Label _pad = new()
    {
        Text = "Tap here or press Space", TextAlign = ContentAlignment.MiddleCenter, Size = new Size(380, 110),
        BackColor = Idle, ForeColor = Color.White, Margin = Padding.Empty,
    };
    readonly Button _start = new() { Text = "Start", AutoSize = true };
    readonly Button _use = new() { AutoSize = true, Visible = false, DialogResult = DialogResult.OK };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    readonly float[] _recording = new float[(int)(Length * Rate) + Rate];
    readonly List<double> _taps = [], _mapping = [];
    IntPtr _sound;
    int _recorded;
    long _from, _started, _flashUntil, _ignoreUntil;
    bool _running, _held;

    public int DelayMs { get; private set; }

    public readonly record struct Result(int DelayMs, double Latency, double Spread, string? Problem);

    public DelayTest(AudioCapture audio, int fps)
    {
        _audio = audio;
        _fps = fps;
        Text = "Detect delay";
        Font = new Font("Segoe UI", 9f);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        KeyPreview = true;

        _message.Text = "Put on the headphones or speakers you listen with and pause any music. Press Start, then press "
            + "Space or click the box every time you hear a click. It takes about 13 seconds.";
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(380, 36), Margin = new Padding(0, 10, 0, 0),
        };
        buttons.Controls.AddRange([close, _use, _start]);
        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(14) };
        layout.Controls.AddRange([_message, _pad, buttons]);
        Controls.Add(layout);
        CancelButton = close;
        ActiveControl = _start;

        _start.Click += (_, _) => Begin();
        _pad.MouseDown += (_, e) =>
        {
            long at = Stopwatch.GetTimestamp();
            if (e.Button == MouseButtons.Left) Tap(at);
        };
        _timer.Tick += (_, _) => Poll();
        FormClosed += (_, _) => Stop();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        long at = Stopwatch.GetTimestamp();
        if (e.KeyCode == Keys.Space && (_running || at < _ignoreUntil))
        {
            e.Handled = e.SuppressKeyPress = true;
            if (!_held) Tap(at);
            _held = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            _held = false;
            if (_running || Stopwatch.GetTimestamp() < _ignoreUntil)
            {
                e.Handled = true;
                return;
            }
        }
        base.OnKeyUp(e);
    }

    void Begin()
    {
        if (_sound == IntPtr.Zero)
        {
            byte[] track = Track();
            _sound = Marshal.AllocHGlobal(track.Length);
            Marshal.Copy(track, 0, _sound, track.Length);
        }
        _taps.Clear();
        _mapping.Clear();
        _recorded = 0;
        _from = _audio.Written;
        _started = Stopwatch.GetTimestamp();
        _running = true;
        Native.PlaySound(_sound, IntPtr.Zero, 0x0001 | 0x0002 | 0x0004);
        _start.Enabled = false;
        _use.Visible = false;
        _timer.Start();
        Poll();
    }

    void Tap(long at)
    {
        if (!_running) return;
        _taps.Add(Seconds(at - _started));
        _pad.BackColor = Lit;
        _flashUntil = at + Stopwatch.Frequency / 12;
    }

    void Poll()
    {
        long now = Stopwatch.GetTimestamp();
        if (_flashUntil != 0 && now >= _flashUntil)
        {
            _flashUntil = 0;
            _pad.BackColor = Idle;
        }
        if (!_running) return;
        _recorded += _audio.Copy(_from + _recorded, _recording.AsSpan(_recorded), out long written, out long ticks);
        if (Seconds(now - ticks) < 0.05) _mapping.Add(Seconds(ticks - _started) - (double)(written - _from) / Rate);
        double elapsed = Seconds(now - _started);
        int click = Math.Clamp((int)Math.Floor((elapsed - Lead) / Gap) + 1, 0, Clicks);
        _message.Text = $"Listening: click {click} of {Clicks}, {_taps.Count} taps so far. Press Space or click the box on every click you hear.";
        if (elapsed >= Length || _recorded >= _recording.Length) Finish();
    }

    void Finish()
    {
        Stop();
        _flashUntil = 0;
        _pad.BackColor = Idle;
        _ignoreUntil = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
        var result = Measure(_recording.AsSpan(0, _recorded), _mapping.Count > 0 ? _mapping.Average() : double.NaN, _taps, _fps);
        _start.Text = "Try again";
        _start.Enabled = true;
        if (result.Problem != null)
        {
            _message.Text = result.Problem;
            _start.Focus();
            return;
        }
        DelayMs = result.DelayMs;
        _message.Text = DelayMs == 0
            ? "Your sound reaches you about as soon as Windows plays it, so the visuals don't need a delay."
            : $"Your sound arrives about {result.Latency * 1000:F0} ms after Windows plays it, so the visuals should wait {DelayMs} ms "
                + $"(your taps were steady to about ±{result.Spread * 1000:F0} ms). It's an estimate, so fine-tune it with the slider if needed.";
        _use.Text = DelayMs == 0 ? "Use no delay" : $"Use {DelayMs} ms";
        _use.Visible = true;
        _use.Focus();
    }

    void Stop()
    {
        _timer.Stop();
        if (_running) Native.PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
        _running = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            _timer.Dispose();
        }
        if (_sound != IntPtr.Zero)
        {
            Native.PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
            Marshal.FreeHGlobal(_sound);
            _sound = IntPtr.Zero;
        }
        base.Dispose(disposing);
    }

    static double Seconds(long ticks) => (double)ticks / Stopwatch.Frequency;

    public static byte[] Track()
    {
        int count = (int)((Lead + Clicks * Gap + 0.3) * Rate);
        var pcm = new short[count];
        for (int k = 0; k < Clicks; k++)
        {
            int start = (int)Math.Round((Lead + k * Gap) * Rate);
            for (int i = 0; i < Rate / 40; i++)
            {
                double t = (double)i / Rate, envelope = Math.Min(1, i / 24.0) * Math.Exp(-t / 0.006);
                pcm[start + i] = (short)(0.7 * short.MaxValue * envelope * Math.Sin(2 * Math.PI * 1800 * t));
            }
        }
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + count * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(count * 2);
        foreach (short sample in pcm) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }

    public static Result Measure(ReadOnlySpan<float> recording, double mapping, IReadOnlyList<double> taps, int fps)
    {
        if (double.IsNaN(mapping) || FirstClick(recording) is not { } first)
            return new(0, 0, 0, "The test clicks didn't come through the sound output. Pause any music, check that the volume isn't muted, then try again.");
        double click0 = mapping + first / Rate;
        var offsets = new List<double>();
        foreach (double tap in taps)
        {
            int n = (int)Math.Floor((tap + 0.1 - click0) / Gap);
            if (n >= Warmup && n < Clicks) offsets.Add(tap - click0 - n * Gap);
        }
        const string Few = "Not enough taps lined up with the clicks. Press Space or click the box each time you hear one, then try again.";
        if (offsets.Count < 6) return new(0, 0, 0, Few);
        double middle = Median(offsets), deviation = Median([.. offsets.Select(o => Math.Abs(o - middle))]);
        List<double> kept = [.. offsets.Where(o => Math.Abs(o - middle) <= Math.Max(0.06, 3 * deviation))];
        if (kept.Count < 6) return new(0, 0, 0, Few);
        double tapped = Median(kept), spread = Median([.. kept.Select(o => Math.Abs(o - tapped))]), latency = tapped + Anticipation;
        if (spread > 0.04) return new(0, latency, spread, "Your taps were too uneven to measure. Try again and tap along steadily with the clicks.");
        int delay = (int)Math.Clamp(Math.Round(latency * 1000 - 500.0 / fps - 2), 0, Visualizer.MaxDelayMs);
        return new(delay, latency, spread, null);
    }

    static readonly float[] Shares = [0.5f, 0.3f, 0.15f, 0.08f, 0.04f];

    static double? FirstClick(ReadOnlySpan<float> x)
    {
        const int Window = Rate / 1000;
        var levels = new float[x.Length / Window];
        float peak = 0;
        for (int w = 0; w < levels.Length; w++)
        {
            foreach (float v in x.Slice(w * Window, Window)) levels[w] = MathF.Max(levels[w], MathF.Abs(v));
            peak = MathF.Max(peak, levels[w]);
        }
        if (peak < 0.002f) return null;

        double? first = null;
        int best = Clicks / 2 - 1;
        foreach (float share in Shares)
        {
            float high = share * peak;
            var onsets = new List<int>();
            bool armed = true;
            for (int w = 0; w < levels.Length; w++)
            {
                if (levels[w] < high)
                {
                    armed = true;
                    continue;
                }
                if (!armed) continue;
                armed = false;
                int at = w * Window;
                if (onsets.Count > 0 && at - onsets[^1] < Rate * 2 / 5) continue;
                while (MathF.Abs(x[at]) < high) at++;
                onsets.Add(at);
            }
            if (Grid(onsets) is var (origin, count) && count > best) (best, first) = (count, origin);
        }
        return first;
    }

    static (double First, int Count)? Grid(List<int> onsets)
    {
        const int Tolerance = Rate / 250;
        int anchor = 0, best = 0;
        foreach (int a in onsets)
        {
            int count = onsets.Count(o => Phase(o - a) <= Tolerance);
            if (count > best) (anchor, best) = (a, count);
        }
        if (best == 0) return null;
        List<double> residuals = [.. onsets.Where(o => Phase(o - anchor) <= Tolerance)
            .Select(o => o - anchor - Math.Round((o - anchor) / (double)Spacing) * Spacing)];
        double origin = anchor + Median(residuals);
        return (origin + Math.Round(((Lead + 0.1) * Rate - origin) / Spacing) * Spacing, best);
    }

    static int Phase(int d)
    {
        int m = (d % Spacing + Spacing) % Spacing;
        return Math.Min(m, Spacing - m);
    }

    static double Median(List<double> values)
    {
        values.Sort();
        int mid = values.Count / 2;
        return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) / 2;
    }
}
