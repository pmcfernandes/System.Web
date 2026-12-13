namespace System.Web.Security;

/// <summary>
/// Forms authentication cookies. Mirrors <c>System.Web.Security.FormsAuthentication</c>
/// (cookie values are HMAC-signed with the application machine key).
/// </summary>
public static class FormsAuthentication
{
    public const string CookieName = ".WEBFORMSAUTH";

    /// <summary>Default login page used by LoginStatus and redirects.</summary>
    public static string LoginUrl { get; set; } = "~/Login.aspx";

    /// <summary>Whether the current request carries an authenticated cookie.</summary>
    public static bool IsAuthenticated => CurrentUserName != null;

    /// <summary>The authenticated user name (null when not signed in).</summary>
    public static string CurrentUserName
    {
        get
        {
            var cookie = HttpContext.Current?.Request.Cookies[CookieName];
            if (cookie == null || string.IsNullOrEmpty(cookie.Value)) return null;

            try
            {
                var payload = UI.ViewStateProtector.Unprotect(cookie.Value, "forms authentication ticket");
                var separator = payload.IndexOf('|');
                return separator > 0 ? payload[..separator] : payload;
            }
            catch (HttpException)
            {
                return null;
            }
        }
    }

    /// <summary>Issues the authentication cookie.</summary>
    public static void SetAuthCookie(string userName, bool persist)
    {
        var expires = persist ? DateTime.UtcNow.AddDays(30) : DateTime.UtcNow.AddHours(8);
        var ticket = UI.ViewStateProtector.Protect(
            userName + "|" + expires.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));

        HttpContext.Current?.Response.Cookies.Set(new HttpCookie(CookieName, ticket)
        {
            HttpOnly = true,
            Expires = expires,
            Path = "/",
        });
    }

    /// <summary>Removes the authentication cookie.</summary>
    public static void SignOut()
    {
        HttpContext.Current?.Response.Cookies.Set(new HttpCookie(CookieName, "")
        {
            Expires = DateTime.UtcNow.AddDays(-1),
            Path = "/",
        });
    }

    /// <summary>Signs the user in and redirects to the return URL (or the default page).</summary>
    public static void RedirectFromLoginPage(string userName, bool persist, string defaultUrl)
    {
        SetAuthCookie(userName, persist);

        var returnUrl = HttpContext.Current?.Request.Params["ReturnUrl"];
        var target = !string.IsNullOrEmpty(returnUrl) ? returnUrl : defaultUrl ?? "~/Default.aspx";
        HttpContext.Current?.Response.Redirect(target);
    }
}
