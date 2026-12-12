namespace System.Web.UI;

/// <summary>A single trace message or timing record.</summary>
public sealed class TraceRecord
{
    public TimeSpan Elapsed { get; set; }
    public string Category { get; set; } = "";
    public string Message { get; set; } = "";
    public bool Warning { get; set; }
}

/// <summary>
/// Page trace output (<c>Trace="true"</c> + <c>Trace.Write/Warn</c>), like
/// <c>System.Web.UI.TraceContext</c>.
/// </summary>
public sealed class TraceContext
{
    private readonly List<TraceRecord> _records = new();

    public bool IsEnabled { get; set; }

    public IReadOnlyList<TraceRecord> Records => _records;

    public void Write(string message) => Add("Info", message, warning: false);

    public void Write(string category, string message) => Add(category, message, warning: false);

    public void Warn(string message) => Add("Warn", message, warning: true);

    public void Warn(string category, string message) => Add(category, message, warning: true);

    internal void AddTiming(string message, TimeSpan elapsed) =>
        _records.Add(new TraceRecord { Category = "Timing", Message = message, Elapsed = elapsed });

    private void Add(string category, string message, bool warning) =>
        _records.Add(new TraceRecord { Category = category ?? "", Message = message ?? "", Warning = warning });
}
