namespace TaskWave;

sealed class SettingsForm : Form
{
    readonly Settings _s;
    readonly Action _changed;
    readonly TableLayoutPanel _layout = new()
    {
        ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 4, 6, 10),
    };
    TableLayoutPanel _table = new();
    readonly List<Action> _reload = [];
    bool _loading, _clearTaskbar = TranslucentTbRunning();
    readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 600 };
    readonly ToolTip _tips = new();

    readonly List<(Control[] Controls, Func<bool> Applies)> _conditional = [];

    static readonly (string Name, ColorMode Mode, string C1, string C2, string C3)[] Presets =
    [
        ("Neon", ColorMode.GradienteHorizontal, "#FF3CAC", "#784BA0", "#2BD2FF"),
        ("Sunset", ColorMode.GradienteVertical, "#FF512F", "#F09819", "#FFE259"),
        ("Ocean", ColorMode.GradienteVertical, "#0052D4", "#4364F7", "#6FFFE9"),
        ("Forest", ColorMode.GradienteHorizontal, "#11998E", "#38EF7D", "#C6FF6B"),
        ("Rainbow", ColorMode.Arcoiris, "#FF0000", "#00FF00", "#0000FF"),
        ("White", ColorMode.Solido, "#FFFFFF", "#FFFFFF", "#FFFFFF"),
    ];

    public SettingsForm(Settings settings, Action changed, AudioCapture? audio = null)
    {
        _s = settings;
        _changed = changed;

        Text = "TaskWave";
        Font = new Font("Segoe UI", 9f);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        bool Style(params VisualStyle[] styles) => styles.Contains(_s.Style);
        bool ByLevel() => _s.Colors == ColorMode.PorNivel;
        bool Advanced() => _s.Advanced;

        Column();
        Header("Visualizer");
        Choice("Style", ["Bars", "Mountain", "Wave", "Waveform", "Scrolling waveform"],
            () => (int)_s.Style, v => _s.Style = (VisualStyle)v);
        Choice("Color mode", ["Horizontal gradient", "Vertical gradient", "Animated rainbow", "Solid", "By audio level"],
            () => (int)_s.Colors, v => _s.Colors = (ColorMode)v);

        When(() => !ByLevel(), PresetRow());
        ColorRow();
        When(ByLevel, LevelRow("Low level", () => _s.LowColor, v => _s.LowColor = v, s => s.LowLevel, v => _s.LowLevel = v));
        When(ByLevel, LevelRow("Mid level", () => _s.MidColor, v => _s.MidColor = v, s => s.MidLevel, v => _s.MidLevel = v));
        When(ByLevel, LevelRow("High level", () => _s.HighColor, v => _s.HighColor = v, s => s.HighLevel, v => _s.HighLevel = v));

        When(() => Style(VisualStyle.Barras, VisualStyle.Montaña),
            Slider("Smoothing", 0, 100, s => s.Smoothing, v => _s.Smoothing = v, v => $"{v}%"));
        var density = Slider("Bar count", 16, 256, s => s.Bars, v => _s.Bars = v, v => $"{v}");
        When(() => Style(VisualStyle.Barras, VisualStyle.Montaña, VisualStyle.Onda), density);
        _reload.Add(() => density[0].Text = _s.Style == VisualStyle.Barras ? "Bar count" : "Detail");
        When(() => Style(VisualStyle.Barras),
            Slider("Bar gap", 0, 12, s => s.Gap, v => _s.Gap = v, v => $"{v} px"));
        When(() => Style(VisualStyle.Waveform),
            Slider("Samples", 512, 16384, s => s.WaveSamples, v => _s.WaveSamples = v, v => $"{v}"));
        When(() => Style(VisualStyle.Cinta),
            Slider("History", 2, WaveHistory.MaxSeconds, s => s.HistorySeconds, v => _s.HistorySeconds = v, v => $"{v} s"));
        When(() => Style(VisualStyle.Barras, VisualStyle.Montaña),
            Check("Mirror", () => _s.Mirror, v => _s.Mirror = v));
        When(() => Style(VisualStyle.Barras, VisualStyle.Montaña) && _s.Mirror,
            Slider("Bass position", 0, 100, s => s.MirrorPosition, v => _s.MirrorPosition = v,
                v => v == 100 ? "Center" : v == 0 ? "Sides" : $"{v}%"));

        Slider("Height", 8, 300, s => s.Height, v => _s.Height = v, v => $"{v} px");
        Slider("Opacity", 10, 100, s => s.Opacity, v => _s.Opacity = v, v => $"{v}%");
        When(Advanced, Slider("Brightness", 25, 200, s => s.Brightness, v => _s.Brightness = v, v => $"{v}%"));
        When(Advanced, Slider("Punch", 0, 100, s => s.Punch, v => _s.Punch = v, v => v == 0 ? "Off" : $"{v}%"));
        When(Advanced, Slider("Glow", 0, 100, s => s.Glow, v => _s.Glow = v, v => v == 0 ? "Off" : $"{v}%"));
        bool Glowing() => _s.Advanced && (_s.Glow > 0 || (_s.Background && _s.BackgroundGlow));
        When(Glowing, Slider("Glow sensitivity", 0, 300, s => s.GlowSensitivity, v => _s.GlowSensitivity = v, v => $"{v}%"));
        When(Glowing, Slider("Glow spill", 0, 200, s => s.GlowSpill, v => _s.GlowSpill = v, v => v == 0 ? "Off" : $"{v} px"));

        Header("Sound");
        Slider("Sensitivity", -20, 40, s => s.SensitivityDb, v => _s.SensitivityDb = v, v => $"{v:+0;-0;0} dB");
        When(Advanced, Choice("Music style", ["Balanced", "EDM", "Pop", "Rock", "Hip-hop", "Acoustic / classical", "Custom"],
            () => (int)_s.MusicStyle, v => { _s.MusicStyle = (MusicStyle)v; Emphasis.ApplyPreset(_s); }));
        bool CustomStyle() => _s.Advanced && _s.MusicStyle == MusicStyle.Custom;
        When(CustomStyle, Slider("Lows", 0, 200, s => s.CustomLow, v => _s.CustomLow = v, v => $"{v}%"));
        When(CustomStyle, Slider("Mids", 0, 200, s => s.CustomMid, v => _s.CustomMid = v, v => $"{v}%"));
        When(CustomStyle, Slider("Highs", 0, 200, s => s.CustomHigh, v => _s.CustomHigh = v, v => $"{v}%"));
        When(Advanced, Slider("Bass flash", -300, 300, s => s.BassFlash, v => _s.BassFlash = v, v => v == 0 ? "Off" : v < 0 ? $"{v}% dark" : $"{v}%"));
        When(Advanced, Slider("Visual delay", 0, Visualizer.MaxDelayMs, s => s.DelayMs, v => _s.DelayMs = v, v => v == 0 ? "Off" : $"{v} ms"));
        if (audio != null)
        {
            var detect = new Button { Text = "Detect delay…", AutoSize = true };
            detect.Click += (_, _) =>
            {
                using var test = new DelayTest(audio, _s.Fps >= 60 ? 60 : 30);
                if (test.ShowDialog(this) != DialogResult.OK) return;
                _s.DelayMs = test.DelayMs;
                Apply();
            };
            _tips.SetToolTip(detect, "Plays a short click track. Tap along with what you hear to measure how late your headphones or speakers play sound");
            When(Advanced, Row("", detect));
        }

        Column();
        Header("Background");
        Check("Animated background", () => _s.Background, v => _s.Background = v);
        When(() => _s.Background && _s.Layer == LayerMode.Detras && !_clearTaskbar, CoveredHint());
        When(() => _s.Advanced && _s.Background, EffectRow());
        When(() => _s.Advanced && _s.Background, Choice("Background colors", ["Match visualizer", "Custom", "Same as visualizer"],
            () => _s.BackgroundColors switch { BackgroundColorMode.Custom => 1, BackgroundColorMode.Visualizer => 2, _ => 0 },
            v => _s.BackgroundColors = v switch { 1 => BackgroundColorMode.Custom, 2 => BackgroundColorMode.Visualizer, _ => BackgroundColorMode.Colorful }));
        bool Harmonized() => _s.Advanced && _s.Background && _s.BackgroundColors == BackgroundColorMode.Colorful;
        bool Paletted() => _s.Advanced && _s.Background && _s.BackgroundColors != BackgroundColorMode.Visualizer;
        When(Harmonized, Choice("Harmony", ["Monochromatic", "Analogous", "Complementary", "Split complementary", "Triadic", "Rectangle", "Square"],
            () => (int)_s.BackgroundHarmony, v => _s.BackgroundHarmony = (Harmony)v));
        var baseColor = Row("Base color", Swatch(() => _s.BackgroundBaseColor, v => _s.BackgroundBaseColor = v));
        _tips.SetToolTip(baseColor[1], "Your visualizer color has no hue (white, gray or black), so the palette is built from this color");
        When(() => Harmonized() && ColorWheel.Anchor(_s, 0) is null, baseColor);
        When(Paletted, PaletteRow());
        var mood = Row("Mood colors", CreateCheck("Scary or happy colors per song section", () => _s.BackgroundMood, v => _s.BackgroundMood = v));
        _tips.SetToolTip(mood[1], "When a new section of the song starts, dark-sounding music turns the palette scary and bright-sounding music turns it happy");
        When(Paletted, mood);
        When(Paletted,
            Slider("Color rotation", 0, 100, s => s.BackgroundRotation, v => _s.BackgroundRotation = v, v => v == 0 ? "Off" : $"{v}%"));
        When(() => _s.Advanced && _s.Background && _s.BackgroundTiles,
            Slider("Tile size", 4, 48, s => s.TileSize, v => _s.TileSize = v, v => $"{v} px"));
        bool Tiled() => _s.Advanced && _s.Background && _s.BackgroundTiles;
        bool Barred() => _s.Advanced && _s.Background && _s.BackgroundBars;
        string Strength(int v) => v == 0 ? "Off" : $"{v}%";
        When(Tiled, Slider("Drum intensity", 0, 300, s => s.DrumTiles, v => _s.DrumTiles = v, Strength));
        When(Tiled, Slider("Drum sensitivity", 0, 300, s => s.DrumSensitivity, v => _s.DrumSensitivity = v, Strength));
        When(Tiled, Slider("Bass intensity", 0, 300, s => s.BassTiles, v => _s.BassTiles = v, Strength));
        When(Tiled, Slider("Bass sensitivity", 0, 300, s => s.BassSensitivity, v => _s.BassSensitivity = v, Strength));
        When(Tiled, Slider("Piano intensity", 0, 300, s => s.PianoTiles, v => _s.PianoTiles = v, Strength));
        When(Tiled, Slider("Piano sensitivity", 0, 300, s => s.PianoSensitivity, v => _s.PianoSensitivity = v, Strength));
        When(Tiled, Slider("Hi-hat intensity", 0, 300, s => s.HatTiles, v => _s.HatTiles = v, Strength));
        When(Tiled, Slider("Hi-hat sensitivity", 0, 300, s => s.HatSensitivity, v => _s.HatSensitivity = v, Strength));
        When(Tiled, Slider("Static intensity", 0, 300, s => s.StaticTiles, v => _s.StaticTiles = v, Strength));
        When(Tiled, Slider("Static sensitivity", 0, 300, s => s.StaticSensitivity, v => _s.StaticSensitivity = v, Strength));
        When(Barred, Slider("Running bar intensity", 0, 300, s => s.BarStrength, v => _s.BarStrength = v, Strength));
        When(Barred, Slider("Running bar sensitivity", 0, 300, s => s.BarSensitivity, v => _s.BarSensitivity = v, Strength));
        When(() => _s.Advanced && _s.Background,
            Slider("Background brightness", 25, 200, s => s.BackgroundBrightness, v => _s.BackgroundBrightness = v, v => $"{v}%"));
        When(() => _s.Advanced && _s.Background,
            Slider("Background opacity", 0, 100, s => s.BackgroundOpacity, v => _s.BackgroundOpacity = v, v => $"{v}%"));

        Header("App");
        Choice("Position", ["Behind the taskbar", "On top"], () => (int)_s.Layer, v => _s.Layer = (LayerMode)v);
        Choice("Frame rate", ["30 FPS", "60 FPS"], () => _s.Fps >= 60 ? 1 : 0, v => _s.Fps = v == 1 ? 60 : 30);
        Choice("Tray icon", ["Colorful", "White", "Black"], () => (int)_s.TrayIcon, v => _s.TrayIcon = (TrayIconStyle)v);
        Check("Priority mode (never pause or hide)", () => _s.Priority, v => _s.Priority = v);
        Check("Show on all monitors", () => _s.AllMonitors, v => _s.AllMonitors = v);
        Check("Start with Windows", () => Settings.StartWithWindows, v => Settings.StartWithWindows = v);
        Check("Advanced mode (show every fine-tuning option)", () => _s.Advanced, v => _s.Advanced = v);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(_layout);
        Controls.Add(scroller);
        _layout.SizeChanged += (_, _) => Fit();
        Reload();
        Fit();
        Activated += (_, _) =>
        {
            bool clear = TranslucentTbRunning();
            if (clear == _clearTaskbar) return;
            _clearTaskbar = clear;
            UpdateVisibility();
        };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); _s.Save(); };
        FormClosed += (_, _) => { _saveTimer.Dispose(); _tips.Dispose(); _s.Save(); };
    }

    void Reload()
    {
        _loading = true;
        foreach (var load in _reload) load();
        _loading = false;
        UpdateVisibility();
    }

    void Apply()
    {
        if (_loading) return;
        Reload();
        _changed();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    void Fit()
    {
        int limit = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height);
        var size = _layout.Size;
        bool scroll = size.Height > limit;
        ClientSize = new Size(size.Width + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(size.Height, limit));
    }

    void When(Func<bool> applies, params Control[] controls) => _conditional.Add((controls, applies));

    void UpdateVisibility()
    {
        _layout.SuspendLayout();
        foreach (var (controls, applies) in _conditional)
        {
            bool visible = applies();
            foreach (var control in controls) control.Visible = visible;
        }
        _layout.ResumeLayout();
    }

    void Column()
    {
        _table = new TableLayoutPanel
        {
            ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10, 0, 10, 0), Anchor = AnchorStyles.Top | AnchorStyles.Left,
        };
        _layout.Controls.Add(_table, _layout.Controls.Count, 0);
    }

    void Header(string text)
    {
        var label = new Label
        {
            Text = text, AutoSize = true, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold),
            Margin = new Padding(0, _table.RowCount == 0 ? 8 : 20, 0, 6),
        };
        _table.Controls.Add(label, 0, _table.RowCount++);
        _table.SetColumnSpan(label, 3);
    }

    Control[] Row(string label, Control control, Control? extra = null)
    {
        int row = _table.RowCount++;
        var title = new Label { Text = label.Trim(), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 7) };
        _table.Controls.Add(title, 0, row);
        control.Anchor = AnchorStyles.Left;
        _table.Controls.Add(control, 1, row);
        if (extra == null)
        {
            _table.SetColumnSpan(control, 2);
            return [title, control];
        }
        _table.Controls.Add(extra, 2, row);
        return [title, control, extra];
    }

    Control[] Choice(string label, string[] items, Func<int> get, Action<int> set)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        box.Items.AddRange(items);
        box.SelectedIndexChanged += (_, _) => { if (!_loading) { set(box.SelectedIndex); Apply(); } };
        _reload.Add(() => box.SelectedIndex = get());
        return Row(label, box);
    }

    TrackBar CreateBar(int min, int max, int width, Func<Settings, int> get, Action<int> set, Func<int, string> format, Label value)
    {
        var bar = new TrackBar { Minimum = min, Maximum = max, TickStyle = TickStyle.None, Width = width, AutoSize = false, Height = 28 };
        bar.ValueChanged += (_, _) =>
        {
            value.Text = format(bar.Value);
            if (!_loading) { set(bar.Value); Apply(); }
        };
        _reload.Add(() => { bar.Value = Math.Clamp(get(_s), min, max); value.Text = format(bar.Value); });
        bar.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) bar.Value = get(new Settings()); };
        return bar;
    }

    static Label ValueLabel() => new() { AutoSize = false, Width = 60, Anchor = AnchorStyles.Left };

    Control[] Slider(string label, int min, int max, Func<Settings, int> get, Action<int> set, Func<int, string> format)
    {
        var value = ValueLabel();
        return Row(label, CreateBar(min, max, 220, get, set, format, value), value);
    }

    Control[] LevelRow(string label, Func<string> getColor, Action<string> setColor, Func<Settings, int> get, Action<int> set)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.Add(Swatch(getColor, setColor, 34));
        var value = ValueLabel();
        panel.Controls.Add(CreateBar(0, 100, 180, get, set, v => $"{v}%", value));
        return Row(label, panel, value);
    }

    CheckBox CreateCheck(string label, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { Text = label, AutoSize = true };
        box.CheckedChanged += (_, _) => { if (!_loading) { set(box.Checked); Apply(); } };
        _reload.Add(() => box.Checked = get());
        return box;
    }

    CheckBox Check(string label, Func<bool> get, Action<bool> set)
    {
        var box = CreateCheck(label, get, set);
        box.Margin = new Padding(3, 6, 3, 6);
        _table.Controls.Add(box, 0, _table.RowCount++);
        _table.SetColumnSpan(box, 3);
        return box;
    }

    static bool TranslucentTbRunning()
    {
        var found = System.Diagnostics.Process.GetProcessesByName("TranslucentTB");
        foreach (var process in found) process.Dispose();
        return found.Length > 0;
    }

    LinkLabel CoveredHint()
    {
        const string onTop = "switch Position to On top", clear = "TranslucentTB";
        const string text = "Can't see it? The Windows taskbar hides what is behind it: " + onTop + ", or make the taskbar clear with " + clear + ".";
        var hint = new LinkLabel { Text = text, AutoSize = true, MaximumSize = new Size(300, 0), Margin = new Padding(3, 0, 3, 6) };
        hint.Links.Clear();
        hint.Links.Add(text.IndexOf(onTop), onTop.Length, LayerMode.Encima);
        hint.Links.Add(text.IndexOf(clear), clear.Length, "https://github.com/TranslucentTB/TranslucentTB");
        hint.LinkClicked += (_, e) =>
        {
            if (e.Link?.LinkData is LayerMode layer)
            {
                _s.Layer = layer;
                Apply();
            }
            else if (e.Link?.LinkData is string url)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        };
        _table.Controls.Add(hint, 0, _table.RowCount++);
        _table.SetColumnSpan(hint, 3);
        return hint;
    }

    Control[] EffectRow()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.Add(CreateCheck("Tiles", () => _s.BackgroundTiles, v => _s.BackgroundTiles = v));
        panel.Controls.Add(CreateCheck("Running bars", () => _s.BackgroundBars, v => _s.BackgroundBars = v));
        panel.Controls.Add(CreateCheck("Glow", () => _s.BackgroundGlow, v => _s.BackgroundGlow = v));
        panel.Controls.Add(CreateCheck("Dark lines", () => _s.BackgroundLines, v => _s.BackgroundLines = v));
        return Row("Effects", panel);
    }

    Control[] PaletteRow()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        (string Tip, Func<string> Get, Action<string> Set)[] parts =
        [
            ("Main (60%): piano and glow", () => _s.MainColor, v => _s.MainColor = v),
            ("Second (30%): bass", () => _s.SecondColor, v => _s.SecondColor = v),
            ("Accent (10%): drums, hi-hats and running bars", () => _s.AccentColor, v => _s.AccentColor = v),
        ];
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            int index = i;
            var swatch = Swatch(() => _s.BackgroundColors == BackgroundColorMode.Custom ? part.Get() : Generated(index), v =>
            {
                if (_s.BackgroundColors != BackgroundColorMode.Custom)
                {
                    (_s.MainColor, _s.SecondColor, _s.AccentColor) = (Generated(ColorWheel.Main), Generated(ColorWheel.Second), Generated(ColorWheel.Accent));
                    _s.BackgroundColors = BackgroundColorMode.Custom;
                }
                part.Set(v);
            });
            _tips.SetToolTip(swatch, part.Tip);
            panel.Controls.Add(swatch);
        }
        return Row("Palette", panel);
    }

    string Generated(int index)
    {
        var palette = new Color[3];
        ColorWheel.Palette(_s, 0, 0, palette);
        return Settings.ToHex(palette[index]);
    }

    Control[] PresetRow()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        box.Items.AddRange([.. Presets.Select(p => p.Name)]);
        box.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || box.SelectedIndex < 0) return;
            var p = Presets[box.SelectedIndex];
            (_s.Colors, _s.Color1, _s.Color2, _s.Color3) = (p.Mode, p.C1, p.C2, p.C3);
            Apply();
        };
        _reload.Add(() => box.SelectedIndex = Array.FindIndex(Presets,
            p => (p.Mode, p.C1, p.C2, p.C3) == (_s.Colors, _s.Color1, _s.Color2, _s.Color3)));
        return Row("Theme", box);
    }

    void ColorRow()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        var first = Swatch(() => _s.Color1, v => _s.Color1 = v);
        var second = Swatch(() => _s.Color2, v => _s.Color2 = v);
        var third = Swatch(() => _s.Color3, v => _s.Color3 = v);
        panel.Controls.AddRange([first, second, third]);

        bool Gradient() => _s.Colors is ColorMode.GradienteHorizontal or ColorMode.GradienteVertical;
        When(() => Gradient() || _s.Colors == ColorMode.Solido, Row("Colors", panel));
        When(Gradient, second, third);
    }

    Button Swatch(Func<string> get, Action<string> set, int width = 68)
    {
        var button = new Button { Width = width, Height = 26, FlatStyle = FlatStyle.Flat };
        button.Paint += (_, e) => ColorPicker.PaintSwatch(e.Graphics, button.ClientRectangle, Settings.Parse(get()));
        button.Click += (_, _) =>
        {
            using var picker = new ColorPicker(Settings.Parse(get()));
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            set(Settings.ToHex(picker.Color));
            Apply();
        };
        _reload.Add(button.Invalidate);
        return button;
    }
}
