using System.Collections.Specialized;
using System.Text;
using System.Text.Json.Nodes;
using System.Web.UI.WebControls;

namespace System.Web.UI;

/// <summary>
/// Base class for pages and master pages. Provides <c>Eval</c>/<c>Bind</c>
/// data-binding helpers, like <c>System.Web.UI.TemplateControl</c>.
/// </summary>
public abstract class TemplateControl : Control
{
    /// <summary>Gets or sets the data item used by <see cref="Eval"/> at the template level.</summary>
    protected object DataItem { get; set; }

    /// <summary>When true (default), the conventional Page_* handlers are wired automatically.</summary>
    public bool AutoEventWireup { get; set; } = true;

    // ------------------------------------------------------------------
    // Request intrinsics (available on pages and master pages)
    // ------------------------------------------------------------------

    public virtual HttpContext Context => Page?.Context;
    public virtual HttpRequest Request => Page?.Request;
    public virtual HttpResponse Response => Page?.Response;
    public virtual HttpServerUtility Server => Page?.Server;
    public virtual HttpSessionState Session => Page?.Session;
    public virtual HttpApplicationState Application => Page?.Application;
    public virtual System.Web.UI.Cache Cache => System.Web.UI.Cache.Instance;
    public virtual ClientScriptManager ClientScript => Page?.ClientScript;
    public virtual bool IsPostBack => Page?.IsPostBack ?? false;
    public virtual bool IsValid
    {
        get => Page?.IsValid ?? true;
        internal set { if (Page != null) Page.IsValid = value; }
    }

    protected object Eval(string expression) => DataBinder.Eval(DataItem, expression);

    protected object Eval(string expression, string format) =>
        DataBinder.Eval(DataItem, expression, format);

    protected object Bind(string expression) => DataBinder.Eval(DataItem, expression);

    /// <summary>Builds the control tree (implemented by generated page code).</summary>
    protected internal virtual void Construct() { }

    /// <summary>Renders the markup body (implemented by generated page code).</summary>
    protected virtual void RenderBody(HtmlTextWriter writer) => RenderContents(writer);
}

/// <summary>Master page base class. Mirrors <c>System.Web.UI.MasterPage</c>.</summary>
public class MasterPage : TemplateControl
{
    public string MasterPageFile { get; set; }

    protected internal override void Render(HtmlTextWriter writer) => RenderBody(writer);
}

/// <summary>
/// ASP.NET page base class. Mirrors <c>System.Web.UI.Page</c>: view state,
/// post-back data, page lifecycle and master pages.
/// </summary>
public class Page : TemplateControl
{
    private readonly Dictionary<string, ITemplate> _contentTemplates =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ClientScriptManager _clientScript = new();
    private HttpContext _context;
    private bool _isPostBack;

    // ------------------------------------------------------------------
    // Directive-driven properties (set by generated code)
    // ------------------------------------------------------------------

    public string MasterPageFile { get; set; }
    public string Title { get; set; } = "";
    public string ErrorPage { get; set; }
    public bool EnableEventValidation { get; set; }

    // ------------------------------------------------------------------
    // Intrinsics
    // ------------------------------------------------------------------

    public override HttpContext Context => _context;
    public override HttpRequest Request => _context.Request;
    public override HttpResponse Response => _context.Response;
    public override HttpServerUtility Server => _context.Server;
    public override HttpSessionState Session => _context.Session;
    public override HttpApplicationState Application => _context.Application;
    public override ClientScriptManager ClientScript => _clientScript;
    public override bool IsPostBack => _isPostBack;
    public override bool IsValid { get; internal set; } = true;
    public MasterPage Master { get; internal set; }
    internal Type MasterType { get; set; }

    /// <summary>The rendered __VIEWSTATE value for this request.</summary>
    public string RenderedViewState { get; private set; } = "";

    /// <summary>Gets the <c>form runat="server"</c> control on the page.</summary>
    public HtmlControls.HtmlForm Form => FindControlOfType<HtmlControls.HtmlForm>();

    private T FindControlOfType<T>() where T : Control
    {
        var stack = new Stack<Control>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is T match) return match;
            foreach (var child in current.ChildrenSnapshot()) stack.Push(child);
        }
        return null;
    }

    public event EventHandler InitComplete;
    public event EventHandler LoadComplete;
    public event EventHandler PreRenderComplete;
    public event EventHandler Error;

    protected internal virtual void OnInitComplete(EventArgs e) => InitComplete?.Invoke(this, e);
    protected internal virtual void OnLoadComplete(EventArgs e) => LoadComplete?.Invoke(this, e);
    protected internal virtual void OnPreRenderComplete(EventArgs e) => PreRenderComplete?.Invoke(this, e);
    protected virtual void OnError(EventArgs e) => Error?.Invoke(this, e);

    /// <summary>Registers a compiled &lt;asp:Content&gt; template for a master page placeholder.</summary>
    public void RegisterContentTemplate(string contentPlaceHolderId, ITemplate template) =>
        _contentTemplates[contentPlaceHolderId] = template;

    // ------------------------------------------------------------------
    // Request processing
    // ------------------------------------------------------------------

    internal void ProcessRequest(HttpContext context)
    {
        _context = context;
        HttpContext.Current = context;

        var form = context.Request.Form;
        _isPostBack = context.Request.IsPost && form["__VIEWSTATE"] != null;

        try
        {
            ConstructFramework();

            if (AutoEventWireup) ControlEvents.AutoWirePageEvents(this);

            RaiseLifecycle(control => control.OnInit(EventArgs.Empty));
            OnInitComplete(EventArgs.Empty);

            if (IsPostBack) RestoreState(form["__VIEWSTATE"]);

            var changedHandlers = new List<IPostBackDataHandler>();
            if (IsPostBack) LoadPostDataRecursive(this, form, changedHandlers);

            RaiseLifecycle(control => control.OnLoad(EventArgs.Empty));
            OnLoadComplete(EventArgs.Empty);

            if (IsPostBack)
            {
                foreach (var handler in changedHandlers) handler.RaisePostDataChangedEvent();

                if (HasValidators()) Validate();

                RaisePostBackEvent(form["__EVENTTARGET"], form["__EVENTARGUMENT"]);
            }

            RaiseLifecycle(control => control.OnPreRender(EventArgs.Empty));
            OnPreRenderComplete(EventArgs.Empty);

            SaveState();

            var buffer = new StringWriter();
            var writer = new HtmlTextWriter(buffer);
            context.CurrentWriter = buffer;
            RenderControl(writer);
            context.Response.Write(buffer.ToString());
        }
        catch (RequestEndedException)
        {
            // Response.End / Response.Redirect
        }
        finally
        {
            context.CurrentWriter = null;
            RaiseLifecycle(control => control.OnUnload(EventArgs.Empty));
        }
    }

    /// <summary>
    /// Raises a lifecycle event on the page and, recursively, on all child
    /// controls (parent first, like ASP.NET's *Recursive phase methods).
    /// </summary>
    private void RaiseLifecycle(Action<Control> phase)
    {
        var ordered = new List<Control>();
        var stack = new Stack<(Control Control, bool Visited)>();
        stack.Push((this, false));

        while (stack.Count > 0)
        {
            var (control, visited) = stack.Pop();
            if (visited)
            {
                ordered.Add(control);
                continue;
            }

            stack.Push((control, true));
            var children = control.ChildrenSnapshot();
            for (var i = children.Length - 1; i >= 0; i--)
                stack.Push((children[i], false));
        }

        // Post-order traversal reversed yields parent-first order.
        for (var i = ordered.Count - 1; i >= 0; i--)
            phase(ordered[i]);
    }

    /// <summary>Builds the control tree and attaches the master page.</summary>
    internal void ConstructFramework()
    {
        Construct();

        if (MasterPageFile != null && MasterType != null)
        {
            var master = (MasterPage)Activator.CreateInstance(MasterType);
            Controls.Add(master);
            Master = master;
            master.Construct();
            if (master.AutoEventWireup) ControlEvents.AutoWirePageEvents(master);

            foreach (var template in _contentTemplates)
            {
                var placeholder = master.FindControl(template.Key);
                if (placeholder != null) template.Value.InstantiateIn(placeholder);
            }
        }
    }

    // ------------------------------------------------------------------
    // Validation
    // ------------------------------------------------------------------

    private bool HasValidators()
    {
        var stack = new Stack<Control>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is BaseValidator) return true;
            foreach (var child in current.ChildrenSnapshot()) stack.Push(child);
        }
        return false;
    }

    /// <summary>Validates all validation controls on the page.</summary>
    public void Validate()
    {
        IsValid = true;
        foreach (var validator in CollectValidators(this))
        {
            validator.Validate();
            if (!validator.IsValid) IsValid = false;
        }
    }

    private static List<BaseValidator> CollectValidators(Control root)
    {
        var validators = new List<BaseValidator>();
        var stack = new Stack<Control>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is BaseValidator validator) validators.Add(validator);
            foreach (var child in current.ChildrenSnapshot()) stack.Push(child);
        }
        return validators;
    }

    // ------------------------------------------------------------------
    // Post-back plumbing
    // ------------------------------------------------------------------

    private void LoadPostDataRecursive(Control control, NameValueCollection form,
        List<IPostBackDataHandler> changedHandlers)
    {
        if (control is IPostBackDataHandler handler &&
            handler.LoadPostData(control.UniqueID, form))
            changedHandlers.Add(handler);

        foreach (var child in control.ChildrenSnapshot())
            LoadPostDataRecursive(child, form, changedHandlers);
    }

    private void RaisePostBackEvent(string eventTarget, string eventArgument)
    {
        if (string.IsNullOrEmpty(eventTarget)) return;

        var control = FindControlByUniqueID(eventTarget);
        if (control is IPostBackEventHandler handler)
            handler.RaisePostBackEvent(eventArgument ?? "");
    }

    private Control FindControlByUniqueID(string uniqueId)
    {
        var stack = new Stack<Control>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (string.Equals(current.UniqueID, uniqueId, StringComparison.Ordinal))
                return current;
            foreach (var child in current.ChildrenSnapshot()) stack.Push(child);
        }
        return null;
    }

    // ------------------------------------------------------------------
    // View state
    // ------------------------------------------------------------------

    private void SaveState()
    {
        var states = new Dictionary<string, object>(StringComparer.Ordinal);
        SaveRecursive(this, states);

        var json = ViewStateSerializer.Encode(states)?.ToJsonString() ?? "null";
        RenderedViewState = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    private void SaveRecursive(Control control, Dictionary<string, object> states)
    {
        if (!control.EnableViewState) return;

        var state = control.SaveViewState();
        if (state != null) states[control.UniqueID] = state;

        foreach (var child in control.ChildrenSnapshot()) SaveRecursive(child, states);
    }

    private void RestoreState(string encodedState)
    {
        if (string.IsNullOrEmpty(encodedState)) return;

        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(encodedState));
            if (ViewStateSerializer.Decode(JsonNode.Parse(json)) is Dictionary<string, object> states)
                RestoreRecursive(this, states);
        }
        catch (FormatException) { }
        catch (System.Text.Json.JsonException) { }
    }

    private void RestoreRecursive(Control control, Dictionary<string, object> states)
    {
        if (!control.EnableViewState) return;

        if (states.TryGetValue(control.UniqueID, out var state))
            control.LoadViewState(state);

        // Children are enumerated after LoadViewState so templated data
        // controls can rebuild their rows from restored state first.
        foreach (var child in control.ChildrenSnapshot()) RestoreRecursive(child, states);
    }

    // ------------------------------------------------------------------
    // Rendering
    // ------------------------------------------------------------------

    protected internal override void Render(HtmlTextWriter writer)
    {
        if (Master != null) Master.RenderControl(writer);
        else RenderBody(writer);
    }
}

/// <summary>Provides client script registration. Mirrors <c>System.Web.UI.ClientScriptManager</c>.</summary>
public sealed class ClientScriptManager
{
    private readonly List<KeyValuePair<string, string>> _blocks = new();
    private readonly List<KeyValuePair<string, string>> _startup = new();
    private readonly List<KeyValuePair<string, string>> _onSubmit = new();

    public void RegisterClientScriptBlock(string key, string script) =>
        RegisterClientScriptBlock(typeof(Page), key, script);

    public void RegisterClientScriptBlock(Type type, string key, string script)
    {
        if (!IsClientScriptBlockRegistered(key))
            _blocks.Add(new KeyValuePair<string, string>(key, script));
    }

    public void RegisterStartupScript(string key, string script) =>
        RegisterStartupScript(typeof(Page), key, script);

    public void RegisterStartupScript(Type type, string key, string script)
    {
        if (!IsStartupScriptRegistered(key))
            _startup.Add(new KeyValuePair<string, string>(key, script));
    }

    public void RegisterOnSubmitStatement(Type type, string key, string script)
    {
        if (_onSubmit.All(s => s.Key != key))
            _onSubmit.Add(new KeyValuePair<string, string>(key, script));
    }

    public bool IsClientScriptBlockRegistered(string key) => _blocks.Any(b => b.Key == key);
    public bool IsStartupScriptRegistered(string key) => _startup.Any(s => s.Key == key);

    public string GetPostBackEventReference(Control control, string argument) =>
        GetPostBackEventReference(control.UniqueID, argument);

    public string GetPostBackEventReference(string eventTarget, string eventArgument) =>
        $"javascript:__doPostBack('{eventTarget}','{eventArgument}')";

    internal string RenderClientScriptBlocks() =>
        string.Concat(_blocks.Select(b => $"<script type=\"text/javascript\">\n{b.Value}\n</script>\n"));

    internal string RenderStartupScripts() =>
        string.Concat(_startup.Select(s => $"<script type=\"text/javascript\">\n{s.Value}\n</script>\n"));

    internal string GetOnSubmitStatements() =>
        string.Concat(_onSubmit.Select(s => s.Value + ";"));
}

/// <summary>Simple cache façade (mirrors <c>System.Web.Caching.Cache</c>).</summary>
public sealed class Cache
{
    internal static readonly Cache Instance = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (object Value, DateTime Expiry)> _items = new();

    public object this[string key]
    {
        get => _items.TryGetValue(key, out var entry) && entry.Expiry > DateTime.UtcNow ? entry.Value : null;
        set => _items[key] = (value, DateTime.UtcNow.AddMinutes(20));
    }

    public void Insert(string key, object value) => this[key] = value;
    public void Insert(string key, object value, DateTime absoluteExpiration) => _items[key] = (value, absoluteExpiration);
    public object Remove(string key) => _items.TryRemove(key, out var entry) ? entry.Value : null;
}
