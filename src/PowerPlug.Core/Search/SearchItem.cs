namespace PowerPlug.Core.Search;

/// <summary>What kind of thing a search result is. Apps are ranked slightly higher than files.</summary>
public enum SearchKind { App, File, Folder }

/// <summary>One entry of the search index: something the user can find and open.</summary>
/// <param name="Name">The text that is searched and shown (for files: the file name including its extension).</param>
/// <param name="Path">Where it lives. This is what gets opened.</param>
/// <param name="Kind">App, file or folder.</param>
public sealed record SearchItem(string Name, string Path, SearchKind Kind);
