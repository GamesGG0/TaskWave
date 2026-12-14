namespace TaskWave;

static class Program
{
    const string Id = "Kiisum.TaskWave";

    [STAThread]
    static void Main(string[] args)
    {
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Id + "-show");
        using var mutex = new Mutex(true, Id, out bool first);
        if (!first)
        {
            using (var self = System.Diagnostics.Process.GetCurrentProcess())
                foreach (var other in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
                    using (other)
                        if (other.Id != self.Id) Native.AllowSetForegroundWindow(other.Id);
            showSignal.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp(args.Contains("--demo"), showSignal));
    }
}

sealed class TrayApp : ApplicationContext
{
    readonly Settings _settings = Settings.Load();
    readonly Visualizer _visualizer;
    readonly NotifyIcon _tray;
    readonly Control _ui = new();
    SettingsForm? _form;

    public TrayApp(bool demo, EventWaitHandle showSignal)
    {
        bool firstRun = !Settings.Exists;
        _visualizer = new Visualizer(_settings, demo);
        _ = _ui.Handle;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        var pause = new ToolStripMenuItem("Pause") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => { _visualizer.Paused = pause.Checked; _visualizer.Refresh(); };
        menu.Items.Add(pause);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = CreateIcon(_settings.TrayIcon), Text = "TaskWave", ContextMenuStrip = menu, Visible = true };
        _iconStyle = _settings.TrayIcon;
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => _ui.BeginInvoke(ShowSettings), null, -1, false);
        if (firstRun) _ui.BeginInvoke(ShowSettings);
    }

    void ShowSettings()
    {
        if (_form == null || _form.IsDisposed)
        {
            _form = new SettingsForm(_settings, () => { _visualizer.Refresh(); UpdateIcon(); }, _visualizer.Audio);
            _form.FormClosed += (_, _) => _visualizer.Interactive = false;
            _visualizer.Interactive = true;
            _visualizer.Refresh();
            _form.Show();
        }
        _form.WindowState = FormWindowState.Normal;
        _form.TopMost = true;
        _form.TopMost = false;
        _form.Activate();
    }

    TrayIconStyle _iconStyle;

    void UpdateIcon()
    {
        if (_iconStyle == _settings.TrayIcon) return;
        _iconStyle = _settings.TrayIcon;
        var old = _tray.Icon;
        _tray.Icon = CreateIcon(_iconStyle);
        old?.Dispose();
    }

    static Icon CreateIcon(TrayIconStyle style)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            int[] heights = [14, 26, 20, 30];
            Color[] colors = style switch
            {
                TrayIconStyle.White => [Color.White, Color.White, Color.White, Color.White],
                TrayIconStyle.Black => [Color.Black, Color.Black, Color.Black, Color.Black],
                _ => [Color.DeepPink, Color.MediumOrchid, Color.MediumSlateBlue, Color.DeepSkyBlue],
            };
            for (int i = 0; i < 4; i++)
            {
                using var brush = new SolidBrush(colors[i]);
                g.FillRectangle(brush, 1 + i * 8, 31 - heights[i], 6, heights[i]);
            }
        }
        var handle = bitmap.GetHicon();
        var icon = (Icon)Icon.FromHandle(handle).Clone();
        Native.DestroyIcon(handle);
        return icon;
    }

    protected override void ExitThreadCore()
    {
        _form?.Close();
        _settings.Save();
        _tray.Visible = false;
        _tray.Dispose();
        _visualizer.Dispose();
        base.ExitThreadCore();
    }
}
