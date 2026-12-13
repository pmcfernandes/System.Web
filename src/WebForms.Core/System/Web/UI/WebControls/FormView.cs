using System.Collections;
using System.Reflection;

namespace System.Web.UI.WebControls;

public enum FormViewMode { ReadOnly, Edit, Insert }

public class FormViewCommandEventArgs : CommandEventArgs
{
    public FormViewCommandEventArgs(string commandName, object commandArgument)
        : base(commandName, commandArgument) { }

    public bool Cancel { get; set; }
}

public class FormViewModeEventArgs : EventArgs
{
    public FormViewMode NewMode { get; set; }
    public bool CancelingMode { get; set; }
    public bool Cancel { get; set; }
}

public class FormViewUpdateEventArgs : EventArgs
{
    public int RowIndex { get; set; }
    public IDictionary<string, object> Keys { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public IDictionary<string, object> OldValues { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public IDictionary<string, object> NewValues { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public bool Cancel { get; set; }
}

public class FormViewInsertEventArgs : EventArgs
{
    public IDictionary<string, object> NewValues { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public bool Cancel { get; set; }
}

public class FormViewDeleteEventArgs : EventArgs
{
    public int RowIndex { get; set; }
    public IDictionary<string, object> Keys { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public bool Cancel { get; set; }
}

public delegate void FormViewCommandEventHandler(object source, FormViewCommandEventArgs e);
public delegate void FormViewModeEventHandler(object source, FormViewModeEventArgs e);
public delegate void FormViewUpdateEventHandler(object source, FormViewUpdateEventArgs e);
public delegate void FormViewInsertEventHandler(object source, FormViewInsertEventArgs e);
public delegate void FormViewDeleteEventHandler(object source, FormViewDeleteEventArgs e);

/// <summary>Container for the single rendered record of a <see cref="FormView"/>.</summary>
public class FormViewRow : Control, INamingContainer, IDataItemContainer
{
    public FormViewRow(int rowIndex, object dataItem)
    {
        RowIndex = rowIndex;
        DataItem = dataItem;
    }

    public int RowIndex { get; }
    public object DataItem { get; }
    public int DisplayIndex => RowIndex;
}

/// <summary>
/// Single-record data bound control with ReadOnly/Edit/Insert modes.
/// Mirrors <c>System.Web.UI.WebControls.FormView</c>.
/// </summary>
public class FormView : WebControl, INamingContainer, IDataSourceConsumer
{
    private List<object> _materialized;
    private readonly List<DataKey> _dataKeys = new();
    private DataSourceControl _dataSourceControl;
    private FormViewRow _row;

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (declarative data binding).</summary>
    public string DataSourceID { get; set; }

    public ITemplate ItemTemplate { get; set; }
    public ITemplate EditItemTemplate { get; set; }
    public ITemplate InsertItemTemplate { get; set; }
    public ITemplate HeaderTemplate { get; set; }
    public ITemplate FooterTemplate { get; set; }
    public ITemplate EmptyDataTemplate { get; set; }
    public ITemplate PagerTemplate { get; set; }

    public FormViewMode DefaultMode { get; set; } = FormViewMode.ReadOnly;

    public FormViewMode CurrentMode
    {
        get => ViewState["CurrentMode"] is FormViewMode m ? m : DefaultMode;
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

    public object SelectedValue => _row?.DataItem != null && DataKeyNames is { Length: > 0 } keys
        ? DataBinder.GetPropertyValue(_row.DataItem, keys[0])
        : null;

    public event FormViewCommandEventHandler ItemCommand;
    public event FormViewModeEventHandler ModeChanging;
    public event EventHandler ModeChanged;
    public event FormViewUpdateEventHandler ItemUpdating;
    public event EventHandler ItemUpdated;
    public event FormViewInsertEventHandler ItemInserting;
    public event EventHandler ItemInserted;
    public event FormViewDeleteEventHandler ItemDeleting;
    public event EventHandler ItemDeleted;

    protected override string TagName => "div";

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
        _row = null;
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

        if (HeaderTemplate != null)
        {
            var header = new FormViewRow(-1, null);
            HeaderTemplate.InstantiateIn(header);
            Controls.Add(header);
        }

        var hasData = data.Count > 0;
        var index = AllowPaging ? Math.Min(Math.Max(0, PageIndex), data.Count - 1) : 0;
        var item1 = hasData ? data[Math.Max(0, index)] : null;

        if (!hasData && CurrentMode != FormViewMode.Insert && EmptyDataTemplate != null)
        {
            var empty = new FormViewRow(-1, null);
            EmptyDataTemplate.InstantiateIn(empty);
            Controls.Add(empty);
        }
        else
        {
            _row = new FormViewRow(Math.Max(0, index), item1);
            var template = CurrentMode switch
            {
                FormViewMode.Edit => EditItemTemplate ?? ItemTemplate,
                FormViewMode.Insert => InsertItemTemplate ?? ItemTemplate,
                _ => ItemTemplate,
            };
            template?.InstantiateIn(_row);
            Controls.Add(_row);
        }

        if (AllowPaging && data.Count > 1)
        {
            var pager = new FormViewRow(-2, null);
            if (PagerTemplate != null) PagerTemplate.InstantiateIn(pager);
            else
            {
                for (var p = 0; p < data.Count; p++)
                {
                    if (p == PageIndex) pager.Controls.Add(new Literal { Text = " <b>" + (p + 1) + "</b> " });
                    else
                        pager.Controls.Add(new LinkButton
                        {
                            Text = " " + (p + 1) + " ",
                            CommandName = "Page",
                            CommandArgument = p.ToString(),
                            CausesValidation = false,
                        });
                }
            }
            Controls.Add(pager);
        }

        if (FooterTemplate != null)
        {
            var footer = new FormViewRow(-3, null);
            FooterTemplate.InstantiateIn(footer);
            Controls.Add(footer);
        }
    }

    protected internal override bool OnBubbleEvent(object source, EventArgs args)
    {
        if (args is not CommandEventArgs commandArgs) return false;

        var command = commandArgs.CommandName ?? "";
        ItemCommand?.Invoke(this, new FormViewCommandEventArgs(command, commandArgs.CommandArgument));

        switch (command.ToLowerInvariant())
        {
            case "edit":
                ChangeMode(FormViewMode.Edit, canceling: false);
                return true;
            case "new":
                ChangeMode(FormViewMode.Insert, canceling: false);
                return true;
            case "cancel":
                ChangeMode(FormViewMode.ReadOnly, canceling: true);
                return true;
            case "update":
                HandleUpdate();
                return true;
            case "insert":
                HandleInsert();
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

    private void ChangeMode(FormViewMode mode, bool canceling)
    {
        var modeArgs = new FormViewModeEventArgs { NewMode = mode, CancelingMode = canceling };
        ModeChanging?.Invoke(this, modeArgs);
        if (modeArgs.Cancel) return;

        CurrentMode = modeArgs.NewMode;
        DataBind();
        ModeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void HandleUpdate()
    {
        var updateArgs = new FormViewUpdateEventArgs { RowIndex = _row?.RowIndex ?? -1 };

        if (_row?.DataItem != null && DataKeyNames is { Length: > 0 } keys)
            foreach (var name in keys)
                updateArgs.Keys[name] = DataBinder.GetPropertyValue(_row.DataItem, name);

        if (_row != null)
            foreach (var kv in ExtractBoundValues(_row))
                updateArgs.NewValues[kv.Key] = kv.Value;

        if (_row?.DataItem != null)
        {
            foreach (var key in updateArgs.NewValues.Keys)
            {
                try { updateArgs.OldValues[key] = DataBinder.GetPropertyValue(_row.DataItem, key); }
                catch (HttpException) { updateArgs.OldValues[key] = null; }
            }
        }

        ItemUpdating?.Invoke(this, updateArgs);
        if (updateArgs.Cancel) return;

        // Declarative editing: let the data source control run the command.
        if (EnsureDataSource() is { CanUpdate: true })
        {
            _dataSourceControl.Update(updateArgs.Keys, updateArgs.NewValues, updateArgs.OldValues);
            DataSource = null;
        }
        else
        {
            DataBinder.ApplyValues(_row?.DataItem, updateArgs.NewValues);
        }

        CurrentMode = FormViewMode.ReadOnly;
        DataBind();
        ItemUpdated?.Invoke(this, EventArgs.Empty);
    }

    private void HandleInsert()
    {
        var insertArgs = new FormViewInsertEventArgs();
        if (_row != null)
            foreach (var kv in ExtractBoundValues(_row))
                insertArgs.NewValues[kv.Key] = kv.Value;

        ItemInserting?.Invoke(this, insertArgs);
        if (insertArgs.Cancel) return;

        if (EnsureDataSource() is { CanInsert: true })
        {
            _dataSourceControl.Insert(insertArgs.NewValues);
            DataSource = null;
        }
        else
        {
            var type = (_materialized?.FirstOrDefault(i => i != null) ?? _row?.DataItem)?.GetType();
            if (type != null && type.GetConstructor(Type.EmptyTypes) != null)
            {
                var instance = Activator.CreateInstance(type);
                DataBinder.ApplyValues(instance, insertArgs.NewValues);
                (_materialized ??= new List<object>()).Add(instance);
            }
        }

        CurrentMode = FormViewMode.ReadOnly;
        DataBind();
        ItemInserted?.Invoke(this, EventArgs.Empty);
    }

    private void HandleDelete()
    {
        var deleteArgs = new FormViewDeleteEventArgs { RowIndex = _row?.RowIndex ?? -1 };
        if (_row?.DataItem != null && DataKeyNames is { Length: > 0 } keys)
            foreach (var name in keys)
                deleteArgs.Keys[name] = DataBinder.GetPropertyValue(_row.DataItem, name);

        ItemDeleting?.Invoke(this, deleteArgs);
        if (deleteArgs.Cancel) return;

        if (EnsureDataSource() is { CanDelete: true })
        {
            _dataSourceControl.Delete(deleteArgs.Keys, new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase));
            DataSource = null;
        }
        else if (_row?.DataItem != null && _materialized != null)
        {
            _materialized.Remove(_row.DataItem);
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

        // The record form is rebuilt on every request (like classic FormView),
        // so post-backs see the input controls before LoadPostData runs.
        Rebuild();
    }
}
