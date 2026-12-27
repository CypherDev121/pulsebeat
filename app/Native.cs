using System.Runtime.InteropServices;
using System.Text;

namespace PulseBeat;

[StructLayout(LayoutKind.Sequential)]
public struct PbStats
{
    public uint Score, Combo, MaxCombo, Perfect, Good, Ok, Miss;
    public float Accuracy, Progress;
}

[StructLayout(LayoutKind.Sequential)]
public struct PbObj
{
    public double TimeMs, EndMs;
    public float X, Y, X2, Y2;
    public byte Kind, Col;
}

public enum Judgement { Perfect = 0, Good = 1, Ok = 2, Miss = 3 }
public enum GameMode { Standard = 0, Catch = 1, Mania = 2 }

/// <summary>Pont P/Invoke vers le coeur Rust (pulsebeat_core.dll).</summary>
public sealed class GameCore : IDisposable
{
    private const string Dll = "pulsebeat_core";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr pb_game_new();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pb_game_free(IntPtr g);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pb_game_load(IntPtr g, byte[] data, nuint len);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern uint pb_game_len(IntPtr g);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool pb_game_object(IntPtr g, uint i, out PbObj o);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pb_game_judge(IntPtr g, double deltaMs);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pb_game_miss(IntPtr g);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool pb_game_stats(IntPtr g, out PbStats s);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pb_game_reset(IntPtr g);

    private IntPtr _g;
    private bool _disposed;

    public GameCore()
    {
        _g = pb_game_new();
        if (_g == IntPtr.Zero) throw new InvalidOperationException("pb_game_new failed");
    }

    public int Load(string mapText)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(mapText);
        return pb_game_load(_g, bytes, (nuint)bytes.Length);
    }

    public bool TryGetObject(int index, out PbObj o) => pb_game_object(_g, (uint)index, out o);

    public Judgement Judge(double deltaMs) => (Judgement)pb_game_judge(_g, deltaMs);
    public Judgement Miss() => (Judgement)pb_game_miss(_g);

    public PbStats Stats
    {
        get
        {
            pb_game_stats(_g, out PbStats s);
            return s;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        pb_game_free(_g);
        _g = IntPtr.Zero;
    }
}
