using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Web;
using System.Web.UI;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace WebForms.Compilation;

internal sealed class CompiledPage
{
    public Type PageType { get; set; }
    public List<Type> MasterTypes { get; set; } = new();
    public string VirtualPath { get; set; }
    public Assembly Assembly { get; set; }
    public OutputCacheSettings OutputCache { get; set; }
}

internal sealed class OutputCacheSettings
{
    public int Duration { get; set; }
    public string VaryByParam { get; set; } = "none";

    /// <summary>Semicolon-separated request headers that vary the cache.</summary>
    public string VaryByHeader { get; set; }

    /// <summary>Semicolon-separated control IDs whose values vary the cache.</summary>
    public string VaryByControl { get; set; }

    /// <summary>File that invalidates the cached output when it changes.</summary>
    public string Dependency { get; set; }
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
        public bool IsMaster;
        public bool IsUserControl;
    }

    private static PageUnit ParseUnit(string unitVirtualPath, string unitPhysicalPath,
        List<string> files, bool isMaster, bool isUserControl)
    {
        if (!File.Exists(unitPhysicalPath))
            throw new HttpException(404, $"Page '{unitVirtualPath}' does not exist.");

        files.Add(unitPhysicalPath);
        var markup = File.ReadAllText(unitPhysicalPath);
        var document = AspxParser.Parse(markup);
        var directive = document.FindDirective("Page") ?? document.FindDirective("Master")
                        ?? document.FindDirective("Control");

        var unit = new PageUnit
        {
            VirtualPath = unitVirtualPath,
            PhysicalPath = unitPhysicalPath,
            Document = document,
            Inherits = directive?["Inherits"],
            IsMaster = isMaster,
            IsUserControl = isUserControl,
        };

        var codebehind = directive?["Codebehind"] ?? directive?["CodeFile"];
        if (!string.IsNullOrEmpty(codebehind))
        {
            var codebehindPath = Path.Combine(Path.GetDirectoryName(unitPhysicalPath),
                codebehind.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(codebehindPath))
            {
                unit.CodebehindPath = codebehindPath;
                files.Add(codebehindPath);
            }
            else if (!string.IsNullOrEmpty(unit.Inherits))
            {
                throw new HttpException(
                    $"The codebehind '{codebehind}' referenced by '{unitVirtualPath}' was not found.");
            }
        }

        return unit;
    }

    private static string ToPhysicalPath(string virtualPath) =>
        Path.Combine(_siteRoot,
            virtualPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    private static CompiledPage CompileCore(string virtualPath, string physicalPath, List<string> files)
    {
        // Parse the page and its master chain.
        var units = new List<PageUnit>();
        var currentVirtualPath = virtualPath;
        var currentPhysicalPath = physicalPath;
        var isMaster = false;

        while (currentPhysicalPath != null)
        {
            var unit = ParseUnit(currentVirtualPath, currentPhysicalPath, files,
                isMaster, isUserControl: false);
            units.Add(unit);

            var directive = unit.Document.FindDirective("Page") ?? unit.Document.FindDirective("Master");
            var masterVirtual = directive?["MasterPageFile"];
            if (!string.IsNullOrEmpty(masterVirtual))
            {
                currentVirtualPath = masterVirtual.StartsWith("~/", StringComparison.Ordinal)
                    ? masterVirtual[1..]
                    : masterVirtual;
                currentPhysicalPath = ToPhysicalPath(currentVirtualPath);
                isMaster = true;
            }
            else
            {
                currentPhysicalPath = null;
            }
        }

        // Discover user controls registered with Src="~/...".ascx (recursively).
        for (var scan = 0; scan < units.Count; scan++)
        {
            foreach (var register in units[scan].Document.Registers)
            {
                if (string.IsNullOrEmpty(register.Src)) continue;

                var srcVirtual = NormalizeVirtualPath(register.Src);
                if (units.Any(u => string.Equals(u.VirtualPath, srcVirtual, StringComparison.OrdinalIgnoreCase)))
                    continue;

                units.Add(ParseUnit(srcVirtual, ToPhysicalPath(srcVirtual), files,
                    isMaster: false, isUserControl: true));
            }
        }

        // Map registered tag names to user control types.
        var userControls = new Dictionary<string, UserControlRegistration>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units.Where(u => u.IsUserControl))
        {
            var registration = new UserControlRegistration
            {
                GeneratedTypeName = MakeGeneratedTypeName(unit.VirtualPath),
                Inherits = unit.Inherits,
            };

            foreach (var register in units.SelectMany(u => u.Document.Registers))
            {
                if (string.IsNullOrEmpty(register.Src) || string.IsNullOrEmpty(register.TagName)) continue;
                if (!string.Equals(NormalizeVirtualPath(register.Src), unit.VirtualPath,
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                userControls[(register.TagPrefix + ":" + register.TagName).ToLowerInvariant()] = registration;
            }
        }

        // Generate sources. units[0] is the page, following entries are its
        // master chain, then user controls.
        var syntaxTrees = new List<SyntaxTree>();
        string pageGeneratedName = null;
        var masterGeneratedNames = new List<string>();

        foreach (var unit in units)
        {
            var generatedName = MakeGeneratedTypeName(unit.VirtualPath);
            if (unit == units[0]) pageGeneratedName = generatedName;
            else if (unit.IsMaster) masterGeneratedNames.Add(generatedName);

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
                IsMaster = unit.IsMaster,
                IsUserControl = unit.IsUserControl,
                Inherits = unit.Inherits,
                IncludePartialDesigner = includePartial,
                GeneratedTypeName = generatedName,
                UserControls = userControls,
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
            message.AppendLine($"Compilation errors in '{virtualPath}':");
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

        var pageGeneratedType = assembly.GetType("WebForms.GeneratedPages." + pageGeneratedName, throwOnError: true);
        var masterTypes = masterGeneratedNames
            .Select(name => assembly.GetType("WebForms.GeneratedPages." + name, throwOnError: true))
            .ToList();

        // <%@ OutputCache %> of the page (units[0]).
        OutputCacheSettings outputCache = null;
        var outputCacheDirective = units[0].Document.FindDirective("OutputCache");
        if (outputCacheDirective != null &&
            int.TryParse(outputCacheDirective["Duration"], out var duration) && duration > 0)
        {
            outputCache = new OutputCacheSettings
            {
                Duration = duration,
                VaryByParam = outputCacheDirective["VaryByParam"] ?? "none",
                VaryByHeader = outputCacheDirective["VaryByHeader"],
                VaryByControl = outputCacheDirective["VaryByControl"],
                Dependency = outputCacheDirective["Dependency"],
            };
        }

        return new CompiledPage
        {
            PageType = pageGeneratedType,
            MasterTypes = masterTypes,
            VirtualPath = virtualPath,
            Assembly = assembly,
            OutputCache = outputCache,
        };
    }

    private static string NormalizeVirtualPath(string virtualPath) =>
        virtualPath.StartsWith("~/", StringComparison.Ordinal) ? virtualPath[1..] : virtualPath;

    /// <summary>Builds the Roslyn reference set ahead of the first request.</summary>
    public static void WarmUp()
    {
        lock (Sync)
        {
            try { GetReferences(); }
            catch { /* reported on first real compilation */ }
        }
    }

    /// <summary>
    /// Precompiles every page in the site (classic batch compilation), so the
    /// first requests do not pay the compilation cost. Returns the number of
    /// pages compiled.
    /// </summary>
    public static int PrecompileAll(string siteRoot)
    {
        var compiled = 0;
        foreach (var file in Directory.GetFiles(siteRoot, "*.aspx", SearchOption.AllDirectories))
        {
            var separator = Path.DirectorySeparatorChar;
            if (file.Contains($"{separator}bin{separator}") ||
                file.Contains($"{separator}obj{separator}"))
                continue;

            var virtualPath = "/" + Path.GetRelativePath(siteRoot, file)
                .Replace(Path.DirectorySeparatorChar, '/');
            try
            {
                GetPage(virtualPath, file);
                compiled++;
            }
            catch (Exception ex)
            {
                WebFormsErrorLog.Log(ex, virtualPath);
            }
        }

        return compiled;
    }

    // ------------------------------------------------------------------
    // Global.asax
    // ------------------------------------------------------------------

    /// <summary>
    /// Compiles Global.asax and creates the application instance. Returns null
    /// when the site has no Global.asax.
    /// </summary>
    public static HttpApplication GetApplication(string siteRoot)
    {
        lock (Sync)
        {
            _siteRoot = siteRoot;
            var physicalPath = Path.Combine(siteRoot, "Global.asax");
            if (!File.Exists(physicalPath)) return null;

            var files = new List<string> { physicalPath };
            var document = AspxParser.Parse(File.ReadAllText(physicalPath));
            var directive = document.FindDirective("Application");
            var inherits = directive?["Inherits"];

            var syntaxTrees = new List<SyntaxTree>();
            var codebehind = directive?["Codebehind"] ?? directive?["CodeFile"];
            if (!string.IsNullOrEmpty(codebehind))
            {
                var codebehindPath = Path.Combine(siteRoot,
                    codebehind.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(codebehindPath))
                    throw new HttpException(
                        $"The codebehind '{codebehind}' referenced by 'Global.asax' was not found.");

                files.Add(codebehindPath);
                syntaxTrees.Add(CSharpSyntaxTree.ParseText(
                    SourceText.From(File.ReadAllText(codebehindPath), Encoding.UTF8),
                    path: codebehindPath));
            }

            var scripts = string.Join("\n", document.ServerScripts);
            var source = new StringBuilder();
            source.AppendLine("// <auto-generated> generated by WebForms.Core </auto-generated>");
            source.AppendLine("#nullable disable");
            source.AppendLine("#pragma warning disable");
            source.AppendLine("using System;");
            source.AppendLine("using System.Web;");
            source.AppendLine();

            string generatedTypeName;
            if (!string.IsNullOrEmpty(inherits))
            {
                generatedTypeName = null;
                var lastDot = inherits.LastIndexOf('.');
                var namespaceName = lastDot < 0 ? null : inherits[..lastDot];
                var className = lastDot < 0 ? inherits : inherits[(lastDot + 1)..];

                if (!string.IsNullOrEmpty(namespaceName))
                {
                    source.AppendLine($"namespace {namespaceName}");
                    source.AppendLine("{");
                    source.AppendLine($"    public partial class {className}");
                    source.AppendLine("    {");
                    source.AppendLine(Indent(scripts, "        "));
                    source.AppendLine("    }");
                    source.AppendLine("}");
                }
                else
                {
                    source.AppendLine($"public partial class {className}");
                    source.AppendLine("{");
                    source.AppendLine(Indent(scripts, "    "));
                    source.AppendLine("}");
                }
            }
            else
            {
                generatedTypeName = "__wf_global_asax";
                source.AppendLine("namespace WebForms.GeneratedPages");
                source.AppendLine("{");
                source.AppendLine($"    public sealed class {generatedTypeName} : global::System.Web.HttpApplication");
                source.AppendLine("    {");
                source.AppendLine(Indent(scripts, "        "));
                source.AppendLine("    }");
                source.AppendLine("}");
            }

            syntaxTrees.Add(CSharpSyntaxTree.ParseText(
                SourceText.From(source.ToString(), Encoding.UTF8),
                path: "Global.asax.g.cs"));

            var compilation = CSharpCompilation.Create(
                assemblyName: "WebFormsGlobal_" + Guid.NewGuid().ToString("N"),
                syntaxTrees: syntaxTrees,
                references: GetReferences(),
                options: new CSharpCompilationOptions(
                    OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release));

            var errors = compilation.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .ToList();
            if (errors.Count > 0)
            {
                var message = new StringBuilder();
                message.AppendLine("Compilation errors in 'Global.asax':");
                foreach (var error in errors.Take(15))
                {
                    var location = error.Location.GetLineSpan();
                    message.AppendLine(
                        $"  {location.Path}({location.StartLinePosition.Line + 1},{location.StartLinePosition.Character + 1}): {error.GetMessage()}");
                }
                throw new HttpException(message.ToString());
            }

            var assemblyLoadContext = new AssemblyLoadContext(
                "WebFormsGlobal_" + Guid.NewGuid().ToString("N"), isCollectible: true);
            using var stream = new MemoryStream();
            compilation.Emit(stream);
            stream.Position = 0;
            var assembly = assemblyLoadContext.LoadFromStream(stream);

            var type = assembly.GetType(generatedTypeName ?? inherits, throwOnError: true);
            var application = (HttpApplication)Activator.CreateInstance(type);
            ControlEvents.AutoWireApplicationEvents(application);
            return application;
        }
    }

    private static string Indent(string text, string indent) =>
        string.IsNullOrEmpty(text) ? "" :
        string.Join("\n", text.Split('\n').Select(line => indent + line));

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
