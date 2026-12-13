using System.Text.RegularExpressions;

namespace System.Web.Caching;

/// <summary>
/// Invalidates cache entries when the given files change (classic
/// <c>System.Web.Caching.CacheDependency</c>).
/// </summary>
public class CacheDependency
{
    private readonly Dictionary<string, DateTime> _stamps = new(StringComparer.OrdinalIgnoreCase);

    public CacheDependency(params string[] filePaths)
    {
        foreach (var file in filePaths ?? Array.Empty<string>())
            if (!string.IsNullOrEmpty(file))
                _stamps[file] = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
    }

    public string[] FilePaths => _stamps.Keys.ToArray();

    /// <summary>True when any dependent file changed since the dependency was created.</summary>
    public bool HasChanged =>
        _stamps.Any(entry => File.Exists(entry.Key)
            ? File.GetLastWriteTimeUtc(entry.Key) != entry.Value
            : entry.Value != DateTime.MinValue);
}
