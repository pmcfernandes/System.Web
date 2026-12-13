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

    [Fact]
    public void GridView_edits_and_deletes_rows()
    {
        var physical = WritePage("Edit.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Edit.aspx.cs" Inherits="MyApp.EditPage" %>
            <form id="form1" runat="server">
              <asp:GridView ID="Grid1" runat="server" AutoGenerateColumns="false" DataKeyNames="Id"
                  OnRowUpdating="Grid1_Updating">
                <Columns>
                  <asp:BoundField HeaderText="Name" DataField="Name" />
                  <asp:CommandField ShowEditButton="true" ShowDeleteButton="true" />
                </Columns>
              </asp:GridView>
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
                public class Item { public int Id { get; set; } public string Name { get; set; } }

                public partial class EditPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        if (!IsPostBack)
                        {
                            Grid1.DataSource = new List<Item>
                            {
                                new Item { Id = 1, Name = "Alpha" },
                                new Item { Id = 2, Name = "Bravo" },
                                new Item { Id = 3, Name = "Charlie" },
                            };
                            Grid1.DataBind();
                        }
                    }

                    protected void Grid1_Updating(object source, GridViewUpdateEventArgs e)
                    {
                        Info.Text = "updating:" + e.RowIndex + ":key" + e.Keys["Id"];
                    }
                }
            }
            """);

        string MatchLink(string html, string text) =>
            Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)[^>]*>\s*" + text + @"\s*</a>").Groups[1].Value;

        var (html1, _, _) = Execute(physical);
        Assert.Contains(">Alpha<", html1);
        Assert.Contains(">Bravo<", html1);
        Assert.Contains(">Charlie<", html1);

        // 1. Click "edit" on the second row (Bravo).
        var editTargets = Regex.Matches(Unescape(html1),
            @"__doPostBack\('([^']*)',''\)[^>]*>\s*edit\s*</a>").Select(m => m.Groups[1].Value).ToList();
        Assert.True(editTargets.Count >= 2);

        var (html2, _, _) = Execute(physical, BuildPostBack(html1, editTargets[1]), "POST");
        Assert.Contains("value=\"Bravo\"", html2);
        Assert.Contains("update", html2);
        Assert.Contains("cancel", html2);

        // 2. Change the text box value and click "update".
        var textBoxName = Regex.Match(html2,
            "name=\"([^\"]*)\"[^>]*value=\"Bravo\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(textBoxName));

        var updateForm = BuildPostBack(html2, MatchLink(html2, "update"));
        updateForm[textBoxName] = "Bravo2";
        var (html3, _, _) = Execute(physical, updateForm, "POST");

        Assert.Contains(">Bravo2<", html3);
        Assert.Contains("updating:1:key2", html3);
        Assert.DoesNotContain(">Bravo<", html3);

        // 3. Click "delete" on the first row (Alpha).
        var (html4, _, _) = Execute(physical, BuildPostBack(html3, MatchLink(html3, "delete")), "POST");
        Assert.DoesNotContain(">Alpha<", html4);
        Assert.Contains(">Bravo2<", html4);
        Assert.Contains(">Charlie<", html4);
    }

    [Fact]
    public void FormView_edits_inserts_and_deletes()
    {
        var physical = WritePage("Fv.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Fv.aspx.cs" Inherits="MyApp.FvPage" %>
            <form id="form1" runat="server">
              <asp:FormView ID="FV1" runat="server" DataKeyNames="Id" AllowPaging="true"
                  OnItemUpdating="FV1_Updating" OnItemInserted="FV1_Inserted">
                <ItemTemplate>
                  <span><%# Eval("Name") %></span>
                  <asp:LinkButton ID="Edit" runat="server" Text="edit" CommandName="Edit" />
                  <asp:LinkButton ID="Delete" runat="server" Text="delete" CommandName="Delete" />
                  <asp:LinkButton ID="New" runat="server" Text="new" CommandName="New" />
                </ItemTemplate>
                <EditItemTemplate>
                  <asp:TextBox ID="NameBox" runat="server" Text='<%# Bind("Name") %>' />
                  <asp:LinkButton ID="Update" runat="server" Text="update" CommandName="Update" />
                  <asp:LinkButton ID="Cancel" runat="server" Text="cancel" CommandName="Cancel" />
                </EditItemTemplate>
                <InsertItemTemplate>
                  <asp:TextBox ID="NewNameBox" runat="server" Text='<%# Bind("Name") %>' />
                  <asp:LinkButton ID="Insert" runat="server" Text="insert" CommandName="Insert" />
                  <asp:LinkButton ID="Cancel2" runat="server" Text="cancel" CommandName="Cancel" />
                </InsertItemTemplate>
              </asp:FormView>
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
                public class Item { public int Id { get; set; } public string Name { get; set; } }

                public partial class FvPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        if (!IsPostBack)
                        {
                            FV1.DataSource = new List<Item>
                            {
                                new Item { Id = 1, Name = "Alpha" },
                                new Item { Id = 2, Name = "Bravo" },
                            };
                            FV1.DataBind();
                        }
                    }

                    protected void FV1_Updating(object source, FormViewUpdateEventArgs e)
                    {
                        Info.Text = "updating:key" + e.Keys["Id"];
                    }

                    protected void FV1_Inserted(object source, EventArgs e)
                    {
                        Info.Text = "inserted";
                    }
                }
            }
            """);

        string MatchLink(string html, string text) =>
            Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)[^>]*>\s*" + text + @"\s*</a>").Groups[1].Value;

        var (html1, _, _) = Execute(physical);
        Assert.Contains("Alpha", html1);

        // 1. Edit → update the name.
        var (html2, _, _) = Execute(physical, BuildPostBack(html1, MatchLink(html1, "edit")), "POST");
        Assert.Contains("value=\"Alpha\"", html2);

        var textBox = Regex.Match(html2, "name=\"([^\"]*)\"[^>]*value=\"Alpha\"").Groups[1].Value;
        var updateForm = BuildPostBack(html2, MatchLink(html2, "update"));
        updateForm[textBox] = "AlphaX";

        var (html3, _, _) = Execute(physical, updateForm, "POST");
        Assert.Contains("AlphaX", html3);
        Assert.Contains("updating:key1", html3);

        // 2. New → insert a record (goes to the end: page 3).
        var (html4, _, _) = Execute(physical, BuildPostBack(html3, MatchLink(html3, "new")), "POST");
        var newBox = Regex.Match(html4, "name=\"([^\"]*NewNameBox)\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(newBox));
        var insertForm = BuildPostBack(html4, MatchLink(html4, "insert"));
        insertForm[newBox] = "Delta";

        var (html5, _, _) = Execute(physical, insertForm, "POST");
        Assert.Contains("inserted", html5);

        var (html6, _, _) = Execute(physical,
            BuildPostBack(html5, MatchLink(html5, "3")), "POST");
        Assert.Contains("Delta", html6);

        // 3. Delete Delta again.
        var (html7, _, _) = Execute(physical, BuildPostBack(html6, MatchLink(html6, "delete")), "POST");
        Assert.DoesNotContain("Delta", html7);
    }

    [Fact]
    public void DetailsView_edits_and_pages_records()
    {
        var physical = WritePage("Dv.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Dv.aspx.cs" Inherits="MyApp.DvPage" %>
            <form id="form1" runat="server">
              <asp:DetailsView ID="DV1" runat="server" AutoGenerateRows="true" DataKeyNames="Id"
                  AutoGenerateEditButton="true" AllowPaging="true" OnItemUpdated="DV1_Updated" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Collections.Generic;
            using System.Web.UI;

            namespace MyApp
            {
                public class Item { public int Id { get; set; } public string Name { get; set; } }

                public partial class DvPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        if (!IsPostBack)
                        {
                            DV1.DataSource = new List<Item>
                            {
                                new Item { Id = 1, Name = "Alpha" },
                                new Item { Id = 2, Name = "Bravo" },
                            };
                            DV1.DataBind();
                        }
                    }

                    protected void DV1_Updated(object source, EventArgs e)
                    {
                        Info.Text = "updated";
                    }
                }
            }
            """);

        string MatchLink(string html, string text) =>
            Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)[^>]*>\s*" + text + @"\s*</a>").Groups[1].Value;

        var (html1, _, _) = Execute(physical);
        Assert.Contains("Alpha", html1);
        Assert.Contains(">Name<", html1);

        // Edit the first record.
        var (html2, _, _) = Execute(physical, BuildPostBack(html1, MatchLink(html1, "edit")), "POST");
        var textBox = Regex.Match(html2, "name=\"([^\"]*)\"[^>]*value=\"Alpha\"").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(textBox));

        var updateForm = BuildPostBack(html2, MatchLink(html2, "update"));
        updateForm[textBox] = "Alpha2";
        var (html3, _, _) = Execute(physical, updateForm, "POST");
        Assert.Contains("Alpha2", html3);
        Assert.Contains("updated", html3);

        // Page to the second record.
        var (html4, _, _) = Execute(physical, BuildPostBack(html3, MatchLink(html3, "2")), "POST");
        Assert.Contains("Bravo", html4);
    }

    [Fact]
    public void Wizard_navigates_between_steps()
    {
        var physical = WritePage("Wz.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Wz.aspx.cs" Inherits="MyApp.WzPage" %>
            <form id="form1" runat="server">
              <asp:Wizard ID="W1" runat="server" OnFinishButtonClick="W1_Finish">
                <asp:WizardStep ID="S1" runat="server" Title="Step one">
                  <asp:TextBox ID="Box1" runat="server" />
                </asp:WizardStep>
                <asp:WizardStep ID="S2" runat="server" Title="Step two">
                  <asp:Label ID="L2" runat="server" Text="second-step" />
                </asp:WizardStep>
                <asp:WizardStep ID="S3" runat="server" Title="Step three" StepType="Finish">
                  <asp:Label ID="L3" runat="server" Text="third-step" />
                </asp:WizardStep>
              </asp:Wizard>
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public partial class WzPage : Page
                {
                    protected void W1_Finish(object source, WizardNavigationEventArgs e)
                    {
                        Info.Text = "finished";
                    }
                }
            }
            """);

        // Step 1.
        var (html1, _, _) = Execute(physical);
        Assert.Contains("Step one", html1);
        Assert.DoesNotContain("second-step", html1);

        // Next → step 2 (the wizard posts its own ID with the command argument).
        var wizardTarget = Regex.Match(Unescape(html1), @"__doPostBack\('([^']*)','Next'\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(wizardTarget));

        var next1 = BuildPostBack(html1, wizardTarget);
        next1["__EVENTARGUMENT"] = "Next";
        var (html2, _, _) = Execute(physical, next1, "POST");
        Assert.Contains("second-step", html2);
        Assert.Contains("Step two", html2);
        Assert.DoesNotContain("third-step", html2);

        // Next → step 3 (finish step).
        var next2 = BuildPostBack(html2, wizardTarget);
        next2["__EVENTARGUMENT"] = "Next";
        var (html3, _, _) = Execute(physical, next2, "POST");
        Assert.Contains("third-step", html3);

        // Previous → back to step 2 (data in step 1 survives in view state).
        var prev = BuildPostBack(html3, wizardTarget);
        prev["__EVENTARGUMENT"] = "Previous";
        var (html4, _, _) = Execute(physical, prev, "POST");
        Assert.Contains("second-step", html4);

        // Forward again and finish.
        var next3 = BuildPostBack(html4, wizardTarget);
        next3["__EVENTARGUMENT"] = "Next";
        var (html5, _, _) = Execute(physical, next3, "POST");
        var finish = BuildPostBack(html5, wizardTarget);
        finish["__EVENTARGUMENT"] = "Finish";
        var (html6, _, _) = Execute(physical, finish, "POST");
        Assert.Contains("finished", html6);
    }

    [Fact]
    public async Task Output_cache_serves_cached_renders()
    {
        var counterKey = "outcache-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(_siteRoot, "Cached.aspx"),
            $"""
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Cached.aspx.cs" Inherits="MyApp.CachedPage" %>
            <%@ OutputCache Duration="60" VaryByParam="none" %>
            <form id="form1" runat="server">
              <asp:Label ID="Hits" runat="server" />
            </form>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Cached.aspx.cs"),
            $$"""
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class CachedPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        var count = (Application["{{counterKey}}"] as int? ?? 0) + 1;
                        Application["{{counterKey}}"] = count;
                        Hits.Text = "hits:" + count;
                    }
                }
            }
            """);

        var (firstHtml, firstCache) = await ExecuteViaHost("/Cached.aspx");
        Assert.Contains("hits:1", firstHtml);
        Assert.NotEqual("hit", firstCache);

        // Second request within the cache duration: served from the cache and
        // the page does not execute again.
        var (secondHtml, secondCache) = await ExecuteViaHost("/Cached.aspx");
        Assert.Equal("hit", secondCache);
        Assert.Contains("hits:1", secondHtml);
    }

    [Fact]
    public void Culture_and_trace_directives_work()
    {
        var physical = WritePage("Tr.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Tr.aspx.cs"
                Inherits="MyApp.TrPage" Culture="pt-PT" UICulture="en-US" Trace="true" %>
            <form id="form1" runat="server">
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Globalization;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class TrPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        Trace.Write("lifecycle", "trace-message");
                        Info.Text = CultureInfo.CurrentCulture.Name + "/" + CultureInfo.CurrentUICulture.Name;
                    }
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        Assert.Contains("pt-PT/en-US", html);
        Assert.Contains("Trace Information", html);
        Assert.Contains("trace-message", html);
        Assert.Contains("Control Tree", html);
        Assert.Contains("PreRender", html);
    }

    [Fact]
    public void UpdatePanel_renders_partial_async_responses()
    {
        var physical = WritePage("Ajax.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Ajax.aspx.cs" Inherits="MyApp.AjaxPage" %>
            <form id="form1" runat="server">
              <asp:ScriptManager ID="sm" runat="server" />
              <asp:UpdatePanel ID="up1" runat="server">
                <ContentTemplate>
                  <asp:Label ID="L1" runat="server" Text="Count: 0" />
                  <asp:Button ID="B1" runat="server" Text="+" OnClick="B1_Click" />
                </ContentTemplate>
              </asp:UpdatePanel>
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class AjaxPage : Page
                {
                    private int Count
                    {
                        get => ViewState["C"] as int? ?? 0;
                        set => ViewState["C"] = value;
                    }

                    protected void B1_Click(object sender, EventArgs e)
                    {
                        Count++;
                    }

                    protected override void OnPreRender(EventArgs e)
                    {
                        base.OnPreRender(e);
                        L1.Text = "Count: " + Count;
                    }
                }
            }
            """);

        // The ScriptManager client script must be present.
        var (html1, _, _) = Execute(physical);
        Assert.Contains("__wfAsyncInstalled", html1);
        Assert.Contains("Count: 0", html1);

        // Async post-back: the payload contains only the updated panel.
        var target = ExtractPostBackTarget(html1);
        var asyncForm = BuildPostBack(html1, target);
        asyncForm["__ASYNCPOST"] = "true";

        var (html2, page, _) = Execute(physical, asyncForm, "POST");
        Assert.StartsWith("{", html2);

        string payloadViewState;
        string payloadEventValidation;
        using (var doc = System.Text.Json.JsonDocument.Parse(html2))
        {
            var panels = doc.RootElement.GetProperty("panels");
            var updated = "";
            foreach (var property in panels.EnumerateObject())
                updated += property.Value.GetString();
            Assert.Contains("Count: 1", updated);

            payloadViewState = doc.RootElement.GetProperty("viewState").GetString();
            payloadEventValidation = doc.RootElement.GetProperty("eventValidation").GetString();
            Assert.False(string.IsNullOrEmpty(payloadViewState));
        }

        // A regular post-back still works and keeps the count (state from the
        // async payload round-trips).
        var form3 = BuildPostBack(html1, target);
        form3["__VIEWSTATE"] = payloadViewState;
        form3["__EVENTVALIDATION"] = payloadEventValidation;
        var (html3, _, _) = Execute(physical, form3, "POST");
        Assert.Contains("Count: 2", html3);
    }

    /// <summary>Executes a page through the host pipeline (middleware-level features).</summary>
    private async Task<(string Html, string CacheHeader)> ExecuteViaHost(string virtualPath)
    {
        PageCompiler.Configure(_siteRoot);
        var core = new DefaultHttpContext();
        core.Request.Method = "GET";
        core.Request.Path = virtualPath;
        core.Response.Body = new MemoryStream();

        await WebForms.Hosting.PageExecutor.ExecuteAsync(core, _siteRoot, virtualPath);

        core.Response.Body.Position = 0;
        var html = await new StreamReader(core.Response.Body).ReadToEndAsync();
        return (html, core.Response.Headers["X-WebForms-Cache"].ToString());
    }

    [Fact]
    public void ObjectDataSource_supports_declarative_binding_and_editing()
    {
        var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
        var productType = "Product_" + suffix;
        var repoType = "Repo_" + suffix;

        var physical = WritePage("Ods.aspx",
            $"""
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Ods.aspx.cs" Inherits="MyApp.OdsPage" %>
            <form id="form1" runat="server">
              <asp:ObjectDataSource ID="Src" runat="server" TypeName="MyApp.{repoType}"
                  SelectMethod="SelectAll" UpdateMethod="Update" DeleteMethod="Delete"
                  InsertMethod="Insert" DataObjectTypeName="MyApp.{productType}" />
              <asp:GridView ID="Grid1" runat="server" DataSourceID="Src" DataKeyNames="Id" AutoGenerateColumns="false">
                <Columns>
                  <asp:BoundField HeaderText="Name" DataField="Name" />
                  <asp:CommandField ShowEditButton="true" ShowDeleteButton="true" />
                </Columns>
              </asp:GridView>
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public class {{productType}} { public int Id { get; set; } public string Name { get; set; } }

                public class {{repoType}}
                {
                    public static readonly List<{{productType}}> Store = new List<{{productType}}>
                    {
                        new {{productType}} { Id = 1, Name = "Alpha" },
                        new {{productType}} { Id = 2, Name = "Bravo" },
                    };

                    public List<{{productType}}> SelectAll() => Store.ToList();

                    public void Update({{productType}} p)
                    {
                        var index = Store.FindIndex(x => x.Id == p.Id);
                        if (index >= 0) Store[index] = p;
                    }

                    public void Delete(int Id) => Store.RemoveAll(x => x.Id == Id);

                    public void Insert({{productType}} p)
                    {
                        p.Id = (Store.Count == 0 ? 0 : Store.Max(x => x.Id)) + 1;
                        Store.Add(p);
                    }
                }

                public partial class OdsPage : Page
                {
                }
            }
            """);

        string MatchLink(string html, string text) =>
            Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)[^>]*>\s*" + text + @"\s*</a>").Groups[1].Value;

        // 1. Declarative binding: no DataBind() call anywhere.
        var (html1, _, _) = Execute(physical);
        Assert.Contains(">Alpha<", html1);
        Assert.Contains(">Bravo<", html1);

        // 2. Edit the second row: the ObjectDataSource runs Update(Product).
        var editTargets = Regex.Matches(Unescape(html1),
            @"__doPostBack\('([^']*)',''\)[^>]*>\s*edit\s*</a>").Select(m => m.Groups[1].Value).ToList();
        var (html2, _, _) = Execute(physical, BuildPostBack(html1, editTargets[1]), "POST");

        var textBox = Regex.Match(html2, "name=\"([^\"]*)\"[^>]*value=\"Bravo\"").Groups[1].Value;
        var updateForm = BuildPostBack(html2, MatchLink(html2, "update"));
        updateForm[textBox] = "BravoX";

        var (html3, _, _) = Execute(physical, updateForm, "POST");
        Assert.Contains(">BravoX<", html3);
        Assert.DoesNotContain(">Bravo<", html3);

        // 3. Delete the first row: the ObjectDataSource runs Delete(Id).
        var (html4, _, _) = Execute(physical, BuildPostBack(html3, MatchLink(html3, "delete")), "POST");
        Assert.DoesNotContain(">Alpha<", html4);
        Assert.Contains(">BravoX<", html4);
    }

    [Fact]
    public void SqlDataSource_binds_updates_and_inserts()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), "wf_" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText =
                    "CREATE TABLE Products (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);" +
                    "INSERT INTO Products (Id, Name) VALUES (1, 'Alpha'), (2, 'Bravo');";
                command.ExecuteNonQuery();
            }

            var physical = WritePage("Sds.aspx",
                $"""
                <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Sds.aspx.cs" Inherits="MyApp.SdsPage" %>
                <form id="form1" runat="server">
                  <asp:SqlDataSource ID="Src" runat="server"
                      ProviderName="Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite"
                      ConnectionString="Data Source={dbPath}"
                      SelectCommand="SELECT Id, Name FROM Products ORDER BY Id"
                      UpdateCommand="UPDATE Products SET Name = @Name WHERE Id = @Id"
                      InsertCommand="INSERT INTO Products (Name) VALUES (@Name)" />
                  <asp:GridView ID="Grid1" runat="server" DataSourceID="Src" DataKeyNames="Id"
                      AutoGenerateEditButton="true" />
                  <asp:FormView ID="FV1" runat="server" DataSourceID="Src" DataKeyNames="Id" DefaultMode="Insert"
                      OnItemInserted="FV1_Inserted">
                    <InsertItemTemplate>
                      <asp:TextBox ID="NewName" runat="server" Text='<%# Bind("Name") %>' />
                      <asp:LinkButton ID="Insert" runat="server" Text="insert" CommandName="Insert" />
                    </InsertItemTemplate>
                  </asp:FormView>
                  <asp:Label ID="Info" runat="server" />
                </form>
                """,
                """
                using System;
                using System.Web.UI;

                namespace MyApp
                {
                    public partial class SdsPage : Page
                    {
                        protected void FV1_Inserted(object source, EventArgs e)
                        {
                            // Classic pattern: rebind the other data controls.
                            Grid1.DataBind();
                            Info.Text = "inserted";
                        }
                    }
                }
                """);

            string MatchLink(string html, string text) =>
                Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)[^>]*>\s*" + text + @"\s*</a>").Groups[1].Value;

            // 1. Dictionary rows auto-generate columns.
            (string Html, System.Web.UI.Page Page, System.Web.HttpContext Ctx) Step(string name,
                Func<(string, System.Web.UI.Page, System.Web.HttpContext)> action)
            {
                try { return action(); }
                catch (Exception ex) { throw new Exception("STEP-FAILED: " + name, ex); }
            }

            Assert.Equal(2L, CountRows("SELECT COUNT(*) FROM Products"));

            var (html1, _, _) = Step("get", () => Execute(physical));
            Assert.Contains(">Alpha<", html1);
            Assert.Contains(">Bravo<", html1);

            // 2. Edit the second row (UPDATE ... SET Name = @Name WHERE Id = @Id).
            var editTargets = Regex.Matches(Unescape(html1),
                @"__doPostBack\('([^']*)',''\)[^>]*>\s*edit\s*</a>").Select(m => m.Groups[1].Value).ToList();
            var (html2, _, _) = Step("edit-post", () => Execute(physical, BuildPostBack(html1, editTargets[1]), "POST"));

            var textBox = Regex.Match(html2, "name=\"([^\"]*)\"[^>]*value=\"Bravo\"").Groups[1].Value;
            var updateForm = BuildPostBack(html2, MatchLink(html2, "update"));
            updateForm[textBox] = "Bravo2";
            var (html3, _, _) = Step("update-post", () => Execute(physical, updateForm, "POST"));
            Assert.Contains(">Bravo2<", html3);

            // 3. Insert through the FormView (two-way Bind).
            var newBox = Regex.Match(html3, "name=\"([^\"]*NewName)\"").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(newBox));
            var insertForm = BuildPostBack(html3, MatchLink(html3, "insert"));
            insertForm[newBox] = "Gamma";
            var (html4, _, _) = Step("insert-post", () => Execute(physical, insertForm, "POST"));
            Assert.Contains(">Gamma<", html4);
            Assert.Contains("inserted", html4);

            // 4. The database itself was updated.
            Assert.Equal(2L, CountRows("SELECT COUNT(*) FROM Products WHERE Name IN ('Bravo2', 'Gamma')"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { File.Delete(dbPath); } catch { /* best effort */ }
        }

        long CountRows(string sql)
        {
            using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (long)command.ExecuteScalar();
        }
    }

    [Fact]
    public void Themes_apply_skins_over_markup_properties()
    {
        var themeDirectory = Path.Combine(_siteRoot, "App_Theme", "Blue");
        Directory.CreateDirectory(themeDirectory);
        File.WriteAllText(Path.Combine(themeDirectory, "Blue.skin"),
            """
            <asp:Label runat="server" ForeColor="Red" />
            <asp:Label runat="server" ForeColor="Red" SkinID="Fancy" Text="skin-text" />
            """);

        var physical = WritePage("Theme.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Theme.aspx.cs" Inherits="MyApp.ThemePage" Theme="Blue" %>
            <form id="form1" runat="server">
              <asp:Label ID="L1" runat="server" Text="markup-text" ForeColor="Blue" />
              <asp:Label ID="L2" runat="server" Text="fancy-text" SkinID="Fancy" ForeColor="Green" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class ThemePage : System.Web.UI.Page
                {
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        // Theme skins override markup properties (classic Theme semantics).
        Assert.Contains("#ff0000", html);      // both labels become red
        Assert.DoesNotContain("#0000ff", html); // markup blue overridden
        Assert.Contains("markup-text", html);   // plain label keeps its text
        Assert.Contains("skin-text", html);     // SkinID="Fancy" skin overrides the text
    }

    [Fact]
    public void Menu_renders_the_sitemap_hierarchy()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Web.sitemap"),
            """
            <?xml version="1.0" encoding="utf-8" ?>
            <siteMap>
              <siteMapNode url="~/Default.aspx" title="Home">
                <siteMapNode url="~/Data.aspx" title="Data" />
                <siteMapNode url="~/Tools.aspx" title="Tools">
                  <siteMapNode url="~/Tools/Report.aspx" title="Report" />
                </siteMapNode>
              </siteMapNode>
            </siteMap>
            """);

        var physical = WritePage("Nav.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Nav.aspx.cs" Inherits="MyApp.NavPage" %>
            <form id="form1" runat="server">
              <asp:SiteMapDataSource ID="Src" runat="server" />
              <asp:Menu ID="Menu1" runat="server" DataSourceID="Src" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class NavPage : System.Web.UI.Page
                {
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        Assert.Contains(">Data<", html);      // top level
        Assert.Contains(">Tools<", html);
        Assert.Contains(">Report<", html);    // nested level
        Assert.Contains("href=\"/Data.aspx\"", html);
        Assert.Contains("href=\"/Tools/Report.aspx\"", html);
    }

    [Fact]
    public void Login_authenticates_and_rememberes_the_user()
    {
        var physical = WritePage("Login.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Login.aspx.cs" Inherits="MyApp.LoginPage" %>
            <form id="form1" runat="server">
              <asp:Login ID="Login1" runat="server" OnAuthenticate="Login1_Authenticate"
                  DestinationPageUrl="~/Home.aspx" />
              <asp:LoginName ID="Name1" runat="server" FormatString="user:{0}" />
              <asp:LoginStatus ID="Status1" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public partial class LoginPage : Page
                {
                    protected void Login1_Authenticate(object source, AuthenticateEventArgs e)
                    {
                        e.Authenticated = e.UserName == "alice" && e.Password == "secret";
                    }
                }
            }
            """);

        string MatchLink(string html, string text) =>
            Regex.Match(Unescape(html), @"__doPostBack\('([^']*)',''\)[^>]*>\s*" + text + @"\s*</a>").Groups[1].Value;

        // 1. First load: login form, nobody signed in.
        var (html1, _, _) = Execute(physical);
        Assert.Contains("Remember me", html1);
        Assert.DoesNotContain("user:", html1);

        var userBox = Regex.Match(html1, "name=\"([^\"]*UserName)\"").Groups[1].Value;
        var passBox = Regex.Match(html1, "name=\"([^\"]*Password)\"").Groups[1].Value;
        var loginTarget = ExtractPostBackTarget(html1);
        Assert.True(!string.IsNullOrEmpty(userBox) && !string.IsNullOrEmpty(loginTarget));

        // 2. Wrong password → failure text, no cookie.
        var failForm = BuildPostBack(html1, loginTarget, (userBox, "alice"), (passBox, "wrong"));
        var (html2, _, ctx2) = Execute(physical, failForm, "POST");
        Assert.Contains("Login attempt failed", html2);
        Assert.Null(ctx2.Response.Cookies[System.Web.Security.FormsAuthentication.CookieName]);

        // 3. Correct credentials → auth cookie + redirect to the destination.
        var okForm = BuildPostBack(html1, loginTarget, (userBox, "alice"), (passBox, "secret"));
        var (_, _, ctx3) = Execute(physical, okForm, "POST");
        var cookie = ctx3.Response.Cookies[System.Web.Security.FormsAuthentication.CookieName];
        Assert.NotNull(cookie);
        Assert.Equal("/Home.aspx", ctx3.Response.RedirectLocation);

        // 4. The next request with the cookie shows the user and a logout link.
        var (html4, _, _) = Execute(physical, null, "GET", cookie.Value);
        Assert.Contains("user:alice", html4);
        Assert.Contains("Log Out", html4);
    }

    [Fact]
    public void CustomValidator_validates_on_the_server()
    {
        var physical = WritePage("Cv.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Cv.aspx.cs" Inherits="MyApp.CvPage" %>
            <form id="form1" runat="server">
              <asp:ValidationSummary ID="Summary" runat="server" DisplayMode="SingleParagraph" />
              <asp:TextBox ID="Email" runat="server" />
              <asp:CustomValidator ID="EmailCheck" runat="server" ControlToValidate="Email"
                  ErrorMessage="bad-email" ClientValidationFunction="checkEmail"
                  OnServerValidate="Email_ServerValidate" />
              <asp:Button ID="Go" runat="server" Text="go" OnClick="Go_Click" />
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System;
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public partial class CvPage : Page
                {
                    protected void Email_ServerValidate(object source, ServerValidateEventArgs args)
                    {
                        args.IsValid = args.Value != null && args.Value.EndsWith("@example.com");
                    }

                    protected void Go_Click(object sender, EventArgs e)
                    {
                        Info.Text = IsValid ? "valid" : "invalid";
                    }
                }
            }
            """);

        // Client script carries the custom function name.
        var (html1, _, _) = Execute(physical);
        Assert.Contains("checkEmail", html1);
        Assert.Contains("type:'custom'", html1);

        var viewState = ExtractViewState(html1);
        var eventValidation = ExtractEventValidation(html1);
        var target = ExtractPostBackTarget(html1);

        NameValueCollection Post(string value) => new()
        {
            ["__VIEWSTATE"] = viewState,
            ["__EVENTVALIDATION"] = eventValidation,
            ["__EVENTTARGET"] = target,
            ["__EVENTARGUMENT"] = "",
            ["form1$Email"] = value,
        };

        var (html2, _, _) = Execute(physical, Post("x@other.com"), "POST");
        Assert.Contains("invalid", html2);
        Assert.Contains("bad-email", html2);
        Assert.DoesNotContain("<li>bad-email", html2); // SingleParagraph summary

        var (html3, _, _) = Execute(physical, Post("x@example.com"), "POST");
        Assert.Contains("valid", html3);
    }

    [Fact]
    public async Task Substitution_renders_fresh_content_in_cached_pages()
    {
        var counterKey = "subst-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(_siteRoot, "Sub.aspx"),
            $"""
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Sub.aspx.cs" Inherits="MyApp.SubPage" %>
            <%@ OutputCache Duration="60" VaryByParam="none" %>
            <form id="form1" runat="server">
              <asp:Label ID="Hits" runat="server" />
              <asp:Substitution ID="Stamp" runat="server" MethodName="GetStamp" />
            </form>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Sub.aspx.cs"),
            $$"""
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class SubPage : Page
                {
                    protected void Page_Load(object sender, EventArgs e)
                    {
                        var count = (Application["{{counterKey}}"] as int? ?? 0) + 1;
                        Application["{{counterKey}}"] = count;
                        Hits.Text = "hits:" + count;
                    }

                    public static string GetStamp() => "stamp-" + DateTime.UtcNow.Ticks;
                }
            }
            """);

        var (firstHtml, _) = await ExecuteViaHost("/Sub.aspx");
        Assert.Contains("hits:1", firstHtml);
        var stamp1 = Regex.Match(firstHtml, @"stamp-\d+").Value;
        Assert.False(string.IsNullOrEmpty(stamp1));

        // Cached body, but the substitution region stays fresh.
        var (secondHtml, cacheHeader) = await ExecuteViaHost("/Sub.aspx");
        Assert.Equal("hit", cacheHeader);
        Assert.Contains("hits:1", secondHtml);
        var stamp2 = Regex.Match(secondHtml, @"stamp-\d+").Value;
        Assert.NotEqual(stamp1, stamp2);
    }

    [Fact]
    public void Resource_expressions_resolve_from_resx_files()
    {
        var localDir = Path.Combine(_siteRoot, "App_LocalResources");
        var globalDir = Path.Combine(_siteRoot, "App_GlobalResources");
        Directory.CreateDirectory(localDir);
        Directory.CreateDirectory(globalDir);

        File.WriteAllText(Path.Combine(globalDir, "Strings.resx"),
            """
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <data name="SiteGreeting"><value>global-greeting</value></data>
            </root>
            """);

        var physical = WritePage("Res.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Res.aspx.cs" Inherits="MyApp.ResPage" %>
            <form id="form1" runat="server">
              <asp:Label ID="L1" runat="server" Text='<%$ Resources:Welcome %>' />
              <asp:Label ID="L2" runat="server" Text='<%$ Resources:Strings,SiteGreeting %>' />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class ResPage : System.Web.UI.Page
                {
                }
            }
            """);

        // Local resources live next to the page in App_LocalResources.
        File.WriteAllText(Path.Combine(localDir, "Res.aspx.resx"),
            """
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <data name="Welcome"><value>local-welcome</value></data>
            </root>
            """);

        var (html, _, _) = Execute(physical);
        Assert.Contains("local-welcome", html);
        Assert.Contains("global-greeting", html);
    }

    [Fact]
    public void UpdatePanel_triggers_and_progress_are_rendered()
    {
        var physical = WritePage("Trig.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Trig.aspx.cs" Inherits="MyApp.TrigPage" %>
            <form id="form1" runat="server">
              <asp:ScriptManager ID="sm" runat="server" />
              <asp:Button ID="Outside" runat="server" Text="outside" OnClick="Outside_Click" />
              <asp:Button ID="Full" runat="server" Text="full" OnClick="Outside_Click" />
              <asp:UpdatePanel ID="Panel1" runat="server">
                <Triggers>
                  <asp:AsyncPostBackTrigger ControlID="Outside" />
                  <asp:PostBackTrigger ControlID="Full" />
                </Triggers>
                <ContentTemplate>
                  <asp:Label ID="Info" runat="server" Text="ready" />
                </ContentTemplate>
              </asp:UpdatePanel>
              <asp:UpdateProgress ID="Progress" runat="server">
                <ProgressTemplate><span class="busy">working...</span></ProgressTemplate>
              </asp:UpdateProgress>
            </form>
            """,
            """
            using System;
            using System.Web.UI;

            namespace MyApp
            {
                public partial class TrigPage : Page
                {
                    protected void Outside_Click(object sender, EventArgs e)
                    {
                    }
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        // Progress template is rendered hidden with its marker attribute.
        Assert.Contains("working...", html);
        Assert.Contains("data-wfprogress", html);

        // The PostBackTrigger target is in the full-postback list.
        Assert.Contains("__wfFullPostBack", html);
        Assert.Matches(@"__wfFullPostBack = \['[^']*Full'\]", html);

        // The async trigger updates the panel from outside its content.
        var target = Regex.Match(Unescape(html), @"__doPostBack\('([^']*Outside)',''\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(target));

        var form = BuildPostBack(html, target);
        form["__ASYNCPOST"] = "true";
        var (payload, _, _) = Execute(physical, form, "POST");
        Assert.StartsWith("{", payload);
        Assert.Contains("ready", payload);
    }

    [Fact]
    public void Cross_page_postback_exposes_previous_page()
    {
        var sourcePhysical = WritePage("Source.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Source.aspx.cs" Inherits="MyApp.SourcePage" %>
            <form id="form1" runat="server">
              <asp:Label ID="SrcLabel" runat="server" Text="source-data" />
              <asp:Button ID="Go" runat="server" Text="go" PostBackUrl="~/Target.aspx" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class SourcePage : System.Web.UI.Page
                {
                }
            }
            """);
        var targetPhysical = WritePage("Target.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Target.aspx.cs" Inherits="MyApp.TargetPage" %>
            <form id="form1" runat="server">
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public partial class TargetPage : Page
                {
                    protected void Page_Load(object sender, System.EventArgs e)
                    {
                        var label = PreviousPage?.FindControl("SrcLabel") as Label;
                        Info.Text = "received:" + (label != null ? label.Text : "nothing");
                    }
                }
            }
            """);

        // The source page posts to the target page.
        var (sourceHtml, _, _) = Execute(sourcePhysical);
        Assert.Contains("action='/Target.aspx'", Unescape(sourceHtml));
        var previousPageField = Regex.Match(sourceHtml, "name=\"__PREVIOUSPAGE\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
        Assert.Equal("/Source.aspx", previousPageField);

        var form = BuildPostBack(sourceHtml, ExtractPostBackTarget(sourceHtml));
        form["__PREVIOUSPAGE"] = previousPageField;

        var (targetHtml, _, _) = Execute(targetPhysical, form, "POST");
        Assert.Contains("received:source-data", targetHtml);
    }

    [Fact]
    public void Membership_and_CreateUserWizard_register_users()
    {
        var storePath = Path.Combine(Path.GetTempPath(), "wf_users_" + Guid.NewGuid().ToString("N") + ".json");
        System.Web.Security.Membership.StoreFilePath = storePath;
        try
        {
            var physical = WritePage("Register.aspx",
                """
                <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Register.aspx.cs" Inherits="MyApp.RegisterPage" %>
                <form id="form1" runat="server">
                  <asp:CreateUserWizard ID="Wizard" runat="server" />
                  <asp:Label ID="Info" runat="server" />
                </form>
                """,
                """
                namespace MyApp
                {
                    public partial class RegisterPage : System.Web.UI.Page
                    {
                    }
                }
                """);

            string MatchInput(string html, string name) =>
                Regex.Match(html, "name=\"([^\"]*" + name + ")\"").Groups[1].Value;

            var (html1, _, _) = Execute(physical);
            var target = Regex.Match(Unescape(html1), @"__doPostBack\('([^']*CreateUserButton)',''\)").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(target));

            var form = BuildPostBack(html1, target);
            form[MatchInput(html1, "UserName")] = "newuser";
            form[MatchInput(html1, "Email")] = "new@example.com";
            form[MatchInput(html1, "Password")] = "p@ss";
            form[MatchInput(html1, "ConfirmPassword")] = "p@ss";

            var (html2, _, _) = Execute(physical, form, "POST");
            Assert.Contains("newuser", html2);

            Assert.True(System.Web.Security.Membership.UserExists("newuser"));
            Assert.True(System.Web.Security.Membership.ValidateUser("newuser", "p@ss"));
            Assert.False(System.Web.Security.Membership.ValidateUser("newuser", "wrong"));
        }
        finally
        {
            System.Web.Security.Membership.StoreFilePath = null;
            try { File.Delete(storePath); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task Error_log_records_page_exceptions()
    {
        var logPath = Path.Combine(Path.GetTempPath(), "wf_errors_" + Guid.NewGuid().ToString("N") + ".log");
        System.Web.WebFormsErrorLog.LogFilePath = logPath;
        try
        {
            File.WriteAllText(Path.Combine(_siteRoot, "Boom.aspx"),
                """
                <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Boom.aspx.cs" Inherits="MyApp.BoomPage" %>
                <form id="form1" runat="server"></form>
                """);
            File.WriteAllText(Path.Combine(_siteRoot, "Boom.aspx.cs"),
                """
                using System;
                using System.Web.UI;

                namespace MyApp
                {
                    public partial class BoomPage : Page
                    {
                        protected void Page_Load(object sender, EventArgs e)
                        {
                            throw new InvalidOperationException("boom-message");
                        }
                    }
                }
                """);

            await ExecuteViaHost("/Boom.aspx");

            Assert.True(File.Exists(logPath));
            var log = File.ReadAllText(logPath);
            Assert.Contains("boom-message", log);
            Assert.Contains("InvalidOperationException", log);
        }
        finally
        {
            System.Web.WebFormsErrorLog.LogFilePath = null;
            try { File.Delete(logPath); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Session_End_fires_for_idle_sessions()
    {
        var ended = 0;
        void Handler(object sender, EventArgs e) => ended++;
        System.Web.HttpApplication.Instance ??= (System.Web.HttpApplication)System.Activator.CreateInstance(
            typeof(System.Web.HttpApplication));
        System.Web.HttpApplication.Instance.GetType().GetEvent("SessionEnd")
            .AddEventHandler(System.Web.HttpApplication.Instance,
                (EventHandler)Handler);

        try
        {
            System.Web.SessionStateTracker.Touch("idle-session");
            System.Web.SessionStateTracker.Touch("fresh-session");
            Assert.True(System.Web.SessionStateTracker.TrackedSessions >= 2);

            // Sweep with a zero timeout ends every session.
            System.Web.SessionStateTracker.Sweep(TimeSpan.Zero);
            Assert.True(ended >= 2);

            System.Web.SessionStateTracker.Touch("kept-session");
            System.Web.SessionStateTracker.Sweep(TimeSpan.FromMinutes(10));
            Assert.Equal(1, System.Web.SessionStateTracker.TrackedSessions);
        }
        finally
        {
            System.Web.HttpApplication.Instance.GetType().GetEvent("SessionEnd")
                .RemoveEventHandler(System.Web.HttpApplication.Instance, (EventHandler)Handler);
            System.Web.SessionStateTracker.Sweep(TimeSpan.Zero);
        }
    }

    [Fact]
    public void Rendered_markup_keeps_accessibility_attributes()
    {
        var physical = WritePage("A11y.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="A11y.aspx.cs" Inherits="MyApp.A11yPage" %>
            <form id="form1" runat="server">
              <asp:Label ID="Prompt" runat="server" Text="Your name:" AssociatedControlID="NameBox" />
              <asp:TextBox ID="NameBox" runat="server" />
              <asp:Image ID="Logo" runat="server" ImageUrl="~/logo.png" AlternateText="Company logo" />
              <asp:Button ID="Go" runat="server" Text="Go" OnClick="Go_Click" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class A11yPage : System.Web.UI.Page
                {
                    protected void Go_Click(object sender, System.EventArgs e)
                    {
                    }
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        // Labels are associated with their inputs...
        var textBoxClient = Regex.Match(html, "name=\"([^\"]*NameBox)\"").Groups[1].Value.Replace('$', '_');
        Assert.Contains($"for=\"{textBoxClient}\"", html);

        // ...images have alt text...
        Assert.Contains("alt=\"Company logo\"", html);

        // ...inputs and buttons expose name/id and a visible value.
        Assert.Contains("value=\"Go\"", html);
    }

    [Fact]
    public void TreeView_renders_selects_and_toggles_nodes()
    {
        var physical = WritePage("Tree.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Tree.aspx.cs" Inherits="MyApp.TreePage" %>
            <form id="form1" runat="server">
              <asp:TreeView ID="Tree" runat="server" OnSelectedNodeChanged="Tree_Selected">
                <Nodes>
                  <asp:TreeNode Text="Root" Value="r">
                    <asp:TreeNode Text="ChildA" Value="a" />
                    <asp:TreeNode Text="ChildB" Value="b" Expanded="false">
                      <asp:TreeNode Text="Grand" Value="g" />
                    </asp:TreeNode>
                  </asp:TreeNode>
                </Nodes>
              </asp:TreeView>
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public partial class TreePage : Page
                {
                    protected void Tree_Selected(object source, TreeNodeEventArgs e)
                    {
                        Info.Text = "selected:" + e.Node.Text;
                    }
                }
            }
            """);

        // 1. Nested markup nodes render; collapsed branch is hidden.
        var (html1, _, _) = Execute(physical);
        Assert.Contains(">Root<", html1);
        Assert.Contains(">ChildA<", html1);
        Assert.DoesNotContain(">Grand<", html1);

        // 2. Toggle "ChildB" (path 0:1) expands its children.
        var toggle = Regex.Match(Unescape(html1),
            @"__doPostBack\('([^']*)','toggle:0:1'\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(toggle));
        var toggleForm = BuildPostBack(html1, toggle);
        toggleForm["__EVENTARGUMENT"] = "toggle:0:1";
        var (html2, _, _) = Execute(physical, toggleForm, "POST");
        Assert.Contains(">Grand<", html2);

        // 3. Select "ChildA" (path 0:0) raises SelectedNodeChanged.
        var select = Regex.Match(Unescape(html1),
            @"__doPostBack\('([^']*)','select:0:0'\)").Groups[1].Value;
        var selectForm = BuildPostBack(html1, select);
        selectForm["__EVENTARGUMENT"] = "select:0:0";
        var (html3, _, _) = Execute(physical, selectForm, "POST");
        Assert.Contains("selected:ChildA", html3);
    }

    [Fact]
    public void MultiView_shows_the_active_view_and_BulletedList_raises_clicks()
    {
        var physical = WritePage("Views.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Views.aspx.cs" Inherits="MyApp.ViewsPage" %>
            <form id="form1" runat="server">
              <asp:MultiView ID="MV" runat="server" ActiveViewIndex="0">
                <asp:View ID="V1" runat="server"><asp:Label ID="L1" runat="server" Text="view-one" /></asp:View>
                <asp:View ID="V2" runat="server"><asp:Label ID="L2" runat="server" Text="view-two" /></asp:View>
              </asp:MultiView>
              <asp:Button ID="Next" runat="server" Text="next" OnClick="Next_Click" />
              <asp:BulletedList ID="BL" runat="server" DisplayMode="LinkButton" OnClick="BL_Click">
                <asp:ListItem Text="One" Value="1" />
                <asp:ListItem Text="Two" Value="2" />
              </asp:BulletedList>
              <asp:Label ID="Info" runat="server" />
            </form>
            """,
            """
            using System.Web.UI;
            using System.Web.UI.WebControls;

            namespace MyApp
            {
                public partial class ViewsPage : Page
                {
                    protected void Next_Click(object sender, System.EventArgs e)
                    {
                        MV.ActiveViewIndex = 1;
                    }

                    protected void BL_Click(object source, BulletedListEventArgs e)
                    {
                        Info.Text = "picked:" + e.Item.Text;
                    }
                }
            }
            """);

        // 1. Only the active view renders.
        var (html1, _, _) = Execute(physical);
        Assert.Contains("view-one", html1);
        Assert.DoesNotContain("view-two", html1);

        // 2. Switch views through a post-back.
        var (html2, _, _) = Execute(physical,
            BuildPostBack(html1, ExtractPostBackTarget(html1)), "POST");
        Assert.Contains("view-two", html2);
        Assert.DoesNotContain("view-one", html2);

        // 3. BulletedList item click carries the index.
        var pick = Regex.Match(Unescape(html2),
            @"__doPostBack\('([^']*)','1'\)").Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(pick));
        var pickForm = BuildPostBack(html2, pick);
        pickForm["__EVENTARGUMENT"] = "1";
        var (html3, _, _) = Execute(physical, pickForm, "POST");
        Assert.Contains("picked:Two", html3);
    }

    [Fact]
    public void SiteMapPath_renders_breadcrumbs()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Web.sitemap"),
            """
            <?xml version="1.0" encoding="utf-8" ?>
            <siteMap>
              <siteMapNode url="~/Default.aspx" title="Home">
                <siteMapNode url="~/Section.aspx" title="Section">
                  <siteMapNode url="~/Leaf.aspx" title="Leaf" />
                </siteMapNode>
              </siteMapNode>
            </siteMap>
            """);

        var physical = WritePage("Leaf.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Leaf.aspx.cs" Inherits="MyApp.LeafPage" %>
            <form id="form1" runat="server">
              <asp:SiteMapPath ID="Crumbs" runat="server" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class LeafPage : System.Web.UI.Page
                {
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        Assert.Contains("Home", html);
        Assert.Contains("Section", html);
        Assert.Contains("Leaf", html);
        Assert.Contains("href=\"/Section.aspx\"", html); // ancestors are links
        Assert.Contains("wf-current", html);             // current node is not
    }

    [Fact]
    public void XmlDataSource_binds_hierarchy_with_attribute_fields()
    {
        var xmlPath = Path.Combine(_siteRoot, "menu.xml");
        File.WriteAllText(xmlPath,
            """
            <nodes>
              <node label="Alpha" url="/a.aspx">
                <node label="Nested" url="/n.aspx" />
              </node>
              <node label="Beta" url="/b.aspx" />
            </nodes>
            """);

        var physical = WritePage("Xml.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Xml.aspx.cs" Inherits="MyApp.XmlPage" %>
            <form id="form1" runat="server">
              <asp:XmlDataSource ID="Src" runat="server" DataFile="~/menu.xml" />
              <asp:TreeView ID="Tree" runat="server" DataSourceID="Src"
                  DataTextField="@label" DataNavigateUrlField="@url" DataValueField="@label" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class XmlPage : System.Web.UI.Page
                {
                }
            }
            """);

        var (html, _, _) = Execute(physical);

        Assert.Contains(">Alpha<", html);
        Assert.Contains(">Nested<", html);
        Assert.Contains(">Beta<", html);
        Assert.Contains("href=\"/a.aspx\"", html);
        Assert.Contains("href=\"/n.aspx\"", html);
    }

    [Fact]
    public void Roles_manage_user_role_membership()
    {
        var storePath = Path.Combine(Path.GetTempPath(), "wf_roles_" + Guid.NewGuid().ToString("N") + ".json");
        System.Web.Security.Roles.StoreFilePath = storePath;
        try
        {
            System.Web.Security.Roles.AddUserToRole("alice", "admin");
            System.Web.Security.Roles.AddUserToRole("alice", "editor");
            System.Web.Security.Roles.AddUserToRole("bob", "editor");

            Assert.True(System.Web.Security.Roles.IsUserInRole("alice", "admin"));
            Assert.False(System.Web.Security.Roles.IsUserInRole("bob", "admin"));
            Assert.Equal(2, System.Web.Security.Roles.GetRolesForUser("alice").Length);
            Assert.True(System.Web.Security.Roles.RoleExists("editor"));

            System.Web.Security.Roles.RemoveUserFromRole("alice", "editor");
            Assert.False(System.Web.Security.Roles.IsUserInRole("alice", "editor"));

            Assert.True(System.Web.Security.Roles.DeleteRole("admin"));
            Assert.False(System.Web.Security.Roles.RoleExists("admin"));
        }
        finally
        {
            System.Web.Security.Roles.StoreFilePath = null;
            try { File.Delete(storePath); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task Output_cache_varys_by_header()
    {
        File.WriteAllText(Path.Combine(_siteRoot, "Var.aspx"),
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Var.aspx.cs" Inherits="MyApp.VarPage" %>
            <%@ OutputCache Duration="60" VaryByParam="none" VaryByHeader="X-Variant" %>
            <form id="form1" runat="server">
              <asp:Label ID="Info" runat="server" Text="body" />
            </form>
            """);
        File.WriteAllText(Path.Combine(_siteRoot, "Var.aspx.cs"),
            """
            namespace MyApp
            {
                public partial class VarPage : System.Web.UI.Page
                {
                }
            }
            """);

        async Task<(string Html, string Cache)> GetWithHeader(string value)
        {
            PageCompiler.Configure(_siteRoot);
            var core = new DefaultHttpContext();
            core.Request.Method = "GET";
            core.Request.Path = "/Var.aspx";
            core.Request.Headers["X-Variant"] = value;
            core.Response.Body = new MemoryStream();
            await WebForms.Hosting.PageExecutor.ExecuteAsync(core, _siteRoot, "/Var.aspx");
            core.Response.Body.Position = 0;
            return (await new StreamReader(core.Response.Body).ReadToEndAsync(),
                core.Response.Headers["X-WebForms-Cache"].ToString());
        }

        // Each header value gets its own cache entry.
        var (a1, a1Cache) = await GetWithHeader("one");
        var (a2, a2Cache) = await GetWithHeader("one");
        var (b1, b1Cache) = await GetWithHeader("two");

        Assert.NotEqual("hit", a1Cache);
        Assert.Equal("hit", a2Cache);
        Assert.NotEqual("hit", b1Cache);
        Assert.Contains("body", b1);
    }

    [Fact]
    public void PrecompileAll_compiles_the_site_pages()
    {
        WritePage("Pre1.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Pre1.aspx.cs" Inherits="MyApp.PrePage" %>
            <form id="form1" runat="server"><asp:Label ID="L" runat="server" Text="ok" /></form>
            """,
            """
            namespace MyApp
            {
                public partial class PrePage : System.Web.UI.Page
                {
                }
            }
            """);

        // Synchronous batch compilation: the page compiles without errors and
        // renders afterwards.
        var compiled = PageCompiler.PrecompileAll(_siteRoot);
        Assert.True(compiled >= 1);

        var (html, _, _) = Execute(Path.Combine(_siteRoot, "Pre1.aspx"));
        Assert.Contains("ok", html);
    }

    [Fact]
    public async Task Pages_execute_safely_in_parallel()
    {
        var physical = WritePage("Par.aspx",
            """
            <%@ Page Language="C#" AutoEventWireup="true" Codebehind="Par.aspx.cs" Inherits="MyApp.ParPage" %>
            <form id="form1" runat="server">
              <asp:Label ID="L" runat="server" Text="par-ok" />
              <asp:Button ID="B" runat="server" Text="go" OnClick="B_Click" />
            </form>
            """,
            """
            namespace MyApp
            {
                public partial class ParPage : System.Web.UI.Page
                {
                    protected void B_Click(object sender, System.EventArgs e)
                    {
                        L.Text = "clicked";
                    }
                }
            }
            """);

        var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(() =>
        {
            var (html, _, _) = Execute(physical);
            Assert.Contains("par-ok", html);
        })).ToArray();

        await Task.WhenAll(tasks);
    }

    private string WritePage(string name, string markup, string codebehind)
    {
        var physical = Path.Combine(_siteRoot, name);
        File.WriteAllText(physical, markup);
        File.WriteAllText(physical + ".cs", codebehind);
        return physical;
    }

    private (string Html, System.Web.UI.Page Page, System.Web.HttpContext Context) Execute(
        string physicalPath, NameValueCollection form = null, string method = "GET", string authCookie = null)
    {
        PageCompiler.Configure(_siteRoot);
        var virtualPath = "/" + Path.GetFileName(physicalPath);
        var compiled = PageCompiler.GetPage(virtualPath, physicalPath);

        var core = new DefaultHttpContext();
        core.Request.Method = method;
        core.Request.Path = virtualPath;
        if (authCookie != null)
            core.Request.Headers["Cookie"] = System.Web.Security.FormsAuthentication.CookieName + "=" + authCookie;

        var webContext = new System.Web.HttpContext(core, _siteRoot,
            form ?? new NameValueCollection()) { Request = { PhysicalPath = physicalPath } };

        var page = (System.Web.UI.Page)Activator.CreateInstance(compiled.PageType);
        page.MasterChain = compiled.MasterTypes;
        page.ProcessRequest(webContext);

        return (webContext.Response.Buffer.ToString(), page, webContext);
    }
}
