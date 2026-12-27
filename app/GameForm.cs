using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Media;

namespace PulseBeat;

public sealed class GameForm : Form
{
    private const double ApproachMs = 700;
    private const double FallMs = 900;
    private const double WindowMs = 140;
    private const float HitRadius = 46f;
    private const float SpawnRadius = 100f;
    private const float CatchRadius = 78f;
    private const double SliderGap = 500; // temps entre 2 points d'un slider (affichage)

    private enum Mode { Menu, Playing, Result }
    private enum NState { Pending, Hit, Missed }

    private sealed class ObjView
    {
        public PbObj O;
        public NState State;
        public Judgement Judgement;
        public double ResolvedAt;
        public int SpinnerClicks;
    }

    private static readonly Color Pink = Color.FromArgb(255, 102, 170);
    private static readonly Color Purple = Color.FromArgb(110, 70, 190);
    private static readonly Color Cyan = Color.FromArgb(102, 217, 255);
    private static readonly Color Yellow = Color.FromArgb(255, 224, 102);
    private static readonly Color Bg = Color.FromArgb(18, 14, 28);
    private static readonly GameMode[] ModeOrder = { GameMode.Standard, GameMode.Catch, GameMode.Mania };
    private static readonly string[] ModeNames = { "Pulse!Standard", "Pulse!Catch", "Pulse!mania" };
    private static readonly string[] ModeDesc =
    {
        "Cercles, sliders et spinners au clic",
        "Attrape les fruits qui tombent",
        "4 colonnes au clavier (D F J K)",
    };
    private static readonly Keys[] ManiaKeys = { Keys.D, Keys.F, Keys.J, Keys.K };

    private readonly GameCore _core = new();
    private readonly List<Beatmap> _tracks = BeatmapLibrary.LoadAll();
    private readonly List<ObjView> _objs = new();
    private readonly Stopwatch _clock = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly SoundPlayer _sound = new();
    private readonly Font _fontS = new("Segoe UI", 12, FontStyle.Bold);
    private readonly Font _fontM = new("Segoe UI", 20, FontStyle.Bold);
    private readonly Font _fontL = new("Segoe UI", 54, FontStyle.Bold);
    private readonly Font _fontN = new("Segoe UI", 76, FontStyle.Bold);
    private readonly Font _fontT = new("Segoe UI", 15, FontStyle.Bold);

    private Mode _state = Mode.Menu;
    private GameMode _mode = GameMode.Standard;
    private Beatmap _track;
    private readonly string[] _cachedWav = new string[64];
    private float _mx, _my;
    private double _now;
    private int _lastJudge = -1;
    private double _lastJudgeAt;
    private bool _mouseDown;
    private readonly bool[] _keyHeld = new bool[4];
    private readonly double[] _keyFlashAt = { -10, -10, -10, -10 };
    private readonly RectangleF[] _modeRects = new RectangleF[3];
    private readonly List<RectangleF> _trackRects = new();
    private int _trackIndex;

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
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _track = _tracks[0];
        RefreshTrackFilter();
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
        MouseMove += (_, e) => { _mx = e.X; _my = e.Y; };
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { _mouseDown = true; OnClick(); } };
        MouseUp += (_, _) => _mouseDown = false;
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
        FormClosed += (_, _) =>
        {
            _timer.Stop();
            _core.Dispose();
            try { _sound.Stop(); } catch { }
        };
    }

    // ---------- Liste des beatmaps ----------

    private List<Beatmap> _filtered = new();

    private void RefreshTrackFilter()
    {
        _filtered = _tracks.Where(t => t.Mode == _mode).ToList();
        _trackIndex = Math.Clamp(_trackIndex, 0, Math.Max(0, _filtered.Count - 1));
        if (_filtered.Count > 0) _track = _filtered[_trackIndex];
    }

    private void SetMode(GameMode m)
    {
        if (_state != Mode.Menu) return;
        _mode = m;
        _trackIndex = 0;
        RefreshTrackFilter();
    }

    private void CycleMode(int dir)
    {
        int i = Array.IndexOf(ModeOrder, _mode);
        SetMode(ModeOrder[(i + dir + ModeOrder.Length) % ModeOrder.Length]);
    }

    // ---------- Boucle de jeu ----------

    private string WavFor(Beatmap bm)
    {
        int idx = 0;
        foreach (var t in _tracks) { if (ReferenceEquals(t, bm)) break; idx++; }
        if (idx < _cachedWav.Length && _cachedWav[idx] != null) return _cachedWav[idx]!;
        string p = BeatmapLibrary.EnsureWav(bm);
        if (idx < _cachedWav.Length) _cachedWav[idx] = p;
        return p;
    }

    private void StartTrack()
    {
        if (_filtered.Count == 0) return;
        _track = _filtered[_trackIndex];
        _mode = _track.Mode;
        _objs.Clear();
        int count = _core.Load(_track.Text);
        if (count <= 0) return;

        if (_mode == GameMode.Mania)
        {
            // Valide les colonnes avant de lancer la partie.
            var tmp = new List<ObjView>(count);
            for (int i = 0; i < count; i++)
            {
                if (!_core.TryGetObject(i, out PbObj o)) break;
                if (o.Kind == 0 && (o.X < 0 || o.X > 3.99f || o.X != MathF.Floor(o.X))) return;
                tmp.Add(new ObjView { O = o });
            }
            _objs.AddRange(tmp);
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                if (!_core.TryGetObject(i, out PbObj o)) break;
                // Standard et Catch: positions normalisees 0..1 obligatoires.
                if (o.X < 0 || o.X > 1 || o.Y < 0 || o.Y > 1) return;
                if (o.Kind == 1 && (o.X2 < 0 || o.X2 > 1 || o.Y2 < 0 || o.Y2 > 1)) return;
                _objs.Add(new ObjView { O = o });
            }
        }
        if (_objs.Count == 0) return;

        string wav;
        try { wav = WavFor(_track); } catch { wav = ""; }
        if (wav != "" && File.Exists(wav))
        {
            try { _sound.SoundLocation = wav; _sound.Load(); } catch { }
        }
        _lastJudge = -1;
        Array.Clear(_keyHeld);
        Array.Fill(_keyFlashAt, -10.0);
        _mouseDown = false;
        _state = Mode.Playing;
        Cursor = _mode == GameMode.Standard ? Cursors.Cross : Cursors.Default;
        _clock.Restart();
        try { if (wav != "" && File.Exists(wav)) _sound.Play(); } catch { }
    }

    private void FinishTrack()
    {
        _state = Mode.Result;
        _clock.Stop();
        try { _sound.Stop(); } catch { }
        Cursor = Cursors.Default;
    }

    private void BackToMenu()
    {
        _state = Mode.Menu;
        _clock.Stop();
        try { _sound.Stop(); } catch { }
        Cursor = Cursors.Default;
        _objs.Clear();
    }

    private void Resolve(ObjView v, Judgement j, double at)
    {
        v.State = j == Judgement.Miss ? NState.Missed : NState.Hit;
        v.Judgement = j;
        v.ResolvedAt = at;
        _lastJudge = (int)j;
        _lastJudgeAt = at;
    }

    private void OnTick()
    {
        if (_state == Mode.Playing)
        {
            _now = _clock.Elapsed.TotalMilliseconds;
            float w = ClientSize.Width, h = ClientSize.Height;
            float catchX = Math.Clamp(_mx, 50, w - 50);
            int resolved = 0;
            for (int i = 0; i < _objs.Count; i++)
            {
                var v = _objs[i];
                if (v.State != NState.Pending) { resolved++; continue; }
                var o = v.O;
                switch (_mode)
                {
                    case GameMode.Standard:
                        if (o.Kind == 2) // spinner: resolu a la fin
                        {
                            if (_now >= o.EndMs)
                            {
                                Resolve(v, v.SpinnerClicks > 0 ? Judgement.Perfect : Judgement.Miss, _now);
                                if (v.SpinnerClicks > 0) _core.Judge(0); else _core.Miss();
                            }
                        }
                        else if (_now > o.TimeMs + WindowMs)
                        {
                            _core.Miss();
                            Resolve(v, Judgement.Miss, _now);
                        }
                        break;
                    case GameMode.Catch:
                        if (_now > o.TimeMs + WindowMs)
                        {
                            _core.Miss();
                            Resolve(v, Judgement.Miss, _now);
                        }
                        else if (_now >= o.TimeMs)
                        {
                            float fx = o.X * w;
                            float dx = MathF.Abs(catchX - fx);
                            if (dx <= CatchRadius)
                            {
                                double frac = dx / CatchRadius;
                                double synthetic = frac < 0.45 ? 0 : frac < 0.78 ? 60 : 100;
                                var j = _core.Judge(synthetic);
                                Resolve(v, j, _now);
                            }
                        }
                        break;
                    case GameMode.Mania:
                        if (_now > o.TimeMs + WindowMs)
                        {
                            _core.Miss();
                            Resolve(v, Judgement.Miss, _now);
                        }
                        break;
                }
            }
            if (resolved >= _objs.Count)
            {
                FinishTrack();
                return;
            }
        }
        Invalidate();
    }

    private void OnClick()
    {
        if (_state == Mode.Menu)
        {
            for (int i = 0; i < 3; i++)
                if (_modeRects[i].Contains(_mx, _my)) { SetMode(ModeOrder[i]); return; }
            for (int i = 0; i < _trackRects.Count; i++)
                if (_trackRects[i].Contains(_mx, _my))
                {
                    _trackIndex = i;
                    _track = _filtered[_trackIndex];
                    return;
                }
            return;
        }
        if (_state != Mode.Playing) return;
        double now = _clock.Elapsed.TotalMilliseconds;
        if (_mode == GameMode.Standard)
        {
            // Clic sur un spinner en cours ?
            for (int i = 0; i < _objs.Count; i++)
            {
                var v = _objs[i];
                if (v.State == NState.Pending && v.O.Kind == 2 && now >= v.O.TimeMs - WindowMs && now <= v.O.EndMs)
                {
                    v.SpinnerClicks++;
                    return;
                }
            }
        }
        if (_mode != GameMode.Standard) return;
        int best = -1;
        double bestDelta = double.MaxValue;
        for (int i = 0; i < _objs.Count; i++)
        {
            var v = _objs[i];
            if (v.State != NState.Pending || v.O.Kind == 2) continue;
            double delta = now - v.O.TimeMs;
            if (Math.Abs(delta) > WindowMs) continue;
            float cx = v.O.X * ClientSize.Width, cy = v.O.Y * ClientSize.Height;
            float dx = cx - _mx, dy = cy - _my;
            if (dx * dx + dy * dy > HitRadius * HitRadius) continue;
            if (Math.Abs(delta) < Math.Abs(bestDelta)) { bestDelta = delta; best = i; }
        }
        if (best < 0) return;
        var j = _core.Judge(bestDelta);
        Resolve(_objs[best], j, now);
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        int col = Array.IndexOf(ManiaKeys, e.KeyCode);
        if (col >= 0) _keyHeld[col] = false;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_state == Mode.Menu)
        {
            if (e.KeyCode is Keys.D1 or Keys.NumPad1) { SetMode(GameMode.Standard); }
            else if (e.KeyCode is Keys.D2 or Keys.NumPad2) { SetMode(GameMode.Catch); }
            else if (e.KeyCode is Keys.D3 or Keys.NumPad3) { SetMode(GameMode.Mania); }
            else if (e.KeyCode == Keys.Left) CycleMode(-1);
            else if (e.KeyCode == Keys.Right) CycleMode(1);
            else if (e.KeyCode == Keys.Up) { if (_filtered.Count > 0) { _trackIndex = (_trackIndex + _filtered.Count - 1) % _filtered.Count; _track = _filtered[_trackIndex]; } }
            else if (e.KeyCode == Keys.Down) { if (_filtered.Count > 0) { _trackIndex = (_trackIndex + 1) % _filtered.Count; _track = _filtered[_trackIndex]; } }
            else if (e.KeyCode is Keys.Enter or Keys.Space) StartTrack();
            else if (e.KeyCode == Keys.R) { _tracks.Clear(); _tracks.AddRange(BeatmapLibrary.LoadAll()); RefreshTrackFilter(); }
            else if (e.KeyCode == Keys.Escape) Close();
            return;
        }
        if (_state == Mode.Result)
        {
            if (e.KeyCode is Keys.R or Keys.Enter) StartTrack();
            else if (e.KeyCode == Keys.Escape) BackToMenu();
            return;
        }
        // En jeu.
        if (e.KeyCode == Keys.Escape) { BackToMenu(); return; }
        if (e.KeyCode == Keys.R) { StartTrack(); return; }
        if (_mode != GameMode.Mania) return;
        int col = Array.IndexOf(ManiaKeys, e.KeyCode);
        if (col < 0 || _keyHeld[col]) return;
        _keyHeld[col] = true;
        _keyFlashAt[col] = _clock.Elapsed.TotalMilliseconds;
        double now = _keyFlashAt[col];
        int best = -1;
        double bestDelta = double.MaxValue;
        for (int i = 0; i < _objs.Count; i++)
        {
            var v = _objs[i];
            if (v.State != NState.Pending || (int)v.O.X != col) continue;
            double delta = now - v.O.TimeMs;
            if (Math.Abs(delta) > WindowMs) continue;
            if (Math.Abs(delta) < Math.Abs(bestDelta)) { bestDelta = delta; best = i; }
        }
        if (best < 0) return;
        var j = _core.Judge(bestDelta);
        Resolve(_objs[best], j, now);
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

        if (_state == Mode.Menu) DrawMenu(g, w, h);
        else
        {
            DrawBackdrop(g, w, h);
            if (_mode == GameMode.Standard) DrawStandard(g, w, h);
            else if (_mode == GameMode.Catch) DrawCatch(g, w, h);
            else DrawMania(g, w, h);
            DrawHud(g, w, h);
            if (_state == Mode.Result) DrawResult(g, w, h);
        }
    }

    private void DrawBackdrop(Graphics g, int w, int h)
    {
        double phase = _now / 1000.0 * (_track.Bpm / 60.0);
        float pulse = (float)(1.0 - (phase - Math.Floor(phase)));
        using var p = new Pen(Color.FromArgb(22, Pink), 2f);
        for (int i = 0; i < 3; i++)
        {
            float r = 160 + i * 150 + pulse * 22;
            g.DrawEllipse(p, w / 2f - r, h / 2f - r, r * 2, r * 2);
        }
    }

    private void DrawMenu(Graphics g, int w, int h)
    {
        using (var glow = new SolidBrush(Color.FromArgb(40, Cyan))) g.FillEllipse(glow, w / 2 - 150, 18, 300, 150);
        var tile = new RectangleF(w / 2 - 48, 30, 96, 96);
        using (var tp = Rounded(tile, 24))
        {
            using (var dark = new SolidBrush(Color.FromArgb(23, 16, 36))) g.FillPath(dark, tp);
            using (var bd = new Pen(Cyan, 3f)) g.DrawPath(bd, tp);
        }
        using (var wave = new Pen(Color.White, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            float cx = w / 2f, cy = 78f;
            g.DrawLines(wave, new[]
            {
                new PointF(cx - 32, cy), new PointF(cx - 15, cy), new PointF(cx - 7, cy - 22),
                new PointF(cx + 2, cy + 24), new PointF(cx + 11, cy - 10), new PointF(cx + 18, cy), new PointF(cx + 32, cy),
            });
        }
        DrawCentered(g, "PULSEBEAT", _fontT, Color.White, w / 2, 140);

        // 3 modes.
        float mw = 300, gap = 18, x0 = (w - (mw * 3 + gap * 2)) / 2f;
        for (int i = 0; i < 3; i++)
        {
            var m = ModeOrder[i];
            bool sel = m == _mode;
            var rect = new RectangleF(x0 + i * (mw + gap), 176, mw, 62);
            _modeRects[i] = rect;
            using var b = new SolidBrush(sel ? Color.FromArgb(255, 255, 70, 120) : Color.FromArgb(120, 50, 40, 75));
            using var gp = Rounded(rect, 14);
            g.FillPath(b, gp);
            using var pen = new Pen(sel ? Pink : Color.FromArgb(90, 110, 90, 140), sel ? 2.5f : 1.5f);
            g.DrawPath(pen, gp);
            DrawCentered(g, ModeNames[i], _fontT, Color.White, rect.X + mw / 2, rect.Y + 8);
            DrawCentered(g, ModeDesc[i], new Font("Segoe UI", 9.5f), Color.FromArgb(205, 195, 230), rect.X + mw / 2, rect.Y + 36);
        }

        // Liste des beatmaps du mode.
        _trackRects.Clear();
        DrawCentered(g, _filtered.Count == 0 ? "Aucune beatmap pour ce mode" : $"{_filtered.Count} beatmap(s) - Fleches HAUT/BAS", _fontS,
            Color.FromArgb(170, 165, 205), w / 2, 252);
        float y = 286;
        int shown = Math.Min(_filtered.Count, 5);
        int first = Math.Clamp(_trackIndex - 2, 0, Math.Max(0, _filtered.Count - shown));
        for (int k = 0; k < shown; k++)
        {
            int i = first + k;
            var t = _filtered[i];
            bool sel = i == _trackIndex;
            var rect = new RectangleF(w / 2 - 330, y, 660, 60);
            _trackRects.Add(rect);
            using var b = new SolidBrush(sel ? Color.FromArgb(255, 70, 110, 190) : Color.FromArgb(90, 60, 90, 150));
            using var gp = Rounded(rect, 12);
            g.FillPath(b, gp);
            if (sel) { using var p = new Pen(Pink, 2.5f); g.DrawPath(p, gp); }
            DrawCentered(g, t.Title, _fontT, Color.White, w / 2, y + 6);
            string who = t.Community ? $"{t.Artist} - par {t.Creator} (communaute)" : $"{t.Artist}";
            DrawCentered(g, $"{who} - {t.Bpm} BPM - {t.LengthSec}s", new Font("Segoe UI", 10), Color.FromArgb(200, 195, 230), w / 2, y + 33);
            y += 68;
        }

        string hint = _mode switch
        {
            GameMode.Standard => "CLIC GAUCHE sur le cercle au bon moment - reste appuye/clique sur les sliders et spinners",
            GameMode.Catch => "BOUGE LA SOURIS pour deplacer le panier sous les fruits",
            _ => "TOUCHES D F J K pour frapper les notes de chaque colonne",
        };
        DrawCentered(g, hint, _fontS, Cyan, w / 2, 646);
        DrawCentered(g, "GAUCHE/DROITE ou 1-2-3 : mode   -   HAUT/BAS : beatmap   -   ENTREE : jouer   -   R : recharger   -   ECHAP : quitter",
            new Font("Segoe UI", 9.5f, FontStyle.Bold), Color.FromArgb(150, 145, 190), w / 2, 678);
    }

    private void DrawStandard(Graphics g, int w, int h)
    {
        for (int i = 0; i < _objs.Count; i++)
        {
            var v = _objs[i];
            var o = v.O;
            double delta = o.TimeMs - _now;
            float cx = o.X * w, cy = o.Y * h;

            if (o.Kind == 2)
            {
                DrawSpinner(g, w, h, v, delta);
                continue;
            }
            if (o.Kind == 1 && (v.State == NState.Hit || v.State == NState.Pending))
            {
                DrawSlider(g, w, h, v, delta);
            }

            if (v.State == NState.Pending)
            {
                if (delta > ApproachMs || delta < -WindowMs) continue;
                float k = (float)Math.Clamp(delta / ApproachMs, 0, 1);
                float rOuter = HitRadius + (SpawnRadius - HitRadius) * k;
                var col = o.Kind == 1 ? Cyan : Pink;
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
            }
            else if (o.Kind != 1)
            {
                double age = _now - v.ResolvedAt;
                if (age < 0 || age > 420) continue;
                float k = (float)(age / 420.0);
                float r = HitRadius + 34 * k;
                using var ring = new Pen(Color.FromArgb((int)(220 * (1 - k)), JudgeColor(v.Judgement)), 5f);
                g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
            }
        }
    }

    private void DrawSlider(Graphics g, int w, int h, ObjView v, double delta)
    {
        var o = v.O;
        float x1 = o.X * w, y1 = o.Y * h, x2 = o.X2 * w, y2 = o.Y2 * h;
        bool active = _now >= o.TimeMs && _now <= o.EndMs;
        float progress = active ? (float)((_now - o.TimeMs) / Math.Max(1, o.EndMs - o.TimeMs)) : (v.State == NState.Hit ? 1f : 0f);
        using var pathPen = new Pen(Color.FromArgb(v.State == NState.Pending ? 110 : 190, Cyan), 16f)
        { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (!active && v.State == NState.Hit) pathPen.Color = Color.FromArgb(90, Cyan);
        g.DrawLine(pathPen, x1, y1, x2, y2);
        // Point de fin du slider.
        using var endFill = new SolidBrush(Color.FromArgb(140, Purple));
        using var endRing = new Pen(Color.FromArgb(170, Cyan), 3f);
        g.FillEllipse(endFill, x2 - 26, y2 - 26, 52, 52);
        g.DrawEllipse(endRing, x2 - 26, y2 - 26, 52, 52);
        if (active)
        {
            float bx = x1 + (x2 - x1) * progress, by = y1 + (y2 - y1) * progress;
            using var ball = new SolidBrush(active && _mouseDown ? Yellow : Color.White);
            g.FillEllipse(ball, bx - 13, by - 13, 26, 26);
            using var holdText = new SolidBrush(Color.FromArgb(220, 255, 255, 255));
            DrawCentered(g, "MAINTIENS LE CLIC", new Font("Segoe UI", 9.5f, FontStyle.Bold), holdText, w / 2, h - 52);
        }
        _ = delta;
    }

    private void DrawSpinner(Graphics g, int w, int h, ObjView v, double delta)
    {
        var o = v.O;
        if (delta > ApproachMs || _now > o.EndMs + 420 || v.State != NState.Pending) return;
        float cx = w / 2f, cy = h / 2f;
        double span = Math.Max(1, o.EndMs - o.TimeMs);
        double elapsed = Math.Clamp(_now - o.TimeMs, 0, span);
        float progress = v.State == NState.Pending ? (float)(elapsed / span) : 1f;
        float alpha = (float)Math.Clamp((o.TimeMs - _now) / ApproachMs + 1, 0, 1);
        using var baseRing = new Pen(Color.FromArgb((int)(160 * alpha), Purple), 14f);
        g.DrawEllipse(baseRing, cx - 190, cy - 190, 380, 380);
        using var arc = new Pen(Color.FromArgb(230, Pink), 16f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (progress > 0.002f)
            g.DrawArc(arc, cx - 190, cy - 190, 380, 380, -90, 360f * progress);
        using var note = new SolidBrush(Color.White);
        using var nf = new Font("Segoe UI", 26, FontStyle.Bold);
        DrawCentered(g, "TOURNER", nf, note, cx, cy - 62);
        using var sf = new Font("Segoe UI", 12, FontStyle.Bold);
        DrawCentered(g, "clique ou maintiens le clic", sf, note, cx, cy - 18);
        using var cnt = new SolidBrush(Yellow);
        DrawCentered(g, $"{v.SpinnerClicks} clic(s)", _fontS, cnt, cx, cy + 14);
        if (v.State == NState.Pending && _now >= o.TimeMs - WindowMs && _now <= o.EndMs)
        {
            using var rot = new SolidBrush(Color.FromArgb(200, Pink));
            g.FillEllipse(rot, cx - 22, cy + 58, 44, 44);
        }
    }

    private void DrawCatch(Graphics g, int w, int h)
    {
        float lineY = h - 96;
        // Ligne de capture.
        using (var line = new Pen(Color.FromArgb(90, Pink), 3f)) g.DrawLine(line, 0, lineY, w, lineY);
        for (int i = 0; i < _objs.Count; i++)
        {
            var v = _objs[i];
            var o = v.O;
            double delta = o.TimeMs - _now;
            float fx = o.X * w;
            if (v.State == NState.Pending)
            {
                if (delta > FallMs || delta < -WindowMs) continue;
                float k = (float)Math.Clamp(delta / FallMs, 0, 1);
                float fy = lineY - (lineY + 50) * k;
                using var fruit = new SolidBrush(i % 3 == 0 ? Cyan : i % 3 == 1 ? Pink : Yellow);
                g.FillEllipse(fruit, fx - 24, fy - 24, 48, 48);
                using var shine = new SolidBrush(Color.FromArgb(120, 255, 255, 255));
                g.FillEllipse(shine, fx - 14, fy - 16, 16, 12);
                using var rim = new Pen(Color.White, 3f);
                g.DrawEllipse(rim, fx - 24, fy - 24, 48, 48);
            }
            else if (v.State == NState.Hit)
            {
                double age = _now - v.ResolvedAt;
                if (age < 0 || age > 360) continue;
                float k = (float)(age / 360.0);
                using var ring = new Pen(Color.FromArgb((int)(230 * (1 - k)), JudgeColor(v.Judgement)), 5f);
                float r = 30 + 34 * k;
                g.DrawEllipse(ring, fx - r, lineY - r, r * 2, r * 2);
            }
        }
        // Panier (personnage) qui suit la souris horizontalement.
        float cx = Math.Clamp(_mx, 50, w - 50);
        using var body = new SolidBrush(Color.FromArgb(240, Purple));
        using var rimPen = new Pen(Pink, 5f);
        using var gp = Rounded(new RectangleF(cx - 62, lineY - 40, 124, 46), 16);
        g.FillPath(body, gp);
        g.DrawPath(rimPen, gp);
        using var face = new SolidBrush(Color.White);
        g.FillEllipse(face, cx - 34, lineY - 74, 22, 22);
        g.FillEllipse(face, cx + 12, lineY - 74, 22, 22);
        using var pupil = new SolidBrush(Color.FromArgb(30, 16, 44));
        g.FillEllipse(pupil, cx - 28, lineY - 68, 10, 10);
        g.FillEllipse(pupil, cx + 18, lineY - 68, 10, 10);
        using var smile = new Pen(Color.White, 4f);
        g.DrawArc(smile, cx - 16, lineY - 66, 32, 20, 20, 140);
    }

    private void DrawMania(Graphics g, int w, int h)
    {
        const int cols = 4;
        float fieldW = 520, left = (w - fieldW) / 2f, colW = fieldW / cols;
        float receptorY = h - 130;
        // Colonnes.
        for (int c = 0; c < cols; c++)
        {
            var rect = new RectangleF(left + c * colW + 3, 64, colW - 6, receptorY - 64 + 40);
            bool held = _keyHeld[c];
            using var bg = new SolidBrush(held ? Color.FromArgb(210, 70, 90, 150) : Color.FromArgb(150, 30, 22, 52));
            g.FillRectangle(bg, rect);
            using var sep = new Pen(Color.FromArgb(110, 110, 90, 160), 2f);
            g.DrawRectangle(sep, rect.X, rect.Y, rect.Width, rect.Height);
            // Touche (recepteur).
            float flash = (float)Math.Clamp(1 - (_now - _keyFlashAt[c]) / 180.0, 0, 1);
            var keyRect = new RectangleF(rect.X + 4, receptorY + 4, rect.Width - 8, 34);
            using var kb = new SolidBrush(held || flash > 0 ? Color.FromArgb(255, (int)(120 + 135 * flash), 110, 190) : Color.FromArgb(200, 50, 40, 80));
            using var kgp = Rounded(keyRect, 8);
            g.FillPath(kb, kgp);
            using var kp = new Pen(Color.FromArgb(190, Pink), 2f);
            g.DrawPath(kp, kgp);
            DrawCentered(g, ManiaKeys[c].ToString(), _fontS, Color.White, rect.X + rect.Width / 2, receptorY + 6);
        }
        using (var line = new Pen(Color.FromArgb(200, Pink), 3f)) g.DrawLine(line, left, receptorY, left + fieldW, receptorY);

        Color[] colColors = { Pink, Cyan, Yellow, Color.FromArgb(140, 230, 140) };
        for (int i = 0; i < _objs.Count; i++)
        {
            var v = _objs[i];
            var o = v.O;
            int col = (int)o.X;
            if (col < 0 || col >= cols) continue;
            double delta = o.TimeMs - _now;
            float cx = left + col * colW + colW / 2f;
            if (v.State == NState.Pending)
            {
                if (delta > FallMs || delta < -WindowMs) continue;
                float k = (float)Math.Clamp(delta / FallMs, 0, 1);
                float y = receptorY - (receptorY + 30) * k;
                var noteRect = new RectangleF(cx - colW / 2f + 12, y - 15, colW - 24, 30);
                using var nb = new SolidBrush(colColors[col]);
                using var ngp = Rounded(noteRect, 8);
                g.FillPath(nb, ngp);
                using var nb2 = new Pen(Color.White, 2.5f);
                g.DrawPath(nb2, ngp);
            }
            else
            {
                double age = _now - v.ResolvedAt;
                if (age < 0 || age > 300) continue;
                float k = (float)(age / 300.0);
                float r = 26 + 26 * k;
                using var ring = new Pen(Color.FromArgb((int)(220 * (1 - k)), JudgeColor(v.Judgement)), 5f);
                g.DrawEllipse(ring, cx - r, receptorY - r, r * 2, r * 2);
            }
        }
    }

    private void DrawHud(Graphics g, int w, int h)
    {
        var s = _core.Stats;
        using (var panel = new SolidBrush(Color.FromArgb(130, 10, 8, 20))) g.FillRectangle(panel, 0, 0, w, 58);
        string modeName = ModeNames[(int)_mode];
        using (var mb = new SolidBrush(Pink)) _ = g.MeasureString(modeName, _fontS);
        g.DrawString(modeName, _fontS, new SolidBrush(Cyan), 20, 17);
        g.DrawString(_track.Title, _fontS, new SolidBrush(Color.White), 240, 17);
        g.DrawString($"SCORE {s.Score:N0}", _fontM, new SolidBrush(Color.White), w - 420, 12);
        g.DrawString($"{s.Accuracy * 100:0.00}%", _fontM, new SolidBrush(Cyan), w - 175, 12);
        if (_state == Mode.Playing && s.Combo > 0)
            DrawCentered(g, $"{s.Combo}x", _fontL, Color.White, w / 2, 70);
        if (_state == Mode.Playing && _lastJudge >= 0 && _now - _lastJudgeAt < 520)
        {
            float alpha = (float)Math.Clamp(1 - (_now - _lastJudgeAt) / 520.0, 0, 1);
            string txt = _lastJudge switch { 0 => "PARFAIT", 1 => "BIEN", 2 => "OK", _ => "RATE" };
            using var jb = new SolidBrush(Color.FromArgb((int)(255 * alpha), JudgeColor((Judgement)_lastJudge)));
            DrawCentered(g, txt, _fontM, jb, w / 2, h - 96);
        }
    }

    private void DrawResult(Graphics g, int w, int h)
    {
        var st = _core.Stats;
        using (var box = new SolidBrush(Color.FromArgb(170, 10, 8, 20))) g.FillRectangle(box, w / 2 - 340, 90, 680, 520);
        DrawCentered(g, $"{ModeNames[(int)_mode].ToUpperInvariant()} - {_track.Title.ToUpperInvariant()}", _fontT, Pink, w / 2, 112);
        DrawCentered(g, $"{st.Score:N0}", _fontN, Color.White, w / 2, 160);
        DrawCentered(g, $"Precision {st.Accuracy * 100:0.00}%   -   Combo max {st.MaxCombo}x", _fontM, Cyan, w / 2, 275);
        DrawCentered(g, $"Parfait {st.Perfect}   Bien {st.Good}   OK {st.Ok}   Rate {st.Miss}", _fontS, Color.FromArgb(210, 205, 235), w / 2, 325);
        DrawCentered(g, Rank(st.Accuracy).ToString(), _fontN, RankColor(st.Accuracy), w / 2, 370);
        DrawCentered(g, "R / ENTREE : rejouer   -   ECHAP : menu", _fontS, Color.FromArgb(180, 175, 215), w / 2, 555);
    }

    private static Color JudgeColor(Judgement j) => j switch
    {
        Judgement.Perfect => Pink,
        Judgement.Good => Cyan,
        Judgement.Ok => Yellow,
        _ => Color.FromArgb(150, 150, 170),
    };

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
