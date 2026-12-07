namespace QuickFind.Core.Search;

/// <summary>
/// Kategori cepat untuk memfilter tipe berkas.
/// </summary>
public enum FileCategory
{
    All,
    Folders,
    Files,
    Documents,
    Images,
    Videos,
    Audio,
    Code,
    Archives
}

/// <summary>
/// Opsi filter ukuran file.
/// </summary>
public enum SizeFilterOption
{
    Any,
    Under1MB,
    From1To10MB,
    From10To100MB,
    Over100MB
}

/// <summary>
/// Opsi filter tanggal modifikasi.
/// </summary>
public enum DateFilterOption
{
    Any,
    Today,
    Last7Days,
    Last30Days,
    ThisYear
}

/// <summary>
/// Parameter pencarian lengkap yang dikirim dari UI ke SearchEngine.
/// </summary>
public sealed class SearchQuery
{
    public string RawText { get; init; } = string.Empty;
    public bool UseRegex { get; init; }
    public bool CaseSensitive { get; init; }
    public bool MatchFullPath { get; init; }
    public FileCategory Category { get; init; } = FileCategory.All;
    public string ExtensionFilter { get; init; } = string.Empty;
    public SizeFilterOption SizeFilter { get; init; } = SizeFilterOption.Any;
    public DateFilterOption DateFilter { get; init; } = DateFilterOption.Any;
    public string DriveFilter { get; init; } = string.Empty;
    public string ScopeFolder { get; init; } = string.Empty;
    public int MaxResults { get; init; } = 2000;
}

/// <summary>
/// Hasil parsing operator inline (seperti ext:pdf, type:folder, size:>10mb, dm:7d, in:folder) dari teks pencarian.
/// </summary>
public sealed record ParsedSearchQuery(
    string SearchTermsText,
    FileCategory Category,
    string ExtensionFilter,
    long? MinSizeBytes,
    long? MaxSizeBytes,
    DateTime? MinDateUtc,
    string ScopeFolder);

/// <summary>
/// Parser untuk mengekstrak operator inline dari teks query tanpa merusak kata kunci utama.
/// </summary>
public static class SearchQueryParser
{
    public static ParsedSearchQuery Parse(SearchQuery query)
    {
        FileCategory category = query.Category;
        string extFilter = NormalizeExtension(query.ExtensionFilter);
        string scopeFolder = NormalizeScopeFolder(query.ScopeFolder);
        long? minSize = null;
        long? maxSize = null;
        DateTime? minDateUtc = null;

        // Terapkan filter dropdown ukuran terlebih dahulu
        switch (query.SizeFilter)
        {
            case SizeFilterOption.Under1MB:
                maxSize = 1024L * 1024L;
                break;
            case SizeFilterOption.From1To10MB:
                minSize = 1024L * 1024L;
                maxSize = 10L * 1024L * 1024L;
                break;
            case SizeFilterOption.From10To100MB:
                minSize = 10L * 1024L * 1024L;
                maxSize = 100L * 1024L * 1024L;
                break;
            case SizeFilterOption.Over100MB:
                minSize = 100L * 1024L * 1024L;
                break;
        }

        // Terapkan filter dropdown tanggal modifikasi
        DateTime nowUtc = DateTime.UtcNow;
        minDateUtc = query.DateFilter switch
        {
            DateFilterOption.Today => DateTime.Today.ToUniversalTime(),
            DateFilterOption.Last7Days => nowUtc.AddDays(-7),
            DateFilterOption.Last30Days => nowUtc.AddDays(-30),
            DateFilterOption.ThisYear => new DateTime(nowUtc.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            _ => null
        };

        if (query.UseRegex || string.IsNullOrWhiteSpace(query.RawText))
        {
            return new ParsedSearchQuery(query.RawText ?? string.Empty, category, extFilter, minSize, maxSize, minDateUtc, scopeFolder);
        }

        List<string> tokens = TokenizePreservingQuotes(query.RawText);
        var remainingTokens = new List<string>(tokens.Count);

        foreach (string token in tokens)
        {
            if (token.StartsWith("ext:", StringComparison.OrdinalIgnoreCase))
            {
                string val = token[4..].Trim();
                if (!string.IsNullOrEmpty(val))
                {
                    extFilter = NormalizeExtension(val);
                    continue;
                }
            }
            else if (token.StartsWith("in:", StringComparison.OrdinalIgnoreCase))
            {
                string val = NormalizeScopeFolder(token[3..]);
                if (!string.IsNullOrEmpty(val))
                {
                    scopeFolder = val;
                    continue;
                }
            }
            else if (token.StartsWith("dir:", StringComparison.OrdinalIgnoreCase))
            {
                string val = NormalizeScopeFolder(token[4..]);
                if (!string.IsNullOrEmpty(val))
                {
                    scopeFolder = val;
                    continue;
                }
            }
            else if (token.StartsWith("type:", StringComparison.OrdinalIgnoreCase))
            {
                string val = token[5..].Trim().ToLowerInvariant();
                if (TryParseCategory(val, out FileCategory parsedCat))
                {
                    category = parsedCat;
                    continue;
                }
            }
            else if (token.StartsWith("size:", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseSizeOperator(token[5..].Trim(), out long? opMin, out long? opMax))
                {
                    minSize = opMin ?? minSize;
                    maxSize = opMax ?? maxSize;
                    continue;
                }
            }
            else if (token.StartsWith("dm:", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseDateOperator(token[3..].Trim(), nowUtc, out DateTime parsedDate))
                {
                    minDateUtc = parsedDate;
                    continue;
                }
            }

            remainingTokens.Add(token);
        }

        return new ParsedSearchQuery(
            string.Join(' ', remainingTokens),
            category,
            extFilter,
            minSize,
            maxSize,
            minDateUtc,
            scopeFolder);
    }

    public static string NormalizeScopeFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string clean = path.Trim().Trim('"').Replace('/', '\\').Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return string.Empty;
        }

        // Pertahankan backslash akhir jika hanya berupa root drive seperti C:\
        if (clean.Length == 2 && clean[1] == ':')
        {
            return clean + "\\";
        }

        if (clean.Length == 3 && clean[1] == ':' && clean[2] == '\\')
        {
            return clean;
        }

        return clean.TrimEnd('\\');
    }

    private static List<string> TokenizePreservingQuotes(string raw)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;

        foreach (char c in raw)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                current.Append(c);
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    public static string NormalizeExtension(string ext)
    {
        if (string.IsNullOrWhiteSpace(ext))
        {
            return string.Empty;
        }

        string trimmed = ext.Trim().ToLowerInvariant();
        if (trimmed.StartsWith("*."))
        {
            trimmed = trimmed[1..];
        }

        return trimmed.StartsWith('.') ? trimmed : "." + trimmed;
    }

    private static bool TryParseCategory(string value, out FileCategory category)
    {
        category = value switch
        {
            "folder" or "folders" or "dir" => FileCategory.Folders,
            "file" or "files" => FileCategory.Files,
            "doc" or "docs" or "document" or "documents" => FileCategory.Documents,
            "img" or "image" or "images" => FileCategory.Images,
            "vid" or "video" or "videos" => FileCategory.Videos,
            "audio" or "music" => FileCategory.Audio,
            "code" or "src" => FileCategory.Code,
            "zip" or "archive" or "archives" => FileCategory.Archives,
            _ => FileCategory.All
        };

        return category != FileCategory.All || value == "all";
    }

    private static bool TryParseSizeOperator(string expr, out long? minBytes, out long? maxBytes)
    {
        minBytes = null;
        maxBytes = null;
        if (string.IsNullOrWhiteSpace(expr))
        {
            return false;
        }

        bool isGreater = expr.StartsWith('>');
        bool isLess = expr.StartsWith('<');
        string raw = (isGreater || isLess) ? expr[1..].Trim() : expr.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        long multiplier = 1;
        string numPart = raw;

        if (raw.EndsWith("gb", StringComparison.OrdinalIgnoreCase))
        {
            multiplier = 1024L * 1024L * 1024L;
            numPart = raw[..^2];
        }
        else if (raw.EndsWith("mb", StringComparison.OrdinalIgnoreCase))
        {
            multiplier = 1024L * 1024L;
            numPart = raw[..^2];
        }
        else if (raw.EndsWith("kb", StringComparison.OrdinalIgnoreCase))
        {
            multiplier = 1024L;
            numPart = raw[..^2];
        }
        else if (raw.EndsWith('b') || raw.EndsWith('B'))
        {
            numPart = raw[..^1];
        }

        if (!double.TryParse(numPart, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value))
        {
            return false;
        }

        long bytes = (long)(value * multiplier);
        if (isLess)
        {
            maxBytes = bytes;
        }
        else
        {
            minBytes = bytes;
        }

        return true;
    }

    private static bool TryParseDateOperator(string expr, DateTime nowUtc, out DateTime minDateUtc)
    {
        minDateUtc = DateTime.MinValue;
        string lower = expr.ToLowerInvariant();
        switch (lower)
        {
            case "today":
                minDateUtc = DateTime.Today.ToUniversalTime();
                return true;
            case "7d" or "week":
                minDateUtc = nowUtc.AddDays(-7);
                return true;
            case "30d" or "month":
                minDateUtc = nowUtc.AddDays(-30);
                return true;
            case "year" or "365d":
                minDateUtc = new DateTime(nowUtc.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                return true;
            default:
                return false;
        }
    }
}
