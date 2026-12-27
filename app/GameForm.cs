using System.Diagnostics;
using System.Media;
using System.Drawing.Drawing2D;

namespace PulseBeat;

public sealed class GameForm : Form
{
    private const double ApproachMs = 700;
    private const double WindowMs = 140;
    private const float HitRadius = 46f;
    private const float SpawnRadius = 100f;

    private enum Mode { Menu, Playing, Result }
    private enum NState { Pending, Hit, Missed }

    private sealed class NoteView
    {
        public double Time;
        public float X, Y;
        public NState State;
        public Judgement Judgement;
        public double ResolvedAt;
    }

    private static readonly Color Pink = Color.FromArgb(255, 102, 170);
    private static readonly Color Purple = Color.FromArgb(110, 70, 190);
    private static readonly Color Cyan = Color.FromArgb(102, 217, 255);
    private static readonly Color Yellow = Color.FromArgb(255, 224, 102);
    private static readonly Color Bg = Color.FromArgb(18, 14, 28);

    private readonly GameCore _core = new();
    private readonly List<NoteView> _notes = new();
    private readonly HashSet<int> _resolved = new();
    private readonly Stopwatch _clock = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly SoundPlayer _sound = new();
    private readonly Font _fontS = new("Segoe UI", 12, FontStyle.Bold);
    private readonly Font _fontM = new("Segoe UI", 20, FontStyle.Bold);
    private readonly Font _fontL = new("Segoe UI", 54, FontStyle.Bold);
    private readonly Font _fontN = new("Segoe UI", 76, FontStyle.Bold);

    private Mode _mode = Mode.Menu;
    private TrackInfo _track = Track.Tracks[0];
    private string _wavPath = "";
    private float _mx, _my;
    private double _now;
    private int _lastJudge = -1;
    private double _lastJudgeAt;
    private double _flashAt = -10;
    private int _menuIndex;

    public GameForm()
    {
        Text = "PulseBeat";
        ClientSize = new Size(1280, 720);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        DoubleBuffered = true;
        KeyPreview = true;
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(this, true);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
        MouseMove += (_, e) => { _mx = e.X; _my = e.Y; };
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) OnClick(); };
        KeyDown += OnKey;
        FormClosed += (_, _) => { _timer.Stop(); _core.Dispose(); if (_wavPath != "" && File.Exists(_wavPath)) try { File.Delete(_wavPath); } catch { } };
    }

    // ---------- Logique ----------

    private void OnTick()
    {
        if (_mode == Mode.Playing)
        {
            _now = _clock.Elapsed.TotalMilliseconds;
            for (int i = 0; i < _notes.Count; i++)
            {
                var n = _notes[i];
                if (n.State != NState.Pending || _now <= n.Time + WindowMs) continue;
                _core.Miss();
                n.State = NState.Missed;
                n.Judgement = Judgement.Miss;
                n.ResolvedAt = _now;
                _resolved.Add(i);
                _lastJudge = (int)Judgement.Miss;
                _lastJudgeAt = _now;
            }
            if (_resolved.Count >= _notes.Count)
            {
                FinishTrack();
                return;
            }
        }
        Invalidate();
    }

    private void StartTrack(int index)
    {
        _menuIndex = index;
        _track = Track.Tracks[index];
        _notes.Clear();
        _resolved.Clear();
        int count = _core.Load(Track.BuildMap(_track));
        if (count <= 0) return;
        for (int i = 0; i < count; i++)
        {
            if (!_core.TryGetNote(i, out double t, out float x, out float y)) break;
            _notes.Add(new NoteView { Time = t, X = x, Y = y });
        }
        _wavPath = Path.Combine(Path.GetTempPath(), $"pulsebeat_{_track.Bpm}.wav");
        if (!File.Exists(_wavPath)) Track.WriteWav(_track, _wavPath);
        try
        {
            _sound.SoundLocation = _wavPath;
            _sound.Load();
        }
        catch { /* pas de son: le jeu reste jouable */ }
        _lastJudge = -1;
        _mode = Mode.Playing;
        Cursor = Cursors.Cross;
        _clock.Restart();
        try { _sound.Play(); } catch { }
    }

    private void FinishTrack()
    {
        _mode = Mode.Result;
        _clock.Stop();
        try { _sound.Stop(); } catch { }
        Cursor = Cursors.Default;
    }

    private void BackToMenu()
    {
        _mode = Mode.Menu;
        _clock.Stop();
        try { _sound.Stop(); } catch { }
        Cursor = Cursors.Default;
        _notes.Clear();
        _resolved.Clear();
    }

    private void OnClick()
    {
        if (_mode != Mode.Playing) return;
        double now = _clock.Elapsed.TotalMilliseconds;
        int best = -1;
        double bestDelta = double.MaxValue;
        for (int i = 0; i < _notes.Count; i++)
        {
            var n = _notes[i];
            if (n.State != NState.Pending) continue;
            double delta = now - n.Time;
            if (Math.Abs(delta) > WindowMs) continue;
            float cx = n.X * ClientSize.Width, cy = n.Y * ClientSize.Height;
            float dx = cx - _mx, dy = cy - _my;
            if (dx * dx + dy * dy > HitRadius * HitRadius) continue;
            if (Math.Abs(delta) < Math.Abs(bestDelta)) { bestDelta = delta; best = i; }
        }
        if (best < 0) return;
        var note = _notes[best];
        var j = _core.Judge(bestDelta);
        note.State = NState.Hit;
        note.Judgement = j;
        note.ResolvedAt = now;
        _resolved.Add(best);
        _lastJudge = (int)j;
        _lastJudgeAt = now;
        _flashAt = now;
        if (j == Judgement.Perfect) _flashAt = now; // feedback visuel
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_mode == Mode.Menu)
        {
            if (e.KeyCode == Keys.D1 || e.KeyCode == Keys.NumPad1) StartTrack(0);
            else if (e.KeyCode == Keys.D2 || e.KeyCode == Keys.NumPad2) StartTrack(1);
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) StartTrack(_menuIndex);
            else if (e.KeyCode == Keys.Left) _menuIndex = (_menuIndex + Track.Tracks.Length - 1) % Track.Tracks.Length;
            else if (e.KeyCode == Keys.Right) _menuIndex = (_menuIndex + 1) % Track.Tracks.Length;
            else if (e.KeyCode == Keys.Escape) Close();
        }
        else if (_mode == Mode.Playing)
        {
            if (e.KeyCode == Keys.Escape) BackToMenu();
            else if (e.KeyCode == Keys.R) StartTrack(_menuIndex);
        }
        else
        {
            if (e.KeyCode == Keys.R || e.KeyCode == Keys.Enter) StartTrack(_menuIndex);
            else if (e.KeyCode == Keys.Escape) BackToMenu();
        }
    }

    // ---------- Rendu ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        int w = ClientSize.Width, h = ClientSize.Height;
        using (var bg = new LinearGradientBrush(new Point(0, 0), new Point(w, h), Color.FromArgb(28, 18, 48), Bg))
            g.FillRectangle(bg, 0, 0, w, h);

        if (_mode == Mode.Menu) DrawMenu(g, w, h);
        else DrawPlayfield(g, w, h);
    }

    private void DrawMenu(Graphics g, int w, int h)
    {
        using var glow = new SolidBrush(Color.FromArgb(40, Pink));
        g.FillEllipse(glow, w / 2 - 150, 40, 300, 300);
        using var logo = new SolidBrush(Pink);
        g.FillEllipse(logo, w / 2 - 110, 70, 220, 220);
        using var ring = new Pen(Color.White, 8);
        g.DrawEllipse(ring, w / 2 - 104, 76, 208, 208);
        DrawCentered(g, "PB!", _fontL, Color.White, w / 2, 180);
        DrawCentered(g, "PULSEBEAT", _fontM, Color.White, w / 2, 290);
        DrawCentered(g, "Jeu de rythme original - C# + Rust", _fontS, Color.FromArgb(190, 180, 220), w / 2, 325);

        float y = 385;
        for (int i = 0; i < Track.Tracks.Length; i++)
        {
            var t = Track.Tracks[i];
            bool sel = i == _menuIndex;
            var rect = new RectangleF(w / 2 - 300, y - 8, 600, 62);
            using var b = new SolidBrush(sel ? Color.FromArgb(255, 70, 110, 190) : Color.FromArgb(90, 60, 90, 150));
            using var gp = Rounded(rect, 14);
            g.FillPath(b, gp);
            if (sel) { using var p = new Pen(Pink, 2.5f); g.DrawPath(p, gp); }
            DrawCentered(g, $"{i + 1}. {t.Name}", _fontM, Color.White, w / 2, y + 10);
            DrawCentered(g, $"{t.Artist} - {t.Bpm} BPM - {t.DurationSec}s", _fontS, Color.FromArgb(200, 195, 230), w / 2, y + 40);
            y += 76;
        }
        DrawCentered(g, "ENTREE / ESPACE : jouer   -   CLIC GAUCHE : frapper la note   -   ECHAP : menu", _fontS, Color.FromArgb(170, 165, 205), w / 2, 590);
        DrawCentered(g, "R : recommencer   -   ECHAP : quitter", _fontS, Color.FromArgb(130, 125, 170), w / 2, 625);
    }

    private void DrawPlayfield(Graphics g, int w, int h)
    {
        // Ondes de fond discretes (pas de calcul lourd).
        double phase = _now / 1000.0 * (_track.Bpm / 60.0);
        float pulse = (float)(1.0 - (phase - Math.Floor(phase)));
        using (var p = new Pen(Color.FromArgb(24, Pink), 2f))
        {
            for (int i = 0; i < 3; i++)
            {
                float r = 160 + i * 150 + pulse * 22;
                g.DrawEllipse(p, w / 2f - r, h / 2f - r, r * 2, r * 2);
            }
        }

        if (_mode == Mode.Playing)
        {
            for (int i = 0; i < _notes.Count; i++)
            {
                var n = _notes[i];
                double delta = n.Time - _now;
                float cx = n.X * w, cy = n.Y * h;

                if (n.State == NState.Pending)
                {
                    if (delta > ApproachMs || delta < -WindowMs) continue;
                    float k = (float)Math.Clamp(delta / ApproachMs, 0, 1);
                    float rOuter = HitRadius + (SpawnRadius - HitRadius) * k;
                    bool inWindow = Math.Abs(delta) <= WindowMs;
                    var col = n.Time % 2 < 1 && inWindow ? Cyan : Pink;
                    using var approach = new Pen(Color.FromArgb(150, col), 3f);
                    g.DrawEllipse(approach, cx - rOuter, cy - rOuter, rOuter * 2, rOuter * 2);
                    using var fill = new SolidBrush(Color.FromArgb(220, Purple));
                    g.FillEllipse(fill, cx - HitRadius, cy - HitRadius, HitRadius * 2, HitRadius * 2);
                    using var body = new SolidBrush(col);
                    g.FillEllipse(body, cx - HitRadius + 6, cy - HitRadius + 6, (HitRadius - 6) * 2, (HitRadius - 6) * 2);
                    using var border = new Pen(Color.White, 4f);
                    g.DrawEllipse(border, cx - HitRadius, cy - HitRadius, HitRadius * 2, HitRadius * 2);
                    using var numFont = new Font("Segoe UI", 15, FontStyle.Bold);
                    DrawCentered(g, (i + 1).ToString(), numFont, Color.FromArgb(40, 20, 60), cx, cy - 1);
                    numFont.Dispose();
                }
                else
                {
                    double age = _now - n.ResolvedAt;
                    if (age < 0 || age > 420) continue;
                    float k = (float)(age / 420.0);
                    float r = HitRadius + 34 * k;
                    var col = n.Judgement switch
                    {
                        Judgement.Perfect => Pink,
                        Judgement.Good => Cyan,
                        Judgement.Ok => Yellow,
                        _ => Color.FromArgb(120, 120, 140),
                    };
                    using var ring = new Pen(Color.FromArgb((int)(220 * (1 - k)), col), 5f);
                    g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                }
            }

            var s = _core.Stats;
            using var panel = new SolidBrush(Color.FromArgb(120, 10, 8, 20));
            g.FillRectangle(panel, 0, 0, w, 58);
            using var big = new SolidBrush(Color.White);
            g.DrawString($"SCORE {s.Score:N0}", _fontM, big, 20, 12);
            g.DrawString($"{s.Accuracy * 100:0.00}%", _fontM, new SolidBrush(Cyan), w - 190, 12);
            if (s.Combo > 0)
                DrawCentered(g, $"{s.Combo}x", _fontL, Color.White, w / 2, 70);

            if (_lastJudge >= 0 && _now - _lastJudgeAt < 520)
            {
                float alpha = (float)Math.Clamp(1 - (_now - _lastJudgeAt) / 520.0, 0, 1);
                string txt = _lastJudge switch { 0 => "PARFAIT", 1 => "BIEN", 2 => "OK", _ => "RATE" };
                var col = _lastJudge switch { 0 => Pink, 1 => Cyan, 2 => Yellow, _ => Color.FromArgb(180, 180, 200) };
                using var jb = new SolidBrush(Color.FromArgb((int)(255 * alpha), col));
                DrawCentered(g, txt, _fontM, jb, w / 2, h - 90);
            }
            return;
        }

        // Resultats
        var st = _core.Stats;
        using var box = new SolidBrush(Color.FromArgb(150, 10, 8, 20));
        g.FillRectangle(box, w / 2 - 340, 90, 680, 520);
        DrawCentered(g, _track.Name.ToUpperInvariant(), _fontM, Pink, w / 2, 115);
        DrawCentered(g, $"{st.Score:N0}", _fontN, Color.White, w / 2, 185);
        DrawCentered(g, $"Precision {st.Accuracy * 100:0.00}%   -   Combo max {st.MaxCombo}x", _fontM, Cyan, w / 2, 300);
        DrawCentered(g, $"Parfait {st.Perfect}   Bien {st.Good}   OK {st.Ok}   Rate {st.Miss}", _fontS, Color.FromArgb(210, 205, 235), w / 2, 350);
        DrawCentered(g, Rank(st.Accuracy).ToString(), _fontN, RankColor(st.Accuracy), w / 2, 400);
        DrawCentered(g, "R / ENTREE : rejouer   -   ECHAP : menu", _fontS, Color.FromArgb(180, 175, 215), w / 2, 560);
    }

    private static char Rank(float acc)
    {
        if (acc >= 0.95f) return 'S';
        if (acc >= 0.90f) return 'A';
        if (acc >= 0.80f) return 'B';
        if (acc >= 0.70f) return 'C';
        return 'D';
    }

    private static Color RankColor(float acc) => acc switch
    {
        >= 0.95f => Pink,
        >= 0.90f => Cyan,
        >= 0.80f => Yellow,
        _ => Color.FromArgb(200, 200, 220),
    };

    private static void DrawCentered(Graphics g, string text, Font font, Color color, float cx, float y)
    {
        using var b = new SolidBrush(color);
        DrawCentered(g, text, font, b, cx, y);
    }

    private static void DrawCentered(Graphics g, string text, Font font, Brush brush, float cx, float y)
    {
        var size = g.MeasureString(text, font);
        g.DrawString(text, font, brush, cx - size.Width / 2, y);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
