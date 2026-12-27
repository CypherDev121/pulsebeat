namespace PulseBeat;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--selftest")) return SelfTest.Run();
        ApplicationConfiguration.Initialize();
        Application.Run(new GameForm());
        return 0;
    }
}

/// <summary>Test sans affichage: coeur Rust, 3 modes, beatmaps de la communaute.</summary>
internal static class SelfTest
{
    private static int Fail(string msg)
    {
        Console.Error.WriteLine("FAIL " + msg);
        return 1;
    }

    public static int Run()
    {
        try
        {
            using var core = new GameCore();
            int n = core.Load("0,0.5,0.5,0\n500,0.2,0.2,1,900,0.8,0.8\n1000,0.8,0.8,2,1600\n");
            if (n != 3) return Fail($"load={n}");
            if (!core.TryGetObject(0, out PbObj a) || a.TimeMs != 0 || a.Kind != 0 || a.X != 0.5f) return Fail("obj0");
            if (!core.TryGetObject(1, out PbObj b) || b.Kind != 1 || b.EndMs != 900 || b.X2 != 0.8f) return Fail("slider");
            if (!core.TryGetObject(2, out PbObj c) || c.Kind != 2 || c.EndMs != 1600) return Fail("spinner");
            if (core.Judge(10) != Judgement.Perfect) return Fail("perfect");
            if (core.Miss() != Judgement.Miss) return Fail("miss");
            if (core.Judge(-80) != Judgement.Good) return Fail("good");
            var s = core.Stats;
            if (s.Score != 303 + 101 || s.MaxCombo != 1 || s.Miss != 1 || s.Perfect != 1 || s.Good != 1)
                return Fail($"stats score={s.Score} combo={s.MaxCombo}");
            if (core.Load("bad,map") != -1) return Fail("invalid map");
            if (core.Load("100,0.5,0.5,0\n200,0.5,0.5,1,150,0.2,0.2") != -1) return Fail("slider end < start");
            if (core.Load("100,0.5,0.5,0\n200,0.5,0.5,7") != -1) return Fail("bad kind");

            // Les 3 generateurs produisent des beatmaps valides.
            var std = BeatmapLibrary.BuildStandard("T", "A", 100, 55, 1217);
            var cat = BeatmapLibrary.BuildCatch("T", "A", 112, 50, 77);
            var man = BeatmapLibrary.BuildMania("T", "A", 124, 50, 88);
            foreach (var (name, map) in new[] { ("standard", std), ("catch", cat), ("mania", man) })
            {
                int count = core.Load(map);
                if (count < 20) return Fail($"{name} notes={count}");
                int kinds = 0, sliders = 0, spinners = 0;
                for (int i = 0; i < count; i++)
                {
                    if (!core.TryGetObject(i, out PbObj o)) return Fail($"{name} obj{i}");
                    if (o.Kind == 1) sliders++;
                    if (o.Kind == 2) spinners++;
                    if (o.Kind != 0) kinds++;
                    if (name == "mania" && (o.X < 0 || o.X > 3 || o.X != MathF.Floor(o.X))) return Fail($"mania col {o.X}");
                    if (name == "catch" && o.Kind != 0) return Fail("catch kind");
                }
                if (name == "standard" && (sliders == 0 || spinners == 0)) return Fail($"standard sliders={sliders} spinners={spinners}");
                Console.WriteLine($"OK {name} notes={count} sliders={sliders} spinners={spinners} special={kinds}");
            }

            // Beatmap de la communaute (.pbmap) + validation.
            string dir = Path.Combine(Path.GetTempPath(), $"pb_selftest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "test.pbmap");
                File.WriteAllText(file,
                    "# test\n@mode:catch\n@title:Test Catch\n@artist:Communaute\n@bpm:120\n@length:30\n" +
                    "1000,0.2,0,0\n1545,0.8,0,0\n");
                var bm = BeatmapLibrary.TryLoadFile(file);
                if (bm == null) return Fail("pbmap null");
                if (bm.Mode != GameMode.Catch || bm.Title != "Test Catch" || bm.Bpm != 120 || !bm.Community) return Fail("pbmap meta");
                if (core.Load(bm.Text) != 2) return Fail("pbmap load");
                File.WriteAllText(file, "@mode:standard\n@title:Vide\n");
                if (BeatmapLibrary.TryLoadFile(file) != null) return Fail("pbmap vide accepte");
                File.WriteAllText(file, "@mode:standard\n1000,0.5,0.5,0\n");
                var std2 = BeatmapLibrary.TryLoadFile(file);
                if (std2 == null || std2.Mode != GameMode.Standard || std2.Artist != "Communaute") return Fail("pbmap defauts");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            var all = BeatmapLibrary.LoadAll();
            if (all.Count < 3 || all.Count(t => t.Mode == GameMode.Standard) < 1 ||
                all.Count(t => t.Mode == GameMode.Catch) < 1 || all.Count(t => t.Mode == GameMode.Mania) < 1)
                return Fail("librairie incomplete");
            Console.WriteLine($"OK librairie={all.Count}");
            return 0;
        }
        catch (Exception e)
        {
            return Fail(e.Message);
        }
    }
}
