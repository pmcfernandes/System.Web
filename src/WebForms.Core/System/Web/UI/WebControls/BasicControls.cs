using System.Collections;
using System.Collections.Specialized;

namespace System.Web.UI.WebControls;

/// <summary>Event handler for command events (Button, data controls).</summary>
public delegate void CommandEventHandler(object sender, CommandEventArgs e);

/// <summary>Event data for command events.</summary>
public class CommandEventArgs : EventArgs
{
    public CommandEventArgs(string commandName, object commandArgument)
    {
        CommandName = commandName;
        CommandArgument = commandArgument;
    }

    public string CommandName { get; }
    public object CommandArgument { get; }
}

/// <summary>Displays a static text label. Mirrors <c>System.Web.UI.WebControls.Label</c>.</summary>
public class Label : WebControl
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    /// <summary>Control this label is associated with (renders a <c>for</c> attribute).</summary>
    public string AssociatedControlID
    {
        get => (string)ViewState["AssociatedControlID"] ?? "";
        set => ViewState["AssociatedControlID"] = value;
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        if (!string.IsNullOrEmpty(AssociatedControlID))
        {
            var target = Page?.FindControl(AssociatedControlID);
            writer.AddAttribute("for", target?.ClientID ?? AssociatedControlID);
        }
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        writer.WriteEncodedText(Text);
        base.RenderContents(writer);
    }
}

/// <summary>Text box modes.</summary>
public enum TextBoxMode { SingleLine, MultiLine, Password }

/// <summary>Text input control. Mirrors <c>System.Web.UI.WebControls.TextBox</c>.</summary>
public class TextBox : WebControl, IPostBackDataHandler
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    public TextBoxMode TextMode
    {
        get => ViewState["TextMode"] is TextBoxMode m ? m : TextBoxMode.SingleLine;
        set => ViewState["TextMode"] = value;
    }

    public bool ReadOnly
    {
        get => ViewState["ReadOnly"] is bool b && b;
        set => ViewState["ReadOnly"] = value;
    }

    public bool AutoPostBack
    {
        get => ViewState["AutoPostBack"] is bool b && b;
        set => ViewState["AutoPostBack"] = value;
    }

    public int MaxLength
    {
        get => ViewState["MaxLength"] is int i ? i : 0;
        set => ViewState["MaxLength"] = value;
    }

    public int Columns
    {
        get => ViewState["Columns"] is int i ? i : 0;
        set => ViewState["Columns"] = value;
    }

    public int Rows
    {
        get => ViewState["Rows"] is int i ? i : 0;
        set => ViewState["Rows"] = value;
    }

    public event EventHandler TextChanged;

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("name", UniqueID);
        if (ReadOnly) writer.AddAttribute("readonly", "readonly");
        if (MaxLength > 0) writer.AddAttribute("maxlength", MaxLength.ToString());
        if (Columns > 0) writer.AddAttribute("cols", Columns.ToString());
        if (Rows > 0) writer.AddAttribute("rows", Rows.ToString());
        if (AutoPostBack)
            writer.AddAttribute("onchange",
                $"javascript:setTimeout('__doPostBack(\\'{UniqueID}\\',\\'\\')', 0)");
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        if (TextMode == TextBoxMode.MultiLine)
        {
            AddAttributesToRender(writer);
            writer.RenderBeginTag("textarea");
            writer.WriteEncodedText(Text);
            writer.RenderEndTag();
            return;
        }

        AddAttributesToRender(writer);
        writer.AddAttribute("type", TextMode == TextBoxMode.Password ? "password" : "text");
        writer.AddAttribute("value", Text);
        writer.RenderSelfClosingTag("input");
    }

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        var value = postCollection[postDataKey];
        if (value == null) return false;
        if (string.Equals(value, Text, StringComparison.Ordinal)) return false;
        Text = value;
        return true;
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent() => TextChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Submit button. Mirrors <c>System.Web.UI.WebControls.Button</c>.</summary>
public class Button : WebControl, IPostBackEventHandler, IButtonControl
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    public bool CausesValidation
    {
        get => ViewState["CausesValidation"] is not bool b || b;
        set => ViewState["CausesValidation"] = value;
    }

    public string ValidationGroup
    {
        get => (string)ViewState["ValidationGroup"] ?? "";
        set => ViewState["ValidationGroup"] = value;
    }

    public string CommandName
    {
        get => (string)ViewState["CommandName"];
        set => ViewState["CommandName"] = value;
    }

    public object CommandArgument
    {
        get => ViewState["CommandArgument"];
        set => ViewState["CommandArgument"] = value;
    }

    public string OnClientClick
    {
        get => (string)ViewState["OnClientClick"] ?? "";
        set => ViewState["OnClientClick"] = value;
    }

    /// <summary>Posts the form to another page (cross-page post-back).</summary>
    public string PostBackUrl
    {
        get => (string)ViewState["PostBackUrl"] ?? "";
        set => ViewState["PostBackUrl"] = value;
    }

    public event EventHandler Click;
    public event CommandEventHandler Command;

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("name", UniqueID);
        writer.AddAttribute("value", Text);
        writer.AddAttribute("onclick",
            ClientScriptHelper.BuildPostBackHandler(this, OnClientClick, PostBackUrl));
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.AddAttribute("type", "submit");
        writer.RenderSelfClosingTag("input");
    }

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument)
    {
        Click?.Invoke(this, EventArgs.Empty);

        if (CommandName != null)
        {
            var args = new CommandEventArgs(CommandName, CommandArgument);
            Command?.Invoke(this, args);
            RaiseBubbleEvent(this, args);
        }
    }
}

/// <summary>Link-styled button. Mirrors <c>System.Web.UI.WebControls.LinkButton</c>.</summary>
public class LinkButton : WebControl, IPostBackEventHandler, IButtonControl
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    public bool CausesValidation
    {
        get => ViewState["CausesValidation"] is not bool b || b;
        set => ViewState["CausesValidation"] = value;
    }

    public string ValidationGroup
    {
        get => (string)ViewState["ValidationGroup"] ?? "";
        set => ViewState["ValidationGroup"] = value;
    }

    public string CommandName
    {
        get => (string)ViewState["CommandName"];
        set => ViewState["CommandName"] = value;
    }

    public object CommandArgument
    {
        get => ViewState["CommandArgument"];
        set => ViewState["CommandArgument"] = value;
    }

    /// <summary>Posts the form to another page (cross-page post-back).</summary>
    public string PostBackUrl
    {
        get => (string)ViewState["PostBackUrl"] ?? "";
        set => ViewState["PostBackUrl"] = value;
    }

    public event EventHandler Click;
    public event CommandEventHandler Command;

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("href",
            ClientScriptHelper.BuildPostBackHref(this, PostBackUrl));
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag("a");
        RenderContents(writer);
        writer.RenderEndTag();
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        writer.WriteEncodedText(Text);
        base.RenderContents(writer);
    }

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument)
    {
        Click?.Invoke(this, EventArgs.Empty);

        if (CommandName != null)
        {
            var args = new CommandEventArgs(CommandName, CommandArgument);
            Command?.Invoke(this, args);
            RaiseBubbleEvent(this, args);
        }
    }
}

/// <summary>Hyperlink. Mirrors <c>System.Web.UI.WebControls.HyperLink</c>.</summary>
public class HyperLink : WebControl
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    public string NavigateUrl
    {
        get => (string)ViewState["NavigateUrl"] ?? "";
        set => ViewState["NavigateUrl"] = value;
    }

    public string Target
    {
        get => (string)ViewState["Target"] ?? "";
        set => ViewState["Target"] = value;
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("href", ResolveUrl(NavigateUrl));
        if (!string.IsNullOrEmpty(Target)) writer.AddAttribute("target", Target);
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag("a");
        RenderContents(writer);
        writer.RenderEndTag();
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        writer.WriteEncodedText(Text);
        base.RenderContents(writer);
    }
}

/// <summary>Check box. Mirrors <c>System.Web.UI.WebControls.CheckBox</c>.</summary>
public class CheckBox : WebControl, IPostBackDataHandler
{
    public bool Checked
    {
        get => ViewState["Checked"] is bool b && b;
        set => ViewState["Checked"] = value;
    }

    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    public bool AutoPostBack
    {
        get => ViewState["AutoPostBack"] is bool b && b;
        set => ViewState["AutoPostBack"] = value;
    }

    public event EventHandler CheckedChanged;

    /// <summary>The form field name (overridden by RadioButton for groups).</summary>
    protected virtual string PostDataKey => UniqueID;

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("name", PostDataKey);
        if (Checked) writer.AddAttribute("checked", "checked");
        if (AutoPostBack)
            writer.AddAttribute("onchange",
                $"javascript:setTimeout('__doPostBack(\\'{UniqueID}\\',\\'\\')', 0)");
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.AddAttribute("value", "on");
        writer.AddAttribute("type", "checkbox");
        writer.RenderSelfClosingTag("input");

        if (!string.IsNullOrEmpty(Text))
        {
            writer.Write(" ");
            writer.WriteEncodedText(Text);
        }
    }

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        var isChecked = postCollection[PostDataKey] != null;
        if (isChecked == Checked) return false;
        Checked = isChecked;
        return true;
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent() => CheckedChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Radio button. Mirrors <c>System.Web.UI.WebControls.RadioButton</c>.</summary>
public class RadioButton : CheckBox, IPostBackDataHandler
{
    public string GroupName
    {
        get => (string)ViewState["GroupName"] ?? "";
        set => ViewState["GroupName"] = value;
    }

    protected override string PostDataKey =>
        string.IsNullOrEmpty(GroupName) ? UniqueID : GroupName;

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.AddAttribute("type", "radio");
        writer.AddAttribute("value", UniqueID);
        writer.RenderSelfClosingTag("input");

        if (!string.IsNullOrEmpty(Text))
        {
            writer.Write(" ");
            writer.WriteEncodedText(Text);
        }
    }

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        // In a group, the posted value is the UniqueID of the selected radio.
        bool isChecked;
        if (string.IsNullOrEmpty(GroupName))
            isChecked = postCollection[PostDataKey] != null;
        else
            isChecked = string.Equals(postCollection[PostDataKey], UniqueID, StringComparison.Ordinal);

        if (isChecked == Checked) return false;
        Checked = isChecked;
        return true;
    }
}

/// <summary>Hidden input. Mirrors <c>System.Web.UI.WebControls.HiddenField</c>.</summary>
public class HiddenField : WebControl, IPostBackDataHandler
{
    public string Value
    {
        get => (string)ViewState["Value"] ?? "";
        set => ViewState["Value"] = value;
    }

    public event EventHandler ValueChanged;

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("name", UniqueID);
        writer.AddAttribute("value", Value);
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.AddAttribute("type", "hidden");
        writer.RenderSelfClosingTag("input");
    }

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        var value = postCollection[postDataKey];
        if (value == null || string.Equals(value, Value, StringComparison.Ordinal)) return false;
        Value = value;
        return true;
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent() => ValueChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Panel container. Mirrors <c>System.Web.UI.WebControls.Panel</c>.</summary>
public class Panel : WebControl
{
    protected override string TagName => "div";
}

/// <summary>An empty container control. Mirrors <c>System.Web.UI.WebControls.PlaceHolder</c>.</summary>
public class PlaceHolder : Control, INamingContainer { }

/// <summary>Master page content container. Mirrors <c>System.Web.UI.WebControls.Content</c>.</summary>
public class Content : Control
{
    public string ContentPlaceHolderID { get; set; }
}

/// <summary>Master page placeholder. Mirrors <c>System.Web.UI.WebControls.ContentPlaceHolder</c>.</summary>
public class ContentPlaceHolder : Control, INamingContainer { }

/// <summary>Renders raw text. Mirrors <c>System.Web.UI.WebControls.Literal</c>.</summary>
public class Literal : Control
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;
    }

    protected internal override void Render(HtmlTextWriter writer) => writer.Write(Text);
}

/// <summary>Image. Mirrors <c>System.Web.UI.WebControls.Image</c>.</summary>
public class Image : WebControl
{
    public string ImageUrl
    {
        get => (string)ViewState["ImageUrl"] ?? "";
        set => ViewState["ImageUrl"] = value;
    }

    public string AlternateText
    {
        get => (string)ViewState["AlternateText"] ?? "";
        set => ViewState["AlternateText"] = value;
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("src", ResolveUrl(ImageUrl));
        writer.AddAttribute("alt", AlternateText);
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderSelfClosingTag("img");
    }
}

// ----------------------------------------------------------------------
// List controls
// ----------------------------------------------------------------------

/// <summary>An item in a list control. Mirrors <c>System.Web.UI.WebControls.ListItem</c>.</summary>
public class ListItem
{
    public ListItem() { }
    public ListItem(string text) => Text = text;
    public ListItem(string text, string value) { Text = text; Value = value; }
    public ListItem(string text, string value, bool selected) { Text = text; Value = value; Selected = selected; }

    public string Text { get; set; } = "";
    public string Value { get; set; } = "";
    public bool Selected { get; set; }
    public bool Enabled { get; set; } = true;

    public override string ToString() => Text;
}

/// <summary>Collection of list items.</summary>
public class ListItemCollection : IEnumerable<ListItem>
{
    private readonly List<ListItem> _items = new();

    public ListItem this[int index]
    {
        get => _items[index];
        set => _items[index] = value;
    }

    public int Count => _items.Count;

    public ListItem Add(ListItem item) { _items.Add(item); return item; }
    public ListItem Add(string text) { var item = new ListItem(text, text); _items.Add(item); return item; }
    public void AddRange(IEnumerable<ListItem> items) => _items.AddRange(items);
    public void Remove(ListItem item) => _items.Remove(item);
    public void RemoveAt(int index) => _items.RemoveAt(index);
    public void Clear() => _items.Clear();
    public bool Contains(ListItem item) => _items.Contains(item);
    public ListItem FindByText(string text) => _items.FirstOrDefault(i => string.Equals(i.Text, text, StringComparison.Ordinal));
    public ListItem FindByValue(string value) => _items.FirstOrDefault(i => string.Equals(i.Value, value, StringComparison.Ordinal));

    public IEnumerator<ListItem> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Base class for list-based controls.</summary>
public abstract class ListControl : WebControl, IPostBackDataHandler, IDataSourceConsumer
{
    private DataSourceControl _dataSourceControl;

    public ListItemCollection Items { get; } = new();

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (declarative data binding).</summary>
    public string DataSourceID { get; set; }

    public string DataTextField { get; set; }
    public string DataValueField { get; set; }

    public string SelectedValue
    {
        get => SelectedItem?.Value;
        set
        {
            foreach (var item in Items)
                item.Selected = string.Equals(item.Value, value, StringComparison.Ordinal);
        }
    }

    public ListItem SelectedItem => Items.FirstOrDefault(i => i.Selected);

    public int SelectedIndex
    {
        get
        {
            for (var i = 0; i < Items.Count; i++)
                if (Items[i].Selected) return i;
            return -1;
        }
        set
        {
            for (var i = 0; i < Items.Count; i++)
                Items[i].Selected = i == value;
        }
    }

    public bool AutoPostBack
    {
        get => ViewState["AutoPostBack"] is bool b && b;
        set => ViewState["AutoPostBack"] = value;
    }

    public event EventHandler SelectedIndexChanged;

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);
        if (DataSource == null && !string.IsNullOrEmpty(DataSourceID))
        {
            _dataSourceControl = Page?.FindControl(DataSourceID) as DataSourceControl;
            DataSource = _dataSourceControl?.Select();
        }
        if (DataSource == null) return;

        Items.Clear();
        foreach (var row in (IEnumerable)DataSource)
        {
            var text = string.IsNullOrEmpty(DataTextField)
                ? Convert.ToString(row)
                : Convert.ToString(DataBinder.Eval(row, DataTextField));
            var value = string.IsNullOrEmpty(DataValueField)
                ? text
                : Convert.ToString(DataBinder.Eval(row, DataValueField));
            Items.Add(new ListItem(text, value));
        }
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("name", UniqueID);
        if (AutoPostBack)
            writer.AddAttribute("onchange",
                $"javascript:setTimeout('__doPostBack(\\'{UniqueID}\\',\\'\\')', 0)");
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag("select");
        foreach (var item in Items)
        {
            writer.AddAttribute("value", item.Value);
            if (item.Selected) writer.AddAttribute("selected", "selected");
            if (!item.Enabled) writer.AddAttribute("disabled", "disabled");
            writer.RenderBeginTag("option");
            writer.WriteEncodedText(item.Text);
            writer.RenderEndTag();
        }
        writer.RenderEndTag();
    }

    /// <summary>Reads the posted selection. Returns true when the selection changed.</summary>
    protected virtual bool LoadSelection(string postDataKey, NameValueCollection postCollection,
        out bool selectionChanged)
    {
        selectionChanged = false;
        return false;
    }

    bool IPostBackDataHandler.LoadPostData(string postDataKey, NameValueCollection postCollection)
    {
        return LoadSelection(postDataKey, postCollection, out _);
    }

    void IPostBackDataHandler.RaisePostDataChangedEvent() =>
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Drop-down list. Mirrors <c>System.Web.UI.WebControls.DropDownList</c>.</summary>
public class DropDownList : ListControl
{
    protected override string TagName => "select";

    protected override bool LoadSelection(string postDataKey, NameValueCollection postCollection,
        out bool selectionChanged)
    {
        selectionChanged = false;
        var value = postCollection[postDataKey];
        if (value == null) return false;

        var changed = false;
        foreach (var item in Items)
        {
            var shouldSelect = string.Equals(item.Value, value, StringComparison.Ordinal);
            if (shouldSelect != item.Selected) changed = true;
            item.Selected = shouldSelect;
        }

        selectionChanged = changed;
        return changed;
    }
}

/// <summary>List box. Mirrors <c>System.Web.UI.WebControls.ListBox</c>.</summary>
public class ListBox : ListControl
{
    public int Rows
    {
        get => ViewState["Rows"] is int i ? i : 4;
        set => ViewState["Rows"] = value;
    }

    public bool SelectionMultiple
    {
        get => ViewState["SelectionMultiple"] is bool b && b;
        set => ViewState["SelectionMultiple"] = value;
    }

    protected override string TagName => "select";

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("size", Rows.ToString());
        if (SelectionMultiple) writer.AddAttribute("multiple", "multiple");
    }

    protected override bool LoadSelection(string postDataKey, NameValueCollection postCollection,
        out bool selectionChanged)
    {
        selectionChanged = false;
        var values = postCollection.GetValues(postDataKey);
        if (values == null) return false;

        var selected = new HashSet<string>(values, StringComparer.Ordinal);
        var changed = false;
        foreach (var item in Items)
        {
            var shouldSelect = selected.Contains(item.Value);
            if (shouldSelect != item.Selected) changed = true;
            item.Selected = shouldSelect;
        }

        selectionChanged = changed;
        return changed;
    }
}

/// <summary>Builds client-side post-back script for buttons and links.</summary>
internal static class ClientScriptHelper
{
    public static string BuildPostBackHandler(IButtonControl button, string onClientClick, string postBackUrl = null)
    {
        var control = (Control)button;
        var script = "";
        if (!string.IsNullOrEmpty(onClientClick)) script += onClientClick + ";";
        if (!string.IsNullOrEmpty(postBackUrl))
            script += $"document.forms[0].action='{ResolvePostBackUrl(postBackUrl)}';";
        if (button.CausesValidation)
            script += "if (typeof(Page_ClientValidate) == 'function') { if (!Page_ClientValidate(" +
                BaseValidator.ToJsStringPublic(button.ValidationGroup ?? "") + ")) return false; } ";
        script += $"__doPostBack('{control.UniqueID}','');return false;";
        return script;
    }

    public static string BuildPostBackHref(IButtonControl button, string postBackUrl = null)
    {
        var control = (Control)button;
        var script = "";
        if (!string.IsNullOrEmpty(postBackUrl))
            script += $"document.forms[0].action='{ResolvePostBackUrl(postBackUrl)}';";
        if (button.CausesValidation)
            script += "if (typeof(Page_ClientValidate) == 'function') { if (!Page_ClientValidate(" +
                BaseValidator.ToJsStringPublic(button.ValidationGroup ?? "") + ")) return false; } ";
        script += $"__doPostBack('{control.UniqueID}','');return false;";
        return "javascript:" + script;
    }

    private static string ResolvePostBackUrl(string url) =>
        url.StartsWith("~/", StringComparison.Ordinal) ? url[1..] : url;
}
