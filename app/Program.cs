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

/// <summary>Test sans affichage: verifie le chargement du DLL Rust et le scoring.</summary>
internal static class SelfTest
{
    public static int Run()
    {
        try
        {
            using var core = new GameCore();
            int n = core.Load("0,0.5,0.5\n500,0.2,0.2\n1000,0.8,0.8\n");
            if (n != 3) { Console.Error.WriteLine($"FAIL load={n}"); return 1; }
            if (!core.TryGetNote(0, out double t, out float x, out float y) || t != 0 || x != 0.5f || y != 0.5f)
            { Console.Error.WriteLine("FAIL note0"); return 1; }
            if (core.Judge(10) != Judgement.Perfect) { Console.Error.WriteLine("FAIL perfect"); return 1; }
            if (core.Miss() != Judgement.Miss) { Console.Error.WriteLine("FAIL miss"); return 1; }
            if (core.Judge(-80) != Judgement.Good) { Console.Error.WriteLine("FAIL good"); return 1; }
            var s = core.Stats;
            if (s.Score != 303 + 101 || s.MaxCombo != 1 || s.Miss != 1 || s.Perfect != 1 || s.Good != 1)
            { Console.Error.WriteLine($"FAIL stats score={s.Score} combo={s.MaxCombo}"); return 1; }
            if (core.Load("bad,map") != -1) { Console.Error.WriteLine("FAIL invalid map"); return 1; }
            int notes = core.Load(Track.BuildMap(Track.Tracks[0]));
            if (notes < 20) { Console.Error.WriteLine($"FAIL map notes={notes}"); return 1; }
            Console.WriteLine($"OK notes={notes}");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
            return 1;
        }
    }
}
