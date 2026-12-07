using PowerPlug.Core.Apps;

namespace PowerPlug.Core.Search;

/// <summary>A place the index gets its entries from (Start menu apps, files in folders, ...).</summary>
public interface ISearchSource
{
    /// <summary>Lists the entries. Must stop early when <paramref name="cancellationToken"/> is cancelled.</summary>
    IEnumerable<SearchItem> Enumerate(QuickSearchSettings settings, CancellationToken cancellationToken);
}

/// <summary>The programs and published remote apps in the Windows Start menu.</summary>
public sealed class StartMenuSource(IReadOnlyList<string>? roots = null) : ISearchSource
{
    public IEnumerable<SearchItem> Enumerate(QuickSearchSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.IncludeStartMenu) yield break;
        foreach (var app in StartMenuScanner.Scan(roots ?? StartMenuScanner.DefaultRoots()))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new SearchItem(app.Name, app.Path, SearchKind.App);
        }
    }
}

/// <summary>
/// Files and folders below the configured folders. The scan goes level by level (shallow folders first),
/// so when the limit is reached the most "prominent" entries are the ones that were kept.
/// Hidden and system entries and links to other folders are skipped, as are well-known bulky folders.
/// </summary>
public sealed class FolderSource : ISearchSource
{
    // Folders full of generated files nobody searches for. (On Windows a ".git" folder is usually not marked hidden.)
    private static readonly HashSet<string> SkippedFolderNames = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", ".git", ".svn", ".vs", "__pycache__", "$RECYCLE.BIN", "System Volume Information" };

    public IEnumerable<SearchItem> Enumerate(QuickSearchSettings settings, CancellationToken cancellationToken)
    {
        var budget = Math.Max(0, settings.MaxIndexedFiles);
        var skip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint; // ReparsePoint: avoids endless loops via links
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = skip, RecurseSubdirectories = false };

        var pending = new Queue<string>(settings.EffectiveFolders().Where(Directory.Exists));
        while (pending.Count > 0 && budget > 0)
        {
            var folder = pending.Dequeue();
            IEnumerable<FileSystemInfo> entries;
            try { entries = new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } // folder vanished or is off limits

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (budget <= 0) yield break;

                var isFolder = (entry.Attributes & FileAttributes.Directory) != 0;
                if (isFolder && SkippedFolderNames.Contains(entry.Name)) continue;

                budget--;
                yield return new SearchItem(entry.Name, entry.FullName, isFolder ? SearchKind.Folder : SearchKind.File);
                if (isFolder) pending.Enqueue(entry.FullName);
            }
        }
    }
}
