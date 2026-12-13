namespace Nudge.Core;

/// <summary>Parses hotkey text such as "Ctrl+Alt+F6" into Win32 RegisterHotKey values.</summary>
public static class Hotkey
{
    public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    public static bool TryParse(string? text, out uint modifiers, out uint vk)
    {
        modifiers = 0; vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        uint key = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": modifiers |= Ctrl; continue;
                case "alt": modifiers |= Alt; continue;
                case "shift": modifiers |= Shift; continue;
                case "win": modifiers |= Win; continue;
            }
            if (key != 0) return false; // two main keys
            key = ParseKey(raw);
            if (key == 0) return false;
        }
        if (key == 0) return false;
        vk = key;
        return true;
    }

    static uint ParseKey(string s)
    {
        if (s.Length >= 2 && (s[0] == 'F' || s[0] == 'f') && int.TryParse(s.AsSpan(1), out int n) && n is >= 1 and <= 24)
            return (uint)(0x70 + n - 1);
        if (s.Length == 1)
        {
            char c = char.ToUpperInvariant(s[0]);
            if (c is >= 'A' and <= 'Z') return c;
            if (c is >= '0' and <= '9') return c;
        }
        return s.ToLowerInvariant() switch
        {
            "space" => 0x20,
            "pause" => 0x13,
            "insert" => 0x2D,
            "delete" => 0x2E,
            "home" => 0x24,
            "end" => 0x23,
            "pageup" => 0x21,
            "pagedown" => 0x22,
            "." => 0xBE,
            "," => 0xBC,
            _ => 0u,
        };
    }
}
