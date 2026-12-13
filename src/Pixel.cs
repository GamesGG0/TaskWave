using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace TaskWave;

static class Pixel
{
    public enum Mode { Copy, Under, Screen }

    public static int Premultiply(Color c, float alpha)
    {
        float a = Math.Clamp(alpha, 0, 1) * c.A / 255f;
        return ((int)(a * 255) << 24) | ((int)(c.R * a) << 16) | ((int)(c.G * a) << 8) | (int)(c.B * a);
    }

    public static int Lerp(int a, int b, int t)
    {
        uint x = (uint)a, y = (uint)b, s = (uint)(256 - t), k = (uint)t;
        uint rb = ((x & 0xFF00FF) * s + (y & 0xFF00FF) * k) >> 8 & 0xFF00FF;
        uint ag = ((x >> 8 & 0xFF00FF) * s + (y >> 8 & 0xFF00FF) * k) & 0xFF00FF00;
        return (int)(rb | ag);
    }

    public static int Over(int top, int bottom)
    {
        uint inv = 255 - ((uint)top >> 24);
        if (inv == 0 || bottom == 0) return top;
        if (inv == 255) return bottom;
        uint rb = ((uint)bottom & 0xFF00FF) * inv + 0x800080;
        uint ag = ((uint)bottom >> 8 & 0xFF00FF) * inv + 0x800080;
        rb = (rb + (rb >> 8 & 0xFF00FF)) >> 8 & 0xFF00FF;
        ag = (ag + (ag >> 8 & 0xFF00FF)) & 0xFF00FF00;
        return (int)((uint)top + rb + ag);
    }

    public static int Screen(int bottom, int top)
    {
        if (top == 0) return bottom;
        if (bottom == 0) return top;
        return (Lighten(bottom >>> 24, top >>> 24) << 24) | (Lighten((bottom >> 16) & 255, (top >> 16) & 255) << 16)
            | (Lighten((bottom >> 8) & 255, (top >> 8) & 255) << 8) | Lighten(bottom & 255, top & 255);
    }

    public static void Screen(Span<int> dest, ReadOnlySpan<int> top)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
            for (; i <= dest.Length - 4; i += 4)
            {
                var (dl, dh) = Vector128.Widen(Load(dest, i));
                var (sl, sh) = Vector128.Widen(Load(top, i));
                Store(Vector128.Narrow(Lighten(dl, sl), Lighten(dh, sh)), dest, i);
            }
        for (; i < dest.Length; i++) dest[i] = Screen(dest[i], top[i]);
    }

    static int Lighten(int d, int s)
    {
        int t = d * s + 128;
        return d + s - ((t + (t >> 8)) >> 8);
    }

    static Vector128<ushort> Lighten(Vector128<ushort> d, Vector128<ushort> s)
    {
        var t = d * s + Vector128.Create((ushort)128);
        return d + s - Vector128.ShiftRightLogical(t + Vector128.ShiftRightLogical(t, 8), 8);
    }

    [ThreadStatic] static int[]? _wide;

    public static void Upscale(ReadOnlySpan<int> source, int sw, int sh, Span<int> dest, int dw, int dh, Mode mode = Mode.Copy)
    {
        if (_wide == null || _wide.Length < sh * dw) _wide = new int[sh * dw];
        var wide = _wide.AsSpan(0, sh * dw);
        Span<bool> empty = sh <= 1024 ? stackalloc bool[sh] : new bool[sh];
        Span<int> columns = dw <= 4096 ? stackalloc int[dw] : new int[dw];
        for (int x = 0; x < dw; x++)
        {
            float sx = Math.Clamp((x + 0.5f) * sw / dw - 0.5f, 0, sw - 1);
            int c = (int)sx;
            columns[x] = (c << 8) | (int)((sx - c) * 256);
        }
        for (int r = 0; r < sh; r++)
        {
            var from = source.Slice(r * sw, sw);
            var to = wide.Slice(r * dw, dw);
            empty[r] = !from.ContainsAnyExcept(0);
            if (empty[r]) { to.Clear(); continue; }
            for (int x = 0; x < dw; x++)
            {
                int c = columns[x] >> 8;
                to[x] = Lerp(from[c], from[Math.Min(c + 1, sw - 1)], columns[x] & 255);
            }
        }

        Span<int> light = mode == Mode.Copy ? default : dw <= 4096 ? stackalloc int[dw] : new int[dw];
        for (int y = 0; y < dh; y++)
        {
            float sy = Math.Clamp((y + 0.5f) * sh / dh - 0.5f, 0, sh - 1);
            int above = (int)sy, below = Math.Min(above + 1, sh - 1), t = (int)((sy - above) * 256);
            var line = dest.Slice(y * dw, dw);
            if (mode != Mode.Copy && empty[above] && empty[below]) continue;
            Lerp(wide.Slice(above * dw, dw), wide.Slice(below * dw, dw), t, mode == Mode.Copy ? line : light);
            if (mode == Mode.Screen) Screen(line, light);
            else if (mode == Mode.Under) Under(line, light);
        }
    }

    static void Lerp(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int t, Span<int> dest)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var k = Vector128.Create((ushort)t);
            var s = Vector128.Create((ushort)(256 - t));
            for (; i <= dest.Length - 4; i += 4)
            {
                var (al, ah) = Vector128.Widen(Load(a, i));
                var (bl, bh) = Vector128.Widen(Load(b, i));
                Store(Vector128.Narrow(Vector128.ShiftRightLogical(al * s + bl * k, 8), Vector128.ShiftRightLogical(ah * s + bh * k, 8)), dest, i);
            }
        }
        for (; i < dest.Length; i++) dest[i] = Lerp(a[i], b[i], t);
    }

    static void Under(Span<int> dest, ReadOnlySpan<int> below)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
            for (; i <= dest.Length - 4; i += 4)
            {
                var (tl, th) = Vector128.Widen(Load(dest, i));
                var (bl, bh) = Vector128.Widen(Load(below, i));
                Store(Vector128.Narrow(Behind(tl, bl), Behind(th, bh)), dest, i);
            }
        for (; i < dest.Length; i++) dest[i] = Over(dest[i], below[i]);
    }

    static Vector128<ushort> Behind(Vector128<ushort> top, Vector128<ushort> bottom)
    {
        var alpha = Vector128.Shuffle(top, Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7));
        var t = bottom * (Vector128.Create((ushort)255) - alpha) + Vector128.Create((ushort)128);
        return top + Vector128.ShiftRightLogical(t + Vector128.ShiftRightLogical(t, 8), 8);
    }

    static Vector128<byte> Load(ReadOnlySpan<int> span, int i) => Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(span), (nuint)i).AsByte();

    static void Store(Vector128<byte> value, Span<int> span, int i) => value.AsInt32().StoreUnsafe(ref MemoryMarshal.GetReference(span), (nuint)i);

    public static void Soften(int[] pixels, int[] scratch, int w, int h)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) scratch[y * w + x] = Taps(pixels, y * w, 1, x, w);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) pixels[y * w + x] = Taps(scratch, x, w, y, h);
    }

    static int Taps(int[] p, int start, int step, int i, int n)
    {
        uint a = (uint)p[start + Math.Max(i - 2, 0) * step], b = (uint)p[start + Math.Max(i - 1, 0) * step];
        uint c = (uint)p[start + i * step];
        uint d = (uint)p[start + Math.Min(i + 1, n - 1) * step], e = (uint)p[start + Math.Min(i + 2, n - 1) * step];
        uint rb = (a & 0xFF00FF) + (e & 0xFF00FF) + ((b & 0xFF00FF) + (d & 0xFF00FF)) * 4 + (c & 0xFF00FF) * 6;
        uint ag = (a >> 8 & 0xFF00FF) + (e >> 8 & 0xFF00FF) + ((b >> 8 & 0xFF00FF) + (d >> 8 & 0xFF00FF)) * 4 + (c >> 8 & 0xFF00FF) * 6;
        return (int)((rb >> 4 & 0xFF00FF) | (ag << 4 & 0xFF00FF00));
    }

    public static void Blit(Graphics g, Bitmap bitmap, int[] pixels, Rectangle dest)
    {
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        bitmap.UnlockBits(data);
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bitmap, dest, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
        g.Restore(state);
    }
}
