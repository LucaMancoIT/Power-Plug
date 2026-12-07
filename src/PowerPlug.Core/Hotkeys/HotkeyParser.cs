namespace PowerPlug.Core.Hotkeys;

/// <summary>Turns text such as "Alt+Space" or "Ctrl+Shift+K" (from settings.json) into a <see cref="Hotkey"/>.</summary>
public static class HotkeyParser
{
    /// <summary>
    /// Returns false if the text is not a valid shortcut. A shortcut needs exactly one main key and at
    /// least one modifier (Ctrl, Alt, Shift or Win); without a modifier it would swallow normal typing.
    /// </summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var modifiers = HotkeyModifiers.None;
        uint? key = null;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": case "control": case "strg": modifiers |= HotkeyModifiers.Control; continue;
                case "alt": modifiers |= HotkeyModifiers.Alt; continue;
                case "shift": modifiers |= HotkeyModifiers.Shift; continue;
                case "win": case "windows": modifiers |= HotkeyModifiers.Win; continue;
            }

            if (key is not null || MainKey(part) is not { } vk) return false; // a second main key, or an unknown name
            key = vk;
        }

        if (key is null || modifiers == HotkeyModifiers.None) return false;
        hotkey = new Hotkey(modifiers, key.Value);
        return true;
    }

    // The Windows key codes of the supported main keys.
    private static uint? MainKey(string name)
    {
        if (name.Length == 1)
        {
            var c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z') return c;   // key code = the capital letter
            if (c is >= '0' and <= '9') return c;   // key code = the digit
            return null;
        }

        if (name.Length is 2 or 3 && (name[0] == 'F' || name[0] == 'f') && int.TryParse(name.AsSpan(1), out var f) && f is >= 1 and <= 24)
            return (uint)(0x70 + f - 1);            // F1 = 0x70

        return name.ToLowerInvariant() switch
        {
            "space" or "leertaste" => 0x20u,
            "enter" or "return" => 0x0Du,
            "tab" => 0x09u,
            "escape" or "esc" => 0x1Bu,
            _ => null,
        };
    }
}
