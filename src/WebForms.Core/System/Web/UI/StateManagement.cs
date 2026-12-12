using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;

namespace System.Web.UI;

/// <summary>
/// Represents the view state dictionary for a <see cref="Control"/>. Mirrors
/// <c>System.Web.UI.StateBag</c> from ASP.NET Web Forms.
/// </summary>
public sealed class StateBag : IEnumerable<KeyValuePair<string, object>>
{
    private readonly Dictionary<string, object> _items = new(StringComparer.Ordinal);

    public int Count => _items.Count;

    public object this[string key]
    {
        get => _items.TryGetValue(key, out var value) ? value : null;
        set
        {
            if (value == null) _items.Remove(key);
            else _items[key] = value;
        }
    }

    public bool ContainsKey(string key) => _items.ContainsKey(key);
    public void Remove(string key) => _items.Remove(key);
    public void Clear() => _items.Clear();

    public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal Dictionary<string, object> Snapshot() => new(_items, StringComparer.Ordinal);

    internal void Restore(IDictionary<string, object> items)
    {
        _items.Clear();
        foreach (var kv in items) _items[kv.Key] = kv.Value;
    }
}

/// <summary>
/// Server-side fallback store for view-state values that cannot be serialized
/// into the client-side hidden field (mirrors the behaviour of complex objects
/// that LosFormatter cannot round-trip).
/// </summary>
internal static class PageStateStore
{
    private static readonly ConcurrentDictionary<string, (object Value, DateTime Expiry)> Store = new();

    public static string StoreValue(object value)
    {
        var id = Guid.NewGuid().ToString("N");
        Store[id] = (value, DateTime.UtcNow.AddMinutes(60));
        return id;
    }

    public static object LoadValue(string id)
    {
        if (!Store.TryGetValue(id, out var entry)) return null;
        if (entry.Expiry < DateTime.UtcNow)
        {
            Store.TryRemove(id, out _);
            return null;
        }
        return entry.Value;
    }
}

/// <summary>
/// Serializes view-state object graphs to and from JSON nodes. Values that
/// cannot be represented in JSON are stored server-side (see
/// <see cref="PageStateStore"/>) and referenced by token.
/// </summary>
internal static class ViewStateSerializer
{
    public static JsonNode Encode(object value)
    {
        switch (value)
        {
            case null: return null;
            case string s: return JsonValue.Create(s);
            case bool b: return JsonValue.Create(b);
            case byte or sbyte or short or ushort or int or uint or long or ulong
                or float or double or decimal:
                return new JsonObject
                {
                    ["$"] = "num",
                    ["t"] = value.GetType().AssemblyQualifiedName,
                    ["v"] = Convert.ToString(value, CultureInfo.InvariantCulture),
                };
            case char c: return JsonValue.Create(c.ToString());
            case WebControls.Color color:
                return new JsonObject { ["$"] = "color", ["v"] = color.ToHexString() };
            case Enum e:
                return new JsonObject
                {
                    ["$"] = "enum",
                    ["t"] = e.GetType().AssemblyQualifiedName,
                    ["v"] = Convert.ToInt64(e)
                };
            case IDictionary<string, object> dict:
            {
                var obj = new JsonObject { ["$"] = "dict" };
                var items = new JsonObject();
                foreach (var kv in dict) items[kv.Key] = Encode(kv.Value);
                obj["v"] = items;
                return obj;
            }
            case IEnumerable list when value is not string:
            {
                var arr = new JsonArray();
                foreach (var item in list) arr.Add(Encode(item));
                return new JsonObject { ["$"] = "list", ["v"] = arr };
            }
            default:
                return new JsonObject { ["$"] = "ref", ["v"] = PageStateStore.StoreValue(value) };
        }
    }

    public static object Decode(JsonNode node)
    {
        switch (node)
        {
            case null: return null;
            case JsonValue v:
                if (v.TryGetValue<string>(out var s)) return s;
                if (v.TryGetValue<bool>(out var b)) return b;
                if (v.TryGetValue<double>(out var d)) return d;
                return v.ToString();
            case JsonObject o:
            {
                var kind = (string)o["$"];
                switch (kind)
                {
                    case "num":
                    {
                        var type = Type.GetType((string)o["t"], throwOnError: false);
                        var text = (string)o["v"];
                        if (type == null || text == null) return null;
                        return Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
                    }
                    case "color":
                        return WebControls.Color.Parse((string)o["v"]);
                    case "enum":
                    {
                        var type = Type.GetType((string)o["t"], throwOnError: false);
                        if (type == null) return null;
                        return Enum.ToObject(type, (long)o["v"]);
                    }
                    case "dict":
                    {
                        var result = new Dictionary<string, object>(StringComparer.Ordinal);
                        foreach (var kv in (JsonObject)o["v"]) result[kv.Key] = Decode(kv.Value);
                        return result;
                    }
                    case "list":
                    {
                        var result = new List<object>();
                        foreach (var item in (JsonArray)o["v"]) result.Add(Decode(item));
                        return result;
                    }
                    case "ref":
                        return PageStateStore.LoadValue((string)o["v"]);
                    default:
                        return null;
                }
            }
            case JsonArray arr:
            {
                var result = new List<object>();
                foreach (var item in arr) result.Add(Decode(item));
                return result;
            }
            default:
                return null;
        }
    }
}
