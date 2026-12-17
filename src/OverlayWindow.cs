using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TaskWave;

enum OverlayPart { All, Front, Back }

sealed class OverlayWindow : NativeWindow, IDisposable
{
    public IntPtr Taskbar { get; }
    public Background Background { get; } = new();
    public Bloom Bloom { get; } = new();
    public Rectangle TaskbarArea { get; private set; }
    public Rectangle VisualArea { get; private set; }
    public int Spill { get; private set; }
    public float Scale { get; private set; } = 1;
    public OverlayPart Part { get; set; }
    public IntPtr Above { get; set; }

    Rectangle _bounds;
    IntPtr _memDc, _dib, _oldBitmap, _bits;
    Bitmap? _bitmap;
    bool _visible;

    public OverlayWindow(IntPtr taskbar)
    {
        Taskbar = taskbar;
        CreateHandle(new CreateParams
        {
            Caption = "TaskWave",
            Style = Native.WS_POPUP,
            ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW
                    | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST,
        });
    }

    public Rectangle Bounds => _bounds;
    public bool Visible => _visible;
    public Rectangle Surface => new(Point.Empty, _bounds.Size);
    public IntPtr Pixels => _bits;

    public bool SameLayout(OverlayWindow other) =>
        Part == other.Part && _bounds.Size == other.Bounds.Size && TaskbarArea == other.TaskbarArea
        && VisualArea == other.VisualArea && Spill == other.Spill && Scale == other.Scale;

    public void Sync(Settings s)
    {
        bool show = false;
        if ((s.Priority || Native.IsWindowVisible(Taskbar)) && Native.GetWindowRect(Taskbar, out var r))
        {
            var bar = r.ToRectangle();
            var screen = Native.MonitorBounds(Taskbar);
            var onScreen = Rectangle.Intersect(bar, screen);
            bool hidden = onScreen.Height <= 8;
            if (s.Priority && hidden)
                onScreen = Rectangle.FromLTRB(screen.Left, screen.Bottom - 1, screen.Right, screen.Bottom);

            if (s.Priority || (!hidden && !Native.IsFullscreenOn(screen)))
            {
                Scale = Native.GetDpiForWindow(Taskbar) / 96f;
                int h = Math.Clamp((int)(s.Height * Scale), 8, screen.Height);
                var visual = new Rectangle(onScreen.Left, onScreen.Bottom - h, onScreen.Width, h);
                var taskbar = hidden ? visual : onScreen;
                bool background = s.Background && Part != OverlayPart.Front, visualizer = Part != OverlayPart.Back;
                var next = background && visualizer ? Rectangle.Union(visual, taskbar) : background ? taskbar : visual;
                int spill = (int)(Math.Clamp(s.GlowSpill, 0, 200) * Scale);
                Spill = background && s.BackgroundGlow ? spill : visualizer && s.Glow > 0 ? Math.Min(spill, Bloom.Reach) : 0;
                next = Rectangle.FromLTRB(next.Left, Math.Max(screen.Top, next.Top - Spill), next.Right, next.Bottom);
                if (next != _bounds) { _bounds = next; CreateSurface(); }
                VisualArea = Relative(visual);
                TaskbarArea = Relative(taskbar);
                show = true;
            }
        }

        if (show != _visible)
        {
            _visible = show;
            ShowWindow(Handle, show ? 8 : 0);
        }

        if (show)
        {
            bool top = Part != OverlayPart.Back && s.Layer == LayerMode.Encima;
            var after = top ? Native.HWND_TOPMOST : Part == OverlayPart.Back && Above != IntPtr.Zero ? Above : Taskbar;
            if (!Below(after))
                Native.SetWindowPos(Handle, after, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
    }

    bool Below(IntPtr after)
    {
        var above = Native.GetWindow(Handle, Native.GW_HWNDPREV);
        for (int hops = 0; above != IntPtr.Zero && hops < 64; hops++)
        {
            if (above == after) return true;
            if (Native.IsWindowVisible(above) && Native.GetWindowRect(above, out var r) && r.ToRectangle().IntersectsWith(_bounds)) return false;
            above = Native.GetWindow(above, Native.GW_HWNDPREV);
        }
        return above == IntPtr.Zero && after == Native.HWND_TOPMOST;
    }

    Rectangle Relative(Rectangle r) => r with { X = r.X - _bounds.X, Y = r.Y - _bounds.Y };

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hwnd, int cmd);

    void CreateSurface()
    {
        FreeSurface();
        var info = new Native.BITMAPINFOHEADER
        {
            Size = 40, Width = _bounds.Width, Height = -_bounds.Height, Planes = 1, BitCount = 32,
        };
        var screenDc = Native.GetDC(IntPtr.Zero);
        _memDc = Native.CreateCompatibleDC(screenDc);
        _dib = Native.CreateDIBSection(screenDc, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);
        Native.ReleaseDC(IntPtr.Zero, screenDc);
        _oldBitmap = Native.SelectObject(_memDc, _dib);
        _bits = bits;
        _bitmap = new Bitmap(_bounds.Width, _bounds.Height, _bounds.Width * 4, PixelFormat.Format32bppPArgb, bits);
    }

    public void Render(Action<Graphics> draw, int opacityPercent)
    {
        if (!_visible || _bitmap == null) return;
        using (var g = Graphics.FromImage(_bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            draw(g);
        }
        Push(opacityPercent);
    }

    public bool Present(int[] pixels, int opacityPercent)
    {
        int count = _bounds.Width * _bounds.Height;
        if (!_visible || _bitmap == null || pixels.Length != count) return false;
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, _bits, count);
        Push(opacityPercent);
        return true;
    }

    public void CopyFrom(OverlayWindow source, int opacityPercent)
    {
        if (!_visible || _bitmap == null || source.Pixels == IntPtr.Zero || source.Bounds.Size != _bounds.Size) return;
        Native.CopyMemory(_bits, source.Pixels, (nint)_bounds.Width * _bounds.Height * 4);
        Push(opacityPercent);
    }

    void Push(int opacityPercent)
    {
        var pos = new Native.POINT { X = _bounds.X, Y = _bounds.Y };
        var size = new Native.SIZE { W = _bounds.Width, H = _bounds.Height };
        var src = new Native.POINT();
        var blend = new Native.BLENDFUNCTION { Alpha = (byte)(opacityPercent * 255 / 100), Format = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, _memDc, ref src, 0, ref blend, 2);
    }

    void FreeSurface()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        if (_memDc != IntPtr.Zero)
        {
            Native.SelectObject(_memDc, _oldBitmap);
            Native.DeleteObject(_dib);
            Native.DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
            _bits = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        FreeSurface();
        Background.Dispose();
        Bloom.Dispose();
        DestroyHandle();
    }
}
