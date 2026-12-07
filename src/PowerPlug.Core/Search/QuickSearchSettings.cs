namespace PowerPlug.Core.Search;

/// <summary>The "QuickSearch" section of settings.json.</summary>
public sealed class QuickSearchSettings
{
    /// <summary>
    /// The global keyboard shortcut that opens the search window, written like "Alt+Space" or "Ctrl+Alt+K".
    /// Keys: letters, digits, F1-F24, Space, Enter, Tab, Escape. At least one of Ctrl, Alt, Shift, Win is required.
    /// </summary>
    public string Hotkey { get; set; } = "Alt+Space";

    /// <summary>
    /// Folders whose files and sub-folders can be found. Leave empty to use the defaults:
    /// Desktop, Documents and Downloads of the current user.
    /// </summary>
    public List<string> Folders { get; set; } = new();

    /// <summary>Also find the apps from the Start menu (including published remote apps).</summary>
    public bool IncludeStartMenu { get; set; } = true;

    /// <summary>
    /// The most files and folders that are indexed. The index lives in memory, so this keeps Power Plug lean
    /// (about 300 bytes per entry). Shallow folders are scanned first.
    /// </summary>
    public int MaxIndexedFiles { get; set; } = 20000;

    /// <summary>How many results the search window shows.</summary>
    public int MaxResults { get; set; } = 8;

    /// <summary>The folders to scan: the configured ones, or the defaults if none are configured.</summary>
    public IReadOnlyList<string> EffectiveFolders()
    {
        var configured = Folders.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        if (configured.Count > 0) return configured;

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            string.IsNullOrEmpty(profile) ? "" : Path.Combine(profile, "Downloads"),
        }.Where(f => f.Length > 0).ToList();
    }
}
