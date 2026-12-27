// PulseBeat-Uninstall.exe - desinstalle PulseBeat (dossier utilisateur, raccourcis, registre).
// Compile avec csc.exe (.NET Framework 4.8, present sur Windows 10/11), donc pas de runtime a installer.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    static string InstallDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PulseBeat"); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool run = Array.IndexOf(args, "--run") >= 0;
        bool quiet = Array.IndexOf(args, "--quiet") >= 0;

        // Se copie dans %TEMP% puis se relance : le dossier d'installation peut ainsi etre supprime entierement.
        if (!run)
        {
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "PulseBeat-Uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(Assembly.GetExecutingAssembly().Location, tmp, true);
                string a = quiet ? "--run --quiet" : "--run";
                Process.Start(new ProcessStartInfo(tmp, a) { UseShellExecute = false });
                return 0;
            }
            catch (Exception e)
            {
                if (!quiet) MessageBox.Show("Impossible de lancer la desinstallation : " + e.Message, "PulseBeat");
                return 1;
            }
        }

        try
        {
            string dir = InstallDir;
            DeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PulseBeat.lnk"));
            DeleteShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PulseBeat.lnk"));
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall", true))
                {
                    if (k != null) k.DeleteSubKeyTree("PulseBeat", false);
                }
            }
            catch { }
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { File.Delete(f); } catch { }
                }
                string[] ds = Directory.GetDirectories(dir, "*", SearchOption.AllDirectories);
                Array.Sort(ds, delegate(string x, string y) { return y.Length.CompareTo(x.Length); });
                foreach (string d in ds)
                {
                    try { Directory.Delete(d, true); } catch { }
                }
                try { Directory.Delete(dir, true); } catch { }
            }
            if (!quiet) MessageBox.Show("PulseBeat a ete desinstalle.", "PulseBeat");
            return 0;
        }
        catch (Exception e)
        {
            if (!quiet) MessageBox.Show("Erreur : " + e.Message, "PulseBeat");
            return 1;
        }
    }

    static void DeleteShortcut(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
