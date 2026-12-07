namespace PowerPlug.Core.Search;

/// <summary>
/// "Fuzzy" matching: decides whether a typed query fits a name and how well.
/// The query "pwr" matches "PowerPoint" because p, w, r appear in that order, and
/// a better fit (whole words, start of the name, letters right next to each other) scores higher.
/// Upper and lower case are treated the same.
/// </summary>
public static class FuzzyMatcher
{
    // Scattered letters may be spread over at most this many characters per typed letter (see Score).
    private const int MaxSpreadFactor = 4;

    /// <summary>
    /// Returns a score (higher = better fit), or null if the query does not match the text at all.
    /// An empty query matches everything with score 0.
    /// </summary>
    public static int? Score(string query, string text)
    {
        if (query.Length == 0) return 0;
        if (query.Length > text.Length) return null;

        // 1) The query appears as one piece of text: always better than scattered letters.
        var at = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            var score = 1000 - at - (text.Length - query.Length) / 4; // earlier and tighter is better
            if (at == 0) score += 500;                                // starts with the query
            else if (IsWordStart(text, at)) score += 250;             // starts a word inside the name
            return score;
        }

        // 2) Scattered letters, in order. Walk through the text and take the next needed letter.
        var qi = 0;
        var points = 0;
        var previousMatch = -2;
        var firstMatch = -1;
        var wordStarts = 0;
        for (var ti = 0; ti < text.Length && qi < query.Length; ti++)
        {
            if (char.ToUpperInvariant(text[ti]) != char.ToUpperInvariant(query[qi])) continue;

            points += 10;                                  // a matched letter
            if (ti == previousMatch + 1) points += 15;     // directly after the previous matched letter
            if (IsWordStart(text, ti)) { points += 20; wordStarts++; } // first letter of a word
            if (ti == 0) points += 25;                     // first letter of the whole name
            if (firstMatch < 0) firstMatch = ti;
            previousMatch = ti;
            qi++;
        }
        if (qi < query.Length) return null;                // some letters were never found

        // Letters that are spread far apart are coincidence, not a match ("note" is also hidden in
        // "Windows Defender Firewall with Advanced Security"). Allow a wide spread only for initials
        // (every letter starts a word, like "wdf" for "Windows Defender Firewall").
        var span = previousMatch - firstMatch + 1;
        if (span > query.Length * MaxSpreadFactor && wordStarts < query.Length) return null;

        return points - text.Length / 4;                   // shorter names win ties
    }

    // A word starts at the beginning, after a separator (space, dot, dash, ...), or at a lower-to-upper change (camelCase).
    private static bool IsWordStart(string text, int index)
    {
        if (index == 0) return true;
        var previous = text[index - 1];
        if (!char.IsLetterOrDigit(previous)) return true;
        return char.IsLower(previous) && char.IsUpper(text[index]);
    }
}
