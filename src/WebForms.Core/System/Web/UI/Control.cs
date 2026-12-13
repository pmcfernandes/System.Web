using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace System.Web.UI;

/// <summary>Marks a control as a naming container (scope for unique IDs).</summary>
public interface INamingContainer { }

/// <summary>Defines methods that allow a control to process post-back data.</summary>
public interface IPostBackDataHandler
{
    bool LoadPostData(string postDataKey, NameValueCollection postCollection);
    void RaisePostDataChangedEvent();
}

/// <summary>Defines a method that enables a control to process a post-back event.</summary>
public interface IPostBackEventHandler
{
    void RaisePostBackEvent(string eventArgument);
}

/// <summary>Provides data item information for templated data controls.</summary>
public interface IDataItemContainer
{
    object DataItem { get; }
    int DisplayIndex { get; }
}

/// <summary>Defines the behaviour of a template instantiated inside a control.</summary>
public interface ITemplate
{
    void InstantiateIn(Control container);
}

/// <summary>Common contract for button controls (validation behaviour). Mirrors <c>System.Web.UI.IButtonControl</c>.</summary>
public interface IButtonControl
{
    string Text { get; set; }
    string CommandName { get; set; }
    object CommandArgument { get; set; }
    string ValidationGroup { get; set; }
    bool CausesValidation { get; set; }

    event EventHandler Click;
}

/// <summary>
/// Base class for all ASP.NET server controls. Mirrors
/// <c>System.Web.UI.Control</c>.
/// </summary>
public abstract class Control
{
    private ControlCollection _controls;
    private StateBag _viewState;
    private Control _parent;
    private Dictionary<int, Control> _renderSlots;
    private HashSet<Control> _slotControls;
    private List<KeyValuePair<string, string>> _bindingFields;

    /// <summary>Gets or sets the programmatic identifier of the control.</summary>
    public string ID { get; set; }

    /// <summary>Gets or sets the skin identifier used by themes (App_Theme).</summary>
    public string SkinID { get; set; }

    /// <summary>Gets the unique, hierarchically qualified identifier used for post-back data.</summary>
    public string UniqueID
    {
        get
        {
            if (this is Page) return ID ?? "";
            var segments = new List<string>();
            var current = this;
            while (current != null && !(current is Page))
            {
                segments.Add(current.ID ?? ("ctl" + current.IndexInParent.ToString(CultureInfo.InvariantCulture)));
                current = current.Parent;
            }
            segments.Reverse();
            return string.Join("$", segments);
        }
    }

    /// <summary>Gets the identifier rendered as the client-side <c>id</c> attribute.</summary>
    public string ClientID => UniqueID.Replace('$', '_').Replace(' ', '_');

    private int IndexInParent => _parent?._controls?.IndexOf(this) ?? -1;

    public Control Parent => _parent;

    /// <summary>Gets the <see cref="Page"/> that contains the control.</summary>
    public Page Page
    {
        get
        {
            var current = this;
            while (current != null)
            {
                if (current is Page page) return page;
                current = current._parent;
            }
            return null;
        }
    }

    /// <summary>Gets the nearest naming container.</summary>
    public Control NamingContainer
    {
        get
        {
            var current = _parent;
            while (current != null)
            {
                if (current is INamingContainer) return current;
                current = current._parent;
            }
            return null;
        }
    }

    public ControlCollection Controls => _controls ??= new ControlCollection(this);

    public StateBag ViewState => _viewState ??= new StateBag();

    public bool EnableViewState { get; set; } = true;
    public bool Visible { get; set; } = true;

    /// <summary>Optional render override used by compiled markup containers.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public Action<HtmlTextWriter> RenderContentsHandler { get; set; }

    public event EventHandler Init;
    public event EventHandler Load;
    public event EventHandler PreRender;
    public event EventHandler Unload;
    public event EventHandler DataBinding;

    internal void SetParent(Control parent) => _parent = parent;

    // ------------------------------------------------------------------
    // Slots (compiled markup keeps document order information here)
    // ------------------------------------------------------------------

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SetRenderSlot(int index, Control control)
    {
        _renderSlots ??= new Dictionary<int, Control>();
        _slotControls ??= new HashSet<Control>();
        _renderSlots[index] = control;
        _slotControls.Add(control);
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public Control GetRenderSlot(int index) =>
        _renderSlots != null && _renderSlots.TryGetValue(index, out var control) ? control : null;

    // ------------------------------------------------------------------
    // Lifecycle
    // ------------------------------------------------------------------

    protected internal virtual void OnInit(EventArgs e) => Init?.Invoke(this, e);
    protected internal virtual void OnLoad(EventArgs e) => Load?.Invoke(this, e);
    protected internal virtual void OnPreRender(EventArgs e) => PreRender?.Invoke(this, e);
    protected internal virtual void OnUnload(EventArgs e) => Unload?.Invoke(this, e);
    protected internal virtual void OnDataBinding(EventArgs e) => DataBinding?.Invoke(this, e);

    /// <summary>Binds a data source to the control and all its children.</summary>
    public virtual void DataBind()
    {
        DataSourceBound = true;
        OnDataBinding(EventArgs.Empty);
        foreach (var child in ChildrenSnapshot()) child.DataBind();
    }

    /// <summary>Set when the control has been data bound (declarative binding).</summary>
    internal bool DataSourceBound { get; set; }

    // ------------------------------------------------------------------
    // Rendering
    // ------------------------------------------------------------------

    public void RenderControl(HtmlTextWriter writer)
    {
        if (Visible) Render(writer);
    }

    protected internal virtual void Render(HtmlTextWriter writer) => RenderContents(writer);

    protected internal virtual void RenderContents(HtmlTextWriter writer)
    {
        if (RenderContentsHandler != null)
        {
            RenderContentsHandler(writer);
            RenderDynamicChildren(writer);
        }
        else
        {
            RenderChildren(writer);
        }
    }

    protected internal virtual void RenderChildren(HtmlTextWriter writer)
    {
        foreach (var child in ChildrenSnapshot()) child.RenderControl(writer);
    }

    /// <summary>Renders children that were added dynamically (not part of compiled markup).</summary>
    public void RenderDynamicChildren(HtmlTextWriter writer)
    {
        foreach (var child in ChildrenSnapshot())
        {
            if (_slotControls == null || !_slotControls.Contains(child))
                child.RenderControl(writer);
        }
    }

    internal Control[] ChildrenSnapshot() =>
        _controls == null ? Array.Empty<Control>() : _controls.ToArray();

    // ------------------------------------------------------------------
    // Two-way data binding (Bind("Field")) — used when extracting editable
    // values from rows/forms.
    // ------------------------------------------------------------------

    /// <summary>Registers that a property of this control is bound to a data field.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void RegisterBindingField(string propertyName, string dataField) =>
        (_bindingFields ??= new List<KeyValuePair<string, string>>())
            .Add(new KeyValuePair<string, string>(propertyName, dataField));

    /// <summary>The bound properties of this control (property name, data field).</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyList<KeyValuePair<string, string>> BindingFields =>
        (IReadOnlyList<KeyValuePair<string, string>>)_bindingFields
        ?? Array.Empty<KeyValuePair<string, string>>();

    /// <summary>
    /// Extracts the current values of the bound input controls inside a
    /// container (used by FormView/GridView editing).
    /// </summary>
    public static Dictionary<string, object> ExtractBoundValues(Control container)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        ExtractBoundValuesCore(container, values);
        return values;
    }

    private static void ExtractBoundValuesCore(Control control, Dictionary<string, object> values)
    {
        foreach (var binding in control.BindingFields)
        {
            var property = control.GetType().GetProperty(binding.Key,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property != null)
                values[binding.Value] = property.GetValue(control);
        }

        foreach (var child in control.ChildrenSnapshot())
            ExtractBoundValuesCore(child, values);
    }

    // ------------------------------------------------------------------
    // State
    // ------------------------------------------------------------------

    protected internal virtual object SaveViewState() =>
        _viewState != null && _viewState.Count > 0 ? _viewState.Snapshot() : null;

    protected internal virtual void LoadViewState(object state)
    {
        if (state is IDictionary<string, object> items) ViewState.Restore(items);
    }

    // ------------------------------------------------------------------
    // Post-back
    // ------------------------------------------------------------------

    protected internal virtual bool LoadPostData(string postDataKey, NameValueCollection postCollection) => false;
    protected internal virtual void RaisePostDataChangedEvent() { }
    protected internal virtual void RaisePostBackEvent(string eventArgument) { }

    /// <summary>Raises an event to the first control up the hierarchy that handles it.</summary>
    protected internal void RaiseBubbleEvent(object source, EventArgs args)
    {
        var current = this;
        while (current != null)
        {
            if (current.OnBubbleEvent(source, args)) return;
            current = current._parent;
        }
    }

    protected internal virtual bool OnBubbleEvent(object source, EventArgs args) => false;

    // ------------------------------------------------------------------
    // Tree helpers
    // ------------------------------------------------------------------

    /// <summary>Searches the naming container for a control with the given identifier.</summary>
    public virtual Control FindControl(string id)
    {
        if (_controls == null) return null;
        foreach (var child in _controls)
        {
            if (string.Equals(child.ID, id, StringComparison.Ordinal)) return child;
            var found = child.FindControl(id);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>Converts a virtual path (starting with ~/) to a path usable by the client.</summary>
    public string ResolveUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (url.StartsWith("~/", StringComparison.Ordinal)) return url[1..];
        return url;
    }

    /// <summary>Registers a compiled template for a content placeholder (used by generated code).</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void RegisterContent(string contentPlaceHolderId, ITemplate template)
    {
        Page?.RegisterContentTemplate(contentPlaceHolderId, template);
    }
}

/// <summary>Collection of child controls.</summary>
public sealed class ControlCollection : IEnumerable<Control>
{
    private readonly List<Control> _items = new();
    private readonly Control _owner;

    internal ControlCollection(Control owner) => _owner = owner;

    public Control this[int index] => _items[index];
    public int Count => _items.Count;

    public void Add(Control child)
    {
        if (child == null) throw new ArgumentNullException(nameof(child));
        child.SetParent(_owner);
        _items.Add(child);
    }

    public void AddAt(int index, Control child)
    {
        if (child == null) throw new ArgumentNullException(nameof(child));
        child.SetParent(_owner);
        _items.Insert(index, child);
    }

    public bool Remove(Control child) => _items.Remove(child);
    public void RemoveAt(int index) => _items.RemoveAt(index);
    public void Clear() => _items.Clear();
    public int IndexOf(Control child) => _items.IndexOf(child);
    public bool Contains(Control child) => _items.Contains(child);
    public void CopyTo(Control[] array, int index) => _items.CopyTo(array, index);

    public IEnumerator<Control> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Stores literal text output. Mirrors <c>System.Web.UI.LiteralControl</c>.</summary>
public class LiteralControl : Control
{
    public LiteralControl() { }
    public LiteralControl(string text) => Text = text;

    public string Text { get; set; } = "";

    protected internal override void Render(HtmlTextWriter writer) => writer.Write(Text);
}

/// <summary>
/// A template compiled from markup. Instantiates the generated build/render
/// pair into a container control.
/// </summary>
public sealed class CompiledTemplate : ITemplate
{
    private readonly Action<Control, object> _build;
    private readonly Action<Control, object, HtmlTextWriter> _render;

    public CompiledTemplate(Action<Control, object> build, Action<Control, object, HtmlTextWriter> render)
    {
        _build = build;
        _render = render;
    }

    public void InstantiateIn(Control container) =>
        InstantiateIn(container, (container as IDataItemContainer)?.DataItem);

    public void InstantiateIn(Control container, object dataItem)
    {
        _build(container, dataItem);
        var captured = dataItem;
        container.RenderContentsHandler = writer => _render(container, captured, writer);
    }
}

/// <summary>Dictionary-like collection of HTML attributes rendered on a control tag.</summary>
public sealed class AttributeCollection : IEnumerable<KeyValuePair<string, string>>
{
    private readonly Dictionary<string, string> _items = new(StringComparer.OrdinalIgnoreCase);

    public string this[string name]
    {
        get => _items.TryGetValue(name, out var value) ? value : null;
        set
        {
            if (value == null) _items.Remove(name);
            else _items[name] = value;
        }
    }

    public int Count => _items.Count;
    public bool ContainsKey(string name) => _items.ContainsKey(name);
    public void Remove(string name) => _items.Remove(name);
    public void Clear() => _items.Clear();

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal Dictionary<string, string> Snapshot() => new(_items, StringComparer.OrdinalIgnoreCase);
    internal void Restore(IDictionary<string, string> items)
    {
        _items.Clear();
        foreach (var kv in items) _items[kv.Key] = kv.Value;
    }
}

/// <summary>Provides data-binding evaluation over arbitrary objects. Mirrors <c>System.Web.UI.DataBinder</c>.</summary>
public static class DataBinder
{
    public static object Eval(object container, string expression)
    {
        if (container == null) return null;
        if (string.IsNullOrWhiteSpace(expression)) return container;

        var current = container;
        foreach (var part in expression.Split('.'))
        {
            if (current == null) return null;
            current = GetPropertyValue(current, part.Trim());
        }
        return current;
    }

    public static string Eval(object container, string expression, string format)
    {
        var value = Eval(container, expression);
        if (string.IsNullOrEmpty(format)) return Convert.ToString(value, CultureInfo.CurrentCulture);
        return string.Format(CultureInfo.CurrentCulture, format, value);
    }

    /// <summary>Applies a dictionary of values to an object's properties (editing support).</summary>
    public static void ApplyValues(object target, IDictionary<string, object> values)
    {
        if (target == null || values == null) return;

        foreach (var pair in values)
        {
            var property = target.GetType().GetProperty(pair.Key,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property != null && property.CanWrite && pair.Value != null)
                property.SetValue(target,
                    ControlPropertySetter.ConvertValue(pair.Value, property.PropertyType, pair.Key));
        }
    }

    public static object GetPropertyValue(object container, string propertyName)
    {
        if (container == null) return null;

        // XML attribute access ("@id") on XmlNodeView rows.
        if (container is WebControls.XmlNodeView node && propertyName.StartsWith("@", StringComparison.Ordinal))
            return node.Attributes.TryGetValue(propertyName[1..], out var attribute) ? attribute : null;

        // Dictionary access
        if (container is IDictionary<string, object> generic && generic.TryGetValue(propertyName, out var genericValue))
            return genericValue;
        if (container is IDictionary dictionary && dictionary.Contains(propertyName))
            return dictionary[propertyName];

        // ADO.NET rows
        if (container is Data.DataRow row)
            return row.Table.Columns.Contains(propertyName) ? row[propertyName] : null;
        if (container is Data.DataRowView rowView)
            return rowView.Row.Table.Columns.Contains(propertyName) ? rowView[propertyName] : null;

        var type = container.GetType();
        var property = type.GetProperty(propertyName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (property != null && property.GetIndexParameters().Length == 0)
            return property.GetValue(container);

        var field = type.GetField(propertyName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (field != null) return field.GetValue(container);

        throw new HttpException(
            $"DataBinder.Eval: property '{propertyName}' does not exist on '{type.FullName}'.");
    }
}

/// <summary>
/// Sets properties on controls from markup attribute values (string conversion
/// included). Used by generated page code.
/// </summary>
public static class ControlPropertySetter
{
    public static void Set(object target, string propertyName, object value)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        var property = target.GetType().GetProperty(propertyName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (property == null || !property.CanWrite)
            throw new HttpException(
                $"Property '{propertyName}' does not exist or is not writable on '{target.GetType().FullName}'.");

        property.SetValue(target, ConvertValue(value, property.PropertyType, propertyName));
    }

    /// <summary>Sets a raw HTML attribute (e.g. class, style, onclick) on the control tag.</summary>
    public static void AddAttribute(object target, string name, string value)
    {
        var property = target.GetType().GetProperty("Attributes",
            BindingFlags.Public | BindingFlags.Instance);
        if (property?.GetValue(target) is AttributeCollection attributes)
        {
            attributes[name] = value;
            return;
        }

        throw new HttpException(
            $"Could not set HTML attribute '{name}' on '{target.GetType().FullName}'.");
    }

    /// <summary>Reads a text-like value (Text/Value) from an arbitrary control.</summary>
    public static string TryGetText(object target)
    {
        if (target == null) return "";
        var type = target.GetType();

        foreach (var name in new[] { "Text", "Value" })
        {
            var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property != null && property.PropertyType == typeof(string))
                return (string)property.GetValue(target) ?? "";
        }

        return "";
    }

    public static object ConvertValue(object value, Type targetType, string propertyName)
    {
        if (value == null) return null;

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying.IsInstanceOfType(value)) return value;

        try
        {
            if (underlying == typeof(string)) return Convert.ToString(value, CultureInfo.InvariantCulture);

            if (targetType == typeof(string[]))
            {
                return value is string[] array
                    ? array
                    : Convert.ToString(value, CultureInfo.InvariantCulture)?
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }

            if (underlying.IsEnum)
            {
                return value is string text
                    ? Enum.Parse(underlying, text, ignoreCase: true)
                    : Enum.ToObject(underlying, Convert.ToInt64(value, CultureInfo.InvariantCulture));
            }

            if (underlying == typeof(bool))
            {
                if (value is bool b) return b;
                var text = Convert.ToString(value, CultureInfo.InvariantCulture);
                return text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(text, "on", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(text, "yes", StringComparison.OrdinalIgnoreCase);
            }

            if (underlying == typeof(WebControls.Color))
            {
                return value is WebControls.Color color
                    ? color
                    : WebControls.Color.Parse(Convert.ToString(value, CultureInfo.InvariantCulture));
            }

            if (underlying == typeof(Guid))
                return value is string g ? Guid.Parse(g) : value;

            if (underlying == typeof(DateTime))
                return DateTime.Parse(Convert.ToString(value, CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture);

            return Convert.ChangeType(value, underlying, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is not HttpException)
        {
            throw new HttpException(
                $"Could not convert value '{value}' to '{underlying.Name}' for property '{propertyName}'.", ex);
        }
    }
}

/// <summary>
/// Wires markup event attributes (OnClick="Handler") to codebehind methods using
/// reflection and expression trees. Used by generated page code.
/// </summary>
public static class ControlEvents
{
    private static readonly Dictionary<string, string> AutoEventMap = new(StringComparer.Ordinal)
    {
        ["Page_Init"] = "Init",
        ["Page_InitComplete"] = "InitComplete",
        ["Page_Load"] = "Load",
        ["Page_LoadComplete"] = "LoadComplete",
        ["Page_PreRender"] = "PreRender",
        ["Page_PreRenderComplete"] = "PreRenderComplete",
        ["Page_Unload"] = "Unload",
        ["Page_Error"] = "Error",
    };

    /// <summary>Wires <paramref name="eventName"/> of <paramref name="control"/> to a method on <paramref name="instance"/>.</summary>
    public static void Wire(object control, string eventName, object instance, string methodName)
    {
        if (control == null) throw new ArgumentNullException(nameof(control));

        var normalized = NormalizeEventName(eventName);
        var eventInfo = FindEvent(control.GetType(), normalized);
        if (eventInfo == null)
            throw new HttpException(
                $"Event '{eventName}' does not exist on '{control.GetType().FullName}'.");

        var method = FindMethod(instance.GetType(), methodName);
        if (method == null)
            throw new HttpException(
                $"Method '{methodName}' was not found on '{instance.GetType().FullName}' (event '{eventName}').");

        eventInfo.AddEventHandler(control, CreateAdapter(eventInfo.EventHandlerType, method, instance));
    }

    /// <summary>Wires the conventional Page_* handlers (AutoEventWireup).</summary>
    public static void AutoWirePageEvents(object page)
    {
        foreach (var mapping in AutoEventMap)
        {
            var method = FindMethod(page.GetType(), mapping.Key);
            if (method == null) continue;
            var eventInfo = FindEvent(page.GetType(), mapping.Value);
            if (eventInfo == null) continue;
            eventInfo.AddEventHandler(page, CreateAdapter(eventInfo.EventHandlerType, method, page));
        }
    }

    private static readonly Dictionary<string, string> ApplicationEventMap = new(StringComparer.Ordinal)
    {
        ["Application_Start"] = "ApplicationStart",
        ["Application_End"] = "ApplicationEnd",
        ["Session_Start"] = "SessionStart",
        ["Session_End"] = "SessionEnd",
        ["Application_Error"] = "ApplicationError",
        ["Application_BeginRequest"] = "BeginRequest",
        ["Application_EndRequest"] = "EndRequest",
    };

    /// <summary>Wires the conventional Global.asax handlers (Application_Start, ...).</summary>
    public static void AutoWireApplicationEvents(object application)
    {
        foreach (var mapping in ApplicationEventMap)
        {
            var method = FindMethod(application.GetType(), mapping.Key);
            if (method == null) continue;
            var eventInfo = FindEvent(application.GetType(), mapping.Value);
            if (eventInfo == null) continue;
            eventInfo.AddEventHandler(application, CreateAdapter(eventInfo.EventHandlerType, method, application));
        }
    }

    private static string NormalizeEventName(string eventName)
    {
        if (string.IsNullOrEmpty(eventName)) return eventName;
        return eventName.StartsWith("On", StringComparison.Ordinal) ? eventName[2..] : eventName;
    }

    private static EventInfo FindEvent(Type type, string eventName)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            var eventInfo = current.GetEvent(eventName,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (eventInfo != null) return eventInfo;
        }
        return null;
    }

    private static MethodInfo FindMethod(Type type, string methodName)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            var method = current.GetMethod(methodName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (method != null) return method;
        }
        return null;
    }

    private static Delegate CreateAdapter(Type handlerType, MethodInfo method, object instance)
    {
        var invoke = handlerType.GetMethod("Invoke");
        var parameters = invoke.GetParameters()
            .Select((p, i) => Expression.Parameter(p.ParameterType, "p" + i))
            .ToArray();

        Expression call;
        var methodParameters = method.GetParameters();
        if (methodParameters.Length == 0)
        {
            call = Expression.Call(Expression.Constant(instance), method);
        }
        else
        {
            var arguments = new List<Expression>();
            for (var i = 0; i < methodParameters.Length; i++)
            {
                Expression argument = i < parameters.Length
                    ? parameters[i]
                    : Expression.Constant(null, methodParameters[i].ParameterType);
                arguments.Add(Expression.Convert(argument, methodParameters[i].ParameterType));
            }
            call = Expression.Call(Expression.Constant(instance), method, arguments);
        }

        return Expression.Lambda(handlerType, call, parameters).Compile();
    }
}

/// <summary>
/// Creates server control instances at runtime for custom tag prefixes whose
/// types are not known when markup is compiled.
/// </summary>
public static class ControlFactory
{
    public static Control Create(string tagPrefix, string tagName)
    {
        var coreAssembly = typeof(Control).Assembly;
        var knownNamespaces = new[]
        {
            "System.Web.UI.WebControls",
            "System.Web.UI.HtmlControls",
            "System.Web.UI",
        };

        foreach (var ns in knownNamespaces)
        {
            var type = coreAssembly.GetType(ns + "." + tagName);
            if (type != null && typeof(Control).IsAssignableFrom(type))
                return (Control)Activator.CreateInstance(type);
        }

        // Search all loaded assemblies for a matching control type.
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type;
            try { type = assembly.GetTypes().FirstOrDefault(t => t.Name == tagName && typeof(Control).IsAssignableFrom(t)); }
            catch (ReflectionTypeLoadException) { continue; }
            if (type != null) return (Control)Activator.CreateInstance(type);
        }

        throw new HttpException(
            $"Could not resolve control '{tagPrefix}:{tagName}'. Check the @ Register directive.");
    }
}
