using PowerPlug.Core.Apps;
using PowerPlug.Core.Hotkeys;
using PowerPlug.Core.Logging;
using PowerPlug.Core.Modules;
using PowerPlug.Core.Search;

namespace PowerPlug.Modules.QuickSearch;

/// <summary>What the search window needs from the module: find things and open them.</summary>
public interface IQuickSearch
{
    /// <summary>The best matches for the typed text, best first.</summary>
    IReadOnlyList<SearchItem> Search(string query);

    /// <summary>True while the index is still being built (results may be incomplete).</summary>
    bool IsIndexing { get; }

    /// <summary>Starts the item (program, file or folder). Returns false and an error text if that failed.</summary>
    bool TryOpen(SearchItem item, out string? error);
}

/// <summary>
/// The search window. The real one lives in the App project (it needs Windows Forms);
/// tests use a fake. It must be created only when it is shown and released when it is closed.
/// </summary>
public interface IQuickSearchUi
{
    /// <summary>Shows the window if it is hidden, hides it if it is visible.</summary>
    void Toggle(IQuickSearch search);

    /// <summary>Closes the window if it is open.</summary>
    void Close();
}

/// <summary>
/// System-wide quick search: a keyboard shortcut (default Alt+Space) opens a small window where you type
/// a few letters and start apps, files or folders. While the module is off, nothing is scanned or kept in memory.
/// </summary>
public sealed class QuickSearchModule(
    IQuickSearchUi ui,
    IProcessLauncher launcher,
    Func<QuickSearchSettings> settings,
    IReadOnlyList<ISearchSource>? sources = null) : IModule, IQuickSearch
{
    /// <summary>Technical name, used as the key in settings.json.</summary>
    public const string Id = "quick-search";

    // After this time the index is scanned again the next time the window opens, so new files are found.
    private static readonly TimeSpan IndexMaxAge = TimeSpan.FromMinutes(5);

    private readonly IReadOnlyList<ISearchSource> _sources = sources ?? new ISearchSource[] { new StartMenuSource(), new FolderSource() };
    private readonly SearchIndex _index = new();
    private readonly object _lock = new();
    private ILog _log = NullLog.Instance;
    private IDisposable? _registration;
    private CancellationTokenSource? _cts;
    private Task _indexing = Task.CompletedTask;
    private DateTime _lastScanUtc = DateTime.MinValue;
    private int _maxResults = 8;

    public bool IsIndexing => !_indexing.IsCompleted;

    /// <summary>Completes when the scan that is running now (if any) has finished. Used by tests.</summary>
    public Task WhenIndexedAsync() => _indexing;

    public Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        var s = settings();
        if (!HotkeyParser.TryParse(s.Hotkey, out var hotkey))
            throw new InvalidOperationException($"The shortcut '{s.Hotkey}' is not valid. Change \"QuickSearch\" > \"Hotkey\" in settings.json (example: \"Alt+Space\").");
        if (!context.Hotkeys.TryRegister(hotkey, OnHotkey, out _registration))
            throw new InvalidOperationException($"The shortcut {s.Hotkey} is already in use by Windows or another program. Change \"QuickSearch\" > \"Hotkey\" in settings.json.");

        _log = context.Log;
        _maxResults = Math.Max(1, s.MaxResults);
        _cts = new CancellationTokenSource();
        StartScan(s);
        return Task.CompletedTask;
    }

    // Runs on the user-interface thread each time the shortcut is pressed.
    private void OnHotkey()
    {
        var s = settings();
        _maxResults = Math.Max(1, s.MaxResults);
        if (DateTime.UtcNow - _lastScanUtc > IndexMaxAge) StartScan(s); // refresh in the background; the window opens at once
        ui.Toggle(this);
    }

    // Scans all sources on one background thread with lowered priority, then swaps the new index in.
    private void StartScan(QuickSearchSettings s)
    {
        lock (_lock)
        {
            if (!_indexing.IsCompleted || _cts is null) return; // a scan is already running, or the module is stopped
            var token = _cts.Token;
            _lastScanUtc = DateTime.UtcNow;
            _indexing = Task.Factory.StartNew(() =>
            {
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; // never compete with the user's work
                try
                {
                    var items = new List<SearchItem>();
                    foreach (var source in _sources) items.AddRange(source.Enumerate(s, token));
                    token.ThrowIfCancellationRequested();
                    _index.Replace(items);
                    _log.Info($"Quick search: indexed {items.Count} entries.");
                }
                catch (OperationCanceledException) { /* the module was switched off: expected */ }
                catch (Exception ex) { _log.Error("Quick search: scanning failed.", ex); }
            }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
    }

    public IReadOnlyList<SearchItem> Search(string query) => _index.Search(query, _maxResults);

    public bool TryOpen(SearchItem item, out string? error)
    {
        try
        {
            launcher.Launch(new AppEntry { Name = item.Name, Path = item.Path });
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            _log.Error($"Quick search: '{item.Path}' could not be opened.", ex);
            error = ex.Message;
            return false;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _registration?.Dispose(); // give the keyboard shortcut back
        _registration = null;
        ui.Close();

        // Stop a running scan and wait briefly for it, so no thread outlives the module.
        _cts?.Cancel();
        try { await _indexing.WaitAsync(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false); }
        catch (Exception) { /* cancelled or took too long: the scan thread ends on its own */ }
        _cts?.Dispose();
        _cts = null;
        _index.Replace(Array.Empty<SearchItem>()); // free the memory
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);
}
