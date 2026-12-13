using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Text;
using System.Text.Json.Nodes;
using CoreHttp = Microsoft.AspNetCore.Http;

namespace System.Web;

/// <summary>Thrown when the framework detects a request-processing error.</summary>
public class HttpException : Exception
{
    public HttpException() { }
    public HttpException(string message) : base(message) { }
    public HttpException(string message, Exception inner) : base(message, inner) { }
    public HttpException(int httpCode, string message) : base(message) => HttpCode = httpCode;

    public int HttpCode { get; } = 500;
}

/// <summary>Thrown by <see cref="HttpResponse.End"/> and <see cref="HttpResponse.Redirect"/> to stop page execution.</summary>
public sealed class RequestEndedException : Exception
{
    public RequestEndedException() : base("The request was ended by the application.") { }
}

/// <summary>Browser capability information (subset of <c>HttpBrowserCapabilities</c>).</summary>
public sealed class HttpBrowserCapabilities
{
    internal HttpBrowserCapabilities(string userAgent)
    {
        var agent = userAgent ?? "";

        if (agent.Contains("Edg/", StringComparison.OrdinalIgnoreCase)) Browser = "Edge";
        else if (agent.Contains("OPR/", StringComparison.OrdinalIgnoreCase)) Browser = "Opera";
        else if (agent.Contains("Chrome/", StringComparison.OrdinalIgnoreCase)) Browser = "Chrome";
        else if (agent.Contains("Firefox/", StringComparison.OrdinalIgnoreCase)) Browser = "Firefox";
        else if (agent.Contains("Safari/", StringComparison.OrdinalIgnoreCase)) Browser = "Safari";
        else if (agent.Contains("MSIE", StringComparison.OrdinalIgnoreCase)) Browser = "IE";

        var marker = Browser switch
        {
            "Edge" => "Edg/",
            "Opera" => "OPR/",
            "IE" => "MSIE ",
            _ => Browser + "/",
        };
        var index = agent.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            var start = index + marker.Length;
            var end = start;
            while (end < agent.Length && (char.IsDigit(agent[end]) || agent[end] == '.')) end++;
            Version = agent[start..end];
        }

        IsMobileDevice = agent.Contains("Mobile", StringComparison.OrdinalIgnoreCase) ||
                         agent.Contains("Android", StringComparison.OrdinalIgnoreCase);
    }

    public string Browser { get; } = "Unknown";
    public string Version { get; } = "";
    public string Type => Browser;
    public bool IsMobileDevice { get; }
    public bool IsTablet => false;
}

/// <summary>Represents an HTTP cookie.</summary>
public sealed class HttpCookie
{
    public HttpCookie(string name) => Name = name;
    public HttpCookie(string name, string value) { Name = name; Value = value; }

    public string Name { get; }
    public string Value { get; set; } = "";
    public DateTime Expires { get; set; }
    public bool HttpOnly { get; set; }
    public string Path { get; set; } = "/";
    public bool Secure { get; set; }
    public NameValueCollection Values { get; } = new();
}

/// <summary>Collection of cookies for a request or response.</summary>
public sealed class HttpCookieCollection : IEnumerable<HttpCookie>
{
    private readonly Dictionary<string, HttpCookie> _cookies = new(StringComparer.OrdinalIgnoreCase);

    public HttpCookie this[string name] => _cookies.TryGetValue(name, out var c) ? c : null;
    public int Count => _cookies.Count;

    public void Add(HttpCookie cookie) => _cookies[cookie.Name] = cookie;
    public void Set(HttpCookie cookie) => _cookies[cookie.Name] = cookie;
    public void Remove(string name) => _cookies.Remove(name);
    public IEnumerator<HttpCookie> GetEnumerator() => _cookies.Values.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Provides access to the incoming HTTP request. Mirrors <c>System.Web.HttpRequest</c>.</summary>
public sealed class HttpRequest
{
    private readonly CoreHttp.HttpRequest _request;
    private NameValueCollection _form;
    private NameValueCollection _query;
    private NameValueCollection _params;
    private HttpCookieCollection _cookies;

    internal HttpRequest(CoreHttp.HttpRequest request, NameValueCollection form)
    {
        _request = request;
        _form = form ?? new NameValueCollection();
    }

    public string HttpMethod => _request.Method;
    public bool IsPost => string.Equals(_request.Method, "POST", StringComparison.OrdinalIgnoreCase);
    public string Path => _request.Path.Value ?? "/";
    public string RawUrl => _request.Path + _request.QueryString;
    public string FilePath => Path;
    public string AppRelativeCurrentExecutionFilePath => "~" + Path;
    public Uri Url => new(_request.Scheme + "://" + _request.Host + _request.PathBase + _request.Path + _request.QueryString);
    public Uri UrlReferrer => _request.Headers.Referer.Count > 0 ? new Uri(_request.Headers.Referer.ToString()) : null;
    public string PhysicalPath { get; internal set; }
    public string ApplicationPath => "/";
    public string ContentType => _request.ContentType;
    public string UserAgent => _request.Headers.UserAgent.ToString();
    public string UserHostAddress => _request.HttpContext.Connection.RemoteIpAddress?.ToString();
    public string HttpMethodRaw => _request.Method;

    private HttpBrowserCapabilities _browser;

    /// <summary>Browser capability information parsed from the user agent.</summary>
    public HttpBrowserCapabilities Browser => _browser ??= new HttpBrowserCapabilities(UserAgent);

    public NameValueCollection QueryString =>
        _query ??= ToCollection(_request.Query);

    public NameValueCollection Form => _form;

    public NameValueCollection Params
    {
        get
        {
            if (_params != null) return _params;
            var merged = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
            foreach (var key in QueryString.AllKeys) merged.Add(key, QueryString[key]);
            foreach (var key in Form.AllKeys) merged.Add(key, Form[key]);
            return _params = merged;
        }
    }

    public string this[string key] => Params[key];

    public NameValueCollection Headers
    {
        get
        {
            var headers = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
            foreach (var header in _request.Headers) headers.Add(header.Key, header.Value.ToString());
            return headers;
        }
    }

    public HttpCookieCollection Cookies
    {
        get
        {
            if (_cookies != null) return _cookies;
            _cookies = new HttpCookieCollection();
            foreach (var cookie in _request.Cookies)
                _cookies.Add(new HttpCookie(cookie.Key, cookie.Value));
            return _cookies;
        }
    }

    internal static NameValueCollection ToCollection(IEnumerable<KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues>> source)
    {
        var collection = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in source)
        {
            foreach (var value in pair.Value)
                collection.Add(pair.Key, value);
        }
        return collection;
    }
}

/// <summary>Response cache policy (subset of <c>System.Web.HttpCachePolicy</c>).</summary>
public enum HttpCacheability { Public, Private, NoCache, Server, ServerAndNoCache, PrivateAndNoCache }

public sealed class HttpCachePolicy
{
    internal bool NoStore { get; private set; }
    internal TimeSpan? MaxAge { get; private set; }
    internal DateTime? Expires { get; private set; }
    internal string Cacheability { get; private set; }

    public void SetNoStore() => NoStore = true;
    public void SetMaxAge(TimeSpan maxAge) => MaxAge = maxAge;
    public void SetExpires(DateTime expires) => Expires = expires;
    public void SetCacheability(HttpCacheability cacheability) =>
        Cacheability = cacheability.ToString().ToLowerInvariant();
}

/// <summary>Provides access to the outgoing HTTP response. Mirrors <c>System.Web.HttpResponse</c>.</summary>
public sealed class HttpResponse
{
    private readonly CoreHttp.HttpResponse _response;
    private readonly StringBuilder _buffer = new();

    internal HttpResponse(CoreHttp.HttpResponse response) => _response = response;

    internal StringBuilder Buffer => _buffer;

    public HttpCachePolicy Cache { get; } = new();

    public string ContentType { get; set; } = "text/html; charset=utf-8";
    public int StatusCode { get; set; } = 200;
    public Encoding ContentEncoding { get; set; } = Encoding.UTF8;
    public string RedirectLocation { get; set; }
    public bool IsRequestBeingRedirected => RedirectLocation != null;
    public HttpCookieCollection Cookies { get; } = new();
    public NameValueCollection Headers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Write(string s) => _buffer.Append(s);
    public void Write(object o) { if (o != null) _buffer.Append(o); }
    public void Write(char c) => _buffer.Append(c);
    public void WriteLine(string s) => _buffer.AppendLine(s);
    public void WriteFile(string fileName) => _buffer.Append(File.ReadAllText(fileName));
    public void BinaryWrite(byte[] buffer) => _buffer.Append(Convert.ToBase64String(buffer));
    public void Clear() => _buffer.Clear();
    public void AppendHeader(string name, string value) => Headers[name] = value;

    public void Redirect(string url) => Redirect(url, endResponse: true);
    public void Redirect(string url, bool endResponse)
    {
        StatusCode = 302;
        RedirectLocation = url;
        if (endResponse) throw new RequestEndedException();
    }

    /// <summary>Stops page execution (like <c>Response.End()</c> in ASP.NET).</summary>
    public void End() => throw new RequestEndedException();

    public void AddCookie(HttpCookie cookie) => Cookies.Set(cookie);
}

/// <summary>Provides server utility methods. Mirrors <c>System.Web.HttpServerUtility</c>.</summary>
public sealed class HttpServerUtility
{
    private readonly HttpContext _context;
    internal HttpServerUtility(HttpContext context) => _context = context;

    public string HtmlEncode(string s) => System.Web.HttpUtility.HtmlEncode(s);
    public string HtmlDecode(string s) => System.Web.HttpUtility.HtmlDecode(s);
    public string UrlEncode(string s) => System.Web.HttpUtility.UrlEncode(s);
    public string UrlDecode(string s) => System.Web.HttpUtility.UrlDecode(s);

    /// <summary>The server computer name.</summary>
    public string MachineName => Environment.MachineName;

    /// <summary>Maps a virtual path (e.g. "~/Web.config") to a physical path.</summary>
    public string MapPath(string virtualPath)
    {
        var relative = virtualPath.StartsWith("~/", StringComparison.Ordinal)
            ? virtualPath[2..]
            : virtualPath.TrimStart('/');
        return Path.Combine(_context.SiteRoot, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    public string UrlPathEncode(string s) => HttpUtility.UrlPathEncode(s);
}

/// <summary>Per-session state storage. Mirrors <c>System.Web.HttpSessionState</c>.</summary>
public sealed class HttpSessionState
{
    private readonly CoreHttp.ISession _session;
    internal HttpSessionState(CoreHttp.ISession session) => _session = session;

    public object this[string key]
    {
        get
        {
            if (_session == null) return null;
            if (!_session.TryGetValue(key, out var bytes)) return null;
            var text = Encoding.UTF8.GetString(bytes);
            return text == null ? null : Web.UI.ViewStateSerializer.Decode(JsonNode.Parse(text));
        }
        set
        {
            if (_session == null) return;
            if (value == null) _session.Remove(key);
            else _session.Set(key,
                Encoding.UTF8.GetBytes(Web.UI.ViewStateSerializer.Encode(value)?.ToJsonString() ?? "null"));
        }
    }

    public int Count => _session?.Keys.Count() ?? 0;
    public void Remove(string key) => _session?.Remove(key);
    public void Clear() => _session?.Clear();
    public IEnumerable<string> Keys => _session?.Keys ?? Array.Empty<string>();
    public bool IsAvailable => _session != null;

    /// <summary>The underlying session identifier.</summary>
    public string SessionID => _session?.Id;
}

/// <summary>Application-wide state storage. Mirrors <c>System.Web.HttpApplicationState</c>.</summary>
public sealed class HttpApplicationState
{
    internal static readonly HttpApplicationState Global = new();
    private readonly ConcurrentDictionary<string, object> _items = new(StringComparer.OrdinalIgnoreCase);

    public object this[string key]
    {
        get => _items.TryGetValue(key, out var value) ? value : null;
        set => _items[key] = value;
    }

    public int Count => _items.Count;
    public void Add(string key, object value) => _items[key] = value;
    public void Remove(string key) => _items.TryRemove(key, out _);
    public void Clear() => _items.Clear();
    public ICollection<string> AllKeys => _items.Keys.ToList();
    public void Lock() { }
    public void Unlock() { }
}

/// <summary>Encapsulates all per-request HTTP intrinsic objects. Mirrors <c>System.Web.HttpContext</c>.</summary>
public sealed class HttpContext
{
    private static readonly AsyncLocal<HttpContext> CurrentContext = new();

    internal HttpContext(CoreHttp.HttpContext core, string siteRoot, NameValueCollection form)
    {
        Core = core;
        SiteRoot = siteRoot;
        Request = new HttpRequest(core.Request, form);
        Response = new HttpResponse(core.Response);
        Server = new HttpServerUtility(this);
    }

    /// <summary>Gets or sets the ambient HTTP context for the executing request.</summary>
    public static HttpContext Current
    {
        get => CurrentContext.Value;
        set => CurrentContext.Value = value;
    }

    internal CoreHttp.HttpContext Core { get; }
    internal string SiteRoot { get; }

    public HttpRequest Request { get; }
    public HttpResponse Response { get; }
    public HttpServerUtility Server { get; }
    public HttpApplicationState Application => HttpApplicationState.Global;
    public HttpSessionState Session
    {
        get
        {
            try { return new HttpSessionState(Core.Session); }
            catch (InvalidOperationException) { return new HttpSessionState(null); }
        }
    }
    public IDictionary Items { get; } = new HybridDictionary();
    public TextWriter CurrentWriter { get; set; }
    public System.Security.Principal.IPrincipal User => Core.User?.Identity?.IsAuthenticated == true
        ? new GenericPrincipalAdapter(Core.User)
        : null;

    private sealed class GenericPrincipalAdapter : System.Security.Principal.IPrincipal
    {
        private readonly System.Security.Claims.ClaimsPrincipal _inner;
        public GenericPrincipalAdapter(System.Security.Claims.ClaimsPrincipal inner) => _inner = inner;
        public System.Security.Principal.IIdentity Identity => _inner.Identity;
        public bool IsInRole(string role) => _inner.IsInRole(role);
    }
}
