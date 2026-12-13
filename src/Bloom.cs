using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TaskWave;

sealed class Bloom : IDisposable
{
    const int Shrink = 8;
    public const int Reach = 4 * Shrink;
    Bitmap? _layer;
    int[] _source = [], _pixels = [], _scratch = [];
    int _bw, _bh;

    public static float Amount(Settings s, Pulse pulse) =>
        Math.Clamp(s.Glow, 0, 100) / 100f * (0.4f + 2f * Sensitive(s, pulse.Strength) + 0.4f * pulse.Beat);

    public static float Sensitive(Settings s, float strength) =>
        Math.Clamp(strength * MathF.Pow(2, (Math.Clamp(s.GlowSensitivity, 0, 100) - 50) / 25f), 0, 1);

    public void Draw(Graphics g, Rectangle area, int spill, float amount, Action<Graphics> draw)
    {
        if (amount < 0.01f || area.Width <= 0 || area.Height <= 0)
        {
            var state = g.Save();
            g.TranslateTransform(area.X, area.Y);
            draw(g);
            g.Restore(state);
            return;
        }

        int top = Math.Clamp(Math.Min(spill, Reach), 0, area.Y);
        var full = Rectangle.FromLTRB(area.Left, area.Top - top, area.Right, area.Bottom);
        if (_layer?.Size != full.Size) Resize(full.Size);
        using (var layer = Graphics.FromImage(_layer!))
        {
            layer.Clear(Color.Transparent);
            layer.SmoothingMode = SmoothingMode.AntiAlias;
            layer.TranslateTransform(0, top);
            draw(layer);
        }
        Blur(amount);
        Pixel.Soften(_pixels, _scratch, _bw, _bh);
        Pixel.Upscale(_pixels, _bw, _bh, _source, full.Width, full.Height, Pixel.Mode.Under);
        Pixel.Blit(g, _layer!, _source, full);
    }

    void Resize(Size size)
    {
        _layer?.Dispose();
        _layer = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        (_bw, _bh) = (Math.Max(1, size.Width / Shrink), Math.Max(1, size.Height / Shrink));
        _source = new int[size.Width * size.Height];
        _pixels = new int[_bw * _bh];
        _scratch = new int[_bw * _bh];
    }

    void Blur(float amount)
    {
        int w = _layer!.Width, h = _layer.Height;
        var source = _layer.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(source.Scan0, _source, 0, _source.Length);
        _layer.UnlockBits(source);

        for (int by = 0; by < _bh; by++)
            for (int bx = 0; bx < _bw; bx++)
            {
                int x0 = bx * w / _bw, x1 = (bx + 1) * w / _bw, y0 = by * h / _bh, y1 = (by + 1) * h / _bh;
                uint rb = 0, ag = 0;
                for (int y = y0; y < y1; y++)
                    for (int i = y * w + x0, end = y * w + x1; i < end; i++)
                    {
                        uint p = (uint)_source[i];
                        rb += p & 0xFF00FF;
                        ag += p >> 8 & 0xFF00FF;
                    }
                float k = amount / ((x1 - x0) * (y1 - y0));
                _pixels[by * _bw + bx] = (Scale(ag >> 16, k) << 24) | (Scale(rb >> 16, k) << 16) | (Scale(ag & 0xFFFF, k) << 8) | Scale(rb & 0xFFFF, k);
            }
    }

    static int Scale(uint sum, float k) => Math.Min(255, (int)(sum * k));

    public void Dispose() => _layer?.Dispose();
}
