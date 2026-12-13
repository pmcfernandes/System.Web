namespace System.Web.UI.WebControls;

/// <summary>
/// Breadcrumb navigation from the current site map node. Mirrors
/// <c>System.Web.UI.WebControls.SiteMapPath</c>.
/// </summary>
public class SiteMapPath : WebControl
{
    /// <summary>Text rendered between the nodes.</summary>
    public string PathSeparator
    {
        get => (string)ViewState["PathSeparator"] ?? " > ";
        set => ViewState["PathSeparator"] = value;
    }

    public bool RenderCurrentNodeAsLink
    {
        get => ViewState["RenderCurrentNodeAsLink"] is bool b && b;
        set => ViewState["RenderCurrentNodeAsLink"] = value;
    }

    protected override string TagName => "span";

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag(TagName);

        // Build the ancestor chain of the current node (or match the URL).
        var node = SiteMap.CurrentNode ?? FindByRequestPath();
        if (node != null)
        {
            var chain = new List<SiteMapNode>();
            for (var current = node; current != null; current = current.ParentNode)
                chain.Add(current);
            chain.Reverse();

            for (var i = 0; i < chain.Count; i++)
            {
                if (i > 0) writer.WriteEncodedText(PathSeparator);

                var isLast = i == chain.Count - 1;
                if (!isLast || RenderCurrentNodeAsLink)
                {
                    writer.AddAttribute("href", ResolveUrl(chain[i].Url));
                    writer.RenderBeginTag("a");
                    writer.WriteEncodedText(chain[i].Title);
                    writer.RenderEndTag();
                }
                else
                {
                    writer.AddAttribute("class", "wf-current");
                    writer.RenderBeginTag("span");
                    writer.WriteEncodedText(chain[i].Title);
                    writer.RenderEndTag();
                }
            }
        }

        writer.RenderEndTag();
    }

    private SiteMapNode FindByRequestPath()
    {
        var requestPath = Page?.Request?.Path;
        if (string.IsNullOrEmpty(requestPath)) return null;

        return SearchNode(SiteMap.RootNode, requestPath);
    }

    private static SiteMapNode SearchNode(SiteMapNode node, string requestPath)
    {
        if (node == null) return null;

        if (!string.IsNullOrEmpty(node.Url) &&
            string.Equals(node.Url.TrimEnd('/').Replace("~/", "/"), requestPath.TrimEnd('/'),
                StringComparison.OrdinalIgnoreCase))
            return node;

        foreach (var child in node.ChildNodes)
        {
            var found = SearchNode(child, requestPath);
            if (found != null) return found;
        }

        return null;
    }
}
