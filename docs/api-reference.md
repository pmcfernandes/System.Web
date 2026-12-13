# API reference (overview)

Namespaces mirror ASP.NET Web Forms 4.0. Everything lives in `WebForms.Core`.

## System.Web

| Type | Purpose |
|---|---|
| `HttpContext` | Per-request intrinsic objects (`Current`, `Request`, `Response`, `Server`, `Session`, `Application`) |
| `HttpRequest` | `Form`, `QueryString`, `Params`, `Headers`, `Cookies`, `Browser` (`HttpBrowserCapabilities`), `Path`, `Url`, `UserAgent` |
| `HttpResponse` | `Write`, `Redirect`, `End`, `Cookies`, `Headers`, `Cache` (`HttpCachePolicy`) |
| `HttpServerUtility` | `MapPath`, `HtmlEncode/Decode`, `UrlEncode/Decode`, `MachineName` |
| `HttpSessionState` | Indexed session values (`Session["key"]`), `SessionID` |
| `HttpApplicationState` | Global indexed state |
| `HttpApplication` | `Global.asax` base: `Application_Start/End`, `Session_Start/End`, `Application_Error`, `Application_BeginRequest/EndRequest` |
| `SiteMap` / `SiteMapNode` | `Web.sitemap` provider (`RootNode`, `CurrentNode`) |
| `HttpUtility`, `HttpException`, `WebFormsErrorLog`, `WebFormsEnvironment` | Helpers |

## System.Web.Configuration

`WebConfigurationManager.AppSettings / ConnectionStrings / Compilation /
CustomErrors / Pages / MachineKey / SessionState` and the
`System.Configuration.ConfigurationManager` facade.

## System.Web.UI

| Type | Purpose |
|---|---|
| `Control` | `ID`, `UniqueID`, `ClientID`, `Controls`, `ViewState`, `Visible`, `DataBind`, `FindControl`, `ResolveUrl`, `ExtractBoundValues` |
| `Page` | Lifecycle (`OnInit/OnLoad/OnPreRender/...`), `IsPostBack`, `IsValid`, `Validate(group)`, `Master`, `PreviousPage`, `Trace`, `Culture/UICulture`, `Theme`, `ClientScript`, `Cache` |
| `MasterPage`, `UserControl`, `TemplateControl` | Base classes; `Eval/Bind`, `GetLocalResourceObject/GetGlobalResourceObject` |
| `CompositeControl` | `CreateChildControls` pattern for custom controls |
| `HtmlTextWriter`, `LiteralControl`, `PlaceHolder`, `StateBag`, `DataBinder`, `BindingContext`, `TraceContext`, `ClientScriptManager` | Rendering/state utilities |
| Interfaces | `INamingContainer`, `IPostBackDataHandler`, `IPostBackEventHandler`, `IDataItemContainer`, `ITemplate`, `IButtonControl`, `IDataSourceConsumer` |

## System.Web.UI.WebControls

- **Input**: `Label` (`AssociatedControlID`), `TextBox`, `Button`, `LinkButton`,
  `CheckBox`, `RadioButton`, `DropDownList`, `ListBox`, `ListItem`, `HiddenField`,
  `Panel`, `HyperLink`, `Image`, `Literal`, `Localize`.
- **Data**: `Repeater`, `DataList`, `GridView` (+ `BoundField`, `TemplateField`,
  `CommandField`, `ButtonField`, `CheckBoxField`, `HyperLinkField`), `FormView`,
  `DetailsView`, `Wizard`/`WizardStep`, `Menu`, `TreeView`/`TreeNode`,
  `MultiView`/`View`, `BulletedList`, `SiteMapPath`, `DataKey`.
- **Data sources**: `DataSourceControl`, `ObjectDataSource`, `SqlDataSource`,
  `XmlDataSource`/`XmlNodeView`, `SiteMapDataSource`, `Parameter`,
  `ControlParameter`, `SessionParameter`.
- **Validation**: `BaseValidator`, `RequiredFieldValidator`, `CompareValidator`,
  `RangeValidator`, `RegularExpressionValidator`, `CustomValidator`,
  `ValidationSummary`.
- **Auth**: `Login`, `LoginName`, `LoginStatus`, `CreateUserWizard`.
- **AJAX**: `ScriptManager`, `UpdatePanel` (+ `AsyncPostBackTrigger`,
  `PostBackTrigger`), `UpdateProgress`.
- **Caching**: `Substitution`.

## System.Web.UI.HtmlControls

`HtmlForm`, `HtmlGenericControl`, `HtmlAnchor`, `HtmlImage`, `HtmlTitle`,
`HtmlInputText/Password/Hidden/Submit/Button/Reset/CheckBox` (with
`AutoPostBack`).

## System.Web.Security

`FormsAuthentication` (HMAC-signed cookies), `Membership` (file-backed users),
`MembershipUser`, `Roles` (file-backed role assignments).

## System.Web.Caching

`Cache` (output entries + `CacheDependency` file invalidation).

## Hosting (WebForms.Hosting)

- `app.UseWebForms()` — maps `*.aspx` and `Default.aspx`, compiles pages on
  demand (Roslyn) and precompiles the site in the background at startup.
- Output cache via `<%@ OutputCache Duration VaryByParam VaryByHeader
  VaryByControl Dependency %>`, partial responses via `__ASYNCPOST`,
  `customErrors` rendering.

## Page directives

`Language`, `Inherits`, `Codebehind`/`CodeFile`, `AutoEventWireup`, `Title`,
`MasterPageFile`, `EnableViewState`, `EnableEventValidation`, `Culture`,
`UICulture`, `Theme`, `Trace`, `ErrorPage`, `Import`, `Register`
(`Src` or `Namespace`), `OutputCache`, `Application` (Global.asax).
