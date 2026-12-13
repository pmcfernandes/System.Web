using System.Collections.Specialized;

namespace System.Web.UI.HtmlControls;

/// <summary>
/// Base class for HTML server controls. Mirrors
/// <c>System.Web.UI.HtmlControls.HtmlControl</c>.
/// </summary>
public abstract class HtmlControl : Control
{
    protected HtmlControl() : this("div") { }

    protected HtmlControl(string tagName) => TagName = tagName;

    public string TagName { get; set; }

    public AttributeCollection Attributes { get; } = new();

    public string Disabled
    {
        get => Attributes["disabled"];
        set => Attributes["disabled"] = value;
    }

    /// <summary>Controls backed by form fields render a name attribute.</summary>
    protected virtual bool RequiresName => this is IPostBackDataHandler;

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
        if (RequiresName && Attributes["name"] == null)
            writer.AddAttribute("name", UniqueID);

        foreach (var attribute in Attributes)
        {
            if (string.Equals(attribute.Key, "id", StringComparison.OrdinalIgnoreCase) ||
                (string.Equals(attribute.Key, "name", StringComparison.OrdinalIgnoreCase) && RequiresName))
                continue;
            writer.AddAttribute(attribute.Key, attribute.Value);
        }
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

/// <summary>Generic HTML element server control (e.g. div, span, table).</summary>
public class HtmlGenericControl : HtmlControl
{
    public HtmlGenericControl() : base("div") { }
    public HtmlGenericControl(string tagName) : base(tagName) { }
}

/// <summary>The form element. Mirrors <c>System.Web.UI.HtmlControls.HtmlForm</c>.</summary>
public class HtmlForm : HtmlControl
{
    public HtmlForm() : base("form") { }

    /// <summary>Optional JavaScript executed on form submit.</summary>
    public string OnSubmitScript { get; set; }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        writer.AddAttribute("name", ID ?? "form1");
        writer.AddAttribute("method", "post");
        writer.AddAttribute("action", Page?.Request.Path ?? "");
        writer.AddAttribute("id", ClientID);

        var onSubmit = Page?.ClientScript.GetOnSubmitStatements();
        if (!string.IsNullOrEmpty(OnSubmitScript) || !string.IsNullOrEmpty(onSubmit))
            writer.AddAttribute("onsubmit", "javascript:" + (OnSubmitScript ?? "") + (onSubmit ?? ""));

        foreach (var attribute in Attributes)
            writer.AddAttribute(attribute.Key, attribute.Value);
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag("form");

        RenderHiddenFields(writer);
        writer.Write(Page?.ClientScript.RenderClientScriptBlocks() ?? "");

        RenderContents(writer);

        writer.Write(Page?.ClientScript.RenderStartupScripts() ?? "");
        writer.RenderEndTag();
    }

    private void RenderHiddenFields(HtmlTextWriter writer)
    {
        var page = Page;

        WriteHiddenField(writer, "__EVENTTARGET", "");
        WriteHiddenField(writer, "__EVENTARGUMENT", "");
        WriteHiddenField(writer, "__VIEWSTATE", page?.RenderedViewState ?? "");
        WriteHiddenField(writer, "__EVENTVALIDATION", page?.RenderedEventValidation ?? "");
        WriteHiddenField(writer, "__PREVIOUSPAGE", page?.Request.Path ?? "");

        writer.Write(PostBackScript);
    }

    private static void WriteHiddenField(HtmlTextWriter writer, string name, string value)
    {
        writer.AddAttribute("type", "hidden");
        writer.AddAttribute("name", name);
        writer.AddAttribute("id", name);
        writer.AddAttribute("value", value);
        writer.RenderSelfClosingTag("input");
    }

    private const string PostBackScript = @"
<script type=""text/javascript"">
//<![CDATA[
function __doPostBack(eventTarget, eventArgument) {
    var theForm = document.forms[0];
    if (!theForm) theForm = document.forms['form1'];
    theForm.__EVENTTARGET.value = eventTarget;
    theForm.__EVENTARGUMENT.value = eventArgument;
    theForm.submit();
}
//]]>
</script>
";
}

/// <summary>Base class for &lt;input&gt; server controls.</summary>
public abstract class HtmlInputControl : HtmlControl
{
    protected HtmlInputControl() : base("input") { }
    protected HtmlInputControl(string inputType) : base("input") => Attributes["type"] = inputType;

    public string Name
    {
        get => Attributes["name"];
        set => Attributes["name"] = value;
    }

    public string Value
    {
        get => Attributes["value"] ?? "";
        set => Attributes["value"] = value;
    }

    /// <summary>Posts back automatically when the value changes.</summary>
    public bool AutoPostBack
    {
        get => ViewState["AutoPostBack"] is bool b && b;
        set => ViewState["AutoPostBack"] = value;
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        if (AutoPostBack)
            writer.AddAttribute("onchange",
                $"javascript:setTimeout('__doPostBack(\\'{UniqueID}\\',\\'\\')', 0)");
        AddAttributesToRender(writer);
        writer.RenderSelfClosingTag("input");
    }
}

/// <summary>Text/password input.</summary>
public class HtmlInputText : HtmlInputControl, IPostBackDataHandler
{
    public HtmlInputText() : base("text") { }
    public HtmlInputText(string inputType) : base(inputType) { }

    public event EventHandler ServerChange;

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        var value = postCollection[postDataKey];
        if (value == null || string.Equals(value, Value, StringComparison.Ordinal)) return false;
        Value = value;
        return true;
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent() => ServerChange?.Invoke(this, EventArgs.Empty);
}

/// <summary>Password input.</summary>
public class HtmlInputPassword : HtmlInputText
{
    public HtmlInputPassword() : base("password") { }
}

/// <summary>Hidden input.</summary>
public class HtmlInputHidden : HtmlInputControl, IPostBackDataHandler
{
    public HtmlInputHidden() : base("hidden") { }

    public event EventHandler ServerChange;

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        var value = postCollection[postDataKey];
        if (value == null || string.Equals(value, Value, StringComparison.Ordinal)) return false;
        Value = value;
        return true;
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent() => ServerChange?.Invoke(this, EventArgs.Empty);
}

/// <summary>Submit input (also covers &lt;input type="button"&gt;).</summary>
public class HtmlInputSubmit : HtmlInputControl, IPostBackEventHandler
{
    public HtmlInputSubmit() : base("submit") { }

    public event EventHandler ServerClick;

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument) =>
        ServerClick?.Invoke(this, EventArgs.Empty);
}

/// <summary>Button input.</summary>
public class HtmlInputButton : HtmlInputControl, IPostBackEventHandler
{
    public HtmlInputButton() : base("button") { }

    public event EventHandler ServerClick;

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument) =>
        ServerClick?.Invoke(this, EventArgs.Empty);
}

/// <summary>Reset input.</summary>
public class HtmlInputReset : HtmlInputControl
{
    public HtmlInputReset() : base("reset") { }
}

/// <summary>Check box input.</summary>
public class HtmlInputCheckBox : HtmlInputControl, IPostBackDataHandler
{
    public HtmlInputCheckBox() : base("checkbox") { }

    public bool Checked
    {
        get => Attributes["checked"] != null;
        set => Attributes["checked"] = value ? "checked" : null;
    }

    public event EventHandler ServerChange;
    public event EventHandler ServerClick;

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        var isChecked = postCollection[postDataKey] != null;
        if (isChecked == Checked) return false;
        Checked = isChecked;
        return true;
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent()
    {
        ServerChange?.Invoke(this, EventArgs.Empty);
        ServerClick?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Anchor element.</summary>
public class HtmlAnchor : HtmlControl, IPostBackEventHandler
{
    public HtmlAnchor() : base("a") { }

    public string HRef
    {
        get => Attributes["href"] ?? "";
        set => Attributes["href"] = value;
    }

    public string Target
    {
        get => Attributes["target"] ?? "";
        set => Attributes["target"] = value;
    }

    public string Title
    {
        get => Attributes["title"] ?? "";
        set => Attributes["title"] = value;
    }

    public event EventHandler ServerClick;

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        if (ServerClick != null && Attributes["href"] == null)
            Attributes["href"] = "javascript:" + ClientScriptHelperPostBack();

        base.AddAttributesToRender(writer);
    }

    private string ClientScriptHelperPostBack() =>
        $"__doPostBack('{UniqueID}','');return false;";

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument) =>
        ServerClick?.Invoke(this, EventArgs.Empty);
}

/// <summary>Image element.</summary>
public class HtmlImage : HtmlControl
{
    public HtmlImage() : base("img") { }

    public string Src
    {
        get => Attributes["src"] ?? "";
        set => Attributes["src"] = value;
    }

    public string Alt
    {
        get => Attributes["alt"] ?? "";
        set => Attributes["alt"] = value;
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderSelfClosingTag("img");
    }
}

/// <summary>Title element; renders <see cref="Page.Title"/> when no text is set.</summary>
public class HtmlTitle : HtmlControl
{
    public HtmlTitle() : base("title") { }

    public string Text { get; set; }

    protected internal override void Render(HtmlTextWriter writer)
    {
        writer.RenderBeginTag("title");
        var text = !string.IsNullOrEmpty(Text) ? Text : Page?.Title ?? "";
        writer.WriteEncodedText(text);
        writer.RenderEndTag();
    }
}
