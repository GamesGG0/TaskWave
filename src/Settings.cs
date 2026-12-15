using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace TaskWave;

enum VisualStyle { Barras, Montaña, Onda, Waveform, Cinta }
enum ColorMode { GradienteHorizontal, GradienteVertical, Arcoiris, Solido, PorNivel }
enum LayerMode { Detras, Encima }
enum TrayIconStyle { Color, White, Black }
enum BackgroundColorMode { Colorful, Visualizer, Custom }
enum Harmony { Monochromatic, Analogous, Complementary, SplitComplementary, Triadic, Rectangle, Square }
enum MusicStyle { Balanced, Edm, Pop, Rock, HipHop, Acoustic, Custom }

sealed class Settings
{
    public VisualStyle Style { get; set; } = VisualStyle.Barras;
    public ColorMode Colors { get; set; } = ColorMode.GradienteHorizontal;
    public LayerMode Layer { get; set; } = LayerMode.Detras;

    public string Color1 { get; set; } = "#FF3CAC";
    public string Color2 { get; set; } = "#784BA0";
    public string Color3 { get; set; } = "#2BD2FF";

    public string LowColor { get; set; } = "#2EE66B";
    public string MidColor { get; set; } = "#FFE13B";
    public string HighColor { get; set; } = "#FF3B3B";
    public int LowLevel { get; set; } = 30;
    public int MidLevel { get; set; } = 65;
    public int HighLevel { get; set; } = 95;

    public int SensitivityDb { get; set; } = 6;
    public int Smoothing { get; set; } = 35;
    public int Height { get; set; } = 48;
    public int Opacity { get; set; } = 90;
    public int Bars { get; set; } = 96;
    public int Gap { get; set; } = 3;
    public int WaveSamples { get; set; } = 4096;
    public int HistorySeconds { get; set; } = 8;
    public bool Mirror { get; set; }
    public int MirrorPosition { get; set; } = 100;
    public TrayIconStyle TrayIcon { get; set; } = TrayIconStyle.Color;
    public bool Priority { get; set; }
    public bool Advanced { get; set; }
    public bool AllMonitors { get; set; } = true;
    public int Fps { get; set; } = 60;
    public int Version { get; set; }
    public int DelayMs { get; set; }
    public int Glow { get; set; }
    public int GlowSpill { get; set; } = 40;
    public int Punch { get; set; }
    public int Brightness { get; set; } = 100;
    public int GlowSensitivity { get; set; } = 100;
    public int BassFlash { get; set; }
    public MusicStyle MusicStyle { get; set; }
    public int CustomLow { get; set; } = 100;
    public int CustomMid { get; set; } = 100;
    public int CustomHigh { get; set; } = 100;

    public bool Background { get; set; }
    public bool BackgroundTiles { get; set; } = true;
    public bool BackgroundBars { get; set; } = true;
    public bool BackgroundGlow { get; set; } = true;
    public bool BackgroundLines { get; set; } = true;
    public bool BackgroundMood { get; set; }
    public int BackgroundBrightness { get; set; } = 100;
    public int DrumTiles { get; set; } = 100;
    public int BassTiles { get; set; } = 100;
    public int PianoTiles { get; set; } = 100;
    public int HatTiles { get; set; } = 100;
    public int StaticTiles { get; set; } = 100;
    public int BarStrength { get; set; } = 100;
    public int DrumSensitivity { get; set; } = 100;
    public int BassSensitivity { get; set; } = 100;
    public int PianoSensitivity { get; set; } = 100;
    public int HatSensitivity { get; set; } = 100;
    public int StaticSensitivity { get; set; } = 100;
    public int BarSensitivity { get; set; } = 100;
    public BackgroundColorMode BackgroundColors { get; set; }
    public Harmony BackgroundHarmony { get; set; } = Harmony.Analogous;
    public string BackgroundBaseColor { get; set; } = "#FF3B6B";
    public int BackgroundRotation { get; set; } = 25;
    public string MainColor { get; set; } = "#6BACFF";
    public string SecondColor { get; set; } = "#E69600";
    public string AccentColor { get; set; } = "#FE7A8E";
    public int BackgroundOpacity { get; set; } = 70;
    public int TileSize { get; set; } = 16;

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static string FilePath => Path.Combine(AppData, "Kiisum!", "TaskWave", "settings.json");
    static string OldFilePath => Path.Combine(AppData, "TaskWave", "settings.json");

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static bool Exists => File.Exists(FilePath);

    public static Settings Load()
    {
        try
        {
            if (!Exists && File.Exists(OldFilePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.Move(OldFilePath, FilePath);
                Directory.Delete(Path.GetDirectoryName(OldFilePath)!);
            }
            if (Exists)
            {
                string text = File.ReadAllText(FilePath);
                return Migrate(JsonSerializer.Deserialize<Settings>(text, Json), JsonNode.Parse(text) as JsonObject);
            }
        }
        catch (Exception e) when (e is IOException or JsonException) { }
        return Migrate(null, null);
    }

    const int CurrentVersion = 3;

    static Settings Migrate(Settings? s, JsonObject? saved)
    {
        if (s == null) return new() { Version = CurrentVersion };
        if (s.Version < 2 && s.Layer == LayerMode.Encima) s.Opacity = Math.Max(10, s.Opacity / 2);
        if (s.Version < 3 && saved != null)
        {
            int Rescale(string name, int v) => saved.ContainsKey(name) ? (int)MathF.Round(100 * MathF.Pow(2, (Math.Clamp(v, 0, 100) - 50) / 50f)) : v;
            s.GlowSensitivity = Rescale(nameof(GlowSensitivity), s.GlowSensitivity);
            s.DrumSensitivity = Rescale(nameof(DrumSensitivity), s.DrumSensitivity);
            s.BassSensitivity = Rescale(nameof(BassSensitivity), s.BassSensitivity);
            s.PianoSensitivity = Rescale(nameof(PianoSensitivity), s.PianoSensitivity);
            s.HatSensitivity = Rescale(nameof(HatSensitivity), s.HatSensitivity);
            s.StaticSensitivity = Rescale(nameof(StaticSensitivity), s.StaticSensitivity);
            s.BarSensitivity = Rescale(nameof(BarSensitivity), s.BarSensitivity);
        }
        s.Version = CurrentVersion;
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (IOException) { }
    }

    public static Color Parse(string hex)
    {
        var digits = hex.TrimStart('#');
        if (digits.Length == 8 && uint.TryParse(digits, System.Globalization.NumberStyles.HexNumber, null, out uint argb))
            return Color.FromArgb(unchecked((int)argb));
        try { return ColorTranslator.FromHtml(hex); }
        catch (Exception) { return Color.White; }
    }

    public static string ToHex(Color c)
    {
        var rgb = $"{c.R:X2}{c.G:X2}{c.B:X2}";
        return c.A == 255 ? $"#{rgb}" : $"#{c.A:X2}{rgb}";
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("TaskWave") != null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("TaskWave", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("TaskWave", false);
        }
    }
}
