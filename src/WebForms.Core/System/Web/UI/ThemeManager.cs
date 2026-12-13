using WebForms.Compilation;

namespace System.Web.UI;

/// <summary>
/// Applies .skin files from App_Theme/{theme}/ to the control tree (classic
/// ASP.NET themes: skin properties override markup properties).
/// </summary>
internal static class ThemeManager
{
    internal sealed class SkinDefinition
    {
        public string ControlName { get; set; }
        public string SkinId { get; set; }
        public List<(string Name, string Value)> Attributes { get; } = new();
    }

    private sealed class CachedTheme
    {
        public List<SkinDefinition> Skins;
        public DateTime Stamp;
    }

    private static readonly object Sync = new();
    private static readonly Dictionary<string, CachedTheme> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void ApplyTheme(Control root, string theme, string siteRoot)
    {
        var skins = LoadSkins(theme, siteRoot);
        if (skins == null) return;

        ApplyRecursive(root, skins);
    }

    private static void ApplyRecursive(Control control, List<SkinDefinition> skins)
    {
        var definition = FindSkin(control, skins);
        if (definition != null)
        {
            foreach (var (name, value) in definition.Attributes)
            {
                if (string.Equals(name, "runat", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "id", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "SkinID", StringComparison.OrdinalIgnoreCase))
                    continue;

                var property = control.GetType().GetProperty(name,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.IgnoreCase);
                if (property != null && property.CanWrite)
                    ControlPropertySetter.Set(control, name, value);
                else
                    ControlPropertySetter.AddAttribute(control, name, value);
            }
        }

        foreach (var child in control.ChildrenSnapshot()) ApplyRecursive(child, skins);
    }

    private static SkinDefinition FindSkin(Control control, List<SkinDefinition> skins)
    {
        var skinId = control.SkinID ?? "";
        var controlName = control.GetType().Name;

        // Walk the type hierarchy so skins can target base control types.
        for (var type = control.GetType(); type != null; type = type.BaseType)
        {
            foreach (var skin in skins)
            {
                if (string.Equals(skin.ControlName, type.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(skin.SkinId ?? "", skinId, StringComparison.Ordinal))
                    return skin;
            }
        }

        return null;
    }

    private static List<SkinDefinition> LoadSkins(string theme, string siteRoot)
    {
        if (string.IsNullOrEmpty(theme) || string.IsNullOrEmpty(siteRoot)) return null;

        var themeDirectory = Path.Combine(siteRoot, "App_Theme", theme);
        if (!Directory.Exists(themeDirectory)) return null;

        var stamp = Directory.GetFiles(themeDirectory, "*.skin")
            .Select(File.GetLastWriteTimeUtc)
            .DefaultIfEmpty(DateTime.MinValue)
            .Max();

        lock (Sync)
        {
            if (Cache.TryGetValue(theme, out var cached) && cached.Stamp == stamp)
                return cached.Skins;

            var skins = new List<SkinDefinition>();
            foreach (var file in Directory.GetFiles(themeDirectory, "*.skin"))
            {
                var document = AspxParser.Parse(File.ReadAllText(file));
                CollectSkins(document.Content, skins);
            }

            Cache[theme] = new CachedTheme { Skins = skins, Stamp = stamp };
            return skins;
        }
    }

    private static void CollectSkins(IEnumerable<MarkupNode> nodes, List<SkinDefinition> skins)
    {
        foreach (var node in nodes)
        {
            if (node is not ElementNode element) continue;

            var definition = new SkinDefinition
            {
                ControlName = element.Name,
                SkinId = element.FindAttribute("SkinID")?.Value?.LiteralText ?? "",
            };

            foreach (var attribute in element.Attributes)
                definition.Attributes.Add((attribute.Name, attribute.Value?.LiteralText ?? ""));

            skins.Add(definition);
        }
    }
}
