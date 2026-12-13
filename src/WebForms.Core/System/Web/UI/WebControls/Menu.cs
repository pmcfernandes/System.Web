using System.Collections;

namespace System.Web.UI.WebControls;

/// <summary>
/// Hierarchical menu bound to a data source (typically a
/// <see cref="SiteMapDataSource"/>). Mirrors <c>System.Web.UI.WebControls.Menu</c>
/// rendering nested &lt;ul&gt; lists.
/// </summary>
public class Menu : WebControl, INamingContainer, IDataSourceConsumer
{
    private sealed class MenuEntry
    {
        public string Text = "";
        public string Url = "";
        public List<MenuEntry> Children { get; } = new();
    }

    private readonly List<MenuEntry> _entries = new();
    private DataSourceControl _dataSourceControl;

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (usually a SiteMapDataSource).</summary>
    public string DataSourceID { get; set; }

    public string DataTextField { get; set; } = "Title";
    public string DataNavigateUrlField { get; set; } = "Url";

    public int StaticDisplayLevels
    {
        get => ViewState["StaticDisplayLevels"] is int i ? i : int.MaxValue;
        set => ViewState["StaticDisplayLevels"] = value;
    }

    protected override string TagName => "div";

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);

        _entries.Clear();
        _currentUrls.Clear();
        var source = DataSource;
        if (source == null && !string.IsNullOrEmpty(DataSourceID))
        {
            _dataSourceControl = Page?.FindControl(DataSourceID) as DataSourceControl;
            source = _dataSourceControl?.Select();
        }

        if (source is not IEnumerable rows) return;
        foreach (var row in rows)
            if (row != null) _entries.Add(CreateEntry(row, 1));
    }

    private MenuEntry CreateEntry(object row, int level)
    {
        var entry = new MenuEntry
        {
            Text = Convert.ToString(DataBinder.Eval(row, DataTextField ?? "Title")) ?? "",
            Url = Convert.ToString(DataBinder.Eval(row, DataNavigateUrlField ?? "Url")) ?? "",
        };

        if (level < StaticDisplayLevels)
        {
            object children = null;
            try { children = DataBinder.GetPropertyValue(row, "ChildNodes"); }
            catch (HttpException) { /* flat rows have no children */ }

            if (children is IEnumerable childRows)
                foreach (var child in childRows)
                    if (child != null) entry.Children.Add(CreateEntry(child, level + 1));
        }

        return entry;
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag(TagName);

        if (_entries.Count > 0)
        {
            var requestPath = Page?.Request?.Path;
            if (!string.IsNullOrEmpty(requestPath)) MarkCurrentNode(_entries, requestPath);
            RenderEntries(writer, _entries, 1);
        }

        writer.RenderEndTag();
    }

    private void MarkCurrentNode(List<MenuEntry> entries, string requestPath)
    {
        foreach (var entry in entries)
        {
            if (!string.IsNullOrEmpty(entry.Url) &&
                string.Equals(ResolveUrl(entry.Url).TrimEnd('/'), requestPath.TrimEnd('/'),
                    StringComparison.OrdinalIgnoreCase))
            {
                SiteMap.CurrentNode ??= new SiteMapNode { Url = entry.Url, Title = entry.Text };
                _currentUrls.Add(entry.Url);
            }
            MarkCurrentNode(entry.Children, requestPath);
        }
    }

    private readonly List<string> _currentUrls = new();

    private void RenderEntries(HtmlTextWriter writer, List<MenuEntry> entries, int level)
    {
        writer.AddAttribute("class", "wf-menu wf-menu-level" + level);
        writer.RenderBeginTag("ul");

        foreach (var entry in entries)
        {
            var isCurrent = _currentUrls.Contains(entry.Url);
            writer.AddAttribute("class", isCurrent ? "wf-menu-current" : "wf-menu-item");
            writer.RenderBeginTag("li");

            if (!string.IsNullOrEmpty(entry.Url))
            {
                writer.AddAttribute("href", ResolveUrl(entry.Url));
                writer.RenderBeginTag("a");
                writer.WriteEncodedText(entry.Text);
                writer.RenderEndTag();
            }
            else
            {
                writer.WriteEncodedText(entry.Text);
            }

            if (entry.Children.Count > 0)
                RenderEntries(writer, entry.Children, level + 1);

            writer.RenderEndTag();
        }

        writer.RenderEndTag();
    }
}

/// <summary>Exposes the Web.sitemap hierarchy as a data source. Mirrors <c>SiteMapDataSource</c>.</summary>
public class SiteMapDataSource : DataSourceControl
{
    /// <summary>When true the root node itself is the first item.</summary>
    public bool ShowStartingNode { get; set; }

    protected override IEnumerable ExecuteSelect()
    {
        var root = SiteMap.RootNode;
        if (root == null) return new List<SiteMapNode>();

        return ShowStartingNode
            ? new List<SiteMapNode> { root }
            : root.ChildNodes;
    }
}
