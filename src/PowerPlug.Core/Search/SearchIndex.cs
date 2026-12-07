namespace PowerPlug.Core.Search;

/// <summary>
/// The in-memory "phone book" of everything that can be found. It is replaced as a whole when a
/// new scan finishes, so searching never has to wait for a scan and never sees half-finished data.
/// </summary>
public sealed class SearchIndex
{
    // Apps get a small bonus so that "calc" finds the Calculator before a file called "calc-notes.txt".
    private const int AppBonus = 100;

    private volatile SearchItem[] _items = Array.Empty<SearchItem>();

    /// <summary>How many entries the index holds right now.</summary>
    public int Count => _items.Length;

    /// <summary>Swaps in a freshly scanned list of entries.</summary>
    public void Replace(IEnumerable<SearchItem> items) => _items = items.ToArray();

    /// <summary>
    /// Finds the best matches for the query, best first.
    /// A query with several words (separated by spaces) only matches entries whose name fits every word.
    /// An empty query returns nothing.
    /// </summary>
    public IReadOnlyList<SearchItem> Search(string query, int maxResults)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0 || maxResults <= 0) return Array.Empty<SearchItem>();

        var matches = new List<(SearchItem Item, int Score)>();
        foreach (var item in _items) // a snapshot: a scan that finishes meanwhile does not disturb us
        {
            var total = 0;
            var all = true;
            foreach (var word in words)
            {
                var s = FuzzyMatcher.Score(word, item.Name);
                if (s is null) { all = false; break; }
                total += s.Value;
            }
            if (!all) continue;
            if (item.Kind == SearchKind.App) total += AppBonus;
            matches.Add((item, total));
        }

        return matches
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Item.Name.Length)
            .ThenBy(m => m.Item.Name, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .Select(m => m.Item)
            .ToList();
    }
}
