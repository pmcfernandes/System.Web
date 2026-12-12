namespace System.Web.UI;

/// <summary>
/// Base class for user controls (.ascx). Mirrors
/// <c>System.Web.UI.UserControl</c>: a reusable composite control compiled
/// from markup with codebehind, exactly like an .aspx page.
/// </summary>
public class UserControl : TemplateControl, INamingContainer
{
    /// <summary>Builds the control tree of the user control.</summary>
    public void InitializeControl()
    {
        Construct();
        if (AutoEventWireup) ControlEvents.AutoWirePageEvents(this);
    }

    protected internal override void Render(HtmlTextWriter writer) => RenderBody(writer);
}
