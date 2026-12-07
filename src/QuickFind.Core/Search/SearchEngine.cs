using System.Diagnostics;
using System.Text.RegularExpressions;
using QuickFind.Core.Models;

namespace QuickFind.Core.Search;

/// <summary>
/// Hasil eksekusi pencarian beserta metrik performa dan pesan kesalahan pola (jika ada).
/// </summary>
public sealed record SearchResult(
    IReadOnlyList<FileEntry> Items,
    int TotalMatches,
    double ElapsedMs,
    string? ErrorMessage = null);

/// <summary>
/// Mesin pencari berkecepatan tinggi yang mendukung multi-kata, wildcard, regex, dan filter metadata.
/// </summary>
public sealed class SearchEngine
{
    private static readonly HashSet<string> DocumentExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf", ".odt", ".csv", ".epub"
    };

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico", ".tiff", ".heic", ".avif"
    };

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".mpeg"
    };

    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".aac", ".ogg", ".wma", ".m4a", ".opus"
    };

    private static readonly HashSet<string> CodeExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".sln", ".axaml", ".xaml", ".py", ".js", ".ts", ".tsx", ".jsx",
        ".html", ".htm", ".css", ".scss", ".json", ".xml", ".yaml", ".yml", ".sql",
        ".ps1", ".sh", ".bat", ".cmd", ".rs", ".go", ".java", ".c", ".cpp", ".h", ".hpp", ".php"
    };

    private static readonly HashSet<string> ArchiveExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".iso"
    };

    public SearchResult Search(
        FileEntry[] entries,
        SearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        ParsedSearchQuery parsed = SearchQueryParser.Parse(query);

        Regex? regexMatcher = null;
        List<Func<string, bool>>? termMatchers = null;
        StringComparison comparison = query.CaseSensitive
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        string termsText = parsed.SearchTermsText.Trim();
        if (!string.IsNullOrEmpty(termsText))
        {
            if (query.UseRegex)
            {
                try
                {
                    RegexOptions options = RegexOptions.Compiled |
                        (query.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
                    regexMatcher = new Regex(termsText, options, TimeSpan.FromMilliseconds(250));
                }
                catch (ArgumentException ex)
                {
                    sw.Stop();
                    return new SearchResult([], 0, sw.Elapsed.TotalMilliseconds, $"Invalid regex: {ex.Message}");
                }
            }
            else
            {
                string[] terms = termsText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                termMatchers = new List<Func<string, bool>>(terms.Length);
                foreach (string term in terms)
                {
                    if (term.Contains('*') || term.Contains('?'))
                    {
                        string pattern = "^" + Regex.Escape(term).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
                        RegexOptions options = RegexOptions.Compiled |
                            (query.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
                        var wcRegex = new Regex(pattern, options, TimeSpan.FromMilliseconds(150));
                        termMatchers.Add(target => wcRegex.IsMatch(target));
                    }
                    else
                    {
                        string captured = term;
                        termMatchers.Add(target => target.Contains(captured, comparison));
                    }
                }
            }
        }

        string driveFilter = string.IsNullOrWhiteSpace(query.DriveFilter) ||
                             query.DriveFilter.Equals("All Drives", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : query.DriveFilter;

        bool needMetadataForFilter = parsed.MinSizeBytes.HasValue ||
                                     parsed.MaxSizeBytes.HasValue ||
                                     parsed.MinDateUtc.HasValue;

        int maxResults = Math.Max(1, query.MaxResults);
        var matched = new List<FileEntry>(Math.Min(maxResults, 256));
        int totalMatches = 0;

        for (int i = 0; i < entries.Length; i++)
        {
            if ((i & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            FileEntry entry = entries[i];

            if (!string.IsNullOrEmpty(parsed.ScopeFolder))
            {
                if (!IsInScopeFolder(entry.ParentPath, parsed.ScopeFolder))
                {
                    continue;
                }
            }
            else if (!string.IsNullOrEmpty(driveFilter) &&
                     !entry.ParentPath.StartsWith(driveFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!MatchesCategory(entry, parsed.Category))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(parsed.ExtensionFilter) &&
                !string.Equals(entry.Extension, parsed.ExtensionFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (regexMatcher != null || termMatchers != null)
            {
                string target = query.MatchFullPath ? entry.FullPath : entry.Name;
                if (regexMatcher != null)
                {
                    try
                    {
                        if (!regexMatcher.IsMatch(target))
                        {
                            continue;
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        continue;
                    }
                }
                else if (termMatchers != null)
                {
                    bool allMatched = true;
                    for (int t = 0; t < termMatchers.Count; t++)
                    {
                        if (!termMatchers[t](target))
                        {
                            allMatched = false;
                            break;
                        }
                    }

                    if (!allMatched)
                    {
                        continue;
                    }
                }
            }

            if (needMetadataForFilter)
            {
                entry.EnsureMetadataLoaded();

                if (parsed.MinSizeBytes.HasValue && (entry.IsDirectory || entry.Size < parsed.MinSizeBytes.Value))
                {
                    continue;
                }

                if (parsed.MaxSizeBytes.HasValue && (entry.IsDirectory || entry.Size > parsed.MaxSizeBytes.Value))
                {
                    continue;
                }

                if (parsed.MinDateUtc.HasValue && entry.ModifiedTicks < parsed.MinDateUtc.Value.Ticks)
                {
                    continue;
                }
            }

            totalMatches++;
            if (matched.Count < maxResults)
            {
                if (!needMetadataForFilter)
                {
                    // Muat metadata secara malas hanya untuk item yang akan ditampilkan di layar
                    entry.EnsureMetadataLoaded();
                }

                matched.Add(entry);
            }
        }

        sw.Stop();
        return new SearchResult(matched, totalMatches, sw.Elapsed.TotalMilliseconds);
    }

    private static bool IsInScopeFolder(string parentPath, string normalizedScope)
    {
        if (normalizedScope.EndsWith('\\'))
        {
            return parentPath.StartsWith(normalizedScope, StringComparison.OrdinalIgnoreCase);
        }

        if (parentPath.Equals(normalizedScope, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return parentPath.Length > normalizedScope.Length &&
               parentPath.StartsWith(normalizedScope, StringComparison.OrdinalIgnoreCase) &&
               parentPath[normalizedScope.Length] == '\\';
    }

    private static bool MatchesCategory(FileEntry entry, FileCategory category)
    {
        return category switch
        {
            FileCategory.All => true,
            FileCategory.Folders => entry.IsDirectory,
            FileCategory.Files => !entry.IsDirectory,
            FileCategory.Documents => !entry.IsDirectory && DocumentExts.Contains(entry.Extension),
            FileCategory.Images => !entry.IsDirectory && ImageExts.Contains(entry.Extension),
            FileCategory.Videos => !entry.IsDirectory && VideoExts.Contains(entry.Extension),
            FileCategory.Audio => !entry.IsDirectory && AudioExts.Contains(entry.Extension),
            FileCategory.Code => !entry.IsDirectory && CodeExts.Contains(entry.Extension),
            FileCategory.Archives => !entry.IsDirectory && ArchiveExts.Contains(entry.Extension),
            _ => true
        };
    }
}
