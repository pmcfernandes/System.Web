using System.Collections;

namespace System.Web.UI.WebControls;

public class GridViewRowEventArgs : EventArgs
{
    public GridViewRowEventArgs(GridViewRow row) => Row = row;
    public GridViewRow Row { get; }
}

public class GridViewCommandEventArgs : CommandEventArgs
{
    public GridViewCommandEventArgs(GridViewRow row, CommandEventArgs args)
        : base(args.CommandName, args.CommandArgument) => Row = row;

    public GridViewRow Row { get; }
}

public delegate void GridViewRowEventHandler(object source, GridViewRowEventArgs e);
public delegate void GridViewCommandEventHandler(object source, GridViewCommandEventArgs e);

/// <summary>A table cell. Mirrors <c>System.Web.UI.WebControls.TableCell</c>.</summary>
public class TableCell : WebControl, INamingContainer, IDataItemContainer
{
    protected override string TagName => "td";

    public string Text { get; set; } = "";
    public int ColumnSpan { get; set; }
    public object DataItem { get; set; }
    public int DisplayIndex { get; set; }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        if (ColumnSpan > 0) writer.AddAttribute("colspan", ColumnSpan.ToString());
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        if (!string.IsNullOrEmpty(Text)) writer.WriteEncodedText(Text);
        base.RenderContents(writer);
    }
}

/// <summary>Header table cell.</summary>
public class TableHeaderCell : TableCell
{
    protected override string TagName => "th";
}

/// <summary>A row inside a <see cref="GridView"/>. Mirrors <c>GridViewRow</c>.</summary>
public class GridViewRow : Control, INamingContainer, IDataItemContainer
{
    public GridViewRow(int rowIndex, DataControlRowType rowType, object dataItem)
    {
        RowIndex = rowIndex;
        RowType = rowType;
        DataItem = dataItem;
    }

    public int RowIndex { get; }
    public DataControlRowType RowType { get; }
    public object DataItem { get; set; }
    public int DisplayIndex => RowIndex;
    public List<TableCell> Cells { get; } = new();

    protected internal override void Render(HtmlTextWriter writer)
    {
        if (RowType == DataControlRowType.DataRow && RowIndex % 2 == 1)
            writer.AddAttribute("class", "alternating");
        writer.RenderBeginTag("tr");
        RenderContents(writer);
        writer.RenderEndTag();
    }
}

/// <summary>A column definition. Base class for grid fields.</summary>
public abstract class DataControlField
{
    public string HeaderText { get; set; }
    public string FooterText { get; set; }
    public bool Visible { get; set; } = true;

    public virtual void InitializeHeaderCell(TableCell cell) => cell.Text = HeaderText ?? "";

    public abstract void InitializeDataCell(TableCell cell, GridViewRow row);

    public virtual void InitializeFooterCell(TableCell cell) => cell.Text = FooterText ?? "";
}

public class DataControlFieldCollection : List<DataControlField>
{
    public new DataControlFieldCollection Add(DataControlField field)
    {
        base.Add(field);
        return this;
    }
}

/// <summary>Binds a property of the data item. Mirrors <c>BoundField</c>.</summary>
public class BoundField : DataControlField
{
    public string DataField { get; set; }
    public string DataFormatString { get; set; }
    public bool HtmlEncode { get; set; } = true;

    public override void InitializeDataCell(TableCell cell, GridViewRow row)
    {
        var value = DataBinder.Eval(row.DataItem, DataField);
        var text = string.IsNullOrEmpty(DataFormatString)
            ? Convert.ToString(value)
            : string.Format(DataFormatString, value);

        if (HtmlEncode) cell.Text = text ?? "";
        else cell.Controls.Add(new Literal { Text = text ?? "" });
    }
}

/// <summary>Binds a boolean property to a check box. Mirrors <c>CheckBoxField</c>.</summary>
public class CheckBoxField : DataControlField
{
    public string DataField { get; set; }

    public override void InitializeDataCell(TableCell cell, GridViewRow row)
    {
        var value = DataBinder.Eval(row.DataItem, DataField);
        var checkBox = new CheckBox
        {
            Checked = value is bool b && b,
            Enabled = false,
        };
        cell.Controls.Add(checkBox);
    }
}

/// <summary>Renders a template. Mirrors <c>TemplateField</c>.</summary>
public class TemplateField : DataControlField
{
    public ITemplate ItemTemplate { get; set; }
    public ITemplate HeaderTemplate { get; set; }
    public ITemplate FooterTemplate { get; set; }
    public ITemplate EditItemTemplate { get; set; }

    public override void InitializeHeaderCell(TableCell cell)
    {
        if (HeaderTemplate != null) HeaderTemplate.InstantiateIn(cell);
        else base.InitializeHeaderCell(cell);
    }

    public override void InitializeDataCell(TableCell cell, GridViewRow row) =>
        ItemTemplate?.InstantiateIn(cell);

    public override void InitializeFooterCell(TableCell cell)
    {
        if (FooterTemplate != null) FooterTemplate.InstantiateIn(cell);
        else base.InitializeFooterCell(cell);
    }
}

/// <summary>Renders a button that raises row commands. Mirrors <c>ButtonField</c>.</summary>
public class ButtonField : DataControlField
{
    public string CommandName { get; set; }
    public string Text { get; set; }

    public override void InitializeDataCell(TableCell cell, GridViewRow row)
    {
        var button = new Button
        {
            Text = Text ?? CommandName ?? "",
            CommandName = CommandName,
            CommandArgument = row.RowIndex.ToString(),
            CausesValidation = false,
        };
        cell.Controls.Add(button);
    }
}

/// <summary>Renders a hyperlink. Mirrors <c>HyperLinkField</c>.</summary>
public class HyperLinkField : DataControlField
{
    public string DataTextField { get; set; }
    public string DataNavigateUrlFormatString { get; set; }
    public string NavigateUrl { get; set; }

    public override void InitializeDataCell(TableCell cell, GridViewRow row)
    {
        var text = string.IsNullOrEmpty(DataTextField)
            ? Text ?? ""
            : Convert.ToString(DataBinder.Eval(row.DataItem, DataTextField));

        var url = !string.IsNullOrEmpty(DataNavigateUrlFormatString)
            ? string.Format(DataNavigateUrlFormatString, DataBinder.Eval(row.DataItem, DataTextField))
            : NavigateUrl ?? "";

        cell.Controls.Add(new HyperLink { Text = text, NavigateUrl = url });
    }

    public string Text { get; set; }
}

/// <summary>Grid view control. Mirrors <c>System.Web.UI.WebControls.GridView</c>.</summary>
public class GridView : WebControl, INamingContainer
{
    private readonly List<GridViewRow> _rows = new();
    private List<object> _materialized;

    public object DataSource { get; set; }

    public DataControlFieldCollection Columns { get; } = new();

    public bool AutoGenerateColumns
    {
        get => ViewState["AutoGenerateColumns"] is not bool b || b;
        set => ViewState["AutoGenerateColumns"] = value;
    }

    public bool ShowHeader
    {
        get => ViewState["ShowHeader"] is not bool b || b;
        set => ViewState["ShowHeader"] = value;
    }

    public int SelectedIndex
    {
        get => ViewState["SelectedIndex"] is int i ? i : -1;
        set => ViewState["SelectedIndex"] = value;
    }

    public GridViewRow SelectedRow =>
        _rows.FirstOrDefault(r => r.RowIndex == SelectedIndex);

    public IReadOnlyList<GridViewRow> Rows => _rows;

    public event GridViewRowEventHandler RowCreated;
    public event GridViewRowEventHandler RowDataBound;
    public event GridViewCommandEventHandler RowCommand;
    public event EventHandler SelectedIndexChanged;

    protected override string TagName => "table";

    public override void DataBind()
    {
        OnDataBinding(EventArgs.Empty);

        foreach (var child in ChildrenSnapshot())
        {
            child.DataBind();
            if (child is GridViewRow row && row.RowType == DataControlRowType.DataRow)
                RowDataBound?.Invoke(this, new GridViewRowEventArgs(row));
        }
    }

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);
        RebuildRows(MaterializeData());
    }

    private List<object> MaterializeData()
    {
        var rows = new List<object>();
        if (DataSource is IEnumerable source && DataSource is not string)
            foreach (var row in source) rows.Add(row);
        return _materialized = rows;
    }

    private void RebuildRows(List<object> rows)
    {
        Controls.Clear();
        _rows.Clear();

        var fields = Columns.Count > 0
            ? Columns.ToList()
            : AutoGenerateColumns ? AutoGenerateFields(rows) : new List<DataControlField>();

        if (ShowHeader)
        {
            var header = new GridViewRow(-1, DataControlRowType.Header, null);
            foreach (var field in fields)
            {
                if (!field.Visible) continue;
                var cell = new TableHeaderCell();
                field.InitializeHeaderCell(cell);
                AddCell(header, cell);
            }
            Controls.Add(header);
            RowCreated?.Invoke(this, new GridViewRowEventArgs(header));
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = new GridViewRow(i, DataControlRowType.DataRow, rows[i]);
            foreach (var field in fields)
            {
                if (!field.Visible) continue;
                var cell = new TableCell { DataItem = rows[i], DisplayIndex = i };
                field.InitializeDataCell(cell, row);
                AddCell(row, cell);
            }

            Controls.Add(row);
            _rows.Add(row);
            RowCreated?.Invoke(this, new GridViewRowEventArgs(row));
        }
    }

    private static void AddCell(GridViewRow row, TableCell cell)
    {
        row.Cells.Add(cell);
        row.Controls.Add(cell);
    }

    private static List<DataControlField> AutoGenerateFields(List<object> rows)
    {
        var fields = new List<DataControlField>();
        var first = rows.FirstOrDefault();
        if (first == null) return fields;

        foreach (var property in first.GetType().GetProperties(
                     System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0) continue;
            fields.Add(new BoundField { HeaderText = property.Name, DataField = property.Name });
        }

        return fields;
    }

    protected internal override bool OnBubbleEvent(object source, EventArgs args)
    {
        if (args is not CommandEventArgs commandArgs) return false;

        var row = FindRow(source as Control);
        if (row != null && string.Equals(commandArgs.CommandName, "Select", StringComparison.OrdinalIgnoreCase))
        {
            SelectedIndex = row.RowIndex;
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }

        RowCommand?.Invoke(this, new GridViewCommandEventArgs(row, commandArgs));
        return true;
    }

    private GridViewRow FindRow(Control source)
    {
        for (var current = source; current != null; current = current.Parent)
            if (current is GridViewRow row) return row;
        return null;
    }

    protected internal override object SaveViewState()
    {
        var state = base.SaveViewState();
        if (_materialized == null || _materialized.Count == 0) return state;

        var copy = state as Dictionary<string, object> != null
            ? new Dictionary<string, object>((Dictionary<string, object>)state, StringComparer.Ordinal)
            : new Dictionary<string, object>(StringComparer.Ordinal);
        copy["$data"] = _materialized;
        return copy;
    }

    protected internal override void LoadViewState(object state)
    {
        List<object> rows = null;
        if (state is Dictionary<string, object> items)
        {
            var copy = new Dictionary<string, object>(items, StringComparer.Ordinal);
            if (copy.Remove("$data", out var data) && data is List<object> restored) rows = restored;
            base.LoadViewState(copy);
        }
        else
        {
            base.LoadViewState(state);
        }

        if (rows != null) RebuildRows(rows);
    }
}
