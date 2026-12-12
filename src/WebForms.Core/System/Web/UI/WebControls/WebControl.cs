namespace System.Web.UI.WebControls;

/// <summary>
/// Base class for all Web server controls. Mirrors
/// <c>System.Web.UI.WebControls.WebControl</c>.
/// </summary>
public abstract class WebControl : Control
{
    public AttributeCollection Attributes { get; } = new();

    public string CssClass
    {
        get => (string)ViewState["CssClass"] ?? "";
        set => ViewState["CssClass"] = value;
    }

    public Color ForeColor
    {
        get => ViewState["ForeColor"] is Color c ? c : Color.Empty;
        set => ViewState["ForeColor"] = value;
    }

    public Color BackColor
    {
        get => ViewState["BackColor"] is Color c ? c : Color.Empty;
        set => ViewState["BackColor"] = value;
    }

    public string ToolTip
    {
        get => (string)ViewState["ToolTip"] ?? "";
        set => ViewState["ToolTip"] = value;
    }

    public string Width
    {
        get => (string)ViewState["Width"] ?? "";
        set => ViewState["Width"] = value;
    }

    public string Height
    {
        get => (string)ViewState["Height"] ?? "";
        set => ViewState["Height"] = value;
    }

    public bool Enabled
    {
        get => ViewState["Enabled"] is not bool b || b;
        set => ViewState["Enabled"] = value;
    }

    /// <summary>The HTML tag rendered by the control.</summary>
    protected virtual string TagName => "span";

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag(TagName);
        RenderContents(writer);
        writer.RenderEndTag();
    }

    protected virtual void AddAttributesToRender(HtmlTextWriter writer)
    {
        writer.AddAttribute("id", ClientID);

        if (!string.IsNullOrEmpty(CssClass)) writer.AddAttribute("class", CssClass);
        if (!string.IsNullOrEmpty(ToolTip)) writer.AddAttribute("title", ToolTip);
        if (!Enabled) writer.AddAttribute("disabled", "disabled");
        if (!string.IsNullOrEmpty(Width)) writer.AddStyleAttribute("width", Width);
        if (!string.IsNullOrEmpty(Height)) writer.AddStyleAttribute("height", Height);
        if (!ForeColor.IsEmpty) writer.AddStyleAttribute("color", ForeColor.ToHexString());
        if (!BackColor.IsEmpty) writer.AddStyleAttribute("background-color", BackColor.ToHexString());

        foreach (var attribute in Attributes)
            writer.AddAttribute(attribute.Key, attribute.Value);
    }

    protected internal override object SaveViewState()
    {
        var state = base.SaveViewState() as Dictionary<string, object>;
        if (Attributes.Count == 0) return state;

        var result = state != null
            ? new Dictionary<string, object>(state, StringComparer.Ordinal)
            : new Dictionary<string, object>(StringComparer.Ordinal);
        result["$attrs"] = Attributes.Snapshot();
        return result;
    }

    protected internal override void LoadViewState(object state)
    {
        if (state is Dictionary<string, object> items &&
            items.TryGetValue("$attrs", out var attrs) &&
            attrs is Dictionary<string, string> attributeValues)
        {
            var copy = new Dictionary<string, object>(items, StringComparer.Ordinal);
            copy.Remove("$attrs");
            Attributes.Restore(attributeValues);
            base.LoadViewState(copy);
        }
        else
        {
            base.LoadViewState(state);
        }
    }
}
