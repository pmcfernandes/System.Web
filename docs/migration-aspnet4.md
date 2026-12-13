# Migrating from ASP.NET Web Forms 4.0

This framework keeps the ASP.NET 4.0 programming model — namespaces, base
classes, directives and lifecycle are the same — so migration is mostly about
project setup.

## 1. Project setup

| ASP.NET 4.0 | This framework |
|---|---|
| Web Application Project (.csproj, .NET Framework) | SDK project (`Microsoft.NET.Sdk.Web`), .NET 8+/11 |
| `Global.asax` | Same (compiled at runtime) |
| `web.config` (system.web) | Same file; a subset of sections is read (`appSettings`, `connectionStrings`, `compilation`, `customErrors`, `pages`, `machineKey`, `sessionState`) |
| `*.aspx`, `*.master`, `*.ascx` | Same files, same directives |
| `*.aspx.cs` codebehind | Same files — **excluded from normal compilation** (compiled at runtime with Roslyn) |
| `Bin/*.dll` | Normal project references |

Required csproj bits:

```xml
<ItemGroup>
  <Compile Remove="**\*.aspx.cs;**\*.master.cs;**\*.ascx.cs" />
</ItemGroup>
```

Required `Program.cs`:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();
var app = builder.Build();
app.UseSession();
app.UseWebForms();   // maps *.aspx
app.Run();
```

## 2. What works unchanged

- `Page`, `MasterPage`, `UserControl`, `HttpApplication` and the lifecycle
  (`Page_Load`, `Page_Init`, `AutoEventWireup`, `IsPostBack`, `ViewState`).
- Server controls (`asp:*`), HTML controls (`runat="server"`), validation
  controls, `GridView`/`FormView`/`DetailsView`/`Repeater`/`DataList`/`Wizard`,
  data source controls (`ObjectDataSource`, `SqlDataSource`) with `DataSourceID`.
- Master pages (incl. nested), user controls (`.ascx`), themes
  (`App_Theme` + `Theme="..."`), `Web.sitemap` + `Menu`, forms authentication
  (`Login`, `FormsAuthentication`), `OutputCache`, `Substitution`,
  `UpdatePanel`/`ScriptManager`, `Trace`, `Culture`/`UICulture`, `<%$ Resources %>`.
- `<% %>`, `<%= %>`, `<%: %>`, `<%# Eval/Bind %>` including code blocks that
  span server controls.

## 3. Differences to be aware of

| Topic | Notes |
|---|---|
| View state MAC | `__VIEWSTATE` is HMAC-SHA256 signed (set `machineKey validationKey` to keep tickets valid across restarts). |
| Event validation | `__EVENTVALIDATION` is required on post-backs (disable per page with `EnableEventValidation="false"`). |
| Data editing | `RowUpdating`/`ItemUpdating` receive `e.Keys/e.NewValues/e.OldValues` and, for in-memory sources, new values are applied to the data item automatically — use `e.Cancel` for full manual control. With `DataSourceID` the commands run through the data source instead. |
| UpdatePanel | `ContentTemplate`, `UpdateMode`, `ChildrenAsTriggers`, `Triggers` and `UpdateProgress` are supported; async responses use `fetch` + JSON instead of `Sys.WebForms`. |
| Compilation | Pages compile on first request (Roslyn) — the cache is invalidated by file timestamps; generated sources can be inspected in `%TEMP%\webforms-generated`. |
| Controls in `<% if %>` | Controls inside non-executed branches stay in the control tree (they simply do not render). |

## 4. Not supported (yet)

- `GridView`/`DetailsView` inline editing templates beyond the classic
  Edit/Update/Delete flow, `FormView` pager templates, `Wizard` navigation
  templates.
- `ValidationGroup` partial support is fine, but `ValidationSummary` display
  modes beyond the three classic ones and `DynamicValidator` are absent.
- Membership roles/profile providers (the file-backed `Membership` covers
  users only), `CreateUserWizard` e-mail verification.
- `TreeView`, `SiteMapPath`, `AdRotator`, `BulletedList`, `MultiView`,
  `Xml`/`XmlDataSource`, `ObjectDataSource` advanced parameter caching.
- Themes: `StyleSheetTheme`, per-control `SkinDesigner`.

## 5. Debugging tips

- Compilation errors are reported with generated-file line numbers; the full
  generated class is in `%TEMP%\webforms-generated/<name>.g.cs`.
- `Trace="true"` on a page prints lifecycle timings, `Trace.Write` messages and
  the control tree at the bottom of the page.
- `customErrors mode="Off"` shows exception details; errors are also appended
  to `App_Data/WebFormsErrors.log` (JSON lines, see `WebFormsErrorLog`).
