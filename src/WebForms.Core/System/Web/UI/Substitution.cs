using System.Reflection;
using System.Text.RegularExpressions;

namespace System.Web.UI;

/// <summary>
/// An output-cache-safe content region. Renders a marker that the host
/// replaces on every request (even for cached pages) by invoking a static
/// method of the page class — like the classic <c>Substitution</c> control.
/// </summary>
public class Substitution : Control
{
    internal const string MarkerPrefix = "__WF_SUBSTITUTION__";

    /// <summary>Name of a static string method on the page (optionally taking an HttpContext).</summary>
    public string MethodName { get; set; }

    protected internal override void Render(HtmlTextWriter writer) =>
        writer.Write(MarkerPrefix + (MethodName ?? "") + "__");
}

/// <summary>Resolves Substitution markers in rendered output.</summary>
internal static class SubstitutionResolver
{
    private static readonly Regex Marker =
        new(Substitution.MarkerPrefix + @"(?<m>[A-Za-z_]\w*)__", RegexOptions.Compiled);

    public static string Resolve(string html, Type pageType)
    {
        if (string.IsNullOrEmpty(html) || pageType == null ||
            html.IndexOf(Substitution.MarkerPrefix, StringComparison.Ordinal) < 0)
            return html;

        return Marker.Replace(html, match =>
        {
            try
            {
                var method = pageType.GetMethod(match.Groups["m"].Value,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                    BindingFlags.FlattenHierarchy);
                if (method == null) return match.Value;

                var result = method.GetParameters().Length == 0
                    ? method.Invoke(null, null)
                    : method.Invoke(null, new object[] { HttpContext.Current });

                return Convert.ToString(result) ?? "";
            }
            catch (Exception)
            {
                return match.Value;
            }
        });
    }
}
