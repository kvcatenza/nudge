using Nudge.Core;

namespace Nudge.App;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\Nudge.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Nudge is already running. Look for its icon in the tray.", "Nudge");
            return;
        }

        ApplicationConfiguration.Initialize();
        var opts = Options.Parse(args);
        Application.ThreadException += (_, e) =>
        {
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "nudge-crash.txt"), e.Exception.ToString()); } catch { }
            MessageBox.Show("Nudge hit a problem.\n\n" + e.Exception.Message + "\n\nDetails: %TEMP%\\nudge-crash.txt", "Nudge");
        };
        try
        {
            Application.Run(new MainForm(opts));
        }
        catch (Exception ex)
        {
            // Show what went wrong in plain text and keep a copy next to the settings.
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "nudge-crash.txt"), ex.ToString()); } catch { }
            MessageBox.Show("Nudge hit a problem and must close.\n\n" + ex.Message + "\n\nDetails: %TEMP%\\nudge-crash.txt", "Nudge");
        }
    }
}

sealed record Options(string SettingsPath, bool StartMinimized, bool AutoStart, string? ProfileName, bool OpenAdvanced)
{
    public static Options Parse(string[] args)
    {
        string? settings = null, profile = null;
        bool min = false, start = false, adv = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--settings" when i + 1 < args.Length: settings = args[++i]; break;
                case "--profile" when i + 1 < args.Length: profile = args[++i]; break;
                case "--minimized": min = true; break;
                case "--start": start = true; break;
                case "--advanced": adv = true; break;
            }
        }
        return new Options(settings ?? DefaultSettingsPath(), min, start, profile, adv);
    }

    /// <summary>Portable mode: a nudge.settings.json or portable.flag next to the exe keeps settings there.</summary>
    static string DefaultSettingsPath()
    {
        var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var local = Path.Combine(dir, "nudge.settings.json");
        if (File.Exists(local) || File.Exists(Path.Combine(dir, "portable.flag"))) return local;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nudge", "settings.json");
    }
}


