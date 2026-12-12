using System.Collections.Specialized;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using WebForms.Compilation;
using Xunit;

namespace WebForms.Core.Tests;

/// <summary>
/// End-to-end tests: compile .aspx + codebehind with the runtime compiler and
/// run the full page lifecycle (including post-backs and master pages).
/// </summary>
public class EndToEndTests : IDisposable
{
    private readonly string _siteRoot;

    public EndToEndTests()
    {
        _siteRoot = Path.Combine(Path.GetTempPath(), "wf-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_siteRoot);
        File.WriteAllText(Path.Combine(_siteRoot, "web.config"), "<configuration />");
    }

    public void Dispose()
    {
        try { Directory.Delete(_siteRoot, recursive: true); } catch { /* best effort */ }
    }

    // ------------------------------------------------------------------

    [Fact]
    public void Page_with_codebehind_renders_and_raises_postback_events()
    {
        var physical = WritePage("Test.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Test.aspx.cs" Inherits="MyApp.TestPage" %>
            <form id="form1" runat="server">
              <asp:TextBox ID="TextBox1" runat="server" />
              <asp:Button ID="Button1" runat="server" Text="Go" OnClick="Button1_Click" />
              <asp:Label ID="Result" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class TestPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        if (!IsPostBack) Result.Text = "primeiro-load";
                    }

                    protected void Button1_Click(object sender, EventArgs e)
                    {
                        Result.Text = "Olá, " + TextBox1.Text + "!";
                    }
                }
            }
            """);

        // 1. First request.
        var (firstHtml, _, _) = Execute(physical);
        Assert.Contains("primeiro-load", firstHtml);
        Assert.Contains("__VIEWSTATE", firstHtml);
        Assert.Contains("__doPostBack", firstHtml);

        var viewState = ExtractViewState(firstHtml);
        Assert.False(string.IsNullOrEmpty(viewState));

        // 2. Post-back: click Button1 with "Mundo" in the text box.
        var form = new NameValueCollection
        {
            ["__VIEWSTATE"] = viewState,
            ["__EVENTTARGET"] = "form1$Button1",
            ["__EVENTARGUMENT"] = "",
            ["form1$TextBox1"] = "Mundo",
        };

        var (postHtml, _, _) = Execute(physical, form, "POST");
        Assert.Contains("Olá, Mundo!", System.Net.WebUtility.HtmlDecode(postHtml));
    }

    [Fact]
    public void ViewState_restores_control_state_across_postbacks()
    {
        var physical = WritePage("State.aspx",
            """
            <%@ Page Language="C#" Codebehind="State.aspx.cs" Inherits="MyApp.StatePage" %>
            <form id="form1" runat="server">
              <asp:Label ID="Counter" runat="server" />
              <asp:Button ID="Button1" runat="server" Text="+" OnClick="Button1_Click" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class StatePage : Page
                {
                    protected void Button1_Click(object sender, EventArgs e)
                    {
                        Counter.Text = ((int)(ViewState["Count"] ?? 0) + 1).ToString();
                        ViewState["Count"] = int.Parse(Counter.Text);
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        var viewState = ExtractViewState(html1);

        NameValueCollection NextForm(string state) => new()
        {
            ["__VIEWSTATE"] = state,
            ["__EVENTTARGET"] = "form1$Button1",
            ["__EVENTARGUMENT"] = "",
        };

        var (html2, _, _) = Execute(physical, NextForm(viewState), "POST");
        Assert.Contains(">1<", html2.Replace(" ", ""));

        var state2 = ExtractViewState(html2);
        Assert.NotEqual(viewState, state2);

        var (html3, _, _) = Execute(physical, NextForm(state2), "POST");
        Assert.Contains(">2<", html3.Replace(" ", ""));
    }

    [Fact]
    public void Master_pages_compose_content_placeholders()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Site.master"),
            """
            <%@ Master Language="C#" Codebehind="Site.master.cs" Inherits="MyApp.SiteMaster" %>
            <html><body>
            <form id="form1" runat="server">
              <h1>MASTER</h1>
              <asp:Label ID="MasterInfo" runat="server" />
              <asp:ContentPlaceHolder ID="Main" runat="server"><p>default</p></asp:ContentPlaceHolder>
            </form>
            </body></html>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Site.master.cs"),
            """
            namespace MyApp
            {
                public partial class SiteMaster : System.Web.UI.MasterPage
                {
                    protected void Page_Load(object sender, System.EventArgs e)
                    {
                        MasterInfo.Text = "master-load";
                    }
                }
            }
            """);

        var physical = WritePage("Child.aspx",
            """
            <%@ Page Language="C#" Codebehind="Child.aspx.cs" Inherits="MyApp.ChildPage" MasterPageFile="~/Site.master" %>
            <asp:Content ContentPlaceHolderID="Main" runat="server">
              <p>CHILD CONTENT</p>
              <asp:Label ID="Info" runat="server" />
            </asp:Content>
            """,
            """
            using System.Web.UI;

            namespace MyApp
            {
                public partial class ChildPage : Page
                {
                    protected void Page_Load(object sender, System.EventArgs e)
                    {
                        Info.Text = "via-codebehind";
                    }
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        Assert.Contains("MASTER", html);
        Assert.Contains("CHILD CONTENT", html);
        Assert.DoesNotContain("default", html);
        Assert.Contains("via-codebehind", html);
        // Master codebehind Page_Load must run (child control lifecycle).
        Assert.Contains("master-load", html);
    }

    [Fact]
    public void Repeater_binds_data_with_Eval_and_survives_postback()
    {
        var physical = WritePage("List.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="List.aspx.cs" Inherits="MyApp.ListPage" %>
            <form id="form1" runat="server">
              <asp:Repeater ID="R1" runat="server" OnItemCommand="R1_ItemCommand">
                <ItemTemplate>
                  <span><%# Eval("Name") %><asp:LinkButton ID="Pick" runat="server" Text="go" CommandName="pick" /></span>
                </ItemTemplate>
              </asp:Repeater>
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Collections.Generic;
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public class Item { public string Name { get; set; } }

                public partial class ListPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        if (!IsPostBack)
                        {
                            R1.DataSource = new List<Item> { new Item { Name = "Alpha" }, new Item { Name = "Beta" } };
                            R1.DataBind();
                        }
                    }

                    protected void R1_ItemCommand(object source, RepeaterCommandEventArgs e)
                    {
                        Info.Text = "cmd:" + e.CommandName;
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        Assert.Contains("Alpha", html1);
        Assert.Contains("Beta", html1);

        // Click the first item's link button (post-back with view state only).
        var viewState = ExtractViewState(html1);
        var target = ExtractPostBackTarget(html1);
        Assert.Contains("Pick", target);

        var form = new NameValueCollection
        {
            ["__VIEWSTATE"] = viewState,
            ["__EVENTTARGET"] = target,
            ["__EVENTARGUMENT"] = "",
        };

        var (html2, _, _) = Execute(physical, form, "POST");
        Assert.Contains("cmd:pick", html2);
        Assert.Contains("Alpha", html2);
    }

    [Fact]
    public void Validators_run_server_side()
    {
        var physical = WritePage("Val.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Val.aspx.cs" Inherits="MyApp.ValPage" %>
            <form id="form1" runat="server">
              <asp:TextBox ID="Email" runat="server" />
              <asp:RequiredFieldValidator ID="Req" runat="server" ControlToValidate="Email" ErrorMessage="obrigatório" />
              <asp:Button ID="Button1" runat="server" Text="Send" OnClick="Button1_Click" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class ValPage : Page
                {
                    protected void Button1_Click(object sender, EventArgs e)
                    {
                        Info.Text = IsValid ? "válido" : "inválido";
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        var viewState = ExtractViewState(html1);

        // Post-back with an empty value: validator must fail.
        var form = new NameValueCollection
        {
            ["__VIEWSTATE"] = viewState,
            ["__EVENTTARGET"] = "form1$Button1",
            ["__EVENTARGUMENT"] = "",
            ["form1$Email"] = "",
        };

        var (html2, _, _) = Execute(physical, form, "POST");
        Assert.Contains("inválido", System.Net.WebUtility.HtmlDecode(html2));
    }

    // ------------------------------------------------------------------

    private static string ExtractViewState(string html) =>
        Regex.Match(html, "name=\"__VIEWSTATE\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static string ExtractPostBackTarget(string html) =>
        Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)").Groups[1].Value;

    private static string Unescape(string html) =>
        html.Replace("&#39;", "'").Replace("&quot;", "\"").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");

    private string WritePage(string name, string markup, string codebehind)
    {
        var physical = Path.Combine(_siteRoot, name);
        File.WriteAllText(physical, markup);
        File.WriteAllText(physical + ".cs", codebehind);
        return physical;
    }

    private (string Html, System.Web.UI.Page Page, System.Web.HttpContext Context) Execute(
        string physicalPath, NameValueCollection form = null, string method = "GET")
    {
        PageCompiler.Configure(_siteRoot);
        var virtualPath = "/" + Path.GetFileName(physicalPath);
        var compiled = PageCompiler.GetPage(virtualPath, physicalPath);

        var core = new DefaultHttpContext();
        core.Request.Method = method;
        core.Request.Path = virtualPath;

        var webContext = new System.Web.HttpContext(core, _siteRoot,
            form ?? new NameValueCollection()) { Request = { PhysicalPath = physicalPath } };

        var page = (System.Web.UI.Page)Activator.CreateInstance(compiled.PageType);
        page.MasterType = compiled.MasterType;
        page.ProcessRequest(webContext);

        return (webContext.Response.Buffer.ToString(), page, webContext);
    }
}
