using System.Collections;
using System.Data.Common;
using System.Reflection;
using System.Text.RegularExpressions;

namespace System.Web.UI.WebControls;

// ------------------------------------------------------------------
// Parameters
// ------------------------------------------------------------------

/// <summary>A parameter of a data source command (classic Parameter).</summary>
public class Parameter
{
    public Parameter() { }
    public Parameter(string name) => Name = name;

    public string Name { get; set; }
    public string DefaultValue { get; set; }
    public Type Type { get; set; }

    /// <summary>Resolves the parameter value for the current request.</summary>
    public virtual object GetValue(Page page) => DefaultValue;
}

/// <summary>A parameter whose value comes from another control.</summary>
public class ControlParameter : Parameter
{
    public ControlParameter() { }
    public ControlParameter(string name, string controlName) : base(name) => ControlName = controlName;

    public string ControlName { get; set; }

    public override object GetValue(Page page)
    {
        var control = page?.FindControl(ControlName);
        return control != null ? ControlValueReader.Read(control) : DefaultValue;
    }
}

/// <summary>A parameter whose value comes from the session.</summary>
public class SessionParameter : Parameter
{
    public string SessionField { get; set; }

    public override object GetValue(Page page) =>
        page?.Session?[SessionField] ?? DefaultValue;
}

/// <summary>Collection of data source parameters.</summary>
public class ParameterCollection : List<Parameter>
{
    public Parameter this[string name]
    {
        get => this.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public ParameterCollection AddRange(params Parameter[] parameters)
    {
        base.AddRange(parameters);
        return this;
    }
}

/// <summary>
/// A control that binds declaratively to a <see cref="DataSourceControl"/>
/// through its ID (classic DataSourceID behaviour).
/// </summary>
public interface IDataSourceConsumer
{
    string DataSourceID { get; set; }
}

// ------------------------------------------------------------------
// Data source control base
// ------------------------------------------------------------------

/// <summary>
/// Base class for declarative data source controls. Mirrors
/// <c>System.Web.UI.WebControls.DataSourceControl</c>.
/// </summary>
public abstract class DataSourceControl : Control, INamingContainer
{
    public event EventHandler Selected;
    public event EventHandler Selecting;
    public event EventHandler Updated;
    public event EventHandler Updating;
    public event EventHandler Inserted;
    public event EventHandler Inserting;
    public event EventHandler Deleted;
    public event EventHandler Deleting;

    /// <summary>Whether the data source supports the corresponding operation.</summary>
    public virtual bool CanSelect => true;
    public virtual bool CanUpdate => false;
    public virtual bool CanInsert => false;
    public virtual bool CanDelete => false;

    /// <summary>Runs the select command and returns the data.</summary>
    public IEnumerable Select()
    {
        Selecting?.Invoke(this, EventArgs.Empty);
        var data = ExecuteSelect();
        Selected?.Invoke(this, EventArgs.Empty);
        return data;
    }

    protected abstract IEnumerable ExecuteSelect();

    /// <summary>Runs the update command (key field names drive parameter binding).</summary>
    public virtual void Update(IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues)
    {
        Updating?.Invoke(this, EventArgs.Empty);
        ExecuteUpdate(keys, newValues, oldValues);
        Updated?.Invoke(this, EventArgs.Empty);
    }

    public virtual void Insert(IDictionary<string, object> newValues)
    {
        Inserting?.Invoke(this, EventArgs.Empty);
        ExecuteInsert(newValues);
        Inserted?.Invoke(this, EventArgs.Empty);
    }

    public virtual void Delete(IDictionary<string, object> keys, IDictionary<string, object> oldValues)
    {
        Deleting?.Invoke(this, EventArgs.Empty);
        ExecuteDelete(keys, oldValues);
        Deleted?.Invoke(this, EventArgs.Empty);
    }

    protected virtual void ExecuteUpdate(IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues) =>
        throw new NotSupportedException($"{GetType().Name} does not support updates.");

    protected virtual void ExecuteInsert(IDictionary<string, object> newValues) =>
        throw new NotSupportedException($"{GetType().Name} does not support inserts.");

    protected virtual void ExecuteDelete(IDictionary<string, object> keys, IDictionary<string, object> oldValues) =>
        throw new NotSupportedException($"{GetType().Name} does not support deletes.");

    /// <summary>Data source controls render no visible output.</summary>
    protected internal override void Render(HtmlTextWriter writer) => RenderDynamicChildren(writer);

    /// <summary>
    /// Resolves a parameter value: key fields first (WHERE clauses), then the
    /// new values, then the old values, then the declared parameter collection.
    /// </summary>
    protected static object ResolveParameter(Parameter parameter, Page page,
        IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues)
    {
        if (keys != null && keys.TryGetValue(parameter.Name, out var keyValue)) return keyValue;
        if (newValues != null && newValues.TryGetValue(parameter.Name, out var newValue)) return newValue;
        if (oldValues != null && oldValues.TryGetValue(parameter.Name, out var oldValue)) return oldValue;
        return parameter.GetValue(page);
    }
}

// ------------------------------------------------------------------
// ObjectDataSource
// ------------------------------------------------------------------

/// <summary>
/// Binds a plain object/class as a data source through reflection
/// (SelectMethod/UpdateMethod/InsertMethod/DeleteMethod). Mirrors
/// <c>System.Web.UI.WebControls.ObjectDataSource</c>.
/// </summary>
public class ObjectDataSource : DataSourceControl
{
    public string TypeName { get; set; }
    public string SelectMethod { get; set; }
    public string UpdateMethod { get; set; }
    public string InsertMethod { get; set; }
    public string DeleteMethod { get; set; }

    /// <summary>When set, Update/Insert/Delete receive a single object of this type.</summary>
    public string DataObjectTypeName { get; set; }

    public ParameterCollection SelectParameters { get; } = new();
    public ParameterCollection UpdateParameters { get; } = new();
    public ParameterCollection InsertParameters { get; } = new();
    public ParameterCollection DeleteParameters { get; } = new();

    public override bool CanUpdate => !string.IsNullOrEmpty(UpdateMethod);
    public override bool CanInsert => !string.IsNullOrEmpty(InsertMethod);
    public override bool CanDelete => !string.IsNullOrEmpty(DeleteMethod);

    protected override IEnumerable ExecuteSelect()
    {
        if (string.IsNullOrEmpty(SelectMethod))
            throw new HttpException("ObjectDataSource: SelectMethod is required.");

        var result = InvokeMethod(SelectMethod, SelectParameters, null, null, null);
        return result as IEnumerable ?? new List<object>();
    }

    protected override void ExecuteUpdate(IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues)
    {
        if (!string.IsNullOrEmpty(DataObjectTypeName))
        {
            var instance = BuildDataObject(keys, newValues);
            InvokeMethod(UpdateMethod, UpdateParameters, keys, newValues, oldValues, instance);
        }
        else
        {
            InvokeMethod(UpdateMethod, UpdateParameters, keys, newValues, oldValues);
        }
    }

    protected override void ExecuteInsert(IDictionary<string, object> newValues)
    {
        if (!string.IsNullOrEmpty(DataObjectTypeName))
        {
            var instance = BuildDataObject(null, newValues);
            InvokeMethod(InsertMethod, InsertParameters, null, newValues, null, instance);
        }
        else
        {
            InvokeMethod(InsertMethod, InsertParameters, null, newValues, null);
        }
    }

    protected override void ExecuteDelete(IDictionary<string, object> keys, IDictionary<string, object> oldValues)
    {
        if (!string.IsNullOrEmpty(DataObjectTypeName))
        {
            var instance = BuildDataObject(keys, oldValues);
            InvokeMethod(DeleteMethod, DeleteParameters, keys, null, oldValues, instance);
        }
        else
        {
            InvokeMethod(DeleteMethod, DeleteParameters, keys, null, oldValues);
        }
    }

    private object BuildDataObject(IDictionary<string, object> keys, IDictionary<string, object> values)
    {
        var type = ResolveType(DataObjectTypeName);
        if (type == null)
            throw new HttpException($"ObjectDataSource: type '{DataObjectTypeName}' was not found.");

        var instance = Activator.CreateInstance(type);
        DataBinder.ApplyValues(instance, keys);
        DataBinder.ApplyValues(instance, values);
        return instance;
    }

    private object InvokeMethod(string methodName, ParameterCollection parameters,
        IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues, object dataObject = null)
    {
        var type = ResolveType(TypeName);
        if (type == null)
            throw new HttpException($"ObjectDataSource: type '{TypeName}' was not found.");

        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
            .FirstOrDefault(m => string.Equals(m.Name, methodName, StringComparison.OrdinalIgnoreCase));
        if (method == null)
            throw new HttpException(
                $"ObjectDataSource: method '{methodName}' was not found on '{TypeName}'.");

        object instance = null;
        if (!method.IsStatic) instance = Activator.CreateInstance(type);

        var methodParameters = method.GetParameters();
        if (dataObject != null && methodParameters.Length == 1 &&
            methodParameters[0].ParameterType.IsInstanceOfType(dataObject))
            return method.Invoke(instance, new[] { dataObject });

        var arguments = BuildArguments(method, parameters, keys, newValues, oldValues);
        return method.Invoke(instance, arguments);
    }

    private object[] BuildArguments(MethodInfo method, ParameterCollection parameters,
        IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues)
    {
        var declared = parameters ?? new ParameterCollection();
        var arguments = new List<object>();

        foreach (var parameter in method.GetParameters())
        {
            var match = declared.FirstOrDefault(p =>
                string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));

            object value;
            if (match != null)
                value = ResolveParameter(match, Page, keys, newValues, oldValues);
            else
                value = ResolveParameter(new Parameter { Name = parameter.Name }, Page, keys, newValues, oldValues);

            arguments.Add(ControlPropertySetter.ConvertValue(value, parameter.ParameterType, parameter.Name));
        }

        return arguments.ToArray();
    }

    private static Type ResolveType(string typeName)
    {
        if (string.IsNullOrEmpty(typeName)) return null;

        var direct = Type.GetType(typeName, throwOnError: false);
        if (direct != null) return direct;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var type = assembly.GetType(typeName, throwOnError: false);
            if (type != null) return type;
            try
            {
                type = assembly.GetTypes().FirstOrDefault(t => t.Name == typeName);
            }
            catch (ReflectionTypeLoadException)
            {
                continue;
            }
            if (type != null) return type;
        }

        return null;
    }
}

// ------------------------------------------------------------------
// SqlDataSource
// ------------------------------------------------------------------

/// <summary>
/// Executes SQL commands through an ADO.NET provider (any
/// <see cref="DbProviderFactory"/>). Mirrors
/// <c>System.Web.UI.WebControls.SqlDataSource</c>.
/// </summary>
public class SqlDataSource : DataSourceControl
{
    public string ConnectionString { get; set; }
    public string ProviderName { get; set; } = "System.Data.SqlClient";
    public string SelectCommand { get; set; }
    public string UpdateCommand { get; set; }
    public string InsertCommand { get; set; }
    public string DeleteCommand { get; set; }

    public ParameterCollection SelectParameters { get; } = new();
    public ParameterCollection UpdateParameters { get; } = new();
    public ParameterCollection InsertParameters { get; } = new();
    public ParameterCollection DeleteParameters { get; } = new();

    public override bool CanUpdate => !string.IsNullOrEmpty(UpdateCommand);
    public override bool CanInsert => !string.IsNullOrEmpty(InsertCommand);
    public override bool CanDelete => !string.IsNullOrEmpty(DeleteCommand);

    protected override IEnumerable ExecuteSelect()
    {
        if (string.IsNullOrEmpty(SelectCommand))
            throw new HttpException("SqlDataSource: SelectCommand is required.");

        var rows = new List<IDictionary<string, object>>();
        using var connection = CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = SelectCommand;
        AddParameters(command, SelectParameters, null, null, null);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }

        return rows;
    }

    protected override void ExecuteUpdate(IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues) =>
        ExecuteNonQuery(UpdateCommand, "Update", UpdateParameters, keys, newValues, oldValues);

    protected override void ExecuteInsert(IDictionary<string, object> newValues) =>
        ExecuteNonQuery(InsertCommand, "Insert", InsertParameters, null, newValues, null);

    protected override void ExecuteDelete(IDictionary<string, object> keys, IDictionary<string, object> oldValues) =>
        ExecuteNonQuery(DeleteCommand, "Delete", DeleteParameters, keys, null, oldValues);

    private void ExecuteNonQuery(string commandText, string operation, ParameterCollection parameters,
        IDictionary<string, object> keys, IDictionary<string, object> newValues, IDictionary<string, object> oldValues)
    {
        if (string.IsNullOrEmpty(commandText))
            throw new HttpException($"SqlDataSource: {operation}Command is required.");

        using var connection = CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = commandText;
        AddParameters(command, parameters, keys, newValues, oldValues);
        command.ExecuteNonQuery();
    }

    private void AddParameters(DbCommand command, ParameterCollection parameters,
        IDictionary<string, object> keys, IDictionary<string, object> newValues,
        IDictionary<string, object> oldValues)
    {
        foreach (Match match in ParameterRegex.Matches(command.CommandText))
        {
            var name = match.Value;
            var parameter = parameters?[name] ?? new Parameter { Name = name.TrimStart('@') };

            var dbParameter = command.CreateParameter();
            dbParameter.ParameterName = name;
            var value = ResolveParameter(parameter, Page, keys, newValues, oldValues);
            dbParameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(dbParameter);
        }
    }

    private static readonly System.Text.RegularExpressions.Regex ParameterRegex =
        new(@"@[\w]+", System.Text.RegularExpressions.RegexOptions.Compiled);    private DbConnection CreateConnection()
    {
        DbProviderFactory factory = null;
        try
        {
            factory = DbProviderFactories.GetFactory(ProviderName);
        }
        catch (ArgumentException)
        {
            // Not registered: try to resolve the provider type directly
            // (e.g. "Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite").
        }

        DbConnection connection = null;
        if (factory != null)
        {
            connection = factory.CreateConnection();
        }
        else
        {
            var connectionType = Type.GetType(ProviderName, throwOnError: false);
            if (connectionType == null)
            {
                // Last resort: "{ProviderName}Connection" style type name.
                connectionType = Type.GetType(ProviderName + "Connection, " + ProviderName, throwOnError: false);
            }

            if (connectionType != null && typeof(DbConnection).IsAssignableFrom(connectionType))
                connection = (DbConnection)Activator.CreateInstance(connectionType);
        }

        if (connection == null)
            throw new HttpException(
                $"SqlDataSource: could not resolve the ADO.NET provider '{ProviderName}'.");

        if (string.IsNullOrEmpty(ConnectionString))
            throw new HttpException("SqlDataSource: ConnectionString is required.");

        connection.ConnectionString = ConnectionString;
        return connection;
    }
}

// ------------------------------------------------------------------
// XmlDataSource
// ------------------------------------------------------------------

/// <summary>A read-only view over an XML element (XmlDataSource row).</summary>
public class XmlNodeView
{
    private readonly System.Xml.Linq.XElement _element;

    public XmlNodeView(System.Xml.Linq.XElement element) => _element = element;

    public string Name => _element.Name.LocalName;
    public string Text => _element.Value;

    /// <summary>Element attributes (DataTextField="@id" style access).</summary>
    public Dictionary<string, string> Attributes =>
        _element.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value);

    public List<XmlNodeView> ChildNodes =>
        _element.Elements().Select(e => new XmlNodeView(e)).ToList();
}

/// <summary>
/// Exposes an XML file as hierarchical data (like <c>XmlDataSource</c>).
/// Rows are <see cref="XmlNodeView"/> elements; use "@attribute" field names
/// for attribute binding.
/// </summary>
public class XmlDataSource : DataSourceControl
{
    /// <summary>Path to the XML file ("~/Data/file.xml" or a physical path).</summary>
    public string DataFile { get; set; }

    protected override IEnumerable ExecuteSelect()
    {
        if (string.IsNullOrEmpty(DataFile))
            throw new HttpException("XmlDataSource: DataFile is required.");

        var path = DataFile.StartsWith("~/", StringComparison.Ordinal)
            ? Page?.Server.MapPath(DataFile)
            : DataFile;

        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            throw new HttpException($"XmlDataSource: file '{DataFile}' was not found.");

        var document = System.Xml.Linq.XDocument.Load(path);
        return document.Root?.Elements().Select(e => new XmlNodeView(e)).ToList()
               ?? new List<XmlNodeView>();
    }
}
