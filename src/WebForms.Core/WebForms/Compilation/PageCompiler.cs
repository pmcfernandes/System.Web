using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Web;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace WebForms.Compilation;

internal sealed class CompiledPage
{
    public Type PageType { get; set; }
    public Type MasterType { get; set; }
    public string VirtualPath { get; set; }
    public Assembly Assembly { get; set; }
}

/// <summary>
/// Compiles .aspx markup and codebehind into page classes at runtime using
/// Roslyn — the equivalent of ASP.NET's dynamic page compilation.
/// </summary>
internal static class PageCompiler
{
    private sealed class CacheEntry
    {
        public string Stamp;
        public CompiledPage Page;
        public List<string> Files;
    }

    private static readonly object Sync = new();
    private static readonly Dictionary<string, CacheEntry> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, List<MetadataReference>> ReferenceCache = new(StringComparer.OrdinalIgnoreCase);

    private static string _siteRoot;

    public static void Configure(string siteRoot)
    {
        lock (Sync) _siteRoot = siteRoot;
    }

    /// <summary>
    /// Compiles (or returns from cache) the page class for a virtual path.
    /// The cache is invalidated whenever any source file changes on disk.
    /// </summary>
    public static CompiledPage GetPage(string virtualPath, string physicalPath)
    {
        lock (Sync)
        {
            if (_siteRoot == null) _siteRoot = Path.GetDirectoryName(physicalPath);

            if (Cache.TryGetValue(virtualPath, out var entry))
            {
                var stamp = ComputeStamp(entry.Files);
                if (stamp == entry.Stamp) return entry.Page;
            }

            var files = new List<string>();
            var compiled = CompileCore(virtualPath, physicalPath, files);
            Cache[virtualPath] = new CacheEntry
            {
                Stamp = ComputeStamp(files),
                Page = compiled,
                Files = files,
            };
            return compiled;
        }
    }

    private static string ComputeStamp(List<string> files) =>
        string.Join("|", files.Select(f =>
            f + ":" + (File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks.ToString() : "0")));

    // ------------------------------------------------------------------
    // Compilation
    // ------------------------------------------------------------------

    private sealed class PageUnit
    {
        public string VirtualPath;
        public string PhysicalPath;
        public AspxDocument Document;
        public string Inherits;
        public string CodebehindPath;
    }

    private static CompiledPage CompileCore(string virtualPath, string physicalPath, List<string> files)
    {
        // Parse the page and its master chain.
        var units = new List<PageUnit>();
        var currentVirtualPath = virtualPath;
        var currentPhysicalPath = physicalPath;

        while (currentPhysicalPath != null)
        {
            if (!File.Exists(currentPhysicalPath))
                throw new HttpException(404, $"A página '{currentVirtualPath}' não existe.");

            files.Add(currentPhysicalPath);
            var markup = File.ReadAllText(currentPhysicalPath);
            var document = AspxParser.Parse(markup);
            var directive = document.FindDirective("Page") ?? document.FindDirective("Master");

            var unit = new PageUnit
            {
                VirtualPath = currentVirtualPath,
                PhysicalPath = currentPhysicalPath,
                Document = document,
                Inherits = directive?["Inherits"],
            };

            var codebehind = directive?["Codebehind"] ?? directive?["CodeFile"];
            if (!string.IsNullOrEmpty(codebehind))
            {
                var codebehindPath = Path.Combine(Path.GetDirectoryName(currentPhysicalPath),
                    codebehind.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(codebehindPath))
                {
                    unit.CodebehindPath = codebehindPath;
                    files.Add(codebehindPath);
                }
                else if (!string.IsNullOrEmpty(unit.Inherits))
                {
                    throw new HttpException(
                        $"O codebehind '{codebehind}' referenciado por '{currentVirtualPath}' não foi encontrado.");
                }
            }

            units.Add(unit);

            var masterFile = directive?["MasterPageFile"];
            if (!string.IsNullOrEmpty(masterFile))
            {
                currentVirtualPath = masterFile.StartsWith("~/", StringComparison.Ordinal)
                    ? masterFile[1..]
                    : masterFile;
                currentPhysicalPath = Path.Combine(_siteRoot,
                    currentVirtualPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            }
            else
            {
                currentPhysicalPath = null;
            }
        }

        // Generate sources. units[0] is the page, following entries are masters.
        var syntaxTrees = new List<SyntaxTree>();
        Type pageGeneratedType = null;
        Type masterGeneratedType = null;
        string pageGeneratedName = null;
        string masterGeneratedName = null;

        for (var i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var isMaster = i > 0;
            var generatedName = MakeGeneratedTypeName(unit.VirtualPath);
            if (i == 0) pageGeneratedName = generatedName;
            else if (i == 1) masterGeneratedName = generatedName;

            var includePartial = unit.CodebehindPath != null && !string.IsNullOrEmpty(unit.Inherits);

            if (includePartial)
            {
                syntaxTrees.Add(CSharpSyntaxTree.ParseText(
                    SourceText.From(File.ReadAllText(unit.CodebehindPath), Encoding.UTF8),
                    path: unit.CodebehindPath));
            }

            var generator = new PageGenerator(unit.Document, new GenerationOptions
            {
                VirtualPath = unit.VirtualPath,
                IsMaster = isMaster,
                Inherits = unit.Inherits,
                IncludePartialDesigner = includePartial,
                GeneratedTypeName = generatedName,
            });

            var source = generator.Generate();
            syntaxTrees.Add(CSharpSyntaxTree.ParseText(
                SourceText.From(source, Encoding.UTF8),
                path: unit.VirtualPath + ".g.cs"));

            // Dump generated sources for diagnostics (like ASP.NET's
            // Temporary ASP.NET Files).
            var debugDirectory = Path.Combine(Path.GetTempPath(), "webforms-generated");
            Directory.CreateDirectory(debugDirectory);
            File.WriteAllText(Path.Combine(debugDirectory, generatedName + ".g.cs"), source);
        }

        var references = GetReferences();
        var compilation = CSharpCompilation.Create(
            assemblyName: "WebFormsPages_" + Guid.NewGuid().ToString("N"),
            syntaxTrees: syntaxTrees,
            references: references,
            options: new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release));

        var errors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        if (errors.Count > 0)
        {
            var message = new StringBuilder();
            message.AppendLine($"Erros de compilação em '{virtualPath}':");
            foreach (var error in errors.Take(15))
            {
                var location = error.Location.GetLineSpan();
                message.AppendLine(
                    $"  {location.Path}({location.StartLinePosition.Line + 1},{location.StartLinePosition.Character + 1}): {error.GetMessage()}");
            }
            throw new HttpException(message.ToString());
        }

        var assemblyLoadContext = new AssemblyLoadContext(
            "WebFormsPages_" + Guid.NewGuid().ToString("N"), isCollectible: true);

        using var stream = new MemoryStream();
        compilation.Emit(stream);
        stream.Position = 0;
        var assembly = assemblyLoadContext.LoadFromStream(stream);

        pageGeneratedType = assembly.GetType("WebForms.GeneratedPages." + pageGeneratedName, throwOnError: true);
        masterGeneratedType = masterGeneratedName == null
            ? null
            : assembly.GetType("WebForms.GeneratedPages." + masterGeneratedName, throwOnError: true);

        return new CompiledPage
        {
            PageType = pageGeneratedType,
            MasterType = masterGeneratedType,
            VirtualPath = virtualPath,
            Assembly = assembly,
        };
    }

    private static string MakeGeneratedTypeName(string virtualPath)
    {
        var builder = new StringBuilder("__wf_");
        foreach (var ch in virtualPath)
            builder.Append(char.IsLetterOrDigit(ch) ? ch : '_');
        builder.Append('_');
        builder.Append(unchecked((uint)virtualPath.GetHashCode()).ToString("X8"));
        return builder.ToString();
    }

    // ------------------------------------------------------------------
    // References
    // ------------------------------------------------------------------

    private static List<MetadataReference> GetReferences()
    {
        if (ReferenceCache.TryGetValue(_siteRoot, out var cached)) return cached;

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrEmpty(trusted))
            foreach (var path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                paths.Add(path);

        paths.Add(typeof(System.Web.UI.Control).Assembly.Location);

        var binDirectory = Path.Combine(_siteRoot, "bin");
        if (Directory.Exists(binDirectory))
            foreach (var dll in Directory.GetFiles(binDirectory, "*.dll"))
                paths.Add(dll);

        var references = paths
            .Where(File.Exists)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

        ReferenceCache[_siteRoot] = references;
        return references;
    }
}
