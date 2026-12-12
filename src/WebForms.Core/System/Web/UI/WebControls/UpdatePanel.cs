namespace System.Web.UI.WebControls;

public enum UpdateMode { Always, Conditional }

/// <summary>
/// Partial-rendering panel (AJAX). Content lives in <see cref="ContentTemplate"/>;
/// with a <see cref="ScriptManager"/> on the page, post-backs from inside the
/// panel refresh it without a full page reload.
/// </summary>
public class UpdatePanel : WebControl, INamingContainer
{
    private bool _updated;

    public ITemplate ContentTemplate { get; set; }

    public UpdateMode UpdateMode
    {
        get => ViewState["UpdateMode"] is UpdateMode m ? m : UpdateMode.Always;
        set => ViewState["UpdateMode"] = value;
    }

    public bool ChildrenAsTriggers
    {
        get => ViewState["ChildrenAsTriggers"] is not bool b || b;
        set => ViewState["ChildrenAsTriggers"] = value;
    }

    /// <summary>Forces the panel to re-render on the current async post-back.</summary>
    public void Update() => _updated = true;

    protected override string TagName => "div";

    protected internal override void OnInit(EventArgs e)
    {
        base.OnInit(e);
        ContentTemplate?.InstantiateIn(this);
    }

    /// <summary>Whether the panel must be re-rendered for this async post-back.</summary>
    internal bool RequiresUpdate(Control page, string eventTarget)
    {
        if (UpdateMode == UpdateMode.Always || _updated) return true;
        if (!ChildrenAsTriggers) return false;
        if (string.IsNullOrEmpty(eventTarget)) return false;

        var target = FindByUniqueID(page, eventTarget);
        return target != null && IsAncestorOf(target);
    }

    private bool IsAncestorOf(Control control)
    {
        for (var current = control.Parent; current != null; current = current.Parent)
            if (current == this) return true;
        return false;
    }

    private static Control FindByUniqueID(Control root, string uniqueId)
    {
        foreach (var child in root.ChildrenSnapshot())
        {
            if (string.Equals(child.UniqueID, uniqueId, StringComparison.Ordinal)) return child;
            var found = FindByUniqueID(child, uniqueId);
            if (found != null) return found;
        }
        return null;
    }
}

/// <summary>
/// Enables partial-page rendering: registers the client script that turns
/// post-backs inside <see cref="UpdatePanel"/> controls into async ones
/// (mirrors <c>System.Web.UI.ScriptManager</c>).
/// </summary>
public class ScriptManager : Control
{
    protected internal override void OnPreRender(EventArgs e)
    {
        base.OnPreRender(e);
        Page?.ClientScript.RegisterClientScriptBlock("WebFormsAsyncScript", AsyncScriptLibrary);
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        // The ScriptManager renders only its client script block.
        RenderDynamicChildren(writer);
    }

    internal const string AsyncScriptLibrary = @"
(function () {
    if (window.__wfAsyncInstalled) return;
    window.__wfAsyncInstalled = true;

    window.__doPostBack = function (eventTarget, eventArgument) {
        var theForm = document.forms[0];
        if (!theForm) theForm = document.forms['form1'];
        theForm.__EVENTTARGET.value = eventTarget;
        theForm.__EVENTARGUMENT.value = eventArgument;

        if (window.fetch && window.FormData) {
            var data = new FormData(theForm);
            data.append('__ASYNCPOST', 'true');
            fetch(theForm.action, { method: 'POST', body: data })
                .then(function (r) { return r.text(); })
                .then(function (text) {
                    var payload = JSON.parse(text);
                    for (var id in payload.panels) {
                        var el = document.getElementById(id);
                        if (el) el.outerHTML = payload.panels[id];
                    }
                    if (payload.viewState != null) theForm.__VIEWSTATE.value = payload.viewState;
                    if (payload.eventValidation != null) theForm.__EVENTVALIDATION.value = payload.eventValidation;
                    var scripts = payload.scripts || [];
                    for (var i = 0; i < scripts.length; i++) {
                        try { eval(scripts[i]); } catch (e) { }
                    }
                });
        } else {
            theForm.submit();
        }
    };
})();
";
}

/// <summary>
/// Renders localized text without HTML encoding. Mirrors
/// <c>System.Web.UI.WebControls.Localize</c>.
/// </summary>
public class Localize : Literal
{
}
