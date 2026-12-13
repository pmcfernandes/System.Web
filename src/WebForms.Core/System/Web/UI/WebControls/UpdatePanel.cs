namespace System.Web.UI.WebControls;

public enum UpdateMode { Always, Conditional }

/// <summary>A trigger of an UpdatePanel.</summary>
public abstract class UpdatePanelTrigger
{
    /// <summary>ID of the control that triggers the update.</summary>
    public string ControlID { get; set; }
}

/// <summary>The trigger control updates this panel through an async post-back.</summary>
public class AsyncPostBackTrigger : UpdatePanelTrigger { }

/// <summary>The trigger control always performs a full post-back.</summary>
public class PostBackTrigger : UpdatePanelTrigger { }

/// <summary>Collection of UpdatePanel triggers.</summary>
public class UpdatePanelTriggerCollection : List<UpdatePanelTrigger>
{
    public UpdatePanelTriggerCollection Add(UpdatePanelTrigger trigger)
    {
        base.Add(trigger);
        return this;
    }
}

/// <summary>
/// Partial-rendering panel (AJAX). Content lives in <see cref="ContentTemplate"/>;
/// with a <see cref="ScriptManager"/> on the page, post-backs from inside the
/// panel refresh it without a full page reload.
/// </summary>
public class UpdatePanel : WebControl, INamingContainer
{
    private bool _updated;

    public ITemplate ContentTemplate { get; set; }

    /// <summary>Explicit async/full post-back triggers.</summary>
    public UpdatePanelTriggerCollection Triggers { get; } = new();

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
        if (string.IsNullOrEmpty(eventTarget)) return false;

        // Explicit triggers win over the automatic behaviour.
        foreach (var trigger in Triggers)
        {
            var control = page.FindControl(trigger.ControlID);
            if (control == null ||
                !string.Equals(control.UniqueID, eventTarget, StringComparison.Ordinal))
                continue;

            return trigger is AsyncPostBackTrigger;
        }

        if (UpdateMode == UpdateMode.Always || _updated) return true;
        if (!ChildrenAsTriggers) return false;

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

        var fullTargets = new List<string>();
        CollectFullPostBackTargets(Page, fullTargets);

        var script = AsyncScriptLibrary +
            "\nwindow.__wfFullPostBack = [" +
            string.Join(",", fullTargets.Select(t => "'" + t.Replace("\\", "\\\\").Replace("'", "\\'") + "'")) +
            "];\n";

        Page?.ClientScript.RegisterClientScriptBlock("WebFormsAsyncScript", script);
    }

    private static void CollectFullPostBackTargets(Control root, List<string> targets)
    {
        foreach (var child in root.ChildrenSnapshot())
        {
            if (child is UpdatePanel panel)
            {
                foreach (var trigger in panel.Triggers.OfType<PostBackTrigger>())
                {
                    var control = panel.Page?.FindControl(trigger.ControlID);
                    if (control != null) targets.Add(control.UniqueID);
                }
            }

            CollectFullPostBackTargets(child, targets);
        }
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

    function __wfSetProgress(visible) {
        var nodes = document.querySelectorAll('[data-wfprogress]');
        for (var i = 0; i < nodes.length; i++) nodes[i].style.display = visible ? '' : 'none';
    }

    window.__doPostBack = function (eventTarget, eventArgument) {
        var theForm = document.forms[0];
        if (!theForm) theForm = document.forms['form1'];
        theForm.__EVENTTARGET.value = eventTarget;
        theForm.__EVENTARGUMENT.value = eventArgument;

        var full = window.__wfFullPostBack || [];
        var isFull = false;
        for (var i = 0; i < full.length; i++) if (full[i] == eventTarget) isFull = true;

        if (window.fetch && window.FormData && !isFull) {
            __wfSetProgress(true);
            var data = new FormData(theForm);
            data.append('__ASYNCPOST', 'true');
            fetch(theForm.action, { method: 'POST', body: data })
                .then(function (r) { return r.text(); })
                .then(function (text) {
                    __wfSetProgress(false);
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
/// Progress indicator shown while an async post-back is in flight (like the
/// classic <c>UpdateProgress</c> control).
/// </summary>
public class UpdateProgress : Control, INamingContainer
{
    /// <summary>Template rendered while the request runs.</summary>
    public ITemplate ProgressTemplate { get; set; }

    /// <summary>Optional UpdatePanel ID this indicator belongs to.</summary>
    public string AssociatedUpdatePanelID { get; set; }

    protected internal override void OnInit(EventArgs e)
    {
        base.OnInit(e);
        ProgressTemplate?.InstantiateIn(this);
    }

    protected internal override void Render(HtmlTextWriter writer)
    {
        writer.AddAttribute("id", ClientID);
        writer.AddAttribute("data-wfprogress", AssociatedUpdatePanelID ?? "");
        writer.AddAttribute("style", "display:none;");
        writer.RenderBeginTag("div");
        RenderContents(writer);
        writer.RenderEndTag();
    }
}

/// <summary>
/// Renders localized text without HTML encoding. Mirrors
/// <c>System.Web.UI.WebControls.Localize</c>.
/// </summary>
public class Localize : Literal
{
}
