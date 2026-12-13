namespace TaskWave;

readonly record struct Tone(float L, float A, float B, float Alpha)
{
    public float C => MathF.Sqrt(A * A + B * B);

    public Tone Lighten(float amount, float keep) => new(L + (0.97f - L) * amount, A * keep, B * keep, Alpha);
}

static class Oklab
{
    static readonly float[] Decoded = [.. Enumerable.Range(0, 256).Select(i => MathF.Pow(i / 255f, 2.2f))];
    static readonly byte[] Encoded = [.. Enumerable.Range(0, 4096).Select(i => (byte)(MathF.Pow(i / 4095f, 1 / 2.2f) * 255 + 0.5f))];

    public static float Decode(byte channel) => Decoded[channel];

    public static int Encode(float linear) => Encoded[(int)(Math.Clamp(linear, 0, 1) * 4095)];

    public static Tone ToTone(Color c)
    {
        float r = Decoded[c.R], g = Decoded[c.G], b = Decoded[c.B];
        float l = MathF.Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b);
        float m = MathF.Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b);
        float s = MathF.Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b);
        return new Tone(0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
            1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
            0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s, c.A / 255f);
    }

    public static Tone FromLch(float lightness, float chroma, float hue, float alpha)
    {
        float radians = hue * MathF.PI / 180;
        return new Tone(lightness, chroma * MathF.Cos(radians), chroma * MathF.Sin(radians), alpha);
    }

    public static float Hue(Tone t) => MathF.Atan2(t.B, t.A) * 180 / MathF.PI;

    public static (float R, float G, float B) ToLinear(Tone t)
    {
        float lightness = Math.Clamp(t.L, 0, 1);
        float l = lightness + 0.3963377774f * t.A + 0.2158037573f * t.B;
        float m = lightness - 0.1055613458f * t.A - 0.0638541728f * t.B;
        float s = lightness - 0.0894841775f * t.A - 1.2914855480f * t.B;
        l = l * l * l;
        m = m * m * m;
        s = s * s * s;
        float r = 4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s;
        float g = -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s;
        float b = -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s;
        float gray = lightness * lightness * lightness;
        float fit = MathF.Min(Fit(r, gray), MathF.Min(Fit(g, gray), Fit(b, gray)));
        return (gray + (r - gray) * fit, gray + (g - gray) * fit, gray + (b - gray) * fit);
    }

    public static Color ToColor(Tone t)
    {
        var (r, g, b) = ToLinear(t);
        return Color.FromArgb((int)(Math.Clamp(t.Alpha, 0, 1) * 255 + 0.5f), Encode(r), Encode(g), Encode(b));
    }

    static float Fit(float value, float gray) => value > 1 ? (1 - gray) / (value - gray) : value < 0 ? gray / (gray - value) : 1;
}

struct Blend
{
    const float MaxPull = 35 * MathF.PI / 180;
    Tone _main;
    float _top, _weight, _l, _a, _b, _c, _alpha;

    public readonly float Weight => _weight;

    public void Add(Tone tone, float weight)
    {
        _weight += weight;
        _l += weight * tone.L;
        _a += weight * tone.A;
        _b += weight * tone.B;
        _c += weight * tone.C;
        _alpha += weight * tone.Alpha;
        if (weight > _top) (_top, _main) = (weight, tone);
    }

    public readonly Tone Result()
    {
        float l = _l / _weight, c = _c / _weight, alpha = _alpha / _weight;
        float meanA = _a / _weight, meanB = _b / _weight, mean = MathF.Sqrt(meanA * meanA + meanB * meanB);
        float main = _main.C;
        if (c < 1e-4f || (main < 1e-4f && mean < 1e-4f)) return new Tone(l, 0, 0, alpha);
        if (main < 1e-4f) return new Tone(l, meanA / mean * c, meanB / mean * c, alpha);
        float dx = _main.A / main, dy = _main.B / main;
        if (mean > 1e-4f)
        {
            float mx = meanA / mean, my = meanB / mean;
            float angle = Math.Clamp(MathF.Atan2(dx * my - dy * mx, dx * mx + dy * my) * mean / c, -MaxPull, MaxPull);
            var (sin, cos) = MathF.SinCos(angle);
            (dx, dy) = (dx * cos - dy * sin, dx * sin + dy * cos);
        }
        return new Tone(l, dx * c, dy * c, alpha);
    }
}
