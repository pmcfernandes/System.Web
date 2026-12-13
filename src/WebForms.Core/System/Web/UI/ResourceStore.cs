using System.Xml.Linq;

namespace System.Web.UI;

/// <summary>
/// Reads .resx resources for &lt;%$ Resources:... %&gt; expressions:
/// local resources from App_LocalResources/{page}.resx and global resources
/// from App_GlobalResources/{classKey}.resx.
/// </summary>
internal static class ResourceStore
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, (Dictionary<string, string> Values, DateTime Stamp)> Cache = new();

    public static object GetLocal(string physicalPagePath, string key)
    {
        if (string.IsNullOrEmpty(physicalPagePath)) return null;

        var resxPath = Path.Combine(Path.GetDirectoryName(physicalPagePath) ?? "",
            "App_LocalResources", Path.GetFileName(physicalPagePath) + ".resx");
        return Lookup(resxPath, key);
    }

    public static object GetGlobal(string siteRoot, string classKey, string key)
    {
        if (string.IsNullOrEmpty(siteRoot) || string.IsNullOrEmpty(classKey)) return null;

        var resxPath = Path.Combine(siteRoot, "App_GlobalResources", classKey + ".resx");
        return Lookup(resxPath, key);
    }

    private static object Lookup(string resxPath, string key)
    {
        if (!File.Exists(resxPath) || string.IsNullOrEmpty(key)) return null;

        var stamp = File.GetLastWriteTimeUtc(resxPath);
        lock (Sync)
        {
            if (!Cache.TryGetValue(resxPath, out var entry) || entry.Stamp != stamp)
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var document = XDocument.Load(resxPath);
                foreach (var data in document.Root?.Elements("data") ?? Enumerable.Empty<XElement>())
                {
                    var name = (string)data.Attribute("name");
                    if (name != null)
                        values[name] = data.Element("value")?.Value ?? "";
                }

                entry = (values, stamp);
                Cache[resxPath] = entry;
            }

            return entry.Values.TryGetValue(key, out var found) ? found : null;
        }
    }
}
