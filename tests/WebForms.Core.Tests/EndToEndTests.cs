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
        var form = BuildPostBack(firstHtml, "form1$Button1", ("form1$TextBox1", "Mundo"));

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

        NameValueCollection NextForm(string html) => BuildPostBack(html, "form1$Button1");

        var (html2, _, _) = Execute(physical, NextForm(html1), "POST");
        Assert.Contains(">1<", html2.Replace(" ", ""));

        var state2 = ExtractViewState(html2);
        Assert.NotEqual(viewState, state2);

        var (html3, _, _) = Execute(physical, NextForm(html2), "POST");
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

        var form = BuildPostBack(html1, target);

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
        var form = BuildPostBack(html1, "form1$Button1", ("form1$Email", ""));

        var (html2, _, _) = Execute(physical, form, "POST");
        Assert.Contains("inválido", System.Net.WebUtility.HtmlDecode(html2));
    }

    // ------------------------------------------------------------------

    private static string ExtractViewState(string html) =>
        Regex.Match(html, "name=\"__VIEWSTATE\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static string ExtractEventValidation(string html) =>
        Regex.Match(html, "name=\"__EVENTVALIDATION\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    /// <summary>Builds a classic post-back form from a previously rendered page.</summary>
    private static NameValueCollection BuildPostBack(string html, string target,
        params (string Key, string Value)[] extra)
    {
        var form = new NameValueCollection
        {
            ["__VIEWSTATE"] = ExtractViewState(html),
            ["__EVENTVALIDATION"] = ExtractEventValidation(html),
            ["__EVENTTARGET"] = target,
            ["__EVENTARGUMENT"] = "",
        };
        foreach (var (key, value) in extra) form[key] = value;
        return form;
    }

    private static string ExtractPostBackTarget(string html) =>
        Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)").Groups[1].Value;

    private static string Unescape(string html) =>
        html.Replace("&#39;", "'").Replace("&quot;", "\"").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");

    [Fact]
    public void Validation_groups_are_isolated()
    {
        var physical = WritePage("Groups.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Groups.aspx.cs" Inherits="MyApp.GroupsPage" %>
            <form id="form1" runat="server">
              <asp:TextBox ID="BoxA" runat="server" />
              <asp:RequiredFieldValidator ID="VA" runat="server" ControlToValidate="BoxA"
                  ErrorMessage="groupA-required" ValidationGroup="GroupA" />
              <asp:TextBox ID="BoxB" runat="server" />
              <asp:RequiredFieldValidator ID="VB" runat="server" ControlToValidate="BoxB"
                  ErrorMessage="groupB-required" ValidationGroup="GroupB" />
              <asp:Button ID="BtnA" runat="server" ValidationGroup="GroupA" OnClick="BtnA_Click" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class GroupsPage : Page
                {
                    protected void BtnA_Click(object sender, EventArgs e)
                    {
                        Info.Text = IsValid ? "groupA-valid" : "groupA-invalid";
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        var viewState = ExtractViewState(html1);
        var target = ExtractPostBackTarget(html1);

        NameValueCollection Post(string a, string b) =>
            BuildPostBack(html1, target, ("form1$BoxA", a), ("form1$BoxB", b));

        // Group A button with empty BoxA: the GroupA validator must fail even
        // though BoxB (GroupB) is empty as well.
        var (html2, _, _) = Execute(physical, Post("", ""), "POST");
        Assert.Contains("groupA-invalid", html2);
        Assert.Contains("groupA-required</span>", html2);
        Assert.DoesNotContain("groupB-required</span>", html2);

        // Group A button with filled BoxA: GroupB's empty value must NOT
        // invalidate GroupA.
        var (html3, _, _) = Execute(physical, Post("filled", ""), "POST");
        Assert.Contains("groupA-valid", html3);
        Assert.DoesNotContain("groupB-required</span>", html3);
    }

    [Fact]
    public void Nested_master_pages_compose_chain()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Base.master"),
            """
            <%@ Master Language="C#" %>
            <html><body><div id="base">BASE<asp:ContentPlaceHolder ID="Shell" runat="server" /></div></body></html>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Site2.master"),
            """
            <%@ Master Language="C#" MasterPageFile="~/Base.master" %>
            <asp:Content ContentPlaceHolderID="Shell" runat="server">
              <div id="site">SITE<asp:ContentPlaceHolder ID="Main" runat="server" /></div>
            </asp:Content>
            """);

        var physical = WritePage("Deep.aspx",
            """
            <%@ Page Language="C#" Codebehind="Deep.aspx.cs" Inherits="MyApp.DeepPage" MasterPageFile="~/Site2.master" %>
            <asp:Content ContentPlaceHolderID="Main" runat="server">
              <span id="child">CHILD</span>
            </asp:Content>
            """,
            """
            namespace MyApp
            {
                public partial class DeepPage : System.Web.UI.Page
                {
                }
            }
            """);

        var (html, page, _) = Execute(physical);

        Assert.Contains("BASE", html);
        Assert.Contains("SITE", html);
        Assert.Contains("CHILD", html);
        // The chain: page → Site2.master → Base.master.
        Assert.NotNull(page.Master);
        Assert.NotNull(page.Master.Master);
    }

    [Fact]
    public void User_controls_compose_and_handle_their_own_events()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Box.ascx"),
            """
            <%@ Control Language="C#" AutoEventWireup="true" Codebehind="Box.ascx.cs" Inherits="MyBox" %>
            <div class="box">
              <asp:Label ID="Text" runat="server" />
              <asp:Button ID="Inner" runat="server" Text="inner" OnClick="Inner_Click" />
            </div>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Box.ascx.cs"),
            """
            using System;
            using System.Web.UI;

            public partial class MyBox : UserControl
            {
                public string Greeting { get; set; }

                protected void Page_Load(object sender, EventArgs e)
                {
                    Text.Text = Greeting ?? "default";
                }

                protected void Inner_Click(object sender, EventArgs e)
                {
                    Text.Text = "inner-clicked";
                }
            }
            """);

        var physical = WritePage("Host.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Host.aspx.cs" Inherits="MyApp.HostPage" %>
            <%@ Register TagPrefix="uc" TagName="Box" Src="~/Box.ascx" %>
            <form id="form1" runat="server">
              <uc:Box ID="MyBox" runat="server" Greeting="hello-uc" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class HostPage : System.Web.UI.Page
                {
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        Assert.Contains("hello-uc", html1);

        // Click the button inside the user control.
        var viewState = ExtractViewState(html1);
        var target = ExtractPostBackTarget(html1);
        Assert.Contains("Inner", target);

        var form = BuildPostBack(html1, target);

        var (html2, _, _) = Execute(physical, form, "POST");
        Assert.Contains("inner-clicked", html2);
    }

    [Fact]
    public void Global_asax_application_events_fire()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Global.asax"),
            """
            <%@ Application Language="C#" Codebehind="Global.asax.cs" Inherits="MyApp.Global" %>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Global.asax.cs"),
            """
            using System;
            using System.Web;

            namespace MyApp
            {
                public partial class Global : HttpApplication
                {
                    protected void Application_Start(object sender, EventArgs e)
                    {
                        Application["Starts"] = (Application["Starts"] as int? ?? 0) + 1;
                    }

                    protected void Application_BeginRequest(object sender, EventArgs e)
                    {
                        Application["Hits"] = (Application["Hits"] as int? ?? 0) + 1;
                    }
                }
            }
            """);

        var startsBefore = System.Web.HttpApplicationState.Global["Starts"] as int? ?? 0;
        var hitsBefore = System.Web.HttpApplicationState.Global["Hits"] as int? ?? 0;

        var application = PageCompiler.GetApplication(_siteRoot);
        Assert.NotNull(application);

        // The host raises Application_Start at startup (UseWebForms).
        application.RaiseApplicationStart();
        Assert.Equal(startsBefore + 1, System.Web.HttpApplicationState.Global["Starts"] as int?);

        application.RaiseBeginRequest();
        Assert.Equal(hitsBefore + 1, System.Web.HttpApplicationState.Global["Hits"] as int?);
    }

    [Fact]
    public void GridView_sorts_and_pages_through_postbacks()
    {
        var physical = WritePage("Grid.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Grid.aspx.cs" Inherits="MyApp.GridPage" %>
            <form id="form1" runat="server">
              <asp:GridView ID="Grid1" runat="server" AutoGenerateColumns="false"
                  AllowPaging="true" PageSize="2" AllowSorting="true">
                <Columns>
                  <asp:BoundField HeaderText="Name" DataField="Name" SortExpression="Name" />
                </Columns>
              </asp:GridView>
            </form>
            """,
            """
            using System;
            using System.Collections.Generic;
            using System.Web.UI;

            namespace MyApp
            {
                public class Item { public string Name { get; set; } }

                public partial class GridPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        if (!IsPostBack)
                        {
                            Grid1.DataSource = new List<Item>
                            {
                                new Item { Name = "Delta" }, new Item { Name = "Alpha" },
                                new Item { Name = "Echo" }, new Item { Name = "Bravo" },
                                new Item { Name = "Charlie" },
                            };
                            Grid1.DataBind();
                        }
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        Assert.Contains(">Delta<", html1);
        Assert.Contains(">Alpha<", html1);
        Assert.DoesNotContain(">Bravo<", html1);

        var viewState = ExtractViewState(html1);
        var decoded1 = Unescape(html1);

        // Click the column header to sort by Name.
        var sortTarget = Regex.Match(decoded1, @"__doPostBack\('([^']*)',''\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(sortTarget));

        var (html2, _, _) = Execute(physical, BuildPostBack(html1, sortTarget), "POST");

        // Sorted ascending: first page is Alpha, Bravo.
        Assert.Contains(">Alpha<", html2);
        Assert.Contains(">Bravo<", html2);
        Assert.DoesNotContain(">Delta<", html2);

        // Click page "2" of the pager.
        var viewState2 = ExtractViewState(html2);
        var decoded2 = Unescape(html2);
        var pageTarget = Regex.Match(decoded2,
            @"__doPostBack\('([^']*)',''\)[^>]*>\s*2\s*</a>").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(pageTarget));

        var (html3, _, _) = Execute(physical, BuildPostBack(html2, pageTarget), "POST");

        // Page 2 of the sorted data: Charlie, Delta.
        Assert.Contains(">Charlie<", html3);
        Assert.Contains(">Delta<", html3);
        Assert.DoesNotContain(">Alpha<", html3);
    }

    [Fact]
    public void Tampered_view_state_and_forged_targets_are_rejected()
    {
        var physical = WritePage("Secure.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Secure.aspx.cs" Inherits="MyApp.SecurePage" %>
            <form id="form1" runat="server">
              <asp:TextBox ID="Box" runat="server" />
              <asp:Button ID="Go" runat="server" Text="go" OnClick="Go_Click" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class SecurePage : Page
                {
                    protected void Go_Click(object sender, EventArgs e)
                    {
                        Info.Text = "clicked";
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        var viewState = ExtractViewState(html1);
        var target = ExtractPostBackTarget(html1);
        var eventValidation = ExtractEventValidation(html1);
        Assert.False(string.IsNullOrEmpty(eventValidation));

        // 1. A tampered view state must be rejected.
        var tampered = viewState.Substring(0, viewState.Length - 4) +
                       (viewState.EndsWith("AAAA") ? "BBBB" : "AAAA");
        var tamperedForm = BuildPostBack(html1, target);
        tamperedForm["__VIEWSTATE"] = tampered;
        Assert.Throws<System.Web.HttpException>(() => Execute(physical, tamperedForm, "POST"));

        // 2. A forged event target must be rejected by event validation.
        Assert.Throws<System.Web.HttpException>(() =>
            Execute(physical, BuildPostBack(html1, "form1$ForgedButton"), "POST"));

        // 3. A tampered event validation field must be rejected.
        var tamperedValidation = eventValidation.Substring(0, eventValidation.Length - 4) +
                                 (eventValidation.EndsWith("AAAA") ? "BBBB" : "AAAA");
        var tamperedValidationForm = BuildPostBack(html1, target);
        tamperedValidationForm["__EVENTVALIDATION"] = tamperedValidation;
        Assert.Throws<System.Web.HttpException>(() =>
            Execute(physical, tamperedValidationForm, "POST"));

        // 4. The legitimate post-back still works.
        var (html2, _, _) = Execute(physical, BuildPostBack(html1, target), "POST");
        Assert.Contains("clicked", html2);
    }

    [Fact]
    public void Code_blocks_span_server_controls()
    {
        const string markupFormat = """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Span.aspx.cs" Inherits="MyApp.SpanPage" %>
            <form id="form1" runat="server">
              <asp:Label ID="Always" runat="server" Text="always" />
              <% if (ShowExtra) { %>
              <asp:Label ID="Extra" runat="server" Text="extra" />
              <% } %>
            </form>
            """;

        // ShowExtra = true: the control inside the if branch renders.
        var physicalTrue = WritePage("Span.aspx", markupFormat,
            """
            namespace MyApp
            {
                public partial class SpanPage : System.Web.UI.Page
                {
                    public bool ShowExtra => true;
                }
            }
            """);
        var (htmlTrue, _, _) = Execute(physicalTrue);
        Assert.Contains("always", htmlTrue);
        Assert.Contains("extra", htmlTrue);

        // ShowExtra = false: the control stays in the tree but does not render.
        var physicalFalse = Path.Combine(_siteRoot, "Span2.aspx");
        File.WriteAllText(physicalFalse, markupFormat.Replace("Span.aspx.cs", "Span2.aspx.cs"));
        File.WriteAllText(physicalFalse + ".cs",
            """
            namespace MyApp
            {
                public partial class SpanPage : System.Web.UI.Page
                {
                    public bool ShowExtra => false;
                }
            }
            """);
        var (htmlFalse, page, _) = Execute(physicalFalse);
        Assert.Contains("always", htmlFalse);
        Assert.DoesNotContain("extra", htmlFalse);
        Assert.NotNull(page.FindControl("Extra"));
    }

    [Fact]
    public void User_control_instances_are_isolated_and_raise_custom_events()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Counter.ascx"),
            """
            <%@ Control Language="C#" AutoEventWireup="true" Codebehind="Counter.ascx.cs" Inherits="MyCounter" %>
            <div>
              <asp:Label ID="TitleLabel" runat="server" />
              <asp:Button ID="Inc" runat="server" Text="+" OnClick="Inc_Click" />
              <asp:Label ID="CountLabel" runat="server" />
            </div>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Counter.ascx.cs"),
            """
            using System;
            using System.Web.UI;

            public partial class MyCounter : UserControl
            {
                public string Title { get; set; }
                public int Step { get; set; } = 1;

                public event EventHandler Hit;

                public int CurrentCount
                {
                    get => ViewState["Count"] as int? ?? 0;
                    set => ViewState["Count"] = value;
                }

                protected void Page_Load(object sender, EventArgs e)
                {
                    CountLabel.Text = (Title ?? "?") + ":" + CurrentCount;
                }

                protected void Inc_Click(object sender, EventArgs e)
                {
                    CurrentCount += Step;
                    CountLabel.Text = (Title ?? "?") + ":" + CurrentCount;
                    Hit?.Invoke(this, EventArgs.Empty);
                }
            }
            """);

        var physical = WritePage("Two.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Two.aspx.cs" Inherits="MyApp.TwoPage" %>
            <%@ Register TagPrefix="uc" TagName="Counter" Src="~/Counter.ascx" %>
            <form id="form1" runat="server">
              <uc:Counter ID="CtrA" runat="server" Title="A" Step="2" OnHit="CtrA_Hit" />
              <uc:Counter ID="CtrB" runat="server" Title="B" Step="3" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class TwoPage : Page
                {
                    protected void CtrA_Hit(object sender, EventArgs e)
                    {
                        Info.Text = "hit-A";
                    }
                }
            }
            """);

        var (html1, _, _) = Execute(physical);
        Assert.Contains("A:0", html1);
        Assert.Contains("B:0", html1);

        // Click Counter A's "+": Step=2 and the custom event fires.
        var targetA = Regex.Match(Unescape(html1),
            @"__doPostBack\('([^']*CtrA[^']*Inc)',''\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(targetA));

        var (html2, _, _) = Execute(physical, BuildPostBack(html1, targetA), "POST");
        Assert.Contains("A:2", html2);
        Assert.Contains("hit-A", html2);
        Assert.Contains("B:0", html2);

        // Click Counter B's "+": Step=3 and A keeps its own state.
        var targetB = Regex.Match(Unescape(html2),
            @"__doPostBack\('([^']*CtrB[^']*Inc)',''\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(targetB));

        var (html3, _, _) = Execute(physical, BuildPostBack(html2, targetB), "POST");
        Assert.Contains("B:3", html3);
        Assert.Contains("A:2", html3);
    }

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
        page.MasterChain = compiled.MasterTypes;
        page.ProcessRequest(webContext);

        return (webContext.Response.Buffer.ToString(), page, webContext);
    }
}
