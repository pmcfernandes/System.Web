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

/// <summary>Sort direction for <see cref="GridView"/> sorting.</summary>
public enum SortDirection { Ascending, Descending }

public class GridViewPageEventArgs : EventArgs
{
    public GridViewPageEventArgs(int newPageIndex) => NewPageIndex = newPageIndex;
    public int NewPageIndex { get; }
    public bool Cancel { get; set; }
}

public class GridViewSortEventArgs : EventArgs
{
    public GridViewSortEventArgs(string sortExpression, SortDirection sortDirection)
    {
        SortExpression = sortExpression;
        SortDirection = sortDirection;
    }

    public string SortExpression { get; }
    public SortDirection SortDirection { get; }
    public bool Cancel { get; set; }
}

public delegate void GridViewPageEventHandler(object source, GridViewPageEventArgs e);
public delegate void GridViewSortEventHandler(object source, GridViewSortEventArgs e);

// ------------------------------------------------------------------
// Editing
// ------------------------------------------------------------------

public class GridViewEditEventArgs : EventArgs
{
    public GridViewEditEventArgs(int newEditIndex) => NewEditIndex = newEditIndex;
    public int NewEditIndex { get; }
    public bool Cancel { get; set; }
}

public class GridViewCancelEditEventArgs : EventArgs
{
    public GridViewCancelEditEventArgs(int rowIndex) => RowIndex = rowIndex;
    public int RowIndex { get; }
    public bool Cancel { get; set; }
}

public class GridViewUpdateEventArgs : EventArgs
{
    public int RowIndex { get; set; }
    public GridViewRow Row { get; set; }
    public IDictionary<string, object> Keys { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public IDictionary<string, object> OldValues { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public IDictionary<string, object> NewValues { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public bool Cancel { get; set; }
}

public class GridViewDeleteEventArgs : EventArgs
{
    public int RowIndex { get; set; }
    public GridViewRow Row { get; set; }
    public IDictionary<string, object> Keys { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public bool Cancel { get; set; }
}

public class GridViewUpdatedEventArgs : EventArgs
{
    public int RowIndex { get; set; }
    public Exception Exception { get; set; }
    public bool ExceptionHandled { get; set; }
}

public class GridViewDeletedEventArgs : EventArgs
{
    public int RowIndex { get; set; }
    public Exception Exception { get; set; }
    public bool ExceptionHandled { get; set; }
}

public delegate void GridViewEditEventHandler(object source, GridViewEditEventArgs e);
public delegate void GridViewCancelEditEventHandler(object source, GridViewCancelEditEventArgs e);
public delegate void GridViewUpdateEventHandler(object source, GridViewUpdateEventArgs e);
public delegate void GridViewDeleteEventHandler(object source, GridViewDeleteEventArgs e);
public delegate void GridViewUpdatedEventHandler(object source, GridViewUpdatedEventArgs e);
public delegate void GridViewDeletedEventHandler(object source, GridViewDeletedEventArgs e);

/// <summary>The key values of one data row (DataKeyNames).</summary>
public class DataKey
{
    public DataKey(object value, Dictionary<string, object> values)
    {
        Value = value;
        Values = values;
    }

    public object Value { get; }
    public Dictionary<string, object> Values { get; }
}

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
    public string SortExpression { get; set; }
    public bool Visible { get; set; } = true;

    public virtual void InitializeHeaderCell(TableCell cell) => cell.Text = HeaderText ?? "";

    public abstract void InitializeDataCell(TableCell cell, GridViewRow row);

    /// <summary>Initializes the cell of a row being edited.</summary>
    public virtual void InitializeEditDataCell(TableCell cell, GridViewRow row) =>
        InitializeDataCell(cell, row);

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

    public override void InitializeEditDataCell(TableCell cell, GridViewRow row)
    {
        var value = DataBinder.Eval(row.DataItem, DataField);
        var textBox = new TextBox { Text = Convert.ToString(value) ?? "" };
        textBox.RegisterBindingField("Text", DataField ?? "");
        cell.Controls.Add(textBox);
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

    public override void InitializeEditDataCell(TableCell cell, GridViewRow row) =>
        (EditItemTemplate ?? ItemTemplate)?.InstantiateIn(cell);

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

/// <summary>Renders Edit/Delete/Select (and Update/Cancel while editing) links. Mirrors <c>CommandField</c>.</summary>
public class CommandField : DataControlField
{
    public bool ShowEditButton { get; set; }
    public bool ShowDeleteButton { get; set; }
    public bool ShowSelectButton { get; set; }
    public bool ShowCancelButton { get; set; } = true;

    public override void InitializeDataCell(TableCell cell, GridViewRow row)
    {
        if (ShowEditButton) AddLink(cell, "Edit", "edit");
        if (ShowDeleteButton) AddLink(cell, "Delete", "delete");
        if (ShowSelectButton) AddLink(cell, "Select", "select");
    }

    public override void InitializeEditDataCell(TableCell cell, GridViewRow row)
    {
        AddLink(cell, "Update", "update");
        if (ShowCancelButton) AddLink(cell, "Cancel", "cancel");
    }

    private static void AddLink(TableCell cell, string commandName, string text)
    {
        cell.Controls.Add(new LinkButton
        {
            Text = text,
            CommandName = commandName,
            CausesValidation = false,
        });
        cell.Controls.Add(new Literal { Text = "&nbsp;" });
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
public class GridView : WebControl, INamingContainer, IDataSourceConsumer
{
    private readonly List<GridViewRow> _rows = new();
    private readonly List<DataKey> _dataKeys = new();
    private List<object> _materialized;
    private DataSourceControl _dataSourceControl;

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (declarative data binding).</summary>
    public string DataSourceID { get; set; }

    public DataControlFieldCollection Columns { get; } = new();

    // ------------------------------------------------------------------
    // Paging
    // ------------------------------------------------------------------

    public bool AllowPaging
    {
        get => ViewState["AllowPaging"] is bool b && b;
        set => ViewState["AllowPaging"] = value;
    }

    public int PageSize
    {
        get => ViewState["PageSize"] is int i && i > 0 ? i : 10;
        set => ViewState["PageSize"] = value;
    }

    public int PageIndex
    {
        get => ViewState["PageIndex"] is int i ? i : 0;
        set => ViewState["PageIndex"] = value;
    }

    public int PageCount
    {
        get
        {
            var count = (_materialized ?? new List<object>()).Count;
            return AllowPaging ? Math.Max(1, (int)Math.Ceiling(count / (double)PageSize)) : 1;
        }
    }

    // ------------------------------------------------------------------
    // Sorting
    // ------------------------------------------------------------------

    public bool AllowSorting
    {
        get => ViewState["AllowSorting"] is bool b && b;
        set => ViewState["AllowSorting"] = value;
    }

    public string SortExpression
    {
        get => (string)ViewState["SortExpression"] ?? "";
        set => ViewState["SortExpression"] = value;
    }

    public SortDirection SortDirection
    {
        get => ViewState["SortDirection"] is SortDirection d ? d : SortDirection.Ascending;
        set => ViewState["SortDirection"] = value;
    }

    // ------------------------------------------------------------------
    // Editing
    // ------------------------------------------------------------------

    /// <summary>Index of the row being edited (-1 when none).</summary>
    public int EditIndex
    {
        get => ViewState["EditIndex"] is int i ? i : -1;
        set => ViewState["EditIndex"] = value;
    }

    /// <summary>Key fields of the data items (e.g. "Id" or "Id,Name").</summary>
    public string[] DataKeyNames
    {
        get => ((string)ViewState["DataKeyNames"])?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        set => ViewState["DataKeyNames"] = value == null ? null : string.Join(",", value);
    }

    /// <summary>When true, an Edit/Delete command column is rendered automatically.</summary>
    public bool AutoGenerateEditButton
    {
        get => ViewState["AutoGenerateEditButton"] is bool b && b;
        set => ViewState["AutoGenerateEditButton"] = value;
    }

    /// <summary>Key values of each data row.</summary>
    public IReadOnlyList<DataKey> DataKeys => _dataKeys;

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
    public event GridViewPageEventHandler PageIndexChanging;
    public event GridViewPageEventHandler PageIndexChanged;
    public event GridViewSortEventHandler Sorting;
    public event GridViewSortEventHandler Sorted;
    public event GridViewEditEventHandler RowEditing;
    public event GridViewCancelEditEventHandler RowCancelingEdit;
    public event GridViewUpdateEventHandler RowUpdating;
    public event GridViewUpdatedEventHandler RowUpdated;
    public event GridViewDeleteEventHandler RowDeleting;
    public event GridViewDeletedEventHandler RowDeleted;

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
        if (DataSource == null && !string.IsNullOrEmpty(DataSourceID))
        {
            _dataSourceControl = EnsureDataSource();
            DataSource = _dataSourceControl?.Select();
        }
        if (DataSource == null) return _materialized ?? rows;
        if (DataSource is IEnumerable source && DataSource is not string)
            foreach (var row in source) rows.Add(row);
        return _materialized = rows;
    }

    /// <summary>Resolves the DataSourceControl (post-backs restore rows from view state).</summary>
    private DataSourceControl EnsureDataSource()
    {
        if (_dataSourceControl == null && !string.IsNullOrEmpty(DataSourceID))
            _dataSourceControl = Page?.FindControl(DataSourceID) as DataSourceControl;
        return _dataSourceControl;
    }

    private void RebuildRows(List<object> rows)
    {
        Controls.Clear();
        _rows.Clear();

        // Data keys are indexed by the global data index.
        _dataKeys.Clear();
        var keyNames = DataKeyNames;
        if (keyNames is { Length: > 0 })
        {
            foreach (var item in _materialized ?? new List<object>())
            {
                var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in keyNames)
                    values[name] = item == null ? null : DataBinder.GetPropertyValue(item, name);
                _dataKeys.Add(new DataKey(values.TryGetValue(keyNames[0], out var first) ? first : null, values));
            }
        }

        rows = SortRows(rows);
        rows = PageRows(rows);

        var fields = Columns.Count > 0
            ? Columns.ToList()
            : AutoGenerateColumns ? AutoGenerateFields(rows) : new List<DataControlField>();

        if (AutoGenerateEditButton)
            fields.Add(new CommandField { ShowEditButton = true });

        if (ShowHeader)
        {
            var header = new GridViewRow(-1, DataControlRowType.Header, null);
            foreach (var field in fields)
            {
                if (!field.Visible) continue;
                var cell = new TableHeaderCell();
                field.InitializeHeaderCell(cell);
                AddSortLink(field, cell);
                AddCell(header, cell);
            }
            Controls.Add(header);
            RowCreated?.Invoke(this, new GridViewRowEventArgs(header));
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = new GridViewRow(i, DataControlRowType.DataRow, rows[i]);
            var isEditing = i == EditIndex;

            foreach (var field in fields)
            {
                if (!field.Visible) continue;
                var cell = new TableCell { DataItem = rows[i], DisplayIndex = i };
                if (isEditing) field.InitializeEditDataCell(cell, row);
                else field.InitializeDataCell(cell, row);
                AddCell(row, cell);
            }

            Controls.Add(row);
            _rows.Add(row);
            RowCreated?.Invoke(this, new GridViewRowEventArgs(row));
        }

        // Pager row.
        if (AllowPaging && PageCount > 1)
        {
            var pager = new GridViewRow(-2, DataControlRowType.Pager, null);
            var cell = new TableCell { ColumnSpan = Math.Max(1, fields.Count(f => f.Visible)) };

            for (var p = 0; p < PageCount; p++)
            {
                if (p == PageIndex)
                {
                    cell.Controls.Add(new Literal { Text = " <b>" + (p + 1) + "</b> " });
                }
                else
                {
                    cell.Controls.Add(new LinkButton
                    {
                        Text = " " + (p + 1) + " ",
                        CommandName = "Page",
                        CommandArgument = p.ToString(),
                        CausesValidation = false,
                    });
                }
            }

            AddCell(pager, cell);
            Controls.Add(pager);
            RowCreated?.Invoke(this, new GridViewRowEventArgs(pager));
        }
    }

    // ------------------------------------------------------------------
    // Sorting and paging
    // ------------------------------------------------------------------

    private List<object> SortRows(List<object> rows)
    {
        if (!AllowSorting || string.IsNullOrEmpty(SortExpression) || rows.Count < 2) return rows;

        var first = rows.FirstOrDefault(r => r != null);
        var property = first?.GetType().GetProperty(SortExpression,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.IgnoreCase);
        if (property == null) return rows;

        var sorted = rows.ToList();
        sorted.Sort((a, b) =>
        {
            var result = CompareValues(property.GetValue(a), property.GetValue(b));
            return SortDirection == SortDirection.Ascending ? result : -result;
        });
        return sorted;
    }

    private static int CompareValues(object a, object b)
    {
        if (a == null && b == null) return 0;
        if (a == null) return -1;
        if (b == null) return 1;
        if (a is IComparable comparable && a.GetType() == b.GetType()) return comparable.CompareTo(b);
        return string.Compare(Convert.ToString(a), Convert.ToString(b), StringComparison.OrdinalIgnoreCase);
    }

    private List<object> PageRows(List<object> rows)
    {
        if (!AllowPaging) return rows;

        var pageCount = Math.Max(1, (int)Math.Ceiling(rows.Count / (double)PageSize));
        if (PageIndex >= pageCount) PageIndex = pageCount - 1;
        if (PageIndex < 0) PageIndex = 0;

        return rows.Skip(PageIndex * PageSize).Take(PageSize).ToList();
    }

    private void AddSortLink(DataControlField field, TableCell cell)
    {
        if (!AllowSorting || string.IsNullOrEmpty(field.SortExpression)) return;

        var isCurrent = string.Equals(SortExpression, field.SortExpression, StringComparison.OrdinalIgnoreCase);
        var arrow = isCurrent ? (SortDirection == SortDirection.Ascending ? " ▲" : " ▼") : "";

        cell.Text = "";
        cell.Controls.Add(new LinkButton
        {
            Text = (field.HeaderText ?? "") + arrow,
            CommandName = "Sort",
            CommandArgument = field.SortExpression,
            CausesValidation = false,
        });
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

        // Dictionary rows (e.g. SqlDataSource results): one column per key.
        if (first is IDictionary<string, object> dictionary)
        {
            foreach (var key in dictionary.Keys)
                fields.Add(new BoundField { HeaderText = key, DataField = key });
            return fields;
        }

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

        var command = commandArgs.CommandName ?? "";

        if (string.Equals(command, "Edit", StringComparison.OrdinalIgnoreCase))
        {
            var editArgs = new GridViewEditEventArgs(FindRow(source as Control)?.RowIndex ?? -1);
            RowEditing?.Invoke(this, editArgs);
            if (!editArgs.Cancel)
            {
                EditIndex = editArgs.NewEditIndex;
                DataBind();
            }
            return true;
        }

        if (string.Equals(command, "Cancel", StringComparison.OrdinalIgnoreCase))
        {
            var cancelArgs = new GridViewCancelEditEventArgs(FindRow(source as Control)?.RowIndex ?? -1);
            RowCancelingEdit?.Invoke(this, cancelArgs);
            if (!cancelArgs.Cancel)
            {
                EditIndex = -1;
                DataBind();
            }
            return true;
        }

        if (string.Equals(command, "Update", StringComparison.OrdinalIgnoreCase))
        {
            HandleUpdate(FindRow(source as Control));
            return true;
        }

        if (string.Equals(command, "Delete", StringComparison.OrdinalIgnoreCase))
        {
            HandleDelete(FindRow(source as Control));
            return true;
        }

        if (string.Equals(command, "Page", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(Convert.ToString(commandArgs.CommandArgument), out var newPageIndex))
        {
            var pageArgs = new GridViewPageEventArgs(newPageIndex);
            PageIndexChanging?.Invoke(this, pageArgs);
            if (!pageArgs.Cancel)
            {
                PageIndex = newPageIndex;
                PageIndexChanged?.Invoke(this, pageArgs);
                DataBind();
            }
            return true;
        }

        if (string.Equals(commandArgs.CommandName, "Sort", StringComparison.OrdinalIgnoreCase))
        {
            var expression = Convert.ToString(commandArgs.CommandArgument);
            var direction = string.Equals(SortExpression, expression, StringComparison.OrdinalIgnoreCase)
                ? (SortDirection == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending)
                : SortDirection.Ascending;

            var sortArgs = new GridViewSortEventArgs(expression, direction);
            Sorting?.Invoke(this, sortArgs);
            if (!sortArgs.Cancel)
            {
                SortExpression = sortArgs.SortExpression;
                SortDirection = sortArgs.SortDirection;
                Sorted?.Invoke(this, sortArgs);
                DataBind();
            }
            return true;
        }

        var row = FindRow(source as Control);
        if (row != null && string.Equals(commandArgs.CommandName, "Select", StringComparison.OrdinalIgnoreCase))
        {
            SelectedIndex = row.RowIndex;
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }

        RowCommand?.Invoke(this, new GridViewCommandEventArgs(row, commandArgs));
        return true;
    }

    // ------------------------------------------------------------------
    // Editing pipeline
    // ------------------------------------------------------------------

    private void HandleUpdate(GridViewRow row)
    {
        var updateArgs = new GridViewUpdateEventArgs { RowIndex = row?.RowIndex ?? -1, Row = row };

        if (row != null && row.RowIndex >= 0 && row.RowIndex < _dataKeys.Count)
            foreach (var kv in _dataKeys[row.RowIndex].Values)
                updateArgs.Keys[kv.Key] = kv.Value;

        if (row != null)
            foreach (var kv in Control.ExtractBoundValues(row))
                updateArgs.NewValues[kv.Key] = kv.Value;

        if (row?.DataItem != null)
        {
            foreach (var key in updateArgs.NewValues.Keys)
            {
                try { updateArgs.OldValues[key] = DataBinder.GetPropertyValue(row.DataItem, key); }
                catch (HttpException) { updateArgs.OldValues[key] = null; }
            }
        }

        RowUpdating?.Invoke(this, updateArgs);
        if (updateArgs.Cancel) return;

        var updatedArgs = new GridViewUpdatedEventArgs { RowIndex = updateArgs.RowIndex };

        // Declarative editing: let the data source control run the command.
        if (EnsureDataSource() is { CanUpdate: true })
        {
            _dataSourceControl.Update(updateArgs.Keys, updateArgs.NewValues, updateArgs.OldValues);
            DataSource = null;
            EditIndex = -1;
            DataBind();
            RowUpdated?.Invoke(this, updatedArgs);
            return;
        }

        try
        {
            // Convenience for in-memory data sources: apply the new values to
            // the data item (handlers can pre-process or use e.Cancel to take
            // full control).
            if (row?.DataItem != null)
            {
                foreach (var kv in updateArgs.NewValues)
                {
                    var property = row.DataItem.GetType().GetProperty(kv.Key,
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.IgnoreCase);
                    if (property != null && property.CanWrite && kv.Value != null)
                        property.SetValue(row.DataItem,
                            ControlPropertySetter.ConvertValue(kv.Value, property.PropertyType, kv.Key));
                }
            }

            EditIndex = -1;
            DataBind();
        }
        catch (Exception ex)
        {
            updatedArgs.Exception = ex;
        }

        RowUpdated?.Invoke(this, updatedArgs);
        if (updatedArgs.Exception != null && !updatedArgs.ExceptionHandled)
            throw updatedArgs.Exception;
    }

    private void HandleDelete(GridViewRow row)
    {
        var deleteArgs = new GridViewDeleteEventArgs { RowIndex = row?.RowIndex ?? -1, Row = row };

        if (row != null && row.RowIndex >= 0 && row.RowIndex < _dataKeys.Count)
            foreach (var kv in _dataKeys[row.RowIndex].Values)
                deleteArgs.Keys[kv.Key] = kv.Value;

        RowDeleting?.Invoke(this, deleteArgs);
        if (deleteArgs.Cancel) return;

        // Declarative editing: let the data source control run the command.
        if (EnsureDataSource() is { CanDelete: true })
        {
            _dataSourceControl.Delete(deleteArgs.Keys, new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase));
            DataSource = null;
            DataBind();
            RowDeleted?.Invoke(this, new GridViewDeletedEventArgs { RowIndex = deleteArgs.RowIndex });
            return;
        }

        if (row?.DataItem != null && _materialized != null)
            _materialized.Remove(row.DataItem);

        DataBind();
        RowDeleted?.Invoke(this, new GridViewDeletedEventArgs { RowIndex = deleteArgs.RowIndex });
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

        if (rows != null)
        {
            _materialized = rows;
            RebuildRows(rows);
        }
    }
}
