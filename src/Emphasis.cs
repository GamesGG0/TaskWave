namespace TaskWave;

static class Emphasis
{
    public static (float Low, float Mid, float High) Of(Settings s) => s.MusicStyle switch
    {
        MusicStyle.Custom => (Math.Clamp(s.CustomLow, 0, 200) / 100f, Math.Clamp(s.CustomMid, 0, 200) / 100f, Math.Clamp(s.CustomHigh, 0, 200) / 100f),
        MusicStyle.Edm => (1, 0.6f, 1.3f),
        MusicStyle.Pop => (1, 0.9f, 1.15f),
        MusicStyle.Rock => (0.9f, 1.15f, 1),
        MusicStyle.HipHop => (1.25f, 0.8f, 1),
        MusicStyle.Acoustic => (0.8f, 1.2f, 0.9f),
        _ => (1, 1, 1),
    };

    public static void ApplyPreset(Settings s)
    {
        int[]? p = s.MusicStyle switch
        {
            MusicStyle.Balanced => [100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100],
            MusicStyle.Edm => [130, 115, 120, 100, 70, 93, 120, 115, 120, 107, 130, 115],
            MusicStyle.Pop => [100, 100, 100, 100, 115, 107, 100, 100, 80, 93, 100, 100],
            MusicStyle.Rock => [120, 107, 90, 100, 80, 93, 110, 107, 110, 87, 120, 107],
            MusicStyle.HipHop => [120, 107, 140, 115, 90, 100, 110, 115, 70, 87, 90, 100],
            MusicStyle.Acoustic => [70, 107, 90, 107, 140, 115, 60, 93, 40, 81, 60, 93],
            _ => null,
        };
        if (p is null) return;
        (s.DrumTiles, s.DrumSensitivity, s.BassTiles, s.BassSensitivity, s.PianoTiles, s.PianoSensitivity) = (p[0], p[1], p[2], p[3], p[4], p[5]);
        (s.HatTiles, s.HatSensitivity, s.StaticTiles, s.StaticSensitivity, s.BarStrength, s.BarSensitivity) = (p[6], p[7], p[8], p[9], p[10], p[11]);
    }

    public static float At((float Low, float Mid, float High) weights, float position)
    {
        var (low, mid, high) = weights;
        float toMid = Math.Clamp((position - 0.25f) / 0.12f, 0, 1), toHigh = Math.Clamp((position - 0.7f) / 0.12f, 0, 1);
        return low + (mid - low) * toMid + (high - mid) * toHigh;
    }
}
