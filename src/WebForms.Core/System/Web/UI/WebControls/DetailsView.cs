using System.Collections;
using System.Reflection;

namespace System.Web.UI.WebControls;

public enum DetailsViewMode { ReadOnly, Edit, Insert }

public class DetailsViewModeEventArgs : EventArgs
{
    public DetailsViewMode NewMode { get; set; }
    public bool CancelingMode { get; set; }
    public bool Cancel { get; set; }
}
public class DetailsViewUpdateEventArgs : FormViewUpdateEventArgs { }
public class DetailsViewInsertEventArgs : FormViewInsertEventArgs { }
public class DetailsViewDeleteEventArgs : FormViewDeleteEventArgs { }

public delegate void DetailsViewModeEventHandler(object source, DetailsViewModeEventArgs e);
public delegate void DetailsViewUpdateEventHandler(object source, DetailsViewUpdateEventArgs e);
public delegate void DetailsViewInsertEventHandler(object source, DetailsViewInsertEventArgs e);
public delegate void DetailsViewDeleteEventHandler(object source, DetailsViewDeleteEventArgs e);

/// <summary>
/// Single-record, field-based data bound control. Mirrors
/// <c>System.Web.UI.WebControls.DetailsView</c>.
/// </summary>
public class DetailsView : WebControl, INamingContainer, IDataSourceConsumer
{
    private List<object> _materialized;
    private readonly List<DataKey> _dataKeys = new();
    private DataSourceControl _dataSourceControl;
    private object _currentItem;

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (declarative data binding).</summary>
    public string DataSourceID { get; set; }

    public DataControlFieldCollection Fields { get; } = new();

    public bool AutoGenerateRows
    {
        get => ViewState["AutoGenerateRows"] is not bool b || b;
        set => ViewState["AutoGenerateRows"] = value;
    }

    public string HeaderText
    {
        get => (string)ViewState["HeaderText"] ?? "";
        set => ViewState["HeaderText"] = value;
    }

    public DetailsViewMode DefaultMode { get; set; } = DetailsViewMode.ReadOnly;

    public DetailsViewMode CurrentMode
    {
        get => ViewState["CurrentMode"] is DetailsViewMode m ? m : DefaultMode;
        set => ViewState["CurrentMode"] = value;
    }

    public string[] DataKeyNames
    {
        get => ((string)ViewState["DataKeyNames"])?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        set => ViewState["DataKeyNames"] = value == null ? null : string.Join(",", value);
    }

    public IReadOnlyList<DataKey> DataKeys => _dataKeys;

    public bool AllowPaging
    {
        get => ViewState["AllowPaging"] is bool b && b;
        set => ViewState["AllowPaging"] = value;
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
            return AllowPaging ? Math.Max(1, count) : 1;
        }
    }

    public bool AutoGenerateEditButton
    {
        get => ViewState["AutoGenerateEditButton"] is bool b && b;
        set => ViewState["AutoGenerateEditButton"] = value;
    }

    public event FormViewCommandEventHandler ItemCommand;
    public event DetailsViewModeEventHandler ModeChanging;
    public event EventHandler ModeChanged;
    public event DetailsViewUpdateEventHandler ItemUpdating;
    public event EventHandler ItemUpdated;
    public event DetailsViewInsertEventHandler ItemInserting;
    public event EventHandler ItemInserted;
    public event DetailsViewDeleteEventHandler ItemDeleting;
    public event EventHandler ItemDeleted;

    protected override string TagName => "table";

    public override void DataBind()
    {
        OnDataBinding(EventArgs.Empty);
        foreach (var child in ChildrenSnapshot()) child.DataBind();
    }

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);
        Rebuild();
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

    private void Rebuild()
    {
        Controls.Clear();
        _currentItem = null;
        _dataKeys.Clear();

        var data = MaterializeData();

        var keyNames = DataKeyNames;
        if (keyNames is { Length: > 0 })
        {
            foreach (var item in data)
            {
                var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in keyNames)
                    values[name] = item == null ? null : DataBinder.GetPropertyValue(item, name);
                _dataKeys.Add(new DataKey(values.TryGetValue(keyNames[0], out var first) ? first : null, values));
            }
        }

        var fields = Fields.Count > 0
            ? Fields.ToList()
            : AutoGenerateRows && data.Count > 0
                ? AutoGenerateFields(data[0])
                : new List<DataControlField>();

        if (!string.IsNullOrEmpty(HeaderText))
        {
            var header = new GridViewRow(-1, DataControlRowType.Header, null);
            AddCell(header, new TableCell { Text = HeaderText, ColumnSpan = 2 });
            Controls.Add(header);
        }

        var index = AllowPaging ? Math.Min(Math.Max(0, PageIndex), Math.Max(0, data.Count - 1)) : 0;
        _currentItem = data.Count > 0 ? data[index] : null;
        var editMode = CurrentMode != DetailsViewMode.ReadOnly;
        var row = new GridViewRow(index, DataControlRowType.DataRow, _currentItem);

        foreach (var field in fields)
        {
            if (!field.Visible) continue;

            var label = new TableHeaderCell { Text = field.HeaderText ?? "" };
            var cell = new TableCell { DataItem = _currentItem, DisplayIndex = index };
            if (editMode) field.InitializeEditDataCell(cell, row);
            else field.InitializeDataCell(cell, row);

            var line = new GridViewRow(index, DataControlRowType.DataRow, _currentItem);
            AddCell(line, label);
            AddCell(line, cell);
            Controls.Add(line);
        }

        if (AutoGenerateEditButton)
        {
            var commands = new GridViewRow(index, DataControlRowType.DataRow, _currentItem);
            var cell = new TableCell { ColumnSpan = 2 };
            if (CurrentMode == DetailsViewMode.ReadOnly)
            {
                AddLink(cell, "Edit", "edit");
                AddLink(cell, "New", "new");
                AddLink(cell, "Delete", "delete");
            }
            else
            {
                AddLink(cell, "Update", CurrentMode == DetailsViewMode.Insert ? "insert" : "update");
                AddLink(cell, "Cancel", "cancel");
            }
            AddCell(commands, cell);
            Controls.Add(commands);
        }

        if (AllowPaging && data.Count > 1)
        {
            var pager = new GridViewRow(-2, DataControlRowType.Pager, null);
            var cell = new TableCell { ColumnSpan = 2 };
            for (var p = 0; p < data.Count; p++)
            {
                if (p == PageIndex) cell.Controls.Add(new Literal { Text = " <b>" + (p + 1) + "</b> " });
                else
                    cell.Controls.Add(new LinkButton
                    {
                        Text = " " + (p + 1) + " ",
                        CommandName = "Page",
                        CommandArgument = p.ToString(),
                        CausesValidation = false,
                    });
            }
            AddCell(pager, cell);
            Controls.Add(pager);
        }
    }

    private static void AddCell(GridViewRow row, TableCell cell)
    {
        row.Cells.Add(cell);
        row.Controls.Add(cell);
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

    private static List<DataControlField> AutoGenerateFields(object item)
    {
        var fields = new List<DataControlField>();

        if (item is IDictionary<string, object> dictionary)
        {
            foreach (var key in dictionary.Keys)
                fields.Add(new BoundField { HeaderText = key, DataField = key });
            return fields;
        }

        foreach (var property in item.GetType().GetProperties(
                     BindingFlags.Public | BindingFlags.Instance))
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
        ItemCommand?.Invoke(this, new FormViewCommandEventArgs(command, commandArgs.CommandArgument));

        switch (command.ToLowerInvariant())
        {
            case "edit":
                ChangeMode(DetailsViewMode.Edit, canceling: false);
                return true;
            case "new":
                ChangeMode(DetailsViewMode.Insert, canceling: false);
                return true;
            case "cancel":
                ChangeMode(DetailsViewMode.ReadOnly, canceling: true);
                return true;
            case "update":
                HandleUpdate();
                return true;
            case "delete":
                HandleDelete();
                return true;
            case "page" when int.TryParse(Convert.ToString(commandArgs.CommandArgument), out var page):
                if (page >= 0 && page < PageCount)
                {
                    PageIndex = page;
                    DataBind();
                }
                return true;
            default:
                return true;
        }
    }

    private void ChangeMode(DetailsViewMode mode, bool canceling)
    {
        var modeArgs = new DetailsViewModeEventArgs { NewMode = mode, CancelingMode = canceling };
        ModeChanging?.Invoke(this, modeArgs);
        if (modeArgs.Cancel) return;

        CurrentMode = modeArgs.NewMode;
        DataBind();
        ModeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void HandleUpdate()
    {
        var updateArgs = new DetailsViewUpdateEventArgs { RowIndex = PageIndex };

        if (_currentItem != null && DataKeyNames is { Length: > 0 } keys)
            foreach (var name in keys)
                updateArgs.Keys[name] = DataBinder.GetPropertyValue(_currentItem, name);

        foreach (var kv in ExtractBoundValues(this))
            updateArgs.NewValues[kv.Key] = kv.Value;

        if (_currentItem != null)
        {
            foreach (var key in updateArgs.NewValues.Keys)
            {
                try { updateArgs.OldValues[key] = DataBinder.GetPropertyValue(_currentItem, key); }
                catch (HttpException) { updateArgs.OldValues[key] = null; }
            }
        }

        ItemUpdating?.Invoke(this, updateArgs);
        if (updateArgs.Cancel) return;

        if (CurrentMode == DetailsViewMode.Insert)
        {
            var insertArgs = new DetailsViewInsertEventArgs();
            foreach (var kv in updateArgs.NewValues) insertArgs.NewValues[kv.Key] = kv.Value;
            ItemInserting?.Invoke(this, insertArgs);
            if (insertArgs.Cancel) return;

            if (EnsureDataSource() is { CanInsert: true })
            {
                _dataSourceControl.Insert(insertArgs.NewValues);
                DataSource = null;
            }
            else
            {
                var type = (_materialized?.FirstOrDefault(i => i != null) ?? _currentItem)?.GetType();
                if (type != null && type.GetConstructor(Type.EmptyTypes) != null)
                {
                    var instance = Activator.CreateInstance(type);
                    DataBinder.ApplyValues(instance, insertArgs.NewValues);
                    (_materialized ??= new List<object>()).Add(instance);
                }
            }
            CurrentMode = DetailsViewMode.ReadOnly;
            DataBind();
            ItemInserted?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (EnsureDataSource() is { CanUpdate: true })
        {
            _dataSourceControl.Update(updateArgs.Keys, updateArgs.NewValues, updateArgs.OldValues);
            DataSource = null;
        }
        else
        {
            DataBinder.ApplyValues(_currentItem, updateArgs.NewValues);
        }

        CurrentMode = DetailsViewMode.ReadOnly;
        DataBind();
        ItemUpdated?.Invoke(this, EventArgs.Empty);
    }

    private void HandleDelete()
    {
        var deleteArgs = new DetailsViewDeleteEventArgs { RowIndex = PageIndex };
        if (_currentItem != null && DataKeyNames is { Length: > 0 } keys)
            foreach (var name in keys)
                deleteArgs.Keys[name] = DataBinder.GetPropertyValue(_currentItem, name);

        ItemDeleting?.Invoke(this, deleteArgs);
        if (deleteArgs.Cancel) return;

        if (EnsureDataSource() is { CanDelete: true })
        {
            _dataSourceControl.Delete(deleteArgs.Keys, new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase));
            DataSource = null;
        }
        else if (_currentItem != null && _materialized != null)
        {
            _materialized.Remove(_currentItem);
        }

        DataBind();
        ItemDeleted?.Invoke(this, EventArgs.Empty);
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

        if (rows != null) _materialized = rows;

        // The record form is rebuilt on every request (like classic
        // DetailsView), so post-backs see the input controls.
        Rebuild();
    }
}
