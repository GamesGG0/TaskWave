namespace TaskWave;

static class ColorWheel
{
    public const int Drums = 0, Bass = 1, Keys = 2, Hats = 3;
    public const int Main = 0, Second = 1, Accent = 2;
    const float Lightness = 0.72f, NoteStep = 6, NoteLift = 0.006f, Sway = 30;

    static readonly (float Hue, float Light, float Chroma)[][] Schemes =
    [
        [(0, 0.72f, 1), (0, 0.58f, 0.85f), (0, 0.86f, 0.6f)],
        [(30, 0.72f, 1), (-30, 0.72f, 1), (0, 0.72f, 1)],
        [(180, 0.72f, 1), (180, 0.6f, 0.8f), (0, 0.72f, 1)],
        [(150, 0.72f, 1), (210, 0.72f, 1), (0, 0.72f, 1)],
        [(120, 0.72f, 1), (240, 0.72f, 1), (0, 0.72f, 1)],
        [(180, 0.72f, 1), (60, 0.72f, 1), (240, 0.72f, 1)],
        [(180, 0.72f, 1), (90, 0.72f, 1), (270, 0.72f, 1)],
    ];

    public static float Speed(Settings s) =>
        s.BackgroundColors == BackgroundColorMode.Visualizer ? 0 : Math.Clamp(s.BackgroundRotation, 0, 100) * 0.4f;

    public static void Fill(Settings s, float rotation, float time, Color[] roles, Color[] notes, Mood? mood)
    {
        var palette = new Color[3];
        Palette(s, rotation, time, palette);
        if (mood != null && s.BackgroundMood) mood.Apply(palette);
        roles[Drums] = roles[Hats] = palette[Accent];
        roles[Bass] = palette[Second];
        roles[Keys] = palette[Main];
        var main = Oklab.ToTone(palette[Main]);
        float hue = Oklab.Hue(main), chroma = main.C * 0.95f;
        for (int n = 0; n < notes.Length; n++)
            notes[n] = Oklab.ToColor(Oklab.FromLch(main.L + (n - 5.5f) * NoteLift, chroma, hue + (n - 5.5f) * NoteStep, main.Alpha));
    }

    public static void Palette(Settings s, float rotation, float time, Span<Color> palette)
    {
        if (s.BackgroundColors == BackgroundColorMode.Custom)
        {
            palette[Main] = Even(Settings.Parse(s.MainColor), rotation);
            palette[Second] = Even(Settings.Parse(s.SecondColor), rotation);
            palette[Accent] = Even(Settings.Parse(s.AccentColor), rotation);
            return;
        }

        var anchor = Anchor(s, time);
        var source = anchor ?? Oklab.ToTone(Settings.Parse(s.BackgroundBaseColor));
        float spin = anchor is null ? rotation : Sway * MathF.Sin(rotation * MathF.PI / 180);
        float chroma = Math.Clamp(source.C * 0.75f, 0.05f, 0.14f), hue = Oklab.Hue(source) + spin;
        var scheme = Schemes[Math.Clamp((int)s.BackgroundHarmony, 0, Schemes.Length - 1)];
        for (int i = 0; i < palette.Length; i++)
            palette[i] = Oklab.ToColor(Oklab.FromLch(scheme[i].Light + Lift(hue + scheme[i].Hue), chroma * scheme[i].Chroma, hue + scheme[i].Hue, source.Alpha));
    }

    public static Tone? Anchor(Settings s, float time)
    {
        Color[] colors = s.Colors switch
        {
            ColorMode.Solido => [Settings.Parse(s.Color1)],
            ColorMode.Arcoiris => [Renderer.FromHue(180 + time * 40)],
            ColorMode.PorNivel => [Settings.Parse(s.LowColor), Settings.Parse(s.MidColor), Settings.Parse(s.HighColor)],
            _ => [Settings.Parse(s.Color1), Settings.Parse(s.Color2), Settings.Parse(s.Color3)],
        };
        float a = 0, b = 0, chroma = 0;
        Tone vivid = default;
        foreach (var color in colors)
        {
            var tone = Oklab.ToTone(color);
            a += tone.A;
            b += tone.B;
            chroma += tone.C;
            if (tone.C > vivid.C) vivid = tone;
        }
        chroma /= colors.Length;
        if (chroma < 0.04f) return null;
        float length = MathF.Sqrt(a * a + b * b);
        if (length < 0.02f * colors.Length) (a, b, length) = (vivid.A, vivid.B, vivid.C);
        return new Tone(Lightness, a / length * chroma, b / length * chroma, 1);
    }

    static Color Even(Color c, float rotate)
    {
        var tone = Oklab.ToTone(c);
        float hue = Oklab.Hue(tone) + rotate;
        return Oklab.ToColor(Oklab.FromLch(tone.L + (Lightness + Lift(hue) - tone.L) * 0.7f, tone.C, hue, tone.Alpha));
    }

    static float Lift(float hue)
    {
        float distance = MathF.Abs(((hue - 100) % 360 + 540) % 360 - 180);
        return distance >= 60 ? 0 : 0.045f * (1 + MathF.Cos(distance / 60 * MathF.PI));
    }
}
