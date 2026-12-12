namespace System.Web;

/// <summary>
/// Global application object (Global.asax codebehind base class). Mirrors
/// <c>System.Web.HttpApplication</c> with the classic application events:
/// <c>Application_Start</c>, <c>Application_End</c>, <c>Session_Start</c>,
/// <c>Session_End</c>, <c>Application_Error</c>,
/// <c>Application_BeginRequest</c> and <c>Application_EndRequest</c>.
/// </summary>
public class HttpApplication
{
    /// <summary>The running application instance (created from Global.asax).</summary>
    public static HttpApplication Instance { get; internal set; }

    public HttpApplicationState Application => HttpApplicationState.Global;
    public HttpContext Context => HttpContext.Current;
    public HttpRequest Request => Context?.Request;
    public HttpResponse Response => Context?.Response;
    public HttpSessionState Session => Context?.Session;
    public HttpServerUtility Server => Context?.Server;

    public event EventHandler ApplicationStart;
    public event EventHandler ApplicationEnd;
    public event EventHandler SessionStart;
    public event EventHandler SessionEnd;
    public event EventHandler ApplicationError;
    public event EventHandler BeginRequest;
    public event EventHandler EndRequest;

    internal void RaiseApplicationStart() => ApplicationStart?.Invoke(this, EventArgs.Empty);
    internal void RaiseApplicationEnd() => ApplicationEnd?.Invoke(this, EventArgs.Empty);
    internal void RaiseSessionStart() => SessionStart?.Invoke(this, EventArgs.Empty);
    internal void RaiseSessionEnd() => SessionEnd?.Invoke(this, EventArgs.Empty);
    internal void RaiseApplicationError() => ApplicationError?.Invoke(this, EventArgs.Empty);
    internal void RaiseBeginRequest() => BeginRequest?.Invoke(this, EventArgs.Empty);
    internal void RaiseEndRequest() => EndRequest?.Invoke(this, EventArgs.Empty);
}
