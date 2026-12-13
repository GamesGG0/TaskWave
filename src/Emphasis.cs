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

    public static float At((float Low, float Mid, float High) weights, float position)
    {
        var (low, mid, high) = weights;
        float toMid = Math.Clamp((position - 0.25f) / 0.12f, 0, 1), toHigh = Math.Clamp((position - 0.7f) / 0.12f, 0, 1);
        return low + (mid - low) * toMid + (high - mid) * toHigh;
    }
}
