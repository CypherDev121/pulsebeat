using System.Globalization;
using System.Text;

namespace PulseBeat;

/// <summary>Beatmap prêt à jouer: infos, texte et audio.</summary>
public sealed class Beatmap
{
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string Creator { get; init; }
    public required GameMode Mode { get; init; }
    public required int Bpm { get; init; }
    public required int LengthSec { get; init; }
    public required int Seed { get; init; }
    public required string Text { get; init; }
    public string AudioPath { get; init; } = "";
    public bool Community { get; init; }
}

/// <summary>Genere les beatmaps des 3 modes et charge les beatmaps de la communaute (.pbmap).</summary>
public static class BeatmapLibrary
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static List<Beatmap> LoadAll()
    {
        var list = new List<Beatmap>
        {
            BuiltIn("Neon Pulse", "PulseBeat Original", GameMode.Standard, 100, 55, 1217,
                BuildStandard("Neon Pulse", "PulseBeat Original", 100, 55, 1217)),
            BuiltIn("Fruit Rush", "PulseBeat Original", GameMode.Catch, 112, 50, 77,
                BuildCatch("Fruit Rush", "PulseBeat Original", 112, 50, 77)),
            BuiltIn("Piano Neon", "PulseBeat Original", GameMode.Mania, 124, 50, 88,
                BuildMania("Piano Neon", "PulseBeat Original", 124, 50, 88)),
        };
        // Beatmaps de la communaute: dossier "Beatmaps" a cote de l'exe + dossier utilisateur.
        foreach (string dir in CommunityDirs())
        {
            if (!Directory.Exists(dir)) continue;
            foreach (string file in Directory.GetFiles(dir, "*.pbmap").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var bm = TryLoadFile(file);
                if (bm != null) list.Add(bm);
            }
        }
        return list;
    }

    public static IEnumerable<string> CommunityDirs()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "Beatmaps");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseBeat", "Beatmaps");
    }

    private static Beatmap BuiltIn(string title, string artist, GameMode mode, int bpm, int len, int seed, string text) =>
        new()
        {
            Title = title, Artist = artist, Creator = "PulseBeat", Mode = mode,
            Bpm = bpm, LengthSec = len, Seed = seed, Text = text,
        };

    /// <summary>Lit un fichier .pbmap de la communaute. Retourne null si le fichier est invalide.</summary>
    public static Beatmap? TryLoadFile(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (fi.Length > 2_000_000) return null;
            string text = File.ReadAllText(path, Encoding.UTF8);
            var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int objects = 0;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith('@'))
                {
                    int c = line.IndexOf(':');
                    if (c > 1) meta[line[1..c].Trim()] = line[(c + 1)..].Trim();
                }
                else if (line.Length > 0 && !line.StartsWith('#')) objects++;
            }
            if (objects == 0 || objects > 10_000) return null;
            GameMode mode = meta.GetValueOrDefault("mode", "standard").ToLowerInvariant() switch
            {
                "standard" => GameMode.Standard,
                "catch" => GameMode.Catch,
                "mania" => GameMode.Mania,
                _ => GameMode.Standard,
            };
            int bpm = int.TryParse(meta.GetValueOrDefault("bpm", "110"), out int b) && b is >= 40 and <= 300 ? b : 110;
            int len = int.TryParse(meta.GetValueOrDefault("length", "45"), out int l) && l is >= 5 and <= 600 ? l : 45;
            string title = Clean(meta.GetValueOrDefault("title", Path.GetFileNameWithoutExtension(path)), 60);
            string artist = Clean(meta.GetValueOrDefault("artist", "Communaute"), 60);
            string creator = Clean(meta.GetValueOrDefault("creator", "Communaute"), 40);
            string audio = meta.GetValueOrDefault("audio", "");
            string audioPath = "";
            if (audio.Length > 0 && audio.Length < 200 && !Path.IsPathRooted(audio))
            {
                string full = Path.GetFullPath(Path.Combine(fi.DirectoryName ?? ".", audio));
                if (full.StartsWith(fi.DirectoryName ?? "", StringComparison.OrdinalIgnoreCase) && File.Exists(full) &&
                    full.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    audioPath = full;
            }
            return new Beatmap
            {
                Title = title, Artist = artist, Creator = creator, Mode = mode, Bpm = bpm, LengthSec = len,
                Seed = StableSeed(title + artist), Text = text, AudioPath = audioPath, Community = true,
            };
        }
        catch
        {
            return null;
        }
    }

    private static string Clean(string s, int max)
    {
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (char.IsControl(ch)) continue;
            sb.Append(ch);
            if (sb.Length >= max) break;
        }
        string r = sb.ToString().Trim();
        return r.Length == 0 ? "Sans titre" : r;
    }

    private static int StableSeed(string s)
    {
        unchecked
        {
            int h = 23;
            foreach (char c in s) h = h * 31 + c;
            return h & 0x7fffffff;
        }
    }

    private static string Head(string title, string artist, GameMode mode, int bpm, int len)
    {
        string m = mode switch { GameMode.Catch => "catch", GameMode.Mania => "mania", _ => "standard" };
        return $"# PulseBeat beatmap\n@mode:{m}\n@title:{title}\n@artist:{artist}\n@bpm:{bpm}\n@length:{len}\n";
    }

    private static string F(float v) => v.ToString("0.###", Inv);

    /// <summary>Pulse!Standard: cercles, sliders et spinners.</summary>
    public static string BuildStandard(string title, string artist, int bpm, int len, int seed)
    {
        var sb = new StringBuilder(Head(title, artist, GameMode.Standard, bpm, len));
        var rng = new Random(seed);
        double beat = 60000.0 / bpm;
        double start = 2600, end = len * 1000.0 - 2500;
        float lastX = 0.5f, lastY = 0.5f;
        double nextSpinner = start + beat * 16;
        int step = 0;
        for (double time = start; time < end; time += beat / 2.0, step++)
        {
            if (time >= nextSpinner)
            {
                double spinEnd = Math.Min(nextSpinner + beat * 2, end);
                sb.Append($"{Round(time)},{F(0.5f)},{F(0.5f)},2,{Round(spinEnd)}\n");
                time = spinEnd;
                nextSpinner += beat * 16;
                continue;
            }
            int pos = step % 8;
            bool rest = pos == 6 || pos == 7;
            bool denser = pos % 2 == 0;
            if (rest && bpm < 130) continue;
            if (!denser && bpm < 130 && step % 3 == 1) continue;

            float x, y;
            int tries = 0;
            do
            {
                x = 0.12f + (float)rng.NextDouble() * 0.76f;
                y = 0.14f + (float)rng.NextDouble() * 0.72f;
                tries++;
            } while (tries < 8 && MathF.Abs(x - lastX) < 0.16f && MathF.Abs(y - lastY) < 0.16f);

            if (step % 5 == 2 && time + beat < end)
            {
                // Slider: glissement d'un temps vers un point voisin.
                float dx = ((float)rng.NextDouble() - 0.5f) * 0.5f;
                float dy = ((float)rng.NextDouble() - 0.5f) * 0.4f;
                float x2 = Math.Clamp(x + dx, 0.08f, 0.92f);
                float y2 = Math.Clamp(y + dy, 0.10f, 0.90f);
                sb.Append($"{Round(time)},{F(x)},{F(y)},1,{Round(time + beat)},{F(x2)},{F(y2)}\n");
                lastX = x2; lastY = y2;
            }
            else
            {
                sb.Append($"{Round(time)},{F(x)},{F(y)},0\n");
                lastX = x; lastY = y;
            }
        }
        return sb.ToString();
    }

    /// <summary>Pulse!Catch: fruits qui tombent, le joueur deplace le panier.</summary>
    public static string BuildCatch(string title, string artist, int bpm, int len, int seed)
    {
        var sb = new StringBuilder(Head(title, artist, GameMode.Catch, bpm, len));
        var rng = new Random(seed);
        double beat = 60000.0 / bpm;
        double start = 2200, end = len * 1000.0 - 2200;
        float lastX = 0.5f;
        int step = 0;
        for (double time = start; time < end; time += beat / 2.0, step++)
        {
            // Motif: temps forts + croches, avec des pauses.
            if (step % 8 == 7) continue;
            if (step % 2 == 1 && bpm < 120 && step % 4 == 3) continue;
            float x;
            int n = 0;
            do
            {
                x = 0.08f + (float)rng.NextDouble() * 0.84f;
                n++;
            } while (n < 8 && MathF.Abs(x - lastX) < 0.12f);
            lastX = x;
            sb.Append($"{Round(time)},{F(x)},0,0\n");
            // Quelques doubles fruits aux temps forts.
            if (step % 8 == 0 && time + 120 < end)
            {
                float x2 = Math.Clamp(x + (x < 0.5f ? 0.22f : -0.22f), 0.08f, 0.92f);
                sb.Append($"{Round(time + 120)},{F(x2)},0,0\n");
            }
        }
        return sb.ToString();
    }

    /// <summary>Pulse!mania 4 touches: notes verticales sur 4 colonnes.</summary>
    public static string BuildMania(string title, string artist, int bpm, int len, int seed)
    {
        var sb = new StringBuilder(Head(title, artist, GameMode.Mania, bpm, len));
        var rng = new Random(seed);
        double beat = 60000.0 / bpm;
        double start = 2200, end = len * 1000.0 - 2000;
        int lastCol = 1, step = 0;
        for (double time = start; time < end; time += beat / 2.0, step++)
        {
            if (step % 16 == 15) continue; // respiration
            if (step % 2 == 1 && bpm < 130 && step % 8 > 3) continue;
            int col;
            int n = 0;
            do { col = rng.Next(4); n++; } while (n < 5 && col == lastCol);
            lastCol = col;
            sb.Append($"{Round(time)},{col},0,0\n");
            // Accord (2 touches en meme temps) sur les temps forts.
            if (step % 8 == 0)
            {
                int col2 = (col + 2 + rng.Next(2)) % 4;
                sb.Append($"{Round(time)},{col2},0,0\n");
            }
        }
        return sb.ToString();
    }

    private static string Round(double ms) => Math.Round(ms).ToString(Inv);

    // ---------- Audio original (WAV synthetise) ----------

    /// <summary>Ecrit (ou reutilise) le WAV de la piste. Genere kick, hi-hat et melodie.</summary>
    public static string EnsureWav(Beatmap bm)
    {
        if (bm.AudioPath.Length > 0 && File.Exists(bm.AudioPath)) return bm.AudioPath;
        string safe = new string(bm.Title.Where(char.IsLetterOrDigit).Take(24).ToArray());
        string path = Path.Combine(Path.GetTempPath(), $"pulsebeat_{bm.Bpm}_{safe}.wav");
        if (File.Exists(path)) return path;
        WriteWav(bm.Bpm, bm.LengthSec, bm.Seed, path);
        return path;
    }

    private static void WriteWav(int bpm, int lengthSec, int seed, string path)
    {
        const int rate = 44100;
        int samples = rate * lengthSec;
        short[] pcm = new short[samples];
        double beat = 60.0 / bpm;
        int[] scale = { 0, 3, 5, 7, 10 }; // mineure pentatonique
        double root = 110.0 * (seed % 2 == 0 ? 1.0 : 1.189207);
        var rng = new Random(seed);

        for (double time = 0; time < lengthSec; time += beat)
        {
            AddKick(pcm, (int)(time * rate), rate);
            AddHat(pcm, (int)((time + beat / 2) * rate), rate);
        }
        for (int b = 0; b * beat < lengthSec; b++)
        {
            int deg = scale[(b * 3 + rng.Next(0, 3)) % scale.Length];
            double freq = root * 2.0 * Math.Pow(2.0, deg / 12.0);
            AddTone(pcm, (int)(b * beat * rate), (int)(beat * 0.9 * rate), rate, freq);
            if (b % 4 == 0)
                AddTone(pcm, (int)(b * beat * rate), (int)(beat * 1.8 * rate), rate, root * 0.5);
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
