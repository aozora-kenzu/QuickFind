using System.Collections.Concurrent;

namespace QuickFind.Core.Indexing;

/// <summary>
/// Pool string ringan dan thread-safe untuk mendeduplikasi path folder dan ekstensi di RAM.
/// </summary>
public sealed class StringInternPool
{
    private readonly ConcurrentDictionary<string, string> _pool = new(StringComparer.Ordinal);

    public string Intern(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return _pool.GetOrAdd(value, static v => v);
    }

    public int Count => _pool.Count;
}
