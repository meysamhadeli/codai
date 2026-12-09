namespace Codai.Core;

/// <summary>Case-insensitive search matching shared by interactive filters.</summary>
public static class SearchText
{
    /// <summary>
    /// Splits <paramref name="query"/> on whitespace and requires every term to appear in at least one field.
    /// An empty or whitespace-only query matches everything.
    /// </summary>
    public static bool Matches(string query, params string[] fields)
    {
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return terms.All(term => fields.Any(field => field.Contains(term, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Keeps items whose primary fields match. Secondary fields are only searched when no primary field matches.
    /// </summary>
    public static T[] Filter<T>(string query, IEnumerable<T> items, Func<T, string[]> primary, Func<T, string[]> secondary)
    {
        var all = items.ToArray();
        var direct = all.Where(item => Matches(query, primary(item))).ToArray();
        return direct.Length > 0 ? direct : all.Where(item => Matches(query, [.. primary(item), .. secondary(item)])).ToArray();
    }
}
