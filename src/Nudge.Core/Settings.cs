using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nudge.Core;

public enum ThemeChoice { System, Light, Dark }

public sealed class Settings
{
    public List<Profile> Profiles { get; set; } = new() { new Profile() };
    public string ActiveProfile { get; set; } = "Default";
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public bool StartWithWindows { get; set; }
    public bool CloseToTray { get; set; } = true;
    public string ToggleHotkey { get; set; } = "F6";
    public string StopHotkey { get; set; } = "F9";
    public string AddPointHotkey { get; set; } = "F7";

    public Profile Active() =>
        Profiles.FirstOrDefault(p => p.Name == ActiveProfile) ?? Profiles.FirstOrDefault() ?? AddDefault();

    Profile AddDefault() { var p = new Profile(); Profiles.Add(p); return p; }
}

public static class SettingsStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Settings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Options);
                if (s is { Profiles.Count: > 0 }) return s;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // fall through to defaults; a broken file must not stop the app
        }
        return new Settings();
    }

    public static void Save(string path, Settings s)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Options));
        File.Move(tmp, path, overwrite: true);
    }
}
