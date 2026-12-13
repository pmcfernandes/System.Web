using System.Collections;

namespace System.Web.UI.WebControls;

/// <summary>A single view of a <see cref="MultiView"/> control.</summary>
public class View : Control, INamingContainer
{
}

/// <summary>
/// A container with several views, showing one at a time. Mirrors
/// <c>System.Web.UI.WebControls.MultiView</c> + <c>View</c>.
/// </summary>
public class MultiView : WebControl, INamingContainer
{
    /// <summary>The views, in declaration order.</summary>
    public IReadOnlyList<View> Views => ChildrenSnapshot().OfType<View>().ToList();

    public int ActiveViewIndex
    {
        get => ViewState["ActiveViewIndex"] is int i ? i : -1;
        set => ViewState["ActiveViewIndex"] = value;
    }

    public View ActiveView
    {
        get
        {
            var views = Views;
            return ActiveViewIndex >= 0 && ActiveViewIndex < views.Count ? views[ActiveViewIndex] : null;
        }
    }

    public event EventHandler ActiveViewChanged;

    /// <summary>Switches to the given view index.</summary>
    public void SetActiveView(View view)
    {
        var index = Views.ToList().IndexOf(view);
        if (index >= 0) ActiveViewIndex = index;
    }

    protected override string TagName => "div";

    /// <summary>Only the active view is rendered.</summary>
    protected internal override void RenderChildren(HtmlTextWriter writer)
    {
        ActiveView?.RenderControl(writer);
        RenderDynamicChildren(writer);
    }
}

/// <summary>Display mode of a <see cref="BulletedList"/>.</summary>
public enum BulletedListDisplayMode { Text, HyperLink, LinkButton }

/// <summary>
/// Renders a bulleted list of items. Mirrors
/// <c>System.Web.UI.WebControls.BulletedList</c>.
/// </summary>
public class BulletedList : ListControl, IPostBackEventHandler
{
    public BulletedListDisplayMode DisplayMode
    {
        get => ViewState["DisplayMode"] is BulletedListDisplayMode m ? m : BulletedListDisplayMode.Text;
        set => ViewState["DisplayMode"] = value;
    }

    /// <summary>Raised when a LinkButton item is clicked.</summary>
    public event BulletedListEventHandler Click;

    void IPostBackEventHandler.RaisePostBackEvent(string eventArgument)
    {
        if (!int.TryParse(eventArgument, out var index) || index < 0 || index >= Items.Count) return;
        Click?.Invoke(this, new BulletedListEventArgs(index, Items[index]));
    }

    protected override string TagName => "ul";

    protected internal override void Render(HtmlTextWriter writer)
    {
        AddAttributesToRender(writer);
        writer.RenderBeginTag("ul");

        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            writer.RenderBeginTag("li");

            switch (DisplayMode)
            {
                case BulletedListDisplayMode.HyperLink:
                    writer.AddAttribute("href", ResolveUrl(item.Value));
                    writer.RenderBeginTag("a");
                    writer.WriteEncodedText(item.Text);
                    writer.RenderEndTag();
                    break;

                case BulletedListDisplayMode.LinkButton:
                    writer.AddAttribute("href", "javascript:" +
                        $"__doPostBack('{UniqueID}','{i}');return false;");
                    writer.RenderBeginTag("a");
                    writer.WriteEncodedText(item.Text);
                    writer.RenderEndTag();
                    break;

                default:
                    writer.WriteEncodedText(item.Text);
                    break;
            }

            writer.RenderEndTag();
        }

        writer.RenderEndTag();
    }
}

public class BulletedListEventArgs : EventArgs
{
    public BulletedListEventArgs(int index, ListItem item)
    {
        Index = index;
        Item = item;
    }

    public int Index { get; }
    public ListItem Item { get; }
}

public delegate void BulletedListEventHandler(object source, BulletedListEventArgs e);
