using System.Drawing.Drawing2D;

namespace TaskWave;

static class Renderer
{
    public static void Draw(Graphics g, Size size, Settings s, float[] levels, float[] samples,
        WaveHistory history, double historyEnd, float time, float punch = 0, float flash = 0)
    {
        punch = Math.Clamp(punch, 0, 1);
        _brightness = Math.Clamp(s.Brightness, 25, 200) / 100f;
        _flash = Math.Clamp(flash, -1, 1);
        float thick = punch * size.Height / 46f;
        using var brush = CreateBrush(size, s, time, punch);
        switch (s.Style)
        {
            case VisualStyle.Cinta: Tape(g, size, s, history, historyEnd, brush, thick, punch); break;
            case VisualStyle.Barras: Bars(g, size, s, levels, brush, punch); break;
            case VisualStyle.Montaña: Mountain(g, size, s, levels, brush, thick); break;
            case VisualStyle.Onda: Wave(g, size, s, samples, brush, thick); break;
            case VisualStyle.Waveform: Waveform(g, size, s, samples, brush, thick); break;
        }
    }

    static float _brightness = 1, _flash;
    static PointF[] _points = [];
    static float[] _columns = [];

    static Span<PointF> Points(int count) => (_points.Length >= count ? _points : _points = new PointF[count]).AsSpan(0, count);

    static Span<float> Columns(int count) => (_columns.Length >= count ? _columns : _columns = new float[count]).AsSpan(0, count);

    static Color Shade(Color c) => _brightness == 1 ? c : _brightness < 1
        ? Color.FromArgb(c.A, (int)(c.R * _brightness), (int)(c.G * _brightness), (int)(c.B * _brightness))
        : Color.FromArgb(c.A, c.R + (int)((255 - c.R) * 0.6f * (_brightness - 1)), c.G + (int)((255 - c.G) * 0.6f * (_brightness - 1)),
            c.B + (int)((255 - c.B) * 0.6f * (_brightness - 1)));

    static Color Brighten(Color c, float t)
    {
        c = Shade(c);
        if (_flash < 0) c = Color.FromArgb((int)(c.A * (1 + 0.6f * _flash)), (int)(c.R * (1 + 0.85f * _flash)),
            (int)(c.G * (1 + 0.85f * _flash)), (int)(c.B * (1 + 0.85f * _flash)));
        if (_flash > 0) c = Color.FromArgb(c.A + (int)((255 - c.A) * _flash), c.R + (int)((255 - c.R) * 0.5f * _flash),
            c.G + (int)((255 - c.G) * 0.5f * _flash), c.B + (int)((255 - c.B) * 0.5f * _flash));
        return t <= 0 ? c : Color.FromArgb(c.A + (int)((255 - c.A) * t),
            c.R + (int)((255 - c.R) * 0.4f * t), c.G + (int)((255 - c.G) * 0.4f * t), c.B + (int)((255 - c.B) * 0.4f * t));
    }

    static void Tape(Graphics g, Size size, Settings s, WaveHistory history, double end, Brush brush, float thick, float punch)
    {
        int width = size.Width;
        var columns = Columns(width * 3);
        Span<float> min = columns[..width], max = columns.Slice(width, width);
        double seconds = Math.Clamp(s.HistorySeconds, 2, WaveHistory.MaxSeconds);
        lock (history)
            history.Columns(end, seconds * WaveHistory.BlocksPerSecond / width, min, max);

        float gain = MathF.Pow(10, s.SensitivityDb / 20f);
        float mid = size.Height / 2f, amp = size.Height / 2f - 1;
        if (s.Colors == ColorMode.PorNivel)
        {
            LevelColumns(g, size, s, min, max, columns[(2 * width)..], gain, (int)Math.Ceiling(0.012 * width / seconds), thick, punch);
            return;
        }
        var points = Points(width * 2);
        for (int x = 0; x < width; x++)
        {
            float hi = Math.Clamp(max[x] * gain, -1, 1);
            float lo = Math.Clamp(min[x] * gain, -1, 1);
            float half = hi - lo > 0.004f ? 0.7f + 1.2f * thick : 0;
            points[x] = new PointF(x + 0.5f, mid - hi * amp - half);
            points[width * 2 - 1 - x] = new PointF(x + 0.5f, mid - lo * amp + half);
        }
        FillBand(g, brush, points);
    }

    const int BandChunk = 64;
    static PointF[] _chunk = new PointF[(BandChunk + 1) * 2];

    static void FillBand(Graphics g, Brush brush, ReadOnlySpan<PointF> points)
    {
        int n = points.Length / 2;
        for (int from = 0; from < n - 1; from += BandChunk)
        {
            int to = Math.Min(from + BandChunk, n - 1), count = to - from + 1;
            points.Slice(from, count).CopyTo(_chunk);
            points.Slice(2 * n - 1 - to, count).CopyTo(_chunk.AsSpan(count));
            g.FillPolygon(brush, _chunk.AsSpan(0, count * 2), FillMode.Winding);
        }
    }

    static void LevelColumns(Graphics g, Size size, Settings s, ReadOnlySpan<float> min, ReadOnlySpan<float> max, Span<float> peak,
        float gain, int radius, float thick, float punch)
    {
        int grow = (int)MathF.Round(1.2f * thick);
        int width = min.Length;

        peak.Clear();
        for (int x = 0; x < width; x++)
            for (int i = Math.Max(0, x - radius); i <= Math.Min(width - 1, x + radius); i++)
                peak[x] = MathF.Max(peak[x], MathF.Max(max[i], -min[i]));

        var c = new LevelPalette(s);
        g.SmoothingMode = SmoothingMode.None;
        using var brush = new SolidBrush(Color.White);
        float mid = size.Height / 2f, amp = size.Height / 2f - 1;
        for (int x = 0; x < width; x++)
        {
            float hi = Math.Clamp(max[x] * gain, -1, 1);
            float lo = Math.Clamp(min[x] * gain, -1, 1);
            if (hi - lo <= 0.004f) continue;

            float sum = 0;
            int from = Math.Max(0, x - radius), to = Math.Min(width - 1, x + radius);
            for (int i = from; i <= to; i++) sum += peak[i];
            brush.Color = Brighten(LevelColor(c, Math.Min(1, sum / (to - from + 1) * gain)), punch);

            int top = (int)MathF.Round(mid - hi * amp) - grow;
            int bottom = (int)MathF.Round(mid - lo * amp) + grow;
            g.FillRectangle(brush, x, top, 1, Math.Max(1, bottom - top));
        }
    }

    internal readonly struct LevelPalette
    {
        public readonly float Low, Mid, High;
        public readonly Color C1, C2, C3;

        public LevelPalette(Settings s)
        {
            Low = Math.Clamp(s.LowLevel / 100f, 0, 1);
            Mid = Math.Clamp(s.MidLevel / 100f, Low, 1);
            High = Math.Clamp(s.HighLevel / 100f, Mid, 1);
            C1 = Settings.Parse(s.LowColor);
            C2 = Settings.Parse(s.MidColor);
            C3 = Settings.Parse(s.HighColor);
        }
    }

    internal static Color LevelColor(in LevelPalette p, float level)
    {
        if (level <= p.Low) return p.C1;
        if (level < p.Mid) return Mix(p.C1, p.C2, (level - p.Low) / (p.Mid - p.Low));
        if (level < p.High) return Mix(p.C2, p.C3, (level - p.Mid) / (p.High - p.Mid));
        return p.C3;
    }

    internal static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static Brush LevelGradient(Size size, Settings s, float punch)
    {
        var c = new LevelPalette(s);
        bool centered = s.Style is VisualStyle.Onda or VisualStyle.Waveform;
        var stops = new List<(float Position, Color Color)> { (0, Brighten(LevelColor(c, 1), punch)) };
        foreach (var level in new[] { c.High, c.Mid, c.Low })
            stops.Add(((1 - level) * (centered ? 0.5f : 1), Brighten(LevelColor(c, level), punch)));
        stops.Add((centered ? 0.5f : 1, Brighten(LevelColor(c, 0), punch)));
        if (centered)
            for (int i = stops.Count - 2; i >= 0; i--)
                stops.Add((1 - stops[i].Position, stops[i].Color));

        var positions = new float[stops.Count];
        for (int i = 1; i < stops.Count - 1; i++)
            positions[i] = Math.Clamp(stops[i].Position, positions[i - 1] + 0.0001f, 1 - (stops.Count - i) * 0.0001f);
        positions[^1] = 1;

        return new LinearGradientBrush(new Rectangle(0, -1, size.Width, size.Height + 2),
            Color.White, Color.White, LinearGradientMode.Vertical)
        {
            InterpolationColors = new ColorBlend { Positions = positions, Colors = [.. stops.Select(p => p.Color)] },
        };
    }

    public const int TriggerMargin = 2048;

    static void Waveform(Graphics g, Size size, Settings s, float[] samples, Brush brush, float thick)
    {
        int span = samples.Length - TriggerMargin;
        int start = TriggerMargin;
        for (int i = start; i > 0; i--)
            if (samples[i - 1] <= 0 && samples[i] > 0) { start = i; break; }

        float gain = MathF.Pow(10, s.SensitivityDb / 20f);
        float mid = size.Height / 2f, amp = size.Height / 2f - 1;
        float Y(float v) => mid - Math.Clamp(v * gain, -1, 1) * amp;

        bool silent = true;
        for (int i = start; i < start + span && silent; i++)
            silent = MathF.Abs(samples[i] * gain) <= 0.002f;
        if (silent) return;

        float half = 0.8f + 2.4f * thick;
        int width = size.Width;
        var points = Points(width * 2);
        float At(double pos)
        {
            int i = (int)pos;
            float next = samples[Math.Min(i + 1, samples.Length - 1)];
            return samples[i] + (next - samples[i]) * (float)(pos - i);
        }
        for (int x = 0; x < width; x++)
        {
            double from = start + x * (span - 1.0) / width;
            double to = start + (x + 1) * (span - 1.0) / width;
            float min = At(from), max = min, end = At(to);
            min = MathF.Min(min, end);
            max = MathF.Max(max, end);
            for (int i = (int)from + 1; i < to; i++)
            {
                min = MathF.Min(min, samples[i]);
                max = MathF.Max(max, samples[i]);
            }
            points[x] = new PointF(x + 0.5f, Y(max) - half);
            points[width * 2 - 1 - x] = new PointF(x + 0.5f, Y(min) + half);
        }
        FillBand(g, brush, points);
    }

    internal static float FrequencyAt(float x, Settings s)
    {
        if (!s.Mirror) return x;
        float spread = (1 - Math.Clamp(s.MirrorPosition, 0, 100) / 100f) * 0.5f;
        float nearest = Math.Abs(Math.Abs(x - 0.5f) - spread);
        float farthest = Math.Max(0.5f - spread, spread);
        return farthest > 0 ? Math.Min(1, nearest / farthest) : 0;
    }

    static float LevelAt(float[] levels, int i, int count, Settings s) =>
        s.Mirror ? levels[(int)(FrequencyAt((float)i / (count - 1), s) * (levels.Length - 1))] : levels[i];

    static RectangleF[] _bars = [];

    static void Bars(Graphics g, Size size, Settings s, float[] levels, Brush brush, float punch)
    {
        float step = (float)size.Width / levels.Length;
        float width = Math.Max(1, step - s.Gap * (1 - 0.75f * punch));
        g.SmoothingMode = SmoothingMode.None;
        if (_bars.Length < levels.Length) _bars = new RectangleF[levels.Length];
        int count = 0;
        for (int i = 0; i < levels.Length; i++)
        {
            float h = LevelAt(levels, i, levels.Length, s) * size.Height;
            if (h >= 1) _bars[count++] = new RectangleF(i * step + (step - width) / 2, size.Height - h, width, h);
        }
        if (count > 0) g.FillRectangles(brush, _bars.AsSpan(0, count));
    }

    static void Mountain(Graphics g, Size size, Settings s, float[] levels, Brush brush, float thick)
    {
        int n = levels.Length;
        var points = new PointF[n];
        for (int i = 0; i < n; i++)
            points[i] = new PointF(i * (size.Width - 1f) / (n - 1),
                size.Height - LevelAt(levels, i, n, s) * (size.Height - 2));

        using var path = new GraphicsPath();
        path.AddCurve(points, 0.4f);
        path.AddLine(size.Width, size.Height, 0, size.Height);
        path.CloseFigure();
        g.FillPath(brush, path);
        if (thick < 0.05f) return;
        using var pen = new Pen(brush, 2.5f * thick) { LineJoin = LineJoin.Round };
        g.DrawCurve(pen, points, 0.4f);
    }

    static void Wave(Graphics g, Size size, Settings s, float[] samples, Brush brush, float thick)
    {
        const int Span = 1024;
        int start = samples.Length - Span;
        for (int i = start; i > 0; i--)
            if (samples[i - 1] <= 0 && samples[i] > 0) { start = i; break; }

        int n = Math.Min(s.Bars * 3, Span);
        float gain = MathF.Pow(10, s.SensitivityDb / 20f);
        var points = new PointF[n];
        bool silent = true;
        for (int i = 0; i < n; i++)
        {
            float v = Math.Clamp(samples[start + i * (Span - 1) / (n - 1)] * gain, -1, 1);
            if (MathF.Abs(v) > 0.002f) silent = false;
            points[i] = new PointF(i * (size.Width - 1f) / (n - 1), size.Height / 2f - v * (size.Height / 2f - 2));
        }
        if (silent) return;

        using var pen = new Pen(brush, 2f + 3f * thick) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, points);
    }

    static Brush CreateBrush(Size size, Settings s, float time, float punch)
    {
        var c1 = Brighten(Settings.Parse(s.Color1), punch);
        if (s.Colors == ColorMode.Solido) return new SolidBrush(c1);
        if (s.Colors == ColorMode.PorNivel) return LevelGradient(size, s, punch);

        bool vertical = s.Colors == ColorMode.GradienteVertical;
        var rect = new Rectangle(-1, -1, size.Width + 2, size.Height + 2);
        var brush = new LinearGradientBrush(rect, Color.White, Color.White,
            vertical ? LinearGradientMode.Vertical : LinearGradientMode.Horizontal);

        Color[] colors;
        if (s.Colors == ColorMode.Arcoiris)
            colors = [.. Enumerable.Range(0, 7).Select(i => Brighten(FromHue(i * 60 + time * 40), punch))];
        else
        {
            var c2 = Brighten(Settings.Parse(s.Color2), punch);
            var c3 = Brighten(Settings.Parse(s.Color3), punch);
            colors = vertical ? [c3, c2, c1] : [c1, c2, c3];
        }

        brush.InterpolationColors = new ColorBlend
        {
            Colors = colors,
            Positions = [.. Enumerable.Range(0, colors.Length).Select(i => (float)i / (colors.Length - 1))],
        };
        return brush;
    }

    internal static Color FromHue(float hue)
    {
        float h = (hue % 360) / 60f;
        float x = 1 - Math.Abs(h % 2 - 1);
        var (r, g, b) = (int)h switch
        {
            0 => (1f, x, 0f), 1 => (x, 1f, 0f), 2 => (0f, 1f, x),
            3 => (0f, x, 1f), 4 => (x, 0f, 1f), _ => (1f, 0f, x),
        };
        return Color.FromArgb((int)(r * 255), (int)(g * 255), (int)(b * 255));
    }
}
