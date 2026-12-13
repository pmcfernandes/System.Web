# Building custom controls

The framework exposes the same base classes and interfaces as ASP.NET Web
Forms 4.0, so custom controls follow the classic patterns.

## 1. Simple render controls (inherit `WebControl`)

```csharp
using System.Web.UI;
using System.Web.UI.WebControls;

public class BoxedText : WebControl
{
    public string Text
    {
        get => (string)ViewState["Text"] ?? "";
        set => ViewState["Text"] = value;   // view-state backed, like classic
    }

    protected override string TagName => "span";

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        writer.AddAttribute("class", "boxed");
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        writer.WriteEncodedText(Text);
    }
}
```

Notes:
- Properties stored in `ViewState` survive post-backs automatically.
- `AddAttributesToRender` renders tag attributes; `RenderContents` the body.
- Use `writer.WriteEncodedText` for user text and `writer.Write` for raw HTML.

## 2. Composite controls (inherit `CompositeControl`)

Create child controls once in `CreateChildControls` — the framework calls it
before init, binding and rendering:

```csharp
public class StarRating : CompositeControl
{
    public int Rating
    {
        get => ViewState["Rating"] is int i ? i : 0;
        set => ViewState["Rating"] = value;
    }

    public event EventHandler RatingChanged;

    protected override void CreateChildControls()
    {
        Controls.Clear();
        for (var i = 1; i <= 5; i++)
        {
            var star = new LinkButton { ID = "Star" + i, CommandArgument = i.ToString() };
            star.Command += (s, e) =>
            {
                Rating = int.Parse((string)e.CommandEventArgsOrDefault());
                RatingChanged?.Invoke(this, EventArgs.Empty);
            };
            Controls.Add(star);
        }
    }
}
```

(A full working version is in `samples/WebFormsSite/Controls/StarRating.cs`.)

## 3. Post-back interfaces

| Interface | Purpose |
|---|---|
| `IPostBackEventHandler` | `RaisePostBackEvent(string argument)` — receives `__EVENTTARGET` post-backs (buttons, links) |
| `IPostBackDataHandler` | `LoadPostData(key, form)` returns *changed*, then `RaisePostDataChangedEvent()` — input controls |
| `INamingContainer` | Scopes child unique IDs (`form1$Box1$Star3`) |
| `IDataItemContainer` | Exposes `DataItem` for `<%# Eval %>` inside templates |
| `ITemplate` | `InstantiateIn(container)` — template support |

## 4. Templates and data binding

```csharp
public ITemplate ItemTemplate { get; set; }   // assigned from <ItemTemplate>

// render/binding:
ItemTemplate.InstantiateIn(item);            // item is IDataItemContainer
```

`<%# Eval("Name") %>` in the template resolves against
`((IDataItemContainer)container).DataItem`; `<%# Bind("Name") %>` additionally
registers the field for two-way extraction (`Control.ExtractBoundValues`) used
by GridView/FormView editing.

## 5. Using the control on a page

```aspx
<%@ Register TagPrefix="demo" Namespace="MyApp.Controls" %>
...
<demo:StarRating ID="Stars" runat="server" MaxStars="5" OnRatingChanged="Stars_Changed" />
```

- `Namespace` registration resolves the type from the loaded assemblies at
  compile time (the field in the page's designer partial is fully typed).
- User controls (`.ascx`) use `Src="~/Controls/Box.ascx"` registration instead.

## 6. Rendering helpers

- `HtmlTextWriter`: `Write`, `WriteEncodedText`, `AddAttribute`,
  `AddStyleAttribute`, `RenderBeginTag/RenderEndTag`,
  `RenderSelfClosingTag`.
- `Control.ResolveUrl("~/img.png")`, `Control.Page`, `Control.NamingContainer`,
  `Control.FindControl(id)`.
- `ClientScriptManager.RegisterClientScriptBlock/RegisterStartupScript`.
