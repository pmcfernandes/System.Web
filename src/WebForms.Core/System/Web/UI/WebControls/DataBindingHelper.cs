using System.Collections;

namespace System.Web.UI.WebControls;

/// <summary>
/// Shared data-binding plumbing for the data-bound controls
/// (DataSource/DataSourceID resolution and materialization).
/// </summary>
internal static class DataBindingHelper
{
    /// <summary>
    /// Resolves the data: uses DataSource when set, otherwise pulls from the
    /// DataSourceControl with the given ID. Keeps the materialized rows in
    /// <paramref name="materialized"/> for view-state round-trips and reports
    /// the selected data through <paramref name="resolvedDataSource"/>.
    /// </summary>
    public static List<object> Materialize(object dataSource, string dataSourceID, Page page,
        ref DataSourceControl sourceControl, ref List<object> materialized,
        out object resolvedDataSource)
    {
        var rows = new List<object>();
        resolvedDataSource = dataSource;

        if (dataSource == null && !string.IsNullOrEmpty(dataSourceID))
        {
            sourceControl = EnsureSource(dataSourceID, page, sourceControl);
            resolvedDataSource = sourceControl?.Select();
        }

        if (resolvedDataSource == null) return materialized ?? rows;

        if (resolvedDataSource is IEnumerable source && resolvedDataSource is not string)
            foreach (var row in source) rows.Add(row);

        return materialized = rows;
    }

    /// <summary>Resolves the DataSourceControl (post-backs restore rows from view state).</summary>
    public static DataSourceControl EnsureSource(string dataSourceID, Page page,
        DataSourceControl current)
    {
        if (current == null && !string.IsNullOrEmpty(dataSourceID))
            current = page?.FindControl(dataSourceID) as DataSourceControl;
        return current;
    }
}
