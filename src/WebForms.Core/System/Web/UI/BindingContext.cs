namespace System.Web.UI;

/// <summary>
/// Data-binding evaluation context used by generated template code. Exposes
/// the classic <c>Eval</c>/<c>Bind</c> helpers bound to a data item.
/// </summary>
public sealed class BindingContext
{
    private readonly object _dataItem;

    public BindingContext(object dataItem) => _dataItem = dataItem;

    /// <summary>The data item being bound.</summary>
    public object DataItem => _dataItem;

    /// <summary>The container control (settable by generated code).</summary>
    public object Container { get; set; }

    public object Eval(string expression) => DataBinder.Eval(_dataItem, expression);

    public object Eval(string expression, string format) =>
        DataBinder.Eval(_dataItem, expression, format);

    public object Bind(string expression) => DataBinder.Eval(_dataItem, expression);
}
