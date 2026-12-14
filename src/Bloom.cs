using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace TaskWave;

sealed class Bloom : IDisposable
{
    const int Shrink = 8;
    public const int Reach = 4 * Shrink;
    Bitmap? _layer;
    int[] _source = [], _pixels = [], _scratch = [];
    int _width, _height, _bw, _bh;

    public static float Amount(Settings s, Pulse pulse) =>
        Math.Clamp(s.Glow, 0, 100) / 100f * (0.4f + 2f * Sensitive(s, pulse.Strength) + 0.4f * pulse.Beat);

    public static float Sensitive(Settings s, float strength) =>
        Math.Clamp(strength * MathF.Pow(2, (Math.Clamp(s.GlowSensitivity, 0, 100) - 50) / 25f), 0, 1);

    public void Draw(Graphics g, Rectangle area, int spill, float amount, Action<Graphics> draw, IntPtr pixels = default, Size surface = default)
    {
        if (amount < 0.01f || area.Width <= 0 || area.Height <= 0)
        {
            DrawAt(g, area.Location, draw);
            return;
        }

        int top = Math.Clamp(Math.Min(spill, Reach), 0, area.Y);
        var full = Rectangle.FromLTRB(area.Left, area.Top - top, area.Right, area.Bottom);
        Resize(full.Size);
        int count = full.Width * full.Height;
        if (pixels != IntPtr.Zero && full == new Rectangle(Point.Empty, surface))
        {
            DrawAt(g, area.Location, draw);
            g.Flush(FlushIntention.Sync);
            Marshal.Copy(pixels, _source, 0, count);
            Glow(amount);
            Marshal.Copy(_source, 0, pixels, count);
            return;
        }

        if (_layer?.Size != full.Size)
        {
            _layer?.Dispose();
            _layer = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppPArgb);
        }
        using (var layer = Graphics.FromImage(_layer))
        {
            layer.Clear(Color.Transparent);
            layer.SmoothingMode = SmoothingMode.AntiAlias;
            DrawAt(layer, new Point(0, top), draw);
        }
        var data = _layer.LockBits(new Rectangle(Point.Empty, full.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(data.Scan0, _source, 0, count);
        _layer.UnlockBits(data);
        Glow(amount);
        Pixel.Blit(g, _layer, _source, full);
    }

    static void DrawAt(Graphics g, Point at, Action<Graphics> draw)
    {
        var state = g.Save();
        g.TranslateTransform(at.X, at.Y);
        draw(g);
        g.Restore(state);
    }

    void Resize(Size size)
    {
        if (size.Width == _width && size.Height == _height) return;
        (_width, _height) = (size.Width, size.Height);
        (_bw, _bh) = (Math.Max(1, size.Width / Shrink), Math.Max(1, size.Height / Shrink));
        _source = new int[size.Width * size.Height];
        _pixels = new int[_bw * _bh];
        _scratch = new int[_bw * _bh];
    }

    void Glow(float amount)
    {
        Blur(amount);
        Pixel.Soften(_pixels, _scratch, _bw, _bh);
        Pixel.Upscale(_pixels, _bw, _bh, _source, _width, _height, Pixel.Mode.Under);
    }

    void Blur(float amount)
    {
        int w = _width, h = _height;
        for (int by = 0; by < _bh; by++)
            for (int bx = 0; bx < _bw; bx++)
            {
                int x0 = bx * w / _bw, x1 = (bx + 1) * w / _bw, y0 = by * h / _bh, y1 = (by + 1) * h / _bh;
                uint rb = 0, ag = 0;
                for (int y = y0; y < y1; y++)
                {
                    var (r, a) = Sum(_source.AsSpan(y * w + x0, x1 - x0));
                    rb += r;
                    ag += a;
                }
                float k = amount / ((x1 - x0) * (y1 - y0));
                _pixels[by * _bw + bx] = (Scale(ag >> 16, k) << 24) | (Scale(rb >> 16, k) << 16) | (Scale(ag & 0xFFFF, k) << 8) | Scale(rb & 0xFFFF, k);
            }
    }

    static (uint Rb, uint Ag) Sum(ReadOnlySpan<int> pixels)
    {
        uint rb = 0, ag = 0;
        int i = 0;
        if (Vector128.IsHardwareAccelerated && pixels.Length >= 4)
        {
            var mask = Vector128.Create(0x00FF00FFu);
            Vector128<uint> red = default, alpha = default;
            ref int start = ref MemoryMarshal.GetReference(pixels);
            for (; i <= pixels.Length - 4; i += 4)
            {
                var p = Vector128.LoadUnsafe(ref start, (nuint)i).AsUInt32();
                red += p & mask;
                alpha += Vector128.ShiftRightLogical(p, 8) & mask;
            }
            rb = Vector128.Sum(red);
            ag = Vector128.Sum(alpha);
        }
        for (; i < pixels.Length; i++)
        {
            uint p = (uint)pixels[i];
            rb += p & 0xFF00FF;
            ag += p >> 8 & 0xFF00FF;
        }
        return (rb, ag);
    }

    static int Scale(uint sum, float k) => Math.Min(255, (int)(sum * k));

    public void Dispose() => _layer?.Dispose();
}
