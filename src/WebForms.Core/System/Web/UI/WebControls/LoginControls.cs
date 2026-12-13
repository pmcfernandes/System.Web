using System.Web.Security;

namespace System.Web.UI.WebControls;

public class AuthenticateEventArgs : EventArgs
{
    public AuthenticateEventArgs(string userName, string password)
    {
        UserName = userName;
        Password = password;
    }

    public string UserName { get; set; }
    public string Password { get; set; }
    public bool Authenticated { get; set; }
}

public delegate void AuthenticateEventHandler(object source, AuthenticateEventArgs e);

/// <summary>
/// Login form with an <see cref="Authenticate"/> event (like the classic
/// <c>Login</c> control with a custom membership handler).
/// </summary>
public class Login : WebControl, INamingContainer
{
    private TextBox _userNameBox;
    private TextBox _passwordBox;
    private CheckBox _rememberMe;
    private Label _failure;

    public string UserName
    {
        get => _userNameBox?.Text ?? "";
        set { if (_userNameBox != null) _userNameBox.Text = value; }
    }

    public string DestinationPageUrl { get; set; }
    public bool RememberMeSet { get; set; }
    public string LoginButtonText { get; set; } = "Log In";
    public string FailureText { get; set; } = "Login attempt failed. Please try again.";
    public string CreateUserText { get; set; }
    public string CreateUserUrl { get; set; }

    public event AuthenticateEventHandler Authenticate;
    public event EventHandler LoggedIn;
    public event EventHandler LoginError;

    protected override string TagName => "div";

    protected internal override void OnInit(EventArgs e)
    {
        base.OnInit(e);

        _userNameBox = new TextBox { ID = "UserName" };
        _passwordBox = new TextBox { ID = "Password", TextMode = TextBoxMode.Password };
        _rememberMe = new CheckBox { ID = "RememberMe", Text = "Remember me next time", Checked = RememberMeSet };
        var loginButton = new Button { ID = "LoginButton", Text = LoginButtonText, CausesValidation = false };
        loginButton.Click += LoginButton_Click;
        _failure = new Label { ID = "Failure", ForeColor = Color.Red };

        Controls.Add(new LiteralControl("<div class=\"wf-login-field\">User name: "));
        Controls.Add(_userNameBox);
        Controls.Add(new LiteralControl("</div><div class=\"wf-login-field\">Password: "));
        Controls.Add(_passwordBox);
        Controls.Add(new LiteralControl("</div><div class=\"wf-login-field\">"));
        Controls.Add(_rememberMe);
        Controls.Add(new LiteralControl("</div><div class=\"wf-login-field\">"));
        Controls.Add(loginButton);
        Controls.Add(new LiteralControl("</div>"));
        Controls.Add(_failure);

        if (!string.IsNullOrEmpty(CreateUserText) && !string.IsNullOrEmpty(CreateUserUrl))
        {
            Controls.Add(new LiteralControl("<div class=\"wf-login-field\">"));
            Controls.Add(new HyperLink { Text = CreateUserText, NavigateUrl = CreateUserUrl });
            Controls.Add(new LiteralControl("</div>"));
        }
    }

    private void LoginButton_Click(object sender, EventArgs e)
    {
        var args = new AuthenticateEventArgs(_userNameBox.Text, _passwordBox.Text);
        Authenticate?.Invoke(this, args);

        if (args.Authenticated)
        {
            FormsAuthentication.SetAuthCookie(args.UserName, _rememberMe.Checked);
            LoggedIn?.Invoke(this, EventArgs.Empty);

            if (!string.IsNullOrEmpty(DestinationPageUrl))
                Page?.Response.Redirect(ResolveUrl(DestinationPageUrl));
        }
        else
        {
            _failure.Text = FailureText;
            LoginError?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>Renders the authenticated user name. Mirrors <c>LoginName</c>.</summary>
public class LoginName : WebControl
{
    public string FormatString
    {
        get => (string)ViewState["FormatString"] ?? "{0}";
        set => ViewState["FormatString"] = value;
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        var name = FormsAuthentication.CurrentUserName;
        if (!string.IsNullOrEmpty(name))
            writer.WriteEncodedText(string.Format(FormatString, name));
        base.RenderContents(writer);
    }
}

/// <summary>Renders a login or logout link. Mirrors <c>LoginStatus</c>.</summary>
public class LoginStatus : WebControl, INamingContainer
{
    private LinkButton _logoutButton;

    public string LoginText { get; set; } = "Log In";
    public string LogoutText { get; set; } = "Log Out";
    public string LoginUrl { get; set; } = FormsAuthentication.LoginUrl;

    public event EventHandler LoggedOut;

    protected override string TagName => "span";

    protected internal override void OnInit(EventArgs e)
    {
        base.OnInit(e);

        if (FormsAuthentication.IsAuthenticated)
        {
            _logoutButton = new LinkButton { ID = "LogoutButton", Text = LogoutText, CausesValidation = false };
            _logoutButton.Click += LogoutButton_Click;
            Controls.Add(_logoutButton);
        }
    }

    private void LogoutButton_Click(object sender, EventArgs e)
    {
        FormsAuthentication.SignOut();
        LoggedOut?.Invoke(this, EventArgs.Empty);
        Page?.Response.Redirect(ResolveUrl(LoginUrl));
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        if (_logoutButton != null)
        {
            base.RenderContents(writer);
            return;
        }

        writer.AddAttribute("href", ResolveUrl(LoginUrl));
        writer.RenderBeginTag("a");
        writer.WriteEncodedText(LoginText);
        writer.RenderEndTag();
    }
}
