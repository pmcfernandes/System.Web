using System.Collections;
using System.Reflection;
using System.Web.UI;

namespace WebForms.Compilation;

internal sealed class ResolvedControlType
{
    public string ClrTypeExpression { get; set; }
    public string CtorExpression { get; set; }
    public Type RuntimeType { get; set; }
    public bool IsHtmlControl { get; set; }
    public bool IsNonControl { get; set; }
    public bool RequiresInitialization { get; set; }
}

internal sealed class UserControlRegistration
{
    public string GeneratedTypeName { get; set; }
    public string Inherits { get; set; }
}

internal enum AttributeKind { Property, HtmlAttribute, Invalid }

internal readonly struct AttributeMapping
{
    public AttributeMapping(AttributeKind kind, string targetName)
    {
        Kind = kind;
        TargetName = targetName;
    }

    public AttributeKind Kind { get; }
    public string TargetName { get; }
}

/// <summary>
/// Maps markup tags and attributes to CLR control types, properties and
/// events. Types are resolved against the loaded framework assemblies so the
/// generator can validate properties at compile time.
/// </summary>
internal static class ControlTypeResolver
{
    private static readonly Assembly CoreAssembly = typeof(Control).Assembly;

    private static readonly string[] AspNamespaces =
    {
        "System.Web.UI.WebControls",
        "System.Web.UI",
        "System.Web.UI.HtmlControls",
    };

    private static readonly Dictionary<string, string> HtmlTagMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["form"] = "System.Web.UI.HtmlControls.HtmlForm",
        ["a"] = "System.Web.UI.HtmlControls.HtmlAnchor",
        ["img"] = "System.Web.UI.HtmlControls.HtmlImage",
        ["title"] = "System.Web.UI.HtmlControls.HtmlTitle",
        ["input"] = "System.Web.UI.HtmlControls.HtmlInputText",
    };

    private static readonly Dictionary<string, string> InputTypeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["text"] = "System.Web.UI.HtmlControls.HtmlInputText",
        ["password"] = "System.Web.UI.HtmlControls.HtmlInputPassword",
        ["hidden"] = "System.Web.UI.HtmlControls.HtmlInputHidden",
        ["submit"] = "System.Web.UI.HtmlControls.HtmlInputSubmit",
        ["button"] = "System.Web.UI.HtmlControls.HtmlInputButton",
        ["reset"] = "System.Web.UI.HtmlControls.HtmlInputReset",
        ["checkbox"] = "System.Web.UI.HtmlControls.HtmlInputCheckBox",
        ["radio"] = "System.Web.UI.HtmlControls.HtmlInputCheckBox",
    };

    private static readonly HashSet<string> ClientAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "class", "style", "title", "tabindex", "accesskey", "align", "valign", "nowrap",
        "lang", "dir", "colspan", "rowspan", "border", "cellpadding", "cellspacing",
        "alt", "href", "target", "src", "type", "name", "rel", "content", "http-equiv",
    };

    public static ResolvedControlType Resolve(ElementNode element, IReadOnlyList<RegisterDirective> registers,
        IReadOnlyDictionary<string, UserControlRegistration> userControls = null)
    {
        if (!element.RunAtServer)
            return new ResolvedControlType { IsHtmlControl = true };

        var name = element.Name;
        var prefix = element.Prefix;

        // 0. User controls registered with Src="~/..." (compiled .ascx).
        if (userControls != null)
        {
            var key = (prefix + ":" + name).ToLowerInvariant();
            if (userControls.TryGetValue(key, out var registration))
            {
                return new ResolvedControlType
                {
                    ClrTypeExpression = registration.Inherits != null
                        ? "global::" + registration.Inherits
                        : "global::System.Web.UI.UserControl",
                    CtorExpression =
                        $"new global::WebForms.GeneratedPages.{registration.GeneratedTypeName}()",
                    RuntimeType = registration.Inherits != null ? FindTypeByName(registration.Inherits) : null,
                    RequiresInitialization = true,
                };
            }
        }

        // 1. asp: tags in the core framework.
        if (string.IsNullOrEmpty(prefix) || string.Equals(prefix, "asp", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var ns in AspNamespaces)
            {
                var type = CoreAssembly.GetType(ns + "." + name);
                if (type != null)
                {
                    return new ResolvedControlType
                    {
                        ClrTypeExpression = "global::" + type.FullName,
                        CtorExpression = $"new global::{type.FullName}()",
                        RuntimeType = type,
                        IsNonControl = !typeof(Control).IsAssignableFrom(type),
                    };
                }
            }
        }

        // 2. HTML server controls.
        if (string.IsNullOrEmpty(prefix))
        {
            var isHtmlTag = element.FindAttribute("runat") != null;
            if (isHtmlTag)
            {
                var typeName = ResolveHtmlType(element, name);
                var htmlType = CoreAssembly.GetType(typeName);
                return new ResolvedControlType
                {
                    ClrTypeExpression = "global::" + typeName,
                    CtorExpression = $"new global::{typeName}()",
                    RuntimeType = htmlType,
                    IsHtmlControl = true,
                };
            }
        }

        // 3. Registered custom tags.
        var register = registers?.FirstOrDefault(r =>
                           string.Equals(r.TagPrefix, prefix, StringComparison.OrdinalIgnoreCase) &&
                           (string.IsNullOrEmpty(r.TagName) ||
                            string.Equals(r.TagName, name, StringComparison.OrdinalIgnoreCase)))
                       ?? registers?.FirstOrDefault(r =>
                           string.Equals(r.TagPrefix, prefix, StringComparison.OrdinalIgnoreCase));

        if (register?.Namespace != null)
        {
            var fullName = register.Namespace + "." + name;
            var runtimeType = FindTypeByName(fullName);
            return new ResolvedControlType
            {
                ClrTypeExpression = runtimeType != null ? "global::" + runtimeType.FullName : "global::" + fullName,
                CtorExpression = runtimeType != null
                    ? $"new global::{runtimeType.FullName}()"
                    : $"global::System.Web.UI.ControlFactory.Create({Quote(prefix)}, {Quote(name)})",
                RuntimeType = runtimeType,
            };
        }

        // 4. Unknown prefix: runtime factory fallback.
        var fallbackType = FindTypeByName(name);
        return new ResolvedControlType
        {
            ClrTypeExpression = fallbackType != null ? "global::" + fallbackType.FullName : "global::System.Web.UI.Control",
            CtorExpression = $"global::System.Web.UI.ControlFactory.Create({Quote(prefix)}, {Quote(name)})",
            RuntimeType = fallbackType,
            IsNonControl = fallbackType != null && !typeof(Control).IsAssignableFrom(fallbackType),
        };
    }

    private static string ResolveHtmlType(ElementNode element, string name)
    {
        if (string.Equals(name, "input", StringComparison.OrdinalIgnoreCase))
        {
            var typeAttribute = element.FindAttribute("type")?.Value?.LiteralText;
            if (typeAttribute != null && InputTypeMap.TryGetValue(typeAttribute, out var mapped))
                return mapped;
            return "System.Web.UI.HtmlControls.HtmlInputText";
        }

        return HtmlTagMap.TryGetValue(name, out var typeName)
            ? typeName
            : "System.Web.UI.HtmlControls.HtmlGenericControl";
    }

    private static Type FindTypeByName(string fullName)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type;
            try { type = assembly.GetType(fullName, throwOnError: false); }
            catch (ReflectionTypeLoadException) { continue; }
            if (type != null) return type;
        }
        return null;
    }

    /// <summary>Detects property elements such as &lt;ItemTemplate&gt; or &lt;Columns&gt;.</summary>
    public static bool IsPropertyElement(ElementNode element, ResolvedControlType parent,
        out string propertyName)
    {
        propertyName = null;
        if (parent?.RuntimeType == null) return false;

        propertyName = GetPropertyName(element);
        var property = parent.RuntimeType.GetProperty(propertyName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (property == null) return false;

        return typeof(ITemplate).IsAssignableFrom(property.PropertyType) ||
               IsCollectionProperty(property);
    }

    public static string GetPropertyName(ElementNode element)
    {
        var name = element.Name;
        var dot = name.LastIndexOf('.');
        return dot < 0 ? name : name[(dot + 1)..];
    }

    public static bool IsCollectionProperty(PropertyInfo property) =>
        typeof(IEnumerable).IsAssignableFrom(property.PropertyType) &&
        property.PropertyType != typeof(string) &&
        property.PropertyType.GetMethods().Any(m =>
            m.Name == "Add" && m.GetParameters().Length == 1);

    /// <summary>Default collection used when a non-control child (e.g. ListItem) is nested directly.</summary>
    public static string GetDefaultCollectionProperty(ResolvedControlType parent)
    {
        var type = parent?.RuntimeType;
        if (type == null) return null;

        foreach (var candidate in new[] { "Items", "Columns", "Nodes" })
        {
            var property = type.GetProperty(candidate,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property != null && IsCollectionProperty(property)) return property.Name;
        }

        return null;
    }

    /// <summary>Detects server event attributes such as OnClick="Button1_Click".</summary>
    public static bool IsServerEventName(string name, ResolvedControlType type, out string eventName)
    {
        eventName = null;
        if (name.Length < 3 || !name.StartsWith("On", StringComparison.Ordinal) || !char.IsUpper(name[2]))
            return false;

        var candidate = name[2..];

        if (type.RuntimeType != null)
        {
            // A property with the same name wins (e.g. OnClientClick).
            var property = type.RuntimeType.GetProperty(name,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property != null) return false;

            var eventInfo = type.RuntimeType.GetEvent(candidate,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (eventInfo == null) return false;
        }

        eventName = candidate;
        return true;
    }

    public static AttributeMapping MapAttribute(ResolvedControlType type, string name)
    {
        if (type.RuntimeType != null)
        {
            if (type.IsHtmlControl)
                return new AttributeMapping(AttributeKind.HtmlAttribute, name);

            var property = type.RuntimeType.GetProperty(name,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property != null && property.CanWrite)
                return new AttributeMapping(AttributeKind.Property, property.Name);

            if (string.Equals(name, "class", StringComparison.OrdinalIgnoreCase))
            {
                var cssClass = type.RuntimeType.GetProperty("CssClass",
                    BindingFlags.Public | BindingFlags.Instance);
                if (cssClass != null) return new AttributeMapping(AttributeKind.Property, "CssClass");
            }

            if (ClientAttributes.Contains(name) ||
                (name.StartsWith("on", StringComparison.OrdinalIgnoreCase) && !char.IsUpper(name[2])))
                return new AttributeMapping(AttributeKind.HtmlAttribute, name.ToLowerInvariant());

            return new AttributeMapping(AttributeKind.Invalid, name);
        }

        return char.IsUpper(name.FirstOrDefault())
            ? new AttributeMapping(AttributeKind.Property, name)
            : new AttributeMapping(AttributeKind.HtmlAttribute, name);
    }

    private static string Quote(string value) =>
        "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
