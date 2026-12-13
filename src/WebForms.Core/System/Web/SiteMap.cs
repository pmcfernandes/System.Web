using System.Xml.Linq;

namespace System.Web;

/// <summary>A node of the Web.sitemap hierarchy.</summary>
public class SiteMapNode
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public SiteMapNode ParentNode { get; set; }
    public List<SiteMapNode> ChildNodes { get; } = new();
}

/// <summary>
/// Reads Web.sitemap (classic &lt;siteMap&gt; format). Mirrors
/// <c>System.Web.SiteMap</c> for the file-based provider.
/// </summary>
public static class SiteMap
{
    private static readonly object Sync = new();
    private static readonly AsyncLocal<SiteMapNode> CurrentNodeLocal = new();
    private static SiteMapNode _root;
    private static DateTime _stamp = DateTime.MinValue;
    private static string _loadedPath;

    /// <summary>The root node of the site map.</summary>
    public static SiteMapNode RootNode
    {
        get
        {
            var path = MapPath();
            return path == null ? null : Load(path);
        }
    }

    /// <summary>The node matching the current request URL.</summary>
    public static SiteMapNode CurrentNode
    {
        get => CurrentNodeLocal.Value;
        set => CurrentNodeLocal.Value = value;
    }

    private static string MapPath()
    {
        var context = HttpContext.Current;
        var path = context != null
            ? context.Server.MapPath("~/Web.sitemap")
            : Path.Combine(AppContext.BaseDirectory, "Web.sitemap");
        return File.Exists(path) ? path : null;
    }

    private static SiteMapNode Load(string path)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (Sync)
        {
            if (_root != null && _loadedPath == path && _stamp == stamp) return _root;

            var document = XDocument.Load(path);
            var rootElement = document.Root?.Element("siteMapNode");
            _root = rootElement == null ? new SiteMapNode() : ParseNode(rootElement, null);
            _loadedPath = path;
            _stamp = stamp;
            return _root;
        }
    }

    private static SiteMapNode ParseNode(XElement element, SiteMapNode parent)
    {
        var node = new SiteMapNode
        {
            Url = (string)element.Attribute("url") ?? "",
            Title = (string)element.Attribute("title") ?? "",
            Description = (string)element.Attribute("description") ?? "",
            ParentNode = parent,
        };

        foreach (var child in element.Elements("siteMapNode"))
            node.ChildNodes.Add(ParseNode(child, node));

        return node;
    }
}
