namespace TaskWave;

static class DemoSignal
{
    const double Beat = 0.5;
    static readonly double[] BassLine = [55, 46.25, 73.42, 82.41];
    static readonly double[] Arpeggio = [440, 554.37, 659.26, 880, 830.61, 659.26, 554.37, 493.88];

    public static void Fill(float[] dest, double end)
    {
        for (int i = 0; i < dest.Length; i++)
            dest[i] = At(end - (double)(dest.Length - 1 - i) / AudioCapture.SampleRate);
    }

    public static float At(double t)
    {
        double kick = Since(t, Beat), hat = Since(t + Beat / 2, Beat), snare = Since(t + Beat, Beat * 2);
        double bar = Since(t, Beat * 2), bassHz = BassLine[Index(t, Beat * 2, BassLine.Length)];
        double gate = Math.Min(1, Math.Min(bar * 100, (Beat * 2 - bar) * 40));
        double swell = 0.6 + 0.4 * Math.Sin(t * 0.8);
        double v = 0.55 * Math.Exp(-kick * 11) * Math.Sin(2 * Math.PI * (50 * kick + 2.4 * (1 - Math.Exp(-kick * 30))))
            + 0.2 * Math.Exp(-snare * 18) * (0.7 * Noise(t) + Math.Sin(2 * Math.PI * 190 * snare))
            + 0.1 * Math.Exp(-hat * 50) * Hiss(t)
            + 0.15 * gate * (Math.Sin(2 * Math.PI * bassHz * bar) + 0.35 * Math.Sin(4 * Math.PI * bassHz * bar))
            + 0.1 * Piano(t)
            + 0.02 * swell * (Math.Sin(2 * Math.PI * 220 * t) + Math.Sin(2 * Math.PI * 277.18 * t) + Math.Sin(2 * Math.PI * 329.63 * t));
        return (float)v;
    }

    static double Piano(double t)
    {
        double sum = 0;
        for (int back = 0; back < 2; back++)
        {
            double local = Since(t, Beat / 2) + back * Beat / 2;
            double hz = Arpeggio[Index(t - back * Beat / 2, Beat / 2, Arpeggio.Length)];
            sum += Math.Exp(-local * 5) * (1 - Math.Exp(-local * 400))
                * (Math.Sin(2 * Math.PI * hz * local) + 0.25 * Math.Sin(4 * Math.PI * hz * local));
        }
        return sum;
    }

    static double Since(double t, double period) => (t % period + period) % period;

    static int Index(double t, double period, int count) => (int)(((long)Math.Floor(t / period) % count + count) % count);

    static double Hiss(double t)
    {
        double step = 1.0 / AudioCapture.SampleRate;
        return 0.35 * (Noise(t) - 2 * Noise(t - step) + Noise(t - 2 * step));
    }

    static double Noise(double t)
    {
        uint n = unchecked((uint)(long)Math.Floor(t * AudioCapture.SampleRate));
        n = (n ^ 61) ^ (n >> 16);
        n *= 9;
        n ^= n >> 4;
        n *= 0x27D4EB2D;
        n ^= n >> 15;
        return n / (double)uint.MaxValue * 2 - 1;
    }
}
