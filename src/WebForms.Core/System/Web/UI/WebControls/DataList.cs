using System.Collections;

namespace System.Web.UI.WebControls;

public enum ListItemType { Header, Footer, Item, AlternatingItem, Separator, EditItem, SelectedItem, Pager }
public enum DataControlRowType { Header, Footer, DataRow, Pager, EmptyDataRow }

public class RepeaterItemEventArgs : EventArgs
{
    public RepeaterItemEventArgs(RepeaterItem item) => Item = item;
    public RepeaterItem Item { get; }
}

public class RepeaterCommandEventArgs : CommandEventArgs
{
    public RepeaterCommandEventArgs(RepeaterItem item, object source, CommandEventArgs args)
        : base(args.CommandName, args.CommandArgument)
    {
        Item = item;
        CommandSource = source;
    }

    public RepeaterItem Item { get; }
    public object CommandSource { get; }
}

public delegate void RepeaterCommandEventHandler(object source, RepeaterCommandEventArgs e);

/// <summary>An item row inside a <see cref="Repeater"/>.</summary>
public class RepeaterItem : Control, INamingContainer, IDataItemContainer
{
    public RepeaterItem(int itemIndex, object dataItem, ListItemType itemType)
    {
        ItemIndex = itemIndex;
        DataItem = dataItem;
        ItemType = itemType;
    }

    public int ItemIndex { get; }
    public object DataItem { get; }
    public ListItemType ItemType { get; }
    public int DisplayIndex => ItemIndex;
}

/// <summary>Repeating list control. Mirrors <c>System.Web.UI.WebControls.Repeater</c>.</summary>
public class Repeater : Control, INamingContainer, IDataSourceConsumer
{
    private readonly List<RepeaterItem> _items = new();
    private List<object> _materialized;
    private DataSourceControl _dataSourceControl;

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (declarative data binding).</summary>
    public string DataSourceID { get; set; }

    public ITemplate HeaderTemplate { get; set; }
    public ITemplate FooterTemplate { get; set; }
    public ITemplate ItemTemplate { get; set; }
    public ITemplate AlternatingItemTemplate { get; set; }
    public ITemplate SeparatorTemplate { get; set; }

    public IReadOnlyList<RepeaterItem> Items => _items;

    public event EventHandler ItemCreated;
    public event RepeaterItemEventHandler ItemDataBound;
    public event RepeaterCommandEventHandler ItemCommand;

    public override void DataBind()
    {
        OnDataBinding(EventArgs.Empty);

        foreach (var child in ChildrenSnapshot())
        {
            child.DataBind();
            if (child is RepeaterItem item && item.ItemType is ListItemType.Item or ListItemType.AlternatingItem)
                ItemDataBound?.Invoke(this, new RepeaterItemEventArgs(item));
        }
    }

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);
        RebuildItems(MaterializeData());
    }

    private List<object> MaterializeData()
    {
        var rows = new List<object>();
        if (DataSource == null && !string.IsNullOrEmpty(DataSourceID))
        {
            _dataSourceControl = Page?.FindControl(DataSourceID) as DataSourceControl;
            DataSource = _dataSourceControl?.Select();
        }
        if (DataSource == null) return _materialized ?? rows;
        if (DataSource is IEnumerable source && DataSource is not string)
            foreach (var row in source) rows.Add(row);
        return _materialized = rows;
    }

    private void RebuildItems(List<object> rows)
    {
        _items.Clear();
        Controls.Clear();

        if (HeaderTemplate != null)
        {
            var header = new RepeaterItem(-1, null, ListItemType.Header);
            HeaderTemplate.InstantiateIn(header);
            Controls.Add(header);
            ItemCreated?.Invoke(this, new RepeaterItemEventArgs(header));
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var isAlternating = i % 2 == 1 && AlternatingItemTemplate != null;
            var item = new RepeaterItem(i, rows[i],
                isAlternating ? ListItemType.AlternatingItem : ListItemType.Item);

            var template = isAlternating ? AlternatingItemTemplate : ItemTemplate;
            template?.InstantiateIn(item);

            Controls.Add(item);
            _items.Add(item);
            ItemCreated?.Invoke(this, new RepeaterItemEventArgs(item));

            if (SeparatorTemplate != null && i < rows.Count - 1)
            {
                var separator = new RepeaterItem(i, null, ListItemType.Separator);
                SeparatorTemplate.InstantiateIn(separator);
                Controls.Add(separator);
            }
        }

        if (FooterTemplate != null)
        {
            var footer = new RepeaterItem(-1, null, ListItemType.Footer);
            FooterTemplate.InstantiateIn(footer);
            Controls.Add(footer);
            ItemCreated?.Invoke(this, new RepeaterItemEventArgs(footer));
        }
    }

    protected internal override bool OnBubbleEvent(object source, EventArgs args)
    {
        if (args is not CommandEventArgs commandArgs) return false;

        var item = FindItem(source as Control);
        ItemCommand?.Invoke(this, new RepeaterCommandEventArgs(item, source, commandArgs));
        return true;
    }

    private RepeaterItem FindItem(Control source)
    {
        for (var current = source; current != null; current = current.Parent)
            if (current is RepeaterItem item) return item;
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
            RebuildItems(rows);
        }
    }
}

public delegate void RepeaterItemEventHandler(object source, RepeaterItemEventArgs e);

// ----------------------------------------------------------------------
// DataList
// ----------------------------------------------------------------------

public class DataListItem : Control, INamingContainer, IDataItemContainer
{
    public DataListItem(int itemIndex, object dataItem, ListItemType itemType)
    {
        ItemIndex = itemIndex;
        DataItem = dataItem;
        ItemType = itemType;
    }

    public int ItemIndex { get; }
    public object DataItem { get; }
    public ListItemType ItemType { get; }
    public int DisplayIndex => ItemIndex;
    public bool Selected { get; set; }
}

public class DataListCommandEventArgs : CommandEventArgs
{
    public DataListCommandEventArgs(DataListItem item, object source, CommandEventArgs args)
        : base(args.CommandName, args.CommandArgument)
    {
        Item = item;
        CommandSource = source;
    }

    public DataListItem Item { get; }
    public object CommandSource { get; }
}

public delegate void DataListCommandEventHandler(object source, DataListCommandEventArgs e);
public delegate void DataListItemEventHandler(object source, DataListItemEventArgs e);

public class DataListItemEventArgs : EventArgs
{
    public DataListItemEventArgs(DataListItem item) => Item = item;
    public DataListItem Item { get; }
}

/// <summary>Table-based repeating control. Mirrors <c>System.Web.UI.WebControls.DataList</c>.</summary>
public class DataList : WebControl, INamingContainer, IDataSourceConsumer
{
    private readonly List<DataListItem> _items = new();
    private List<object> _materialized;
    private DataSourceControl _dataSourceControl;

    public object DataSource { get; set; }

    /// <summary>ID of a DataSourceControl on the page (declarative data binding).</summary>
    public string DataSourceID { get; set; }

    public ITemplate HeaderTemplate { get; set; }
    public ITemplate FooterTemplate { get; set; }
    public ITemplate ItemTemplate { get; set; }
    public ITemplate AlternatingItemTemplate { get; set; }
    public ITemplate SeparatorTemplate { get; set; }
    public ITemplate SelectedItemTemplate { get; set; }

    public int RepeatColumns
    {
        get => ViewState["RepeatColumns"] is int i ? i : 1;
        set => ViewState["RepeatColumns"] = value;
    }

    public int CellPadding
    {
        get => ViewState["CellPadding"] is int i ? i : 0;
        set => ViewState["CellPadding"] = value;
    }

    public int CellSpacing
    {
        get => ViewState["CellSpacing"] is int i ? i : 0;
        set => ViewState["CellSpacing"] = value;
    }

    public int SelectedIndex
    {
        get => ViewState["SelectedIndex"] is int i ? i : -1;
        set => ViewState["SelectedIndex"] = value;
    }

    public DataListItem SelectedItem =>
        SelectedIndex >= 0 && SelectedIndex < _items.Count ? _items[SelectedIndex] : null;

    public IReadOnlyList<DataListItem> Items => _items;

    public event EventHandler SelectedIndexChanged;
    public event DataListCommandEventHandler ItemCommand;
    public event DataListItemEventHandler ItemCreated;
    public event DataListItemEventHandler ItemDataBound;

    protected override string TagName => "table";

    public override void DataBind()
    {
        OnDataBinding(EventArgs.Empty);

        foreach (var child in ChildrenSnapshot())
        {
            child.DataBind();
            if (child is DataListItem item && item.ItemType is ListItemType.Item or ListItemType.AlternatingItem)
                ItemDataBound?.Invoke(this, new DataListItemEventArgs(item));
        }
    }

    protected internal override void OnDataBinding(EventArgs e)
    {
        base.OnDataBinding(e);
        RebuildItems(MaterializeData());
    }

    private List<object> MaterializeData()
    {
        var rows = new List<object>();
        if (DataSource == null && !string.IsNullOrEmpty(DataSourceID))
        {
            _dataSourceControl = Page?.FindControl(DataSourceID) as DataSourceControl;
            DataSource = _dataSourceControl?.Select();
        }
        if (DataSource == null) return _materialized ?? rows;
        if (DataSource is IEnumerable source && DataSource is not string)
            foreach (var row in source) rows.Add(row);
        return _materialized = rows;
    }

    private void RebuildItems(List<object> rows)
    {
        _items.Clear();
        Controls.Clear();

        if (HeaderTemplate != null)
        {
            var header = new DataListItem(-1, null, ListItemType.Header);
            HeaderTemplate.InstantiateIn(header);
            Controls.Add(header);
            ItemCreated?.Invoke(this, new DataListItemEventArgs(header));
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var isSelected = i == SelectedIndex && SelectedItemTemplate != null;
            var isAlternating = i % 2 == 1 && AlternatingItemTemplate != null && !isSelected;

            var item = new DataListItem(i, rows[i],
                isSelected ? ListItemType.SelectedItem
                : isAlternating ? ListItemType.AlternatingItem
                : ListItemType.Item) { Selected = i == SelectedIndex };

            var template = isSelected ? SelectedItemTemplate
                : isAlternating ? AlternatingItemTemplate
                : ItemTemplate;
            template?.InstantiateIn(item);

            Controls.Add(item);
            _items.Add(item);
            ItemCreated?.Invoke(this, new DataListItemEventArgs(item));

            if (SeparatorTemplate != null && i < rows.Count - 1)
            {
                var separator = new DataListItem(i, null, ListItemType.Separator);
                SeparatorTemplate.InstantiateIn(separator);
                Controls.Add(separator);
            }
        }

        if (FooterTemplate != null)
        {
            var footer = new DataListItem(-1, null, ListItemType.Footer);
            FooterTemplate.InstantiateIn(footer);
            Controls.Add(footer);
            ItemCreated?.Invoke(this, new DataListItemEventArgs(footer));
        }
    }

    protected override void AddAttributesToRender(HtmlTextWriter writer)
    {
        base.AddAttributesToRender(writer);
        if (CellPadding > 0) writer.AddAttribute("cellpadding", CellPadding.ToString());
        if (CellSpacing > 0) writer.AddAttribute("cellspacing", CellSpacing.ToString());
    }

    protected internal override void RenderContents(HtmlTextWriter writer)
    {
        if (RenderContentsHandler != null)
        {
            base.RenderContents(writer);
            return;
        }

        var columns = Math.Max(1, RepeatColumns);
        var column = 0;

        foreach (var child in ChildrenSnapshot())
        {
            if (child is not DataListItem item)
            {
                child.RenderControl(writer);
                continue;
            }

            if (item.ItemType is ListItemType.Header or ListItemType.Footer)
            {
                CloseRow(writer, ref column);
                writer.RenderBeginTag("tr");
                writer.AddAttribute("colspan", columns.ToString());
                writer.RenderBeginTag("td");
                item.RenderControl(writer);
                writer.RenderEndTag();
                writer.RenderEndTag();
                continue;
            }

            if (item.ItemType == ListItemType.Separator)
            {
                writer.RenderBeginTag("tr");
                writer.AddAttribute("colspan", columns.ToString());
                writer.RenderBeginTag("td");
                item.RenderControl(writer);
                writer.RenderEndTag();
                writer.RenderEndTag();
                continue;
            }

            if (column == 0) writer.RenderBeginTag("tr");
            writer.RenderBeginTag("td");
            item.RenderControl(writer);
            writer.RenderEndTag();
            column++;
            if (column >= columns)
            {
                writer.RenderEndTag();
                column = 0;
            }
        }

        CloseRow(writer, ref column);
    }

    private static void CloseRow(HtmlTextWriter writer, ref int column)
    {
        if (column > 0)
        {
            writer.RenderEndTag();
            column = 0;
        }
    }

    protected internal override bool OnBubbleEvent(object source, EventArgs args)
    {
        if (args is not CommandEventArgs commandArgs) return false;

        var item = FindItem(source as Control);
        if (string.Equals(commandArgs.CommandName, "Select", StringComparison.OrdinalIgnoreCase) && item != null)
        {
            SelectedIndex = item.ItemIndex;
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }

        ItemCommand?.Invoke(this, new DataListCommandEventArgs(item, source, commandArgs));
        return true;
    }

    private DataListItem FindItem(Control source)
    {
        for (var current = source; current != null; current = current.Parent)
            if (current is DataListItem item) return item;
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
            RebuildItems(rows);
        }
    }
}
