namespace System.Web.UI;

/// <summary>
/// Base class for custom composite controls: children are created in
/// <see cref="CreateChildControls"/> the first time they are needed. Mirrors
/// <c>System.Web.UI.WebControls.CompositeControl</c>.
/// </summary>
public abstract class CompositeControl : WebControls.WebControl, INamingContainer
{
    private bool _childrenCreated;

    /// <summary>Creates the child controls (called once).</summary>
    protected abstract void CreateChildControls();

    /// <summary>Creates the child controls if they do not exist yet.</summary>
    protected void EnsureChildControls()
    {
        if (_childrenCreated) return;
        Controls.Clear();
        CreateChildControls();
        _childrenCreated = true;
    }

    /// <summary>True after <see cref="CreateChildControls"/> ran.</summary>
    protected bool ChildControlsCreated => _childrenCreated;

    protected internal override void OnInit(EventArgs e)
    {
        EnsureChildControls();
        base.OnInit(e);
    }

    public override void DataBind()
    {
        EnsureChildControls();
        base.DataBind();
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        EnsureChildControls();
        base.Render(writer);
    }
}
