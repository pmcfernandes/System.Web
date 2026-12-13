# WebForms — a C# framework for .NET (ASP.NET Web Forms 4.0 style)

A C# framework for .NET that recreates the **ASP.NET Web Forms 4.0** programming
model: `.aspx` pages with `.aspx.cs` codebehind, `runat="server"` server
controls, view state, post-backs, master pages, validation controls and data
binding — all compiled at runtime with Roslyn, just like classic ASP.NET.

```aspx
<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Default.aspx.cs"
    Inherits="WebFormsSite._Default" MasterPageFile="~/Site.master" Title="Home" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <asp:TextBox ID="NameBox" runat="server" />
    <asp:Button ID="GreetButton" runat="server" Text="Greet" OnClick="GreetButton_Click" />
    <asp:Label ID="Greeting" runat="server" />
</asp:Content>
```

```csharp
// Default.aspx.cs — codebehind identical to ASP.NET 4.0
using System;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class _Default : Page
    {
        protected void Page_Load(object sender, EventArgs e) { }

        protected void GreetButton_Click(object sender, EventArgs e)
        {
            Greeting.Text = "Hello, " + NameBox.Text + "!";
        }
    }
}
```

## Repository layout

| Folder | Contents |
|---|---|
| `src/WebForms.Core` | The framework (`System.Web.*` namespaces, compiler, hosting) |
| `samples/WebFormsSite` | Sample site (master page, data binding, validation) |
| `tests/WebForms.Core.Tests` | Unit and end-to-end tests (59 tests) |
| `tests/smoke-test.ps1` | HTTP smoke test against the running sample site |
| `tests/load-test.ps1` | Simple load test (cold/warm latency + throughput) |
| `tests/coverage.ps1` | Test run with code coverage (coverlet) + summary |
| `docs/` | [Custom controls](docs/custom-controls.md), [Migration from ASP.NET 4.0](docs/migration-aspnet4.md), [API reference](docs/api-reference.md) |

## Running

```bash
dotnet run --project samples/WebFormsSite
# open http://localhost:5177/Default.aspx
```

Tests:

```bash
dotnet test tests/WebForms.Core.Tests          # 59 unit + end-to-end tests
pwsh tests/smoke-test.ps1                      # HTTP smoke test (site must be running)
pwsh tests/load-test.ps1                       # load test (site must be running)
pwsh tests/coverage.ps1                        # tests + code coverage summary
```

## Using it in an application

1. Reference `WebForms.Core` from your web project (`Microsoft.NET.Sdk.Web`).
2. Exclude codebehind from normal compilation (it is compiled at runtime):

```xml
<ItemGroup>
  <Compile Remove="**\*.aspx.cs;**\*.master.cs" />
</ItemGroup>
```

3. Register the host in `Program.cs`:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();          // optional, for Session["..."]
var app = builder.Build();
app.UseSession();                       // optional
app.UseWebForms();                      // handles *.aspx
app.Run();
```

4. Optionally add a `web.config` at the root:

```xml
<configuration>
  <appSettings>
    <add key="SiteName" value="My Site" />
  </appSettings>
  <connectionStrings>
    <add name="Default" connectionString="..." providerName="System.Data.SqlClient" />
  </connectionStrings>
  <system.web>
    <compilation debug="true" />
    <customErrors mode="RemoteOnly" defaultRedirect="~/Error.aspx" />
    <pages enableViewState="true" />
    <machineKey validationKey="my-secret-key-change-me" />
  </system.web>
</configuration>
```

## Features

### Page lifecycle (like ASP.NET 4.0)

```
Construct (builds the control tree)
→ OnInit → OnInitComplete
→ LoadViewState (restores __VIEWSTATE)
→ LoadPostData (IPostBackDataHandler)
→ OnLoad
→ RaisePostDataChangedEvent → RaisePostBackEvent (__EVENTTARGET)
→ OnPreRender → OnPreRenderComplete
→ SaveViewState → Render → OnUnload
```

- `AutoEventWireup="true"` automatically wires `Page_Init`, `Page_Load`,
  `Page_PreRender`, `Page_Unload`, `Page_Error`, etc.
- `IsPostBack`, `ViewState`, `Request`, `Response`, `Server`, `Session`,
  `Application`, `Cache`, `ClientScript`, `Master`, `Page.IsValid`.

### Server controls (`runat="server"`)

| Type | Controls |
|---|---|
| `System.Web.UI.WebControls` | `Label`, `TextBox`, `Button`, `LinkButton`, `CheckBox`, `RadioButton`, `DropDownList`, `ListBox`, `ListItem`, `HiddenField`, `Panel`, `PlaceHolder`, `HyperLink`, `Image`, `Literal`, `Content`, `ContentPlaceHolder` |
| Data controls | `Repeater`, `DataList`, `GridView` (+ `BoundField`, `TemplateField`, `CheckBoxField`, `ButtonField`, `HyperLinkField`, `CommandField`), `FormView`, `DetailsView`, `Wizard`, `Menu` |
| Data sources | `ObjectDataSource`, `SqlDataSource` (any ADO.NET provider), `SiteMapDataSource` + `DataSourceID` declarative binding |
| Validation | `RequiredFieldValidator`, `CompareValidator`, `RangeValidator`, `RegularExpressionValidator`, `CustomValidator`, `ValidationSummary` (BulletList/List/SingleParagraph) |
| Navigation & auth | `Menu`, `TreeView`, `MultiView`, `BulletedList`, `SiteMapPath` (Web.sitemap), `Login`, `LoginName`, `LoginStatus`, `CreateUserWizard`, `FormsAuthentication`, `Roles` |
| Caching | `Substitution`, `CacheDependency` |
| `System.Web.UI.HtmlControls` | `HtmlForm`, `HtmlGenericControl`, `HtmlAnchor`, `HtmlImage`, `HtmlInputText`, `HtmlInputPassword`, `HtmlInputHidden`, `HtmlInputSubmit`, `HtmlInputButton`, `HtmlInputReset`, `HtmlInputCheckBox`, `HtmlTitle` |

- Server events: `OnClick="Handler"`, `OnTextChanged`, `OnCheckedChanged`,
  `OnItemCommand`, `OnRowCommand`, `OnServerClick`, ...
- Plain HTML attributes (`class`, `style`, `onclick`, ...) pass through to the output.

### Data binding

```aspx
<asp:Repeater ID="R1" runat="server" OnItemCommand="R1_ItemCommand">
  <HeaderTemplate><ul></HeaderTemplate>
  <ItemTemplate>
    <li><%# Eval("Name") %> — <%# Eval("Price", "{0:C}") %>
      <asp:LinkButton ID="Pick" runat="server" CommandName="select"
          CommandArgument='<%# Eval("Name") %>' />
    </li>
  </ItemTemplate>
  <FooterTemplate></ul></FooterTemplate>
</asp:Repeater>
```

- `<%# Eval("X") %>` / `<%# Bind("X") %>` — inside templates they evaluate
  against the item's `DataItem`; at page level against `Page.DataItem`.
- `<%= expr %>` writes directly to the output; `<%: expr %>` writes HTML-encoded.
- `<% if (...) { %>...<% } %>` — code blocks are supported in the render phase.
- Data controls keep their data in **view state**: just call `DataBind()` inside
  `if (!IsPostBack)` — rows are rebuilt on post-back.

### Master pages

```aspx
<%@ Master Language="C#" Codebehind="Site.master.cs" Inherits="WebFormsSite.SiteMaster" %>
...
<asp:ContentPlaceHolder ID="MainContent" runat="server">...</asp:ContentPlaceHolder>
```

`<asp:Content ContentPlaceHolderID="MainContent" runat="server">` fills the
placeholder; codebehind accesses the master with `((SiteMaster)Master)`.
Master pages can themselves have a `MasterPageFile` (nested master chains).

### User controls (`.ascx`)

```aspx
<%@ Register TagPrefix="uc" TagName="Box" Src="~/Controls/Box.ascx" %>
<uc:Box ID="MyBox" runat="server" Greeting="hello" />
```

`Box.ascx` is a markup file with codebehind (`Inherits="MyBox"`, base class
`UserControl`), compiled with the page: custom properties, events and its own
`Page_Load` work exactly like ASP.NET user controls.

### Global.asax

```csharp
public partial class Global : HttpApplication
{
    protected void Application_Start(object sender, EventArgs e) { }
    protected void Application_BeginRequest(object sender, EventArgs e) { }
    protected void Application_EndRequest(object sender, EventArgs e) { }
    protected void Application_Error(object sender, EventArgs e) { }
    protected void Session_Start(object sender, EventArgs e) { }
    protected void Application_End(object sender, EventArgs e) { }
}
```

### GridView paging and sorting

```aspx
<asp:GridView ID="Grid1" runat="server" AllowPaging="true" PageSize="10"
    AllowSorting="true" OnPageIndexChanging="Grid1_PageIndexChanging">
  <Columns>
    <asp:BoundField HeaderText="Name" DataField="Name" SortExpression="Name" />
  </Columns>
</asp:GridView>
```

- Pager links and sortable column headers are rendered automatically
  (`PageIndexChanging`/`PageIndexChanged`, `Sorting`/`Sorted` events).
- Sorting works in memory over the bound data; the rows are kept in view state.

### Data editing

- **GridView**: `DataKeyNames`, `AutoGenerateEditButton` or
  `<asp:CommandField ShowEditButton="true" ShowDeleteButton="true" />`,
  `EditItemTemplate`, `EditIndex` and the classic events
  (`RowEditing`, `RowUpdating`, `RowUpdated`, `RowCancelingEdit`, `RowDeleting`,
  `RowDeleted`) with `e.Keys`/`e.OldValues`/`e.NewValues` and `e.Cancel`.
- **FormView** and **DetailsView**: single-record editing with
  `ItemTemplate`/`EditItemTemplate`/`InsertItemTemplate`, `CurrentMode`,
  paging and `ItemUpdating/Inserting/Deleting` events.
- **Wizard**: `WizardStep` children, `ActiveStepIndex`, `NextButtonClick` /
  `PreviousButtonClick` / `FinishButtonClick`.
- Two-way binding: `Text='<%# Bind("Name") %>'` feeds `e.NewValues` during
  updates/inserts. For in-memory data sources the new values are applied to the
  data item automatically (use `e.Cancel` to take full control).

### AJAX (UpdatePanel + ScriptManager)

```aspx
<asp:ScriptManager ID="sm" runat="server" />
<asp:UpdatePanel ID="Panel1" runat="server">
  <ContentTemplate>
    <asp:Button ID="B1" runat="server" Text="+" OnClick="B1_Click" />
  </ContentTemplate>
</asp:UpdatePanel>
```

With a `ScriptManager` on the page, post-backs become async: only the panels
that need updating are re-rendered (JSON payload replacing the panel HTML and
round-tripping `__VIEWSTATE`). `UpdateMode="Conditional"` +
`ChildrenAsTriggers="false"` with `Update()` gives manual control.

### Output cache, culture and trace

- `<%@ OutputCache Duration="60" VaryByParam="none" %>` caches the rendered
  page on the server (also `*` or a `;`-separated parameter list);
  `Response.Cache.SetNoStore()/SetMaxAge()/SetExpires()` for cache headers.
- `<%@ Page Culture="pt-PT" UICulture="en-US" %>` sets the request cultures
  (plus `Localize` for unencoded localized text).
- `<%@ Page Trace="true" %>` appends a trace report (timings per lifecycle
  phase, `Trace.Write/Warn` messages and the control tree) to the page output.

### Data source controls (`DataSourceID`)

```aspx
<asp:ObjectDataSource ID="Src" runat="server" TypeName="MyApp.ProductRepository"
    SelectMethod="SelectAll" UpdateMethod="Update" DeleteMethod="Delete"
    DataObjectTypeName="MyApp.Product" />
<asp:GridView ID="Grid1" runat="server" DataSourceID="Src" DataKeyNames="Id"
    AutoGenerateEditButton="true" />
```

- Declarative binding: controls with `DataSourceID` bind automatically on first
  load; edit/insert/delete commands run through the data source.
- `ObjectDataSource` invokes methods by reflection (`SelectParameters` support
  `ControlParameter`/`SessionParameter`).
- `SqlDataSource` runs `SelectCommand`/`UpdateCommand`/`InsertCommand`/
  `DeleteCommand` through any ADO.NET provider (e.g.
  `ProviderName="Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite"`);
  `@Name` parameters resolve from keys/new/old values or parameter collections.

### Themes and skins

```aspx
<%@ Page Theme="Blue" ... %>
```

`App_Theme/Blue/Blue.skin` holds skin declarations (`<asp:Label runat="server"
ForeColor="Navy" />`, optionally with `SkinID`); skin properties override markup
properties, like classic ASP.NET themes.

### SiteMap and Menu

`Web.sitemap` (classic `<siteMapNode>` format) + `SiteMapDataSource` + `Menu`
renders the hierarchy as nested lists (`StaticDisplayLevels` limits depth).
`SiteMap.CurrentNode` marks the active page.

### Forms authentication (Login controls)

`<asp:Login OnAuthenticate="...">` (set `e.Authenticated` in the handler),
`LoginName`, `LoginStatus` and `FormsAuthentication.SetAuthCookie/SignOut` —
cookies are HMAC-signed with the machine key.

### Substitution and CacheDependency

`<asp:Substitution MethodName="GetFreshTime" />` renders a static method's
result on every request, even inside `<%@ OutputCache %>` pages (the cached body
keeps a marker that the host replaces per request). `CacheDependency` invalidates
`Cache.Insert` entries — and `Dependency="web.config"` invalidates cached pages —
when files change.

### Validation groups

`ValidationGroup` on validators, `ValidationSummary` and buttons/links
(`IButtonControl`): clicking a button validates only its group, on the server
and in the client-side `Page_ClientValidate(group)`.

### More classic features

- **Cross-page post-backs**: `PostBackUrl` on buttons/links; the target page
  reads `PreviousPage` (state restored).
- **Resources**: `<%$ Resources:Key %>` (App_LocalResources) and
  `<%$ Resources:File,Key %>` (App_GlobalResources).
- **Membership**: file-backed `Membership` store, `CreateUserWizard`, and the
  `Login` control falls back to `Membership.ValidateUser` when no
  `OnAuthenticate` handler is attached.
- **UpdatePanel triggers**: `AsyncPostBackTrigger`/`PostBackTrigger` and
  `UpdateProgress` progress templates.
- **More navigation**: `TreeView`/`TreeNode` (expand/collapse + selection),
  `MultiView`/`View`, `BulletedList`, `SiteMapPath` breadcrumbs,
  `XmlDataSource` (XML files with `@attribute` binding).
- **Roles**: file-backed `Roles` store (`IsUserInRole`, `AddUserToRole`, ...).
- **Output cache**: `VaryByHeader` and `VaryByControl` variations.
- **Custom controls**: `CompositeControl` with `CreateChildControls`;
  `Label.AssociatedControlID`, `HtmlInputControl.AutoPostBack`,
  `Request.Browser`.
- **Production**: `WebFormsErrorLog` (JSON-lines error log +
  `ErrorLogged` hook), session tracking with `Session_End` and
  `<sessionState timeout="..." />`, background page pre-compilation at startup
  (`PageCompiler.PrecompileAll`).

### View state and post-back

- `__VIEWSTATE`, `__EVENTTARGET`, `__EVENTARGUMENT`, `__EVENTVALIDATION` and
  `__doPostBack` are generated automatically by `<form runat="server">`.
- `IPostBackDataHandler` / `IPostBackEventHandler` follow ASP.NET semantics.
- Non-serializable values are kept server-side (cache) and referenced by token.

### Security

- **View state MAC**: `__VIEWSTATE` and `__EVENTVALIDATION` are signed with
  HMAC-SHA256. Tampered values are rejected with an `HttpException`. The key
  comes from `<machineKey validationKey="..." />` in web.config or is generated
  per application instance.
- **Event validation**: `__EVENTVALIDATION` carries the signed list of valid
  post-back targets; forged targets are rejected (disable per page with
  `EnableEventValidation="false"`).

### Web.config

`WebConfigurationManager.AppSettings`, `.ConnectionStrings`, `.Compilation.Debug`,
`.CustomErrors` (mode `Off`/`On`/`RemoteOnly` + `defaultRedirect`), `.Pages`.
`System.Configuration.ConfigurationManager` is also available.
The file is automatically reloaded when changed.

## Known limitations

- `Menu` renders nested lists (no dynamic popups) and has no inline
  `MenuItem` markup; `Login` authenticates through `OnAuthenticate` (no
  membership provider); no `CreateUserWizard`/`PasswordRecovery`.
- `SqlDataSource` covers the standard commands (no `SelectCountCommand`,
  filtering or optimistic concurrency); `ObjectDataSource` supports
  `DataObjectTypeName` or parameter-based methods.
- Themes apply at construct time (controls created later are not skinned);
  no `StyleSheetTheme`/theme folders per control kit.
- `UpdatePanel` supports `ContentTemplate`, `UpdateMode` and `ChildrenAsTriggers`;
  `Triggers` collections, `UpdateProgress` and script combining are not included.
- `OutputCache` supports `Duration`, `VaryByParam` and file `Dependency`; no
  `VaryByHeader`/`VaryByControl`.
- `<% %>` blocks work across server controls, but the controls in the
  non-executed branches stay in the control tree (use `Visible` for that).

## Architecture

```
WebForms.Core
├── System/Web            HttpContext/Request/Response/Session/Cache
├── System/Web/Configuration   WebConfigurationManager (web.config)
├── System/Web/UI         Control, Page, MasterPage, StateBag, HtmlTextWriter,
│                         DataBinder, BindingContext, ClientScriptManager
│   ├── WebControls       controls + data controls + validation controls
│   └── HtmlControls      HTML controls
├── WebForms/Compilation  AspxParser (AST) → PageGenerator (C#) → PageCompiler (Roslyn)
└── WebForms/Hosting      WebFormsMiddleware + PageExecutor
```

The compilation pipeline mirrors classic ASP.NET: markup is parsed into an AST,
a C# class is generated (`Construct` + `RenderBody` + template methods) together
with a designer *partial class* (fields for controls with `ID`), and everything
is compiled with Roslyn into an assembly loaded in a collectible
`AssemblyLoadContext`, with a timestamp-invalidated cache.
