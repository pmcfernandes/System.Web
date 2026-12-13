using System.Collections;
using System.Text;

namespace System.Web.UI.WebControls;

/// <summary>A node of a <see cref="TreeView"/>.</summary>
public class TreeNode
{
    public string Text { get; set; } = "";
    public string Value { get; set; } = "";
    public string NavigateUrl { get; set; } = "";
    public string ToolTip { get; set; } = "";
    public bool Expanded { get; set; } = true;
    public TreeNode Parent { get; internal set; }

    /// <summary>Child nodes (classic TreeNode.ChildNodes/Nodes).</summary>
    public TreeNodeCollection Nodes { get; } = new();
}

/// <summary>Collection of tree nodes.</summary>
public class TreeNodeCollection : List<TreeNode>
{
    public TreeNodeCollection Add(TreeNode node)
    {
        base.Add(node);
        return this;
    }
}

public class TreeNodeEventArgs : EventArgs
{
    public TreeNodeEventArgs(TreeNode node) => Node = node;
    public TreeNode Node { get; }
}

public delegate void TreeNodeEventHandler(object source, TreeNodeEventArgs e);

/// <summary>
/// Hierarchical tree with expand/collapse and selection. Mirrors
/// <c>System.Web.UI.WebControls.TreeView</c> (nested list rendering).
/// </summary>
public class TreeView : WebControl, INamingContainer, IDataSourceConsumer, IPostBackEventHandler
{
    private readonly List<TreeNode> _dataNodes = new();
    private DataSourceControl _dataSourceControl;

    /// <summary>Nodes declared in markup (or set from codebehind).</summary>
    public TreeNodeCollection Nodes { get; } = new();

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl (SiteMapDataSource/XmlDataSource).</summary>
    public string DataSourceID { get; set; }

    public string DataTextField { get; set; } = "Title";
    public string DataValueField { get; set; } = "Url";
    public string DataNavigateUrlField { get; set; } = "Url";

    /// <summary>Nodes expanded by default to this depth (-1 = all).</summary>
    public int ExpandDepth
    {
        get => ViewState["ExpandDepth"] is int i ? i : -1;
        set => ViewState["ExpandDepth"] = value;
    }

    public string SelectedNodePath
    {
        get => (string)ViewState["SelectedNodePath"] ?? "";
        set => ViewState["SelectedNodePath"] = value;
    }

    private Dictionary<string, bool> ExpandOverrides
    {
        get
        {
            var map = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var pair in ((string)ViewState["ExpandOverrides"] ?? "")
                         .Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=');
                if (parts.Length == 2) map[parts[0]] = parts[1] == "1";
            }
            return map;
        }
        set => ViewState["ExpandOverrides"] = string.Join(";",
            value.Select(kv => kv.Key + "=" + (kv.Value ? "1" : "0")));
    }

    public TreeNode SelectedNode => FindByPath(RootNodes, SelectedNodePath);

    public event TreeNodeEventHandler SelectedNodeChanged;
    public event TreeNodeEventHandler TreeNodeExpanded;
    public event TreeNodeEventHandler TreeNodeCollapsed;

    protected override string TagName => "div";

    private IReadOnlyList<TreeNode> RootNodes =>
        (_dataNodes.Count > 0 ? _dataNodes : Nodes.ToList());

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);

        _dataNodes.Clear();
        var source = DataSource;
        if (source == null && !string.IsNullOrEmpty(DataSourceID))
        {
            _dataSourceControl = Page?.FindControl(DataSourceID) as DataSourceControl;
            source = _dataSourceControl?.Select();
        }

        if (source is not IEnumerable rows) return;
        foreach (var row in rows)
            if (row != null) _dataNodes.Add(CreateNode(row, null));
    }

    private TreeNode CreateNode(object row, TreeNode parent)
    {
        var node = new TreeNode
        {
            Text = Convert.ToString(DataBinder.Eval(row, DataTextField ?? "Title")) ?? "",
            Value = Convert.ToString(DataBinder.Eval(row, DataValueField ?? "Url")) ?? "",
            NavigateUrl = Convert.ToString(DataBinder.Eval(row, DataNavigateUrlField ?? "Url")) ?? "",
            Parent = parent,
        };

        object children = null;
        try { children = DataBinder.GetPropertyValue(row, "ChildNodes"); }
        catch (HttpException) { /* flat rows have no children */ }

        if (children is IEnumerable childRows)
            foreach (var child in childRows)
                if (child != null) node.Nodes.Add(CreateNode(child, node));

        return node;
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag(TagName);
        RenderNodes(writer, RootNodes, "");
        writer.RenderEndTag();
    }

    private void RenderNodes(HtmlTextWriter writer, IReadOnlyList<TreeNode> nodes, string pathPrefix)
    {
        writer.RenderBeginTag("ul");

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var path = pathPrefix.Length == 0 ? i.ToString() : pathPrefix + ":" + i;
            var isSelected = string.Equals(SelectedNodePath, path, StringComparison.Ordinal);

            writer.AddAttribute("class", isSelected ? "wf-tree-selected" : "wf-tree-node");
            if (!string.IsNullOrEmpty(node.ToolTip)) writer.AddAttribute("title", node.ToolTip);
            writer.RenderBeginTag("li");

            // Expand/collapse toggle for nodes with children.
            if (node.Nodes.Count > 0)
            {
                var expanded = IsExpanded(node, path);
                writer.AddAttribute("href", "javascript:" +
                    $"__doPostBack('{UniqueID}','toggle:{path}');return false;");
                writer.AddAttribute("class", "wf-tree-toggle");
                writer.RenderBeginTag("a");
                writer.Write(expanded ? "&#9662;" : "&#9656;");
                writer.RenderEndTag();
                writer.Write(" ");
            }

            if (!string.IsNullOrEmpty(node.NavigateUrl))
            {
                writer.AddAttribute("href", ResolveUrl(node.NavigateUrl));
                writer.RenderBeginTag("a");
                writer.WriteEncodedText(node.Text);
                writer.RenderEndTag();
            }
            else
            {
                writer.AddAttribute("href", "javascript:" +
                    $"__doPostBack('{UniqueID}','select:{path}');return false;");
                writer.RenderBeginTag("a");
                writer.WriteEncodedText(node.Text);
                writer.RenderEndTag();
            }

            if (node.Nodes.Count > 0 && IsExpanded(node, path))
                RenderNodes(writer, node.Nodes, path);

            writer.RenderEndTag();
        }

        writer.RenderEndTag();
    }

    private bool IsExpanded(TreeNode node, string path)
    {
        var overrides = ExpandOverrides;
        if (overrides.TryGetValue(path, out var state)) return state;
        if (node.Expanded) return true;

        // Nodes at their default state honour ExpandDepth.
        var depth = path.Split(':').Length;
        return ExpandDepth >= 0 && depth <= ExpandDepth;
    }

    private TreeNode FindByPath(IReadOnlyList<TreeNode> nodes, string path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        var indexes = path.Split(':');
        IReadOnlyList<TreeNode> current = nodes;
        TreeNode node = null;

        foreach (var part in indexes)
        {
            if (!int.TryParse(part, out var index) || index < 0 || index >= current.Count) return null;
            node = current[index];
            current = node.Nodes;
        }

        return node;
    }

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument)
    {
        var separator = eventArgument.IndexOf(':');
        if (separator < 0) return;

        var command = eventArgument[..separator];
        var path = eventArgument[(separator + 1)..];
        var node = FindByPath(RootNodes, path);
        if (node == null) return;

        switch (command)
        {
            case "select":
                SelectedNodePath = path;
                SelectedNodeChanged?.Invoke(this, new TreeNodeEventArgs(node));
                break;

            case "toggle":
                var overrides = ExpandOverrides;
                var wasExpanded = IsExpanded(node, path);
                overrides[path] = !wasExpanded;
                ExpandOverrides = overrides;
                if (wasExpanded)
                    TreeNodeCollapsed?.Invoke(this, new TreeNodeEventArgs(node));
                else
                    TreeNodeExpanded?.Invoke(this, new TreeNodeEventArgs(node));
                break;
        }
    }
}
