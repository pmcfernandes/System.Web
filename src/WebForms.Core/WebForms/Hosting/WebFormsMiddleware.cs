using System.Collections.Specialized;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WebForms.Compilation;

namespace WebForms.Hosting;

/// <summary>Executes compiled WebForms pages for an incoming request.</summary>
internal static class PageExecutor
{
    private sealed record OutputCacheEntry(string Html, string ContentType);

    private static System.Web.UI.Page CreatePage(CompiledPage compiled, System.Web.HttpContext webContext)
    {
        var page = (System.Web.UI.Page)Activator.CreateInstance(compiled.PageType);
        page.MasterChain = compiled.MasterTypes;
        page.AttachContext(webContext);
        return page;
    }

    private static string BuildOutputCacheKey(string virtualPath, OutputCacheSettings settings,
        Microsoft.AspNetCore.Http.HttpRequest request)
    {
        var vary = (settings.VaryByParam ?? "none").Trim();
        var key = new StringBuilder("__wf_output:").Append(virtualPath);

        if (!string.IsNullOrEmpty(settings.VaryByHeader))
        {
            foreach (var header in settings.VaryByHeader.Split(';',
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                key.Append("|h:").Append(header).Append('=').Append(request.Headers[header].ToString());
        }

        if (string.Equals(vary, "none", StringComparison.OrdinalIgnoreCase)) return key.ToString();

        var form = request.HasFormContentType ? request.Form : default;
        IEnumerable<string> names = string.Equals(vary, "*", StringComparison.OrdinalIgnoreCase)
            ? request.Query.Keys.Concat(form.Keys).Distinct()
            : vary.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            key.Append('|').Append(name).Append('=')
                .Append(request.Query[name].ToString()).Append(';').Append(form[name].ToString());
        }

        return key.ToString();
    }
    public static async Task ExecuteAsync(HttpContext coreContext, string siteRoot, string virtualPath)
    {
        System.Web.HttpContext webContext = null;

        try
        {
            System.Web.Configuration.WebConfigurationManager.EnsureLoaded();

            var physicalPath = Path.Combine(siteRoot,
                virtualPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(physicalPath))
            {
                coreContext.Response.StatusCode = 404;
                await coreContext.Response.WriteAsync($"<html><body><h1>404 - '{virtualPath}' not found.</h1></body></html>");
                return;
            }

            var compiled = PageCompiler.GetPage(virtualPath, physicalPath);

            var form = new NameValueCollection(StringComparer.OrdinalIgnoreCase);
            if (coreContext.Request.HasFormContentType)
            {
                var formCollection = await coreContext.Request.ReadFormAsync();
                form = System.Web.HttpRequest.ToCollection(formCollection);
            }

            webContext = new System.Web.HttpContext(coreContext, siteRoot, form)
            {
                Request = { PhysicalPath = physicalPath },
            };

            // <%@ OutputCache %>: serve the cached rendering when possible.
            var cacheSettings = compiled.OutputCache;
            var cacheKey = cacheSettings != null && HttpMethods.IsGet(coreContext.Request.Method)
                ? BuildOutputCacheKey(virtualPath, cacheSettings, coreContext.Request)
                : null;

            System.Web.UI.Page page = null;
            if (cacheKey != null && !string.IsNullOrEmpty(cacheSettings.VaryByControl))
            {
                // VaryByControl needs the control tree to compute the key.
                page = CreatePage(compiled, webContext);
                page.ConstructFramework();
                cacheKey += "|" + page.ComputeVaryByControlSuffix(cacheSettings.VaryByControl);
            }

            if (cacheKey != null &&
                System.Web.UI.Cache.Instance[cacheKey] is OutputCacheEntry cached)
            {
                coreContext.Response.StatusCode = 200;
                coreContext.Response.ContentType = cached.ContentType;
                coreContext.Response.Headers["X-WebForms-Cache"] = "hit";
                await coreContext.Response.WriteAsync(
                    System.Web.UI.SubstitutionResolver.Resolve(cached.Html, compiled.PageType));
                return;
            }

            // Global.asax: Session_Start for the first request of a session.
            var application = System.Web.HttpApplication.Instance;
            if (application != null && webContext.Session["__wfSessionStarted"] == null)
            {
                webContext.Session["__wfSessionStarted"] = true;
                application.RaiseSessionStart();
            }

            if (webContext.Session.IsAvailable)
                System.Web.SessionStateTracker.Touch(webContext.Session.SessionID);

            page ??= CreatePage(compiled, webContext);
            page.ProcessRequest(webContext);

            // Cache the raw output so Substitution markers resolve per request.
            if (cacheKey != null && webContext.Response.RedirectLocation == null)
            {
                System.Web.Caching.CacheDependency dependency = null;
                if (!string.IsNullOrEmpty(cacheSettings.Dependency))
                    dependency = new System.Web.Caching.CacheDependency(
                        Path.Combine(siteRoot, cacheSettings.Dependency.Replace('/', Path.DirectorySeparatorChar)));

                System.Web.UI.Cache.Instance.Insert(cacheKey,
                    new OutputCacheEntry(webContext.Response.Buffer.ToString(), webContext.Response.ContentType),
                    dependency,
                    DateTime.UtcNow.AddSeconds(cacheSettings.Duration));
            }

            var resolvedHtml = System.Web.UI.SubstitutionResolver.Resolve(
                webContext.Response.Buffer.ToString(), compiled.PageType);
            webContext.Response.Buffer.Clear();
            webContext.Response.Buffer.Append(resolvedHtml);

            await WriteResponseAsync(coreContext, webContext);
        }
        catch (Exception ex)
        {
            System.Web.WebFormsErrorLog.Log(ex, virtualPath);
            await HandleErrorAsync(coreContext, webContext, ex);
        }
    }

    private static async Task WriteResponseAsync(HttpContext coreContext, System.Web.HttpContext webContext)
    {
        var response = webContext.Response;

        coreContext.Response.StatusCode = response.StatusCode;
        coreContext.Response.ContentType = response.ContentType;

        var policy = response.Cache;
        var cacheControl = new List<string>();
        if (policy.Cacheability != null) cacheControl.Add(policy.Cacheability);
        if (policy.MaxAge.HasValue) cacheControl.Add("max-age=" + (int)policy.MaxAge.Value.TotalSeconds);
        if (policy.NoStore) cacheControl.Add("no-store");
        if (cacheControl.Count > 0) coreContext.Response.Headers["Cache-Control"] = string.Join(", ", cacheControl);
        if (policy.Expires.HasValue) coreContext.Response.Headers["Expires"] = policy.Expires.Value.ToString("R");

        foreach (var header in response.Headers.AllKeys)
            coreContext.Response.Headers[header] = response.Headers[header];

        foreach (var cookie in response.Cookies)
        {
            coreContext.Response.Cookies.Append(cookie.Name, cookie.Value ?? "", new CookieOptions
            {
                HttpOnly = cookie.HttpOnly,
                Secure = cookie.Secure,
                Path = cookie.Path,
                Expires = cookie.Expires == default ? null : cookie.Expires,
            });
        }

        if (response.RedirectLocation != null)
        {
            coreContext.Response.StatusCode = 302;
            coreContext.Response.Headers.Location = response.RedirectLocation;
            return;
        }

        await coreContext.Response.WriteAsync(response.Buffer.ToString());
    }

    private static async Task HandleErrorAsync(HttpContext coreContext, System.Web.HttpContext webContext, Exception ex)
    {
        System.Web.HttpApplication.Instance?.RaiseApplicationError();

        var configuration = System.Web.Configuration.WebConfigurationManager.CustomErrors;
        var isRemote = coreContext.Connection.RemoteIpAddress != null &&
                       !System.Net.IPAddress.IsLoopback(coreContext.Connection.RemoteIpAddress);

        var showDetails = configuration.Mode == System.Web.Configuration.CustomErrorsMode.Off ||
                          (configuration.Mode == System.Web.Configuration.CustomErrorsMode.RemoteOnly && !isRemote);

        if (!showDetails && !string.IsNullOrEmpty(configuration.DefaultRedirect))
        {
            coreContext.Response.StatusCode = 302;
            coreContext.Response.Headers.Location = configuration.DefaultRedirect;
            return;
        }

        var statusCode = ex is System.Web.HttpException httpException && httpException.HttpCode > 0
            ? httpException.HttpCode
            : 500;

        coreContext.Response.StatusCode = statusCode;
        coreContext.Response.ContentType = "text/html; charset=utf-8";

        var body = new StringBuilder();
        body.AppendLine("<html><head><title>Error</title></head><body>");
        body.AppendLine($"<h1>{statusCode} - Error processing the page</h1>");

        if (showDetails)
        {
            body.AppendLine("<pre style=\"background:#fff3f3;border:1px solid #ccc;padding:12px;white-space:pre-wrap;\">");
            body.AppendLine(System.Web.HttpUtility.HtmlEncode(ex.ToString()));
            body.AppendLine("</pre>");
        }
        else
        {
            body.AppendLine("<p>An error occurred while processing the request. Contact the administrator.</p>");
        }

        body.AppendLine("</body></html>");
        await coreContext.Response.WriteAsync(body.ToString());
    }
}

/// <summary>Middleware that maps *.aspx requests to compiled WebForms pages.</summary>
public sealed class WebFormsMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _siteRoot;

    public WebFormsMiddleware(RequestDelegate next, string siteRoot)
    {
        _next = next;
        _siteRoot = siteRoot;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var application = System.Web.HttpApplication.Instance;
        application?.RaiseBeginRequest();
        try
        {
            var path = context.Request.Path.Value ?? "/";

            string virtualPath = null;
            if (path.EndsWith(".aspx", StringComparison.OrdinalIgnoreCase))
            {
                virtualPath = path;
            }
            else if (path.EndsWith("/", StringComparison.Ordinal) || path == "/")
            {
                var candidate = Path.Combine(_siteRoot, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar),
                    "Default.aspx");
                if (File.Exists(candidate))
                    virtualPath = (path.EndsWith("/") ? path : path + "/") + "Default.aspx";
            }

            if (virtualPath == null)
            {
                await _next(context);
                return;
            }

            await PageExecutor.ExecuteAsync(context, _siteRoot, virtualPath);
        }
        finally
        {
            application?.RaiseEndRequest();
        }
    }
}

/// <summary>WebForms host extensions.</summary>
public static class WebFormsAppExtensions
{
    /// <summary>Enables WebForms page execution (mirrors ASP.NET's *.aspx handler mapping).</summary>
    public static IApplicationBuilder UseWebForms(this IApplicationBuilder app)
    {
        var environment = app.ApplicationServices.GetService<IWebHostEnvironment>();
        var siteRoot = environment?.ContentRootPath ?? Directory.GetCurrentDirectory();

        PageCompiler.Configure(siteRoot);
        System.Web.Configuration.WebConfigurationManager.Initialize(
            Path.Combine(siteRoot, "web.config"));
        System.Web.WebFormsEnvironment.SiteRootPath = siteRoot;

        // Global.asax: application events (Application_Start, ...).
        System.Web.HttpApplication.Instance = PageCompiler.GetApplication(siteRoot);
        System.Web.HttpApplication.Instance?.RaiseApplicationStart();

        // Warm the compilation pipeline and precompile pages in the background.
        PageCompiler.WarmUp();
        System.Threading.Tasks.Task.Run(() => PageCompiler.PrecompileAll(siteRoot));

        var lifetime = app.ApplicationServices.GetService<IHostApplicationLifetime>();
        lifetime?.ApplicationStopping.Register(() => System.Web.HttpApplication.Instance?.RaiseApplicationEnd());

        return app.UseMiddleware<WebFormsMiddleware>(siteRoot);
    }
}
