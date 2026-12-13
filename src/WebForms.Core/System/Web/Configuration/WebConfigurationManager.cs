using System.Collections.Specialized;
using System.Xml.Linq;

namespace System.Web.Configuration;

public enum CustomErrorsMode { Off, On, RemoteOnly }

public sealed class ConnectionStringSettings
{
    public string Name { get; set; }
    public string ConnectionString { get; set; }
    public string ProviderName { get; set; }
}

public sealed class ConnectionStringSettingsCollection : IEnumerable<ConnectionStringSettings>
{
    private readonly List<ConnectionStringSettings> _items = new();

    public ConnectionStringSettings this[string name] =>
        _items.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    public int Count => _items.Count;
    internal void Add(ConnectionStringSettings settings) => _items.Add(settings);

    public IEnumerator<ConnectionStringSettings> GetEnumerator() => _items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed class CompilationSettings
{
    public bool Debug { get; set; }
}

public sealed class CustomErrorsSettings
{
    public CustomErrorsMode Mode { get; set; } = CustomErrorsMode.RemoteOnly;
    public string DefaultRedirect { get; set; }
}

public sealed class PagesSettings
{
    public bool EnableViewState { get; set; } = true;
    public bool EnableSessionState { get; set; } = true;
    public bool AutoEventWireup { get; set; } = true;
}

public sealed class MachineKeySettings
{
    public string ValidationKey { get; set; }
}

public sealed class SessionStateSettings
{
    public int TimeoutMinutes { get; set; } = 20;
}

/// <summary>
/// Reads web.config. Mirrors <c>System.Web.Configuration.WebConfigurationManager</c>.
/// </summary>
public static class WebConfigurationManager
{
    private static readonly object Sync = new();
    private static string _configFilePath;
    private static DateTime _lastWrite = DateTime.MinValue;

    public static NameValueCollection AppSettings { get; private set; } = new();
    public static ConnectionStringSettingsCollection ConnectionStrings { get; private set; } = new();
    public static CompilationSettings Compilation { get; private set; } = new();
    public static CustomErrorsSettings CustomErrors { get; private set; } = new();
    public static PagesSettings Pages { get; private set; } = new();
    public static MachineKeySettings MachineKey { get; private set; } = new();
    public static SessionStateSettings SessionState { get; private set; } = new();

    /// <summary>Points the configuration system at a web.config file.</summary>
    public static void Initialize(string configFilePath)
    {
        lock (Sync)
        {
            _configFilePath = configFilePath;
            _lastWrite = DateTime.MinValue;
        }
        EnsureLoaded();
    }

    /// <summary>Reloads configuration when web.config changes on disk.</summary>
    public static void EnsureLoaded()
    {
        if (_configFilePath == null) return;

        var lastWrite = File.GetLastWriteTimeUtc(_configFilePath);
        lock (Sync)
        {
            if (lastWrite == _lastWrite && AppSettings.Count >= 0) return;

            var appSettings = new NameValueCollection();
            var connectionStrings = new ConnectionStringSettingsCollection();
            var compilation = new CompilationSettings();
            var customErrors = new CustomErrorsSettings();
            var pages = new PagesSettings();
            var machineKey = new MachineKeySettings();
            var sessionState = new SessionStateSettings();

            if (File.Exists(_configFilePath))
            {
                try
                {
                    var document = XDocument.Load(_configFilePath);
                    var root = document.Root;

                    foreach (var add in root?.Element("appSettings")?.Elements("add") ?? Enumerable.Empty<XElement>())
                        appSettings[(string)add.Attribute("key")] = (string)add.Attribute("value");

                    foreach (var add in root?.Element("connectionStrings")?.Elements("add") ?? Enumerable.Empty<XElement>())
                        connectionStrings.Add(new ConnectionStringSettings
                        {
                            Name = (string)add.Attribute("name"),
                            ConnectionString = (string)add.Attribute("connectionString"),
                            ProviderName = (string)add.Attribute("providerName"),
                        });

                    var systemWeb = root?.Element("system.web");

                    var compilationNode = systemWeb?.Element("compilation");
                    if (compilationNode != null)
                        compilation.Debug = string.Equals((string)compilationNode.Attribute("debug"),
                            "true", StringComparison.OrdinalIgnoreCase);

                    var customErrorsNode = systemWeb?.Element("customErrors");
                    if (customErrorsNode != null)
                    {
                        if (Enum.TryParse<CustomErrorsMode>((string)customErrorsNode.Attribute("mode"),
                                ignoreCase: true, out var mode))
                            customErrors.Mode = mode;
                        customErrors.DefaultRedirect = (string)customErrorsNode.Attribute("defaultRedirect");
                    }

                    var pagesNode = systemWeb?.Element("pages");
                    if (pagesNode != null)
                    {
                        if ((string)pagesNode.Attribute("enableViewState") is { } evs)
                            pages.EnableViewState = !string.Equals(evs, "false", StringComparison.OrdinalIgnoreCase);
                        if ((string)pagesNode.Attribute("enableSessionState") is { } ess)
                            pages.EnableSessionState = !string.Equals(ess, "false", StringComparison.OrdinalIgnoreCase);
                    }

                    var machineKeyNode = systemWeb?.Element("machineKey");
                    if (machineKeyNode != null)
                        machineKey.ValidationKey = (string)machineKeyNode.Attribute("validationKey");

                    var sessionNode = systemWeb?.Element("sessionState");
                    if (sessionNode != null &&
                        int.TryParse((string)sessionNode.Attribute("timeout"), out var timeout) && timeout > 0)
                        sessionState.TimeoutMinutes = timeout;
                }
                catch (System.Xml.XmlException)
                {
                    // Malformed web.config: keep defaults.
                }
            }

            AppSettings = appSettings;
            ConnectionStrings = connectionStrings;
            Compilation = compilation;
            CustomErrors = customErrors;
            Pages = pages;
            MachineKey = machineKey;
            SessionState = sessionState;
            _lastWrite = lastWrite;
        }
    }
}

/// <summary>Facade over <see cref="WebConfigurationManager"/> (System.Configuration style).</summary>
public static class ConfigurationManager
{
    public static NameValueCollection AppSettings
    {
        get { WebConfigurationManager.EnsureLoaded(); return WebConfigurationManager.AppSettings; }
    }

    public static ConnectionStringSettingsCollection ConnectionStrings
    {
        get { WebConfigurationManager.EnsureLoaded(); return WebConfigurationManager.ConnectionStrings; }
    }
}
