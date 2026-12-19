namespace Modeling.Edit.Shortcuts;

public enum EditorActionId
{
    DeleteSelected,
    Undo,
    Redo,
    Save,
    NewModel,
    OpenModel,
    AddClass,
    Validate,
    Generate,
    AutoLayout,
    OpenHelp,
    OpenShortcuts
}

public enum ShortcutConflictStrategy
{
    RejectIfConflict,
    SwapWithConflicting,
    ReplaceAndClearConflicting
}

public sealed record EditorActionDescriptor(
    EditorActionId Id,
    string Label,
    string Description,
    KeyBinding DefaultBinding);

public sealed record ShortcutConflict(
    EditorActionId ConflictingAction,
    string ConflictingActionLabel,
    KeyBinding Binding);

public sealed record ShortcutAssignmentResult(
    bool Applied,
    ShortcutConflict? Conflict = null,
    string? ErrorMessage = null);

public sealed class KeyBinding : IEquatable<KeyBinding>
{
    private static readonly HashSet<string> ModifierOnlyKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ctrl", "Control", "Shift", "Alt", "Meta", "Super", "Cmd", "Command"
    };

    private static readonly HashSet<string> ReservedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Escape", "Esc"
    };

    public KeyBinding(string key, bool ctrl = false, bool shift = false, bool alt = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = NormalizeKeyName(key);
        Ctrl = ctrl;
        Shift = shift;
        Alt = alt;
    }

    public string Key { get; }

    public bool Ctrl { get; }

    public bool Shift { get; }

    public bool Alt { get; }

    public bool IsAssignable =>
        !string.IsNullOrWhiteSpace(Key) &&
        !ModifierOnlyKeys.Contains(Key) &&
        !ReservedKeys.Contains(Key);

    public string ToStorageString()
    {
        var parts = new List<string>(4);
        if (Ctrl) parts.Add("Ctrl");
        if (Shift) parts.Add("Shift");
        if (Alt) parts.Add("Alt");
        parts.Add(Key);
        return string.Join("+", parts);
    }

    public string ToDisplayString()
    {
        var parts = new List<string>(4);
        if (Ctrl) parts.Add("Ctrl");
        if (Shift) parts.Add("Mayús");
        if (Alt) parts.Add("Alt");
        parts.Add(FormatKeyForSpanishDisplay(Key));
        return string.Join("+", parts);
    }

    public static bool TryParse(string? raw, out KeyBinding? binding)
    {
        binding = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string[] tokens = raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return false;
        }

        bool ctrl = false;
        bool shift = false;
        bool alt = false;
        string? mainKey = null;

        foreach (string token in tokens)
        {
            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                ctrl = true;
            }
            else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Mayús", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Mayus", StringComparison.OrdinalIgnoreCase))
            {
                shift = true;
            }
            else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                alt = true;
            }
            else if (mainKey is null)
            {
                mainKey = token;
            }
            else
            {
                // More than one non-modifier key is invalid.
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(mainKey))
        {
            return false;
        }

        var candidate = new KeyBinding(mainKey, ctrl, shift, alt);
        if (!candidate.IsAssignable)
        {
            return false;
        }

        binding = candidate;
        return true;
    }

    public bool Equals(KeyBinding? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Ctrl == other.Ctrl &&
               Shift == other.Shift &&
               Alt == other.Alt &&
               string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj) => obj is KeyBinding other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Key), Ctrl, Shift, Alt);

    public override string ToString() => ToDisplayString();

    private static string NormalizeKeyName(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.Equals("Del", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Supr", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Delete", StringComparison.OrdinalIgnoreCase))
        {
            return "Delete";
        }

        if (trimmed.Equals("Backspace", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Retroceso", StringComparison.OrdinalIgnoreCase))
        {
            return "Backspace";
        }

        if (trimmed.Equals("Enter", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Return", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Intro", StringComparison.OrdinalIgnoreCase))
        {
            return "Enter";
        }

        if (trimmed.Equals("Space", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Espacio", StringComparison.OrdinalIgnoreCase))
        {
            return "Space";
        }

        if (trimmed.Length == 1)
        {
            return trimmed.ToUpperInvariant();
        }

        if (trimmed.Length is 2 or 3 &&
            (trimmed[0] == 'f' || trimmed[0] == 'F') &&
            int.TryParse(trimmed[1..], out int fNum) &&
            fNum is >= 1 and <= 24)
        {
            return $"F{fNum}";
        }

        return char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
    }

    private static string FormatKeyForSpanishDisplay(string canonicalKey) => canonicalKey switch
    {
        "Delete" => "Supr",
        "Backspace" => "Retroceso",
        "Enter" => "Intro",
        "Space" => "Espacio",
        "Insert" => "Ins",
        "Home" => "Inicio",
        "End" => "Fin",
        "PageUp" => "RePág",
        "PageDown" => "AvPág",
        "Up" => "Arriba",
        "Down" => "Abajo",
        "Left" => "Izquierda",
        "Right" => "Derecha",
        _ => canonicalKey
    };
}
