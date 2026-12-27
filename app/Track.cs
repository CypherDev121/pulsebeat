using System.Text;

namespace PulseBeat;

public sealed record TrackInfo(string Name, string Artist, int Bpm, int DurationSec, int Seed);

/// <summary>Genere beatmaps et pistes audio originales (aucun asset externe).</summary>
public static class Track
{
    public static readonly TrackInfo[] Tracks =
    {
        new("Neon Pulse", "PulseBeat Original", 100, 55, 1217),
        new("Hyperdrive", "PulseBeat Original", 150, 50, 4242),
    };

    /// <summary>Genere le texte beatmap pour le coeur Rust: temps_ms,x,y.</summary>
    public static string BuildMap(TrackInfo t)
    {
        var sb = new StringBuilder();
        sb.Append("# PulseBeat beatmap\n# ").Append(t.Name).Append('\n');
        var rng = new Random(t.Seed);
        double beat = 60000.0 / t.Bpm;
        double start = 2600; // laisse le temps d'entendre l'intro
        double end = t.DurationSec * 1000.0 - 2500;
        float lastX = 0.5f, lastY = 0.5f;
        int step = 0;
        for (double time = start; time < end; time += beat / 2.0, step++)
        {
            // Motif: 3 temps joues puis 1 temps de repos (respecte le rythme).
            int pos = step % 8;
            bool rest = pos == 6 || pos == 7;
            bool denser = pos % 2 == 0;
            if (rest && t.Bpm < 130) continue;
            if (!denser && t.Bpm < 130 && step % 3 == 1) continue;

            float x, y;
            int tries = 0;
            do
            {
                x = 0.12f + (float)rng.NextDouble() * 0.76f;
                y = 0.12f + (float)rng.NextDouble() * 0.76f;
                tries++;
            } while (tries < 8 && MathF.Abs(x - lastX) < 0.16f && MathF.Abs(y - lastY) < 0.16f);
            lastX = x; lastY = y;
            sb.Append((int)Math.Round(time)).Append(',')
              .Append(x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
              .Append(y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Ecrit un WAV mono 16 bits 44.1 kHz: kick, hi-hat et melodie.</summary>
    public static string WriteWav(TrackInfo t, string path)
    {
        const int rate = 44100;
        int samples = rate * t.DurationSec;
        short[] pcm = new short[samples];
        double beat = 60.0 / t.Bpm;
        int[] scale = { 0, 3, 5, 7, 10 }; // mineure pentatonique
        double root = 110.0 * (t.Seed % 2 == 0 ? 1.0 : 1.189207);
        var rng = new Random(t.Seed);

        // Percussions: kick chaque temps, hi-hat chaque demi-temps.
        for (double time = 0; time < t.DurationSec; time += beat)
        {
            AddKick(pcm, (int)(time * rate), rate);
            AddHat(pcm, (int)((time + beat / 2) * rate), rate);
        }
        // Melodie: une note par temps, 4 temps par mesure.
        for (int b = 0; b * beat < t.DurationSec; b++)
        {
            int deg = scale[(b * 3 + rng.Next(0, 3)) % scale.Length];
            double freq = root * 2.0 * Math.Pow(2.0, deg / 12.0);
            AddTone(pcm, (int)(b * beat * rate), (int)(beat * 0.9 * rate), rate, freq);
            if (b % 4 == 0)
            {
                AddTone(pcm, (int)(b * beat * rate), (int)(beat * 1.8 * rate), rate, root * 0.5);
            }
        }
        Normalize(pcm, 0.75);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);
        int dataBytes = samples * 2;
        bw.Write("RIFF"u8); bw.Write(36 + dataBytes); bw.Write("WAVE"u8);
        bw.Write("fmt "u8); bw.Write(16); bw.Write((short)1); bw.Write((short)1);
        bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
        bw.Write("data"u8); bw.Write(dataBytes);
        foreach (short s in pcm) bw.Write(s);
        return path;
    }

    private static void AddKick(short[] pcm, int start, int rate)
    {
        int len = (int)(0.16 * rate);
        double phase = 0;
        for (int i = 0; i < len && start + i < pcm.Length; i++)
        {
            if (start + i < 0) continue;
            double tt = i / (double)rate;
            double freq = 140.0 * Math.Exp(-tt * 28.0) + 45.0;
            phase += 2 * Math.PI * freq / rate;
            double env = Math.Exp(-tt * 22.0);
            pcm[start + i] = (short)Math.Clamp(pcm[start + i] + (int)(Math.Sin(phase) * env * 8200), short.MinValue, short.MaxValue);
        }
    }

    private static void AddHat(short[] pcm, int start, int rate)
    {
        int len = (int)(0.04 * rate);
        int seed = start * 7919 + 13;
        for (int i = 0; i < len && start + i < pcm.Length; i++)
        {
            if (start + i < 0) continue;
            seed = seed * 1103515245 + 12345;
            double noise = ((seed >> 16) & 0x7fff) / 16384.0 - 1.0;
            double env = Math.Exp(-i / (double)len * 6.0);
            pcm[start + i] = (short)Math.Clamp(pcm[start + i] + (int)(noise * env * 1500), short.MinValue, short.MaxValue);
        }
    }

    private static void AddTone(short[] pcm, int start, int len, int rate, double freq)
    {
        double phase = 0;
        for (int i = 0; i < len && start + i < pcm.Length; i++)
        {
            if (start + i < 0) continue;
            double tt = i / (double)rate;
            double env = Math.Min(1.0, tt * 120.0) * Math.Exp(-tt * 2.4);
            phase += 2 * Math.PI * freq / rate;
            double v = (Math.Sin(phase) + 0.35 * Math.Sin(phase * 2)) * env * 2600;
            pcm[start + i] = (short)Math.Clamp(pcm[start + i] + (int)v, short.MinValue, short.MaxValue);
        }
    }

    private static void Normalize(short[] pcm, double peak)
    {
        int max = 1;
        foreach (short s in pcm) max = Math.Max(max, Math.Abs((int)s));
        double gain = peak * short.MaxValue / max;
        if (gain >= 1.0) return;
        for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(pcm[i] * gain);
    }
}
