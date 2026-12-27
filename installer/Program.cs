using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace PulseBeat.Installer;

internal static class Program
{
    public const string AppName = "PulseBeat";
    public const string AppVersion = "0.2.2";
    public const string AppId = "PulseBeat";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--uninstall"))
        {
            return Uninstaller.Run();
        }
        if (args.Contains("--selftest"))
        {
            return SelfTest();
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new InstallerForm());
        return 0;
    }

    private static int SelfTest()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");
            if (s == null) { Console.Error.WriteLine("FAIL: payload.zip absent"); return 1; }
            using var zip = new ZipArchive(s, ZipArchiveMode.Read);
            if (zip.Entries.Count == 0) { Console.Error.WriteLine("FAIL: payload vide"); return 1; }
            if (!zip.Entries.Any(e => e.FullName.EndsWith("PulseBeat.exe", StringComparison.OrdinalIgnoreCase)))
            { Console.Error.WriteLine("FAIL: PulseBeat.exe absent du payload"); return 1; }
            Console.WriteLine($"OK entries={zip.Entries.Count}");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
            return 1;
        }
    }
}

internal static class Uninstaller
{
    public static int Run()
    {
        string dir = Program.InstallDir;
        try
        {
            DeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PulseBeat.lnk"));
            DeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PulseBeat.lnk"));
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall", writable: true))
                key?.DeleteSubKeyTree(Program.AppId, throwOnMissingSubKey: false);
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { File.Delete(f); } catch { }
                }
                foreach (string d in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                {
                    try { Directory.Delete(d, true); } catch { }
                }
                try { Directory.Delete(dir, true); } catch { }
            }
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private static void DeleteShortcut(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

/// <summary>Fenetre d'installation style "now installing..." avec logo en tuile et barre verte.</summary>
public sealed class InstallerForm : Form
{
    private static readonly Color PanelBg = Color.FromArgb(58, 47, 53);
    private static readonly Color Pink = Color.FromArgb(242, 121, 170);
    private static readonly Color Green = Color.FromArgb(40, 214, 40);
    private static readonly Color Track = Color.FromArgb(34, 27, 32);

    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 30 };
    private float _progress;
    private string _status = "Préparation...";
    private bool _done;
    private bool _failed;
    private string _error = "";
    private float _ringPhase;
    private Button? _launch;
    private Button? _close;

    public InstallerForm()
    {
        Text = "PulseBeat Setup";
        ClientSize = new Size(520, 640);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = PanelBg;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

        _anim.Tick += (_, _) =>
        {
            _ringPhase += 0.06f;
            if (_done || _failed) _ringPhase = 0;
            Invalidate();
        };
        _anim.Start();
        Shown += async (_, _) => await RunInstallAsync();
    }

    private async Task RunInstallAsync()
    {
        try
        {
            _status = "Installation en cours...";
            string zipPath = Path.Combine(Path.GetTempPath(), $"pulsebeat_setup_{Guid.NewGuid():N}.zip");
            using (var res = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")
                              ?? throw new InvalidOperationException("Payload d'installation introuvable."))
            await using (var fs = File.Create(zipPath))
            {
                await res.CopyToAsync(fs);
            }
            SetProgress(0.08f);
            await Task.Delay(220);

            string dir = Program.InstallDir;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            using (var zip = ZipFile.OpenRead(zipPath))
            {
                int total = Math.Max(1, zip.Entries.Count);
                for (int i = 0; i < zip.Entries.Count; i++)
                {
                    var entry = zip.Entries[i];
                    string target = Path.GetFullPath(Path.Combine(dir, entry.FullName));
                    // Protection contre le "zip slip" (chemin hors du dossier d'installation).
                    if (!target.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(target, dir, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Archive invalide.");
                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                    {
                        Directory.CreateDirectory(target);
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        entry.ExtractToFile(target, overwrite: true);
                    }
                    SetProgress(0.08f + 0.72f * (i + 1) / total);
                    if (i % 8 == 0) await Task.Delay(12);
                }
            }
            try { File.Delete(zipPath); } catch { }

            _status = "Création des raccourcis...";
            SetProgress(0.86f);
            await Task.Delay(220);
            string exe = Path.Combine(dir, "PulseBeat.exe");
            string icon = Path.Combine(dir, "PulseBeat.exe");
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PulseBeat.lnk"), exe, dir, icon);
            Directory.CreateDirectory(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PulseBeat.lnk"), exe, dir, icon);

            _status = "Enregistrement...";
            SetProgress(0.94f);
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Program.AppId))
            {
                key.SetValue("DisplayName", Program.AppName);
                key.SetValue("DisplayVersion", Program.AppVersion);
                key.SetValue("Publisher", "CypherDev121");
                key.SetValue("InstallLocation", dir);
                key.SetValue("DisplayIcon", exe);
                key.SetValue("UninstallString", $"\"{Path.Combine(dir, "PulseBeat-Uninstall.exe")}\"");
                key.SetValue("QuietUninstallString", $"\"{Path.Combine(dir, "PulseBeat-Uninstall.exe")}\" --quiet");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            await Task.Delay(260);
            SetProgress(1f);
            _status = "Installation terminée !";
            _done = true;
            ShowDoneButtons();
        }
        catch (Exception e)
        {
            _failed = true;
            _error = e.Message;
            _status = "Échec de l'installation";
            ShowFailedButtons();
        }
        Invalidate();
    }

    private void SetProgress(float p)
    {
        _progress = Math.Clamp(p, 0f, 1f);
        Invalidate();
    }

    private void CreateShortcut(string lnk, string target, string workDir, string icon)
    {
        Type? t = Type.GetTypeFromProgID("WScript.Shell");
        if (t == null) return;
        dynamic shell = Activator.CreateInstance(t)!;
        dynamic sc = shell.CreateShortcut(lnk);
        sc.TargetPath = target;
        sc.WorkingDirectory = workDir;
        sc.IconLocation = icon + ",0";
        sc.Description = "PulseBeat";
        sc.Save();
    }

    private void ShowDoneButtons()
    {
        _close = MakeButton("Fermer", 270, 588, 110);
        _close.Click += (_, _) => Close();
        _launch = MakeButton("Lancer PulseBeat", 130, 588, 220, primary: true);
        _launch.Click += (_, _) =>
        {
            string exe = Path.Combine(Program.InstallDir, "PulseBeat.exe");
            try { if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Program.InstallDir, UseShellExecute = true }); } catch { }
            Close();
        };
        Controls.Add(_launch);
        Controls.Add(_close);
    }

    private void ShowFailedButtons()
    {
        _close = MakeButton("Fermer", 205, 588, 110);
        _close.Click += (_, _) => Close();
        Controls.Add(_close);
        Invalidate();
    }

    private Button MakeButton(string text, int x, int y, int width, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Pink : Color.FromArgb(80, 68, 76),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderSize = 0;
        return b;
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        int w = ClientSize.Width, h = ClientSize.Height;
        using (var bg = new SolidBrush(PanelBg)) g.FillRectangle(bg, 0, 0, w, h);

        // Logo: tuile carree arrondie sombre, bord degrade cyan-violet, onde de pouls.
        float cx = w / 2f, cy = 250f, R = 210f, S = 360f;
        var tile = new RectangleF(cx - S / 2f, cy - S / 2f, S, S);
        using (var border = new LinearGradientBrush(tile, Color.FromArgb(102, 217, 255), Color.FromArgb(138, 77, 255), 45f))
        using (var bp = Rounded(tile, 86f))
            g.FillPath(border, bp);
        using (var dark = new SolidBrush(Color.FromArgb(23, 16, 36)))
        using (var ip = Rounded(RectangleF.Inflate(tile, -24f, -24f), 64f))
            g.FillPath(dark, ip);
        using (var wave = new Pen(Color.White, 22f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            float u = S / 360f;
            float ex = cx + 122 * u, ey = cy;
            g.DrawLines(wave, new[]
            {
                new PointF(cx - 122 * u, cy), new PointF(cx - 56 * u, cy), new PointF(cx - 26 * u, cy - 80 * u),
                new PointF(cx + 8 * u, cy + 86 * u), new PointF(cx + 42 * u, cy - 38 * u), new PointF(cx + 66 * u, cy),
                new PointF(ex, ey),
            });
            using var bead = new SolidBrush(Color.FromArgb(102, 217, 255));
            float u2 = S / 360f, rr = 15 * u2;
            g.FillEllipse(bead, ex - rr, ey - rr, rr * 2, rr * 2);
        }

        // Arc d'activite autour du logo pendant l'installation.
        if (!_done && !_failed)
        {
            using var arc = new Pen(Color.FromArgb(230, 255, 255, 255), 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arc, cx - R - 16, cy - R - 16, (R + 16) * 2, (R + 16) * 2, _ringPhase * 57.3f, 70f);
        }

        string status = _status;
        using (var sf = new SolidBrush(Pink))
        {
            var font = new Font("Segoe UI", 17, FontStyle.Bold);
            var sz = g.MeasureString(status, font);
            g.DrawString(status, font, sf, cx - sz.Width / 2, 505);
            font.Dispose();
        }
        if (_failed)
        {
            using var eb = new SolidBrush(Color.FromArgb(255, 120, 120));
            using var ef = new Font("Segoe UI", 8.5f);
            var rect = new RectangleF(30, 548, w - 60, 60);
            g.DrawString(_error, ef, eb, rect);
            // Le bouton Fermer est place plus bas en cas d'echec.
        }
        using var name = new SolidBrush(Color.FromArgb(170, 160, 168));
        using var nf = new Font("Segoe UI", 9);
        string ver = $"PulseBeat {Program.AppVersion} - installation dans le dossier utilisateur";
        var vsz = g.MeasureString(ver, nf);
        g.DrawString(ver, nf, name, cx - vsz.Width / 2, 28);

        // Barre de progression verte en bas, comme sur l'ecran "now installing...".
        int barY = h - 14;
        using (var tr = new SolidBrush(Track)) g.FillRectangle(tr, 0, barY, w, 14);
        using (var pg = new SolidBrush(_failed ? Color.FromArgb(220, 60, 60) : Green))
            g.FillRectangle(pg, 0, barY, (int)(w * _progress), 14);
    }
}
