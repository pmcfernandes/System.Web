using System.Text.Json;

namespace System.Web;

/// <summary>
/// Structured error logging: JSON-lines entries appended to
/// App_Data/WebFormsErrors.log (or <see cref="LogFilePath"/>), with an
/// <see cref="ErrorLogged"/> event for plugging external loggers.
/// </summary>
public static class WebFormsErrorLog
{
    /// <summary>Whether errors are logged (default: true).</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>Custom log file path (defaults to App_Data/WebFormsErrors.log).</summary>
    public static string LogFilePath { get; set; }

    /// <summary>Raised after an error is logged (for integration with loggers).</summary>
    public static event Action<Exception, string> ErrorLogged;

    internal static void Log(Exception exception, string virtualPath)
    {
        if (!Enabled || exception == null) return;

        try
        {
            var entry = JsonSerializer.Serialize(new
            {
                time = DateTime.UtcNow.ToString("o"),
                path = virtualPath ?? "",
                type = exception.GetType().FullName,
                message = exception.Message,
                detail = exception.ToString(),
            });

            var path = ResolvePath();
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.AppendAllText(path, entry + Environment.NewLine);
        }
        catch
        {
            // Logging must never take the request down.
        }

        try { ErrorLogged?.Invoke(exception, virtualPath); }
        catch { /* listener errors are ignored */ }
    }

    private static string ResolvePath()
    {
        if (!string.IsNullOrEmpty(LogFilePath)) return LogFilePath;

        var siteRoot = HttpContext.Current?.SiteRoot;
        return string.IsNullOrEmpty(siteRoot)
            ? Path.Combine(AppContext.BaseDirectory, "WebFormsErrors.log")
            : Path.Combine(siteRoot, "App_Data", "WebFormsErrors.log");
    }
}
