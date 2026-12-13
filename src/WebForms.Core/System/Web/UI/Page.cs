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

    /// <summary>Gets the master page of this page or master page (nested masters).</summary>
    public MasterPage Master { get; internal set; }

    /// <summary>The compiled type of the next master in the chain.</summary>
    internal Type MasterType { get; set; }

    /// <summary>Compiled &lt;asp:Content&gt; templates, installed into the master's placeholders.</summary>
    internal Dictionary<string, ITemplate> ContentTemplates { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registers a compiled &lt;asp:Content&gt; template for a master page placeholder.</summary>
    public void RegisterContentTemplate(string contentPlaceHolderId, ITemplate template) =>
        ContentTemplates[contentPlaceHolderId] = template;

    /// <summary>Resolves a local resource (&lt;%$ Resources:Key %&gt;, App_LocalResources).</summary>
    protected object GetLocalResourceObject(string key) =>
        ResourceStore.GetLocal(Page?.Request?.PhysicalPath, key);

    /// <summary>Resolves a global resource (&lt;%$ Resources:File,Key %&gt;, App_GlobalResources).</summary>
    protected object GetGlobalResourceObject(string classKey, string key) =>
        ResourceStore.GetGlobal(HttpContext.Current?.SiteRoot, classKey, key);

    /// <summary>
    /// Creates the master page of this template control, installs the
    /// registered content templates into its placeholders and recurses for
    /// nested master pages.
    /// </summary>
    internal void AttachMaster(IReadOnlyList<Type> masterChain, int index)
    {
        if (masterChain == null || index >= masterChain.Count) return;

        var master = (MasterPage)Activator.CreateInstance(masterChain[index]);
        Controls.Add(master);
        Master = master;
        master.Construct();
        if (master.AutoEventWireup) ControlEvents.AutoWirePageEvents(master);

        // Build the nested chain first: with nested masters, this level's
        // placeholders live inside the master's own content templates.
        if (master.MasterPageFile != null)
            master.AttachMaster(masterChain, index + 1);

        foreach (var template in ContentTemplates)
        {
            var placeholder = master.FindControl(template.Key);
            if (placeholder != null) template.Value.InstantiateIn(placeholder);
        }
    }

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

    protected internal override void Render(HtmlTextWriter writer)
    {
        if (Master != null) Master.RenderControl(writer);
        else RenderBody(writer);
    }
}

/// <summary>
/// ASP.NET page base class. Mirrors <c>System.Web.UI.Page</c>: view state,
/// post-back data, page lifecycle and master pages.
/// </summary>
public class Page : TemplateControl
{
    private readonly ClientScriptManager _clientScript = new();
    private HttpContext _context;
    private bool _isPostBack;

    // ------------------------------------------------------------------
    // Directive-driven properties (set by generated code)
    // ------------------------------------------------------------------

    public string MasterPageFile { get; set; }
    public string Title { get; set; } = "";
    public string ErrorPage { get; set; }
    public bool EnableEventValidation { get; set; } = true;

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

    /// <summary>Page trace (enabled with Trace="true" in the page directive).</summary>
    public TraceContext Trace { get; } = new();

    /// <summary>Request culture (e.g. "pt-PT"), set from the page directive.</summary>
    public string Culture { get; set; }

    /// <summary>UI culture (e.g. "en-US"), set from the page directive.</summary>
    public string UICulture { get; set; }

    /// <summary>Theme name (App_Theme/{Theme}/*.skin), set from the page directive.</summary>
    public string Theme { get; set; }

    private Page _previousPage;
    private bool _previousPageResolved;

    /// <summary>
    /// The page that posted to this page through a cross-page post-back
    /// (PostBackUrl), with its state restored.
    /// </summary>
    public Page PreviousPage
    {
        get
        {
            if (!_previousPageResolved)
            {
                _previousPageResolved = true;
                _previousPage = LoadPreviousPage();
            }
            return _previousPage;
        }
    }

    private Page LoadPreviousPage()
    {
        var sourcePath = Request.Form["__PREVIOUSPAGE"];
        if (string.IsNullOrEmpty(sourcePath) ||
            string.Equals(sourcePath, Request.Path, StringComparison.OrdinalIgnoreCase))
            return null;

        var physical = _context.Server.MapPath(sourcePath);
        if (!File.Exists(physical)) return null;

        var compiled = WebForms.Compilation.PageCompiler.GetPage(sourcePath, physical);
        var previous = (Page)Activator.CreateInstance(compiled.PageType);
        previous.MasterChain = compiled.MasterTypes;
        previous._context = _context;
        previous.ConstructFramework();
        previous.RestoreState(Request.Form["__VIEWSTATE"]);
        return previous;
    }

    /// <summary>The compiled types of the master page chain (page's master, its master, ...).</summary>
    internal List<Type> MasterChain { get; set; }

    /// <summary>The rendered __VIEWSTATE value for this request.</summary>
    public string RenderedViewState { get; private set; } = "";

    /// <summary>The rendered __EVENTVALIDATION value for this request.</summary>
    public string RenderedEventValidation { get; private set; } = "";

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

    // ------------------------------------------------------------------
    // Request processing
    // ------------------------------------------------------------------

    internal void ProcessRequest(HttpContext context)
    {
        AttachContext(context);

        if (!string.IsNullOrEmpty(Culture))
            Globalization.CultureInfo.CurrentCulture = Globalization.CultureInfo.GetCultureInfo(Culture);
        if (!string.IsNullOrEmpty(UICulture))
            Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.GetCultureInfo(UICulture);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lastMark = TimeSpan.Zero;
        void Mark(string phase)
        {
            if (!Trace.IsEnabled) return;
            var now = clock.Elapsed;
            Trace.AddTiming(phase, now - lastMark);
            lastMark = now;
        }

        var form = context.Request.Form;
        _isPostBack = context.Request.IsPost && form["__VIEWSTATE"] != null;

        try
        {
            ConstructFramework();

            // Classic themes: skin properties override markup properties.
            if (!string.IsNullOrEmpty(Theme))
                ThemeManager.ApplyTheme(this, Theme, _context.SiteRoot);

            if (AutoEventWireup) ControlEvents.AutoWirePageEvents(this);

            RaiseLifecycle(control => control.OnInit(EventArgs.Empty));
            OnInitComplete(EventArgs.Empty);
            Mark("Init");

            if (IsPostBack) RestoreState(form["__VIEWSTATE"]);

            var changedHandlers = new List<IPostBackDataHandler>();
            if (IsPostBack) LoadPostDataRecursive(this, form, changedHandlers);

            // Declarative binding: controls with DataSourceID bind themselves
            // on first load (classic behaviour).
            if (!IsPostBack) AutoBindDataSources();

            RaiseLifecycle(control => control.OnLoad(EventArgs.Empty));
            OnLoadComplete(EventArgs.Empty);
            Mark("Load");

            if (IsPostBack)
            {
                foreach (var handler in changedHandlers) handler.RaisePostDataChangedEvent();

                // Automatic validation: the group comes from the button that
                // caused the post-back (like ASP.NET's IButtonControl behaviour).
                var eventTarget = form["__EVENTTARGET"];
                var postBackSource = FindControlByUniqueID(eventTarget) as IButtonControl;
                var validationGroup = postBackSource?.ValidationGroup ?? string.Empty;

                if (postBackSource == null || postBackSource.CausesValidation)
                {
                    if (HasValidators(validationGroup)) Validate(validationGroup);
                }

                ValidateEventTarget(form["__EVENTVALIDATION"], eventTarget);

                RaisePostBackEvent(eventTarget, form["__EVENTARGUMENT"]);
            }

            RaiseLifecycle(control => control.OnPreRender(EventArgs.Empty));
            OnPreRenderComplete(EventArgs.Empty);
            Mark("PreRender");

            SaveState();

            if (string.Equals(form["__ASYNCPOST"], "true", StringComparison.OrdinalIgnoreCase))
            {
                // Partial-page rendering (UpdatePanel/ScriptManager).
                Mark("Render");
                RenderAsyncResponse(form["__EVENTTARGET"]);
            }
            else
            {
                var buffer = new StringWriter();
                var writer = new HtmlTextWriter(buffer);
                context.CurrentWriter = buffer;
                RenderControl(writer);
                Mark("Render");

                if (Trace.IsEnabled) buffer.Write(RenderTraceReport(clock.Elapsed));

                context.Response.Write(buffer.ToString());
            }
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

    /// <summary>Builds the control tree and attaches the master page chain.</summary>
    internal void ConstructFramework()
    {
        if (_constructed) return;
        _constructed = true;

        Construct();

        if (MasterPageFile != null)
            AttachMaster(MasterChain, 0);
    }

    private bool _constructed;

    /// <summary>Attaches the request context before lifecycle execution.</summary>
    internal void AttachContext(HttpContext context)
    {
        _context = context;
        HttpContext.Current = context;
    }

    /// <summary>Values of the named controls (OutputCache VaryByControl).</summary>
    internal string ComputeVaryByControlSuffix(string varyByControl)
    {
        var values = new List<string>();
        foreach (var id in varyByControl.Split(';',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var control = FindControl(id);
            values.Add(id + "=" + (control == null
                ? ""
                : WebControls.ControlValueReader.Read(control)));
        }
        return string.Join("&", values);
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

    /// <summary>Validates all validation controls in the default (empty) validation group.</summary>
    public void Validate() => Validate(string.Empty);

    /// <summary>Validates the validation controls that belong to the given validation group.</summary>
    public void Validate(string validationGroup)
    {
        IsValid = true;
        foreach (var validator in CollectValidators(this))
        {
            if (!InGroup(validator, validationGroup)) continue;
            validator.Validate();
            if (!validator.IsValid) IsValid = false;
        }
    }

    private static bool InGroup(WebControls.BaseValidator validator, string validationGroup) =>
        string.Equals(validator.ValidationGroup ?? "", validationGroup ?? "",
            StringComparison.OrdinalIgnoreCase);

    private bool HasValidators(string validationGroup) =>
        CollectValidators(this).Any(v => InGroup(v, validationGroup));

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
        RenderedViewState = ViewStateProtector.Protect(json);
        SaveEventValidation();
    }

    /// <summary>
    /// Signs the list of valid post-back targets (__EVENTVALIDATION), like
    /// ASP.NET's event validation feature.
    /// </summary>
    private void SaveEventValidation()
    {
        if (!EnableEventValidation)
        {
            RenderedEventValidation = "";
            return;
        }

        var targets = new List<string>();
        CollectEventTargets(this, targets);
        RenderedEventValidation = ViewStateProtector.Protect(string.Join("\n", targets));
    }

    private static void CollectEventTargets(Control control, List<string> targets)
    {
        if (control is IPostBackEventHandler) targets.Add(control.UniqueID);
        foreach (var child in control.ChildrenSnapshot()) CollectEventTargets(child, targets);
    }

    private void ValidateEventTarget(string signedTargets, string eventTarget)
    {
        if (!EnableEventValidation || string.IsNullOrEmpty(eventTarget)) return;

        // A page with a server form always round-trips the field: its absence
        // means the post-back did not come from a rendered page.
        if (string.IsNullOrEmpty(signedTargets))
            throw new HttpException(
                "Invalid postback or event callback. The event validation field is missing.");

        var targets = ViewStateProtector.Unprotect(signedTargets, "event validation").Split('\n');
        if (!targets.Contains(eventTarget))
            throw new HttpException(
                "Invalid postback or event callback. The event target is not valid for this page.");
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
            var json = ViewStateProtector.Unprotect(encodedState, "view state");
            if (ViewStateSerializer.Decode(JsonNode.Parse(json)) is Dictionary<string, object> states)
                RestoreRecursive(this, states);
        }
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

    // ------------------------------------------------------------------
    // Partial rendering (UpdatePanel) and trace
    // ------------------------------------------------------------------

    /// <summary>Renders only the updated panels as a JSON payload (async post-back).</summary>
    private void RenderAsyncResponse(string eventTarget)
    {
        var panels = new Dictionary<string, string>();
        var updatePanels = new List<WebControls.UpdatePanel>();
        CollectControlsOfType(this, updatePanels);

        foreach (var panel in updatePanels)
        {
            if (!panel.RequiresUpdate(this, eventTarget)) continue;

            var buffer = new StringWriter();
            _context.CurrentWriter = buffer;
            panel.RenderControl(new HtmlTextWriter(buffer));
            _context.CurrentWriter = null;
            panels[panel.ClientID] = buffer.ToString();
        }

        var payload = new Dictionary<string, object>
        {
            ["panels"] = panels,
            ["viewState"] = RenderedViewState,
            ["eventValidation"] = RenderedEventValidation,
            ["scripts"] = ClientScript.GetScriptBlockContents(),
        };

        Response.ContentType = "text/plain; charset=utf-8";
        Response.Write(System.Text.Json.JsonSerializer.Serialize(payload));
    }

    private static void CollectControlsOfType<T>(Control root, List<T> results) where T : Control
    {
        foreach (var child in root.ChildrenSnapshot())
        {
            if (child is T match) results.Add(match);
            CollectControlsOfType(child, results);
        }
    }

    /// <summary>Auto-binds the controls that declare a DataSourceID.</summary>
    private void AutoBindDataSources()
    {
        var stack = new Stack<Control>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is WebControls.IDataSourceConsumer consumer &&
                !string.IsNullOrEmpty(consumer.DataSourceID) &&
                !current.DataSourceBound)
            {
                current.DataBind();
                continue;
            }

            foreach (var child in current.ChildrenSnapshot()) stack.Push(child);
        }
    }

    /// <summary>Builds the trace report appended to the page when Trace="true".</summary>
    private string RenderTraceReport(TimeSpan totalElapsed)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<hr /><div id=\"__wfTrace\" style=\"font:12px Consolas,monospace;background:#fffbe6;border:1px solid #e0d080;padding:12px;margin-top:16px;\">");
        sb.AppendLine("<h2 style=\"font-size:14px;margin:0 0 8px 0;\">Trace Information</h2>");
        sb.AppendLine($"<p><b>Request</b>: {HttpUtility.HtmlEncode(Request.Path)} — total {totalElapsed.TotalMilliseconds:F1} ms</p>");

        sb.AppendLine("<table border=\"1\" cellpadding=\"4\" cellspacing=\"0\" style=\"border-collapse:collapse;\">");
        sb.AppendLine("<tr><th>#</th><th>Category</th><th>Message</th><th>Elapsed (ms)</th></tr>");

        var index = 1;
        foreach (var record in Trace.Records)
        {
            var style = record.Warning ? " style=\"color:#c0392b;\"" : "";
            sb.AppendLine(
                $"<tr{style}><td>{index++}</td><td>{HttpUtility.HtmlEncode(record.Category)}</td>" +
                $"<td>{HttpUtility.HtmlEncode(record.Message)}</td><td>{record.Elapsed.TotalMilliseconds:F1}</td></tr>");
        }
        sb.AppendLine("</table>");

        sb.AppendLine("<h2 style=\"font-size:14px;margin:12px 0 4px 0;\">Control Tree</h2><ul>");
        AppendControlTree(this, sb, 0);
        sb.AppendLine("</ul></div>");
        return sb.ToString();
    }

    private static void AppendControlTree(Control control, StringBuilder sb, int depth)
    {
        var label = (control.ID != null ? control.ID + " — " : "") + control.GetType().Name;
        sb.AppendLine($"<li style=\"margin-left:{depth * 16}px;\">{HttpUtility.HtmlEncode(label)}</li>");
        foreach (var child in control.ChildrenSnapshot()) AppendControlTree(child, sb, depth + 1);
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

    /// <summary>The registered script block bodies (used by async post-backs).</summary>
    internal List<string> GetScriptBlockContents() =>
        _blocks.Select(b => b.Value).ToList();

    internal string RenderStartupScripts() =>
        string.Concat(_startup.Select(s => $"<script type=\"text/javascript\">\n{s.Value}\n</script>\n"));

    internal string GetOnSubmitStatements() =>
        string.Concat(_onSubmit.Select(s => s.Value + ";"));
}

/// <summary>Simple cache façade (mirrors <c>System.Web.Caching.Cache</c>).</summary>
public sealed class Cache
{
    internal static readonly Cache Instance = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (object Value, DateTime Expiry, Caching.CacheDependency Dependency)> _items = new();

    public object this[string key]
    {
        get
        {
            if (!_items.TryGetValue(key, out var entry)) return null;
            if (entry.Expiry <= DateTime.UtcNow || entry.Dependency?.HasChanged == true)
            {
                _items.TryRemove(key, out _);
                return null;
            }
            return entry.Value;
        }
        set => _items[key] = (value, DateTime.UtcNow.AddMinutes(20), null);
    }

    public void Insert(string key, object value) => this[key] = value;
    public void Insert(string key, object value, DateTime absoluteExpiration) =>
        _items[key] = (value, absoluteExpiration, null);
    public void Insert(string key, object value, Caching.CacheDependency dependency) =>
        _items[key] = (value, DateTime.UtcNow.AddMinutes(20), dependency);
    public void Insert(string key, object value, Caching.CacheDependency dependency, DateTime absoluteExpiration) =>
        _items[key] = (value, absoluteExpiration, dependency);

    public object Remove(string key) => _items.TryRemove(key, out var entry) ? entry.Value : null;
}
