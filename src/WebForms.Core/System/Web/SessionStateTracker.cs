using System.Collections.Concurrent;
using System.Threading;

namespace System.Web;

/// <summary>
/// Tracks session activity and raises Session_End (Global.asax) when a session
/// becomes idle for longer than the configured timeout
/// (web.config &lt;sessionState timeout="20" /&gt;).
/// </summary>
internal static class SessionStateTracker
{
    private sealed class Entry
    {
        public DateTime LastAccess;
    }

    private static readonly ConcurrentDictionary<string, Entry> Sessions = new();
    private static Timer _timer;

    public static void Touch(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return;

        Sessions[sessionId] = new Entry { LastAccess = DateTime.UtcNow };
        EnsureTimer();
    }

    private static void EnsureTimer()
    {
        if (_timer != null) return;
        _timer = new Timer(_ => Sweep(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    /// <summary>Ends idle sessions (exposed for tests).</summary>
    internal static void Sweep(TimeSpan? idleTimeout = null)
    {
        var timeout = idleTimeout ?? TimeSpan.FromMinutes(
            Math.Max(1, Configuration.WebConfigurationManager.SessionState.TimeoutMinutes));
        var cutoff = DateTime.UtcNow - timeout;

        foreach (var pair in Sessions)
        {
            if (pair.Value.LastAccess >= cutoff) continue;
            if (Sessions.TryRemove(pair.Key, out _))
                HttpApplication.Instance?.RaiseSessionEnd();
        }
    }

    internal static int TrackedSessions => Sessions.Count;
}
