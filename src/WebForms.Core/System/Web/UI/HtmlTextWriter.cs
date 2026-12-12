using System.Text;

namespace System.Web.UI;

/// <summary>
/// Renders HTML markup. Mirrors the subset of
/// <c>System.Web.UI.HtmlTextWriter</c> used by ASP.NET Web Forms controls.
/// </summary>
public class HtmlTextWriter : TextWriter
{
    private readonly TextWriter _writer;
    private readonly Stack<string> _tags = new();
    private readonly List<KeyValuePair<string, string>> _attributes = new();
    private readonly List<KeyValuePair<string, string>> _styleAttributes = new();

    public HtmlTextWriter(TextWriter writer)
    {
        _writer = writer;
        Encoding = writer.Encoding;
    }

    public override Encoding Encoding { get; }

    public override void Write(char value) => _writer.Write(value);
    public override void Write(string value) { if (value != null) _writer.Write(value); }
    public override void Write(object value) { if (value != null) _writer.Write(value); }
    public override void WriteLine(string value) => _writer.WriteLine(value);
    public override void Flush() => _writer.Flush();

    /// <summary>Writes HTML-encoded text.</summary>
    public void WriteEncodedText(string text)
    {
        if (text != null) _writer.Write(HttpUtility.HtmlEncode(text));
    }

    public void AddAttribute(string name, string value) =>
        _attributes.Add(new KeyValuePair<string, string>(name, value));

    public void AddStyleAttribute(string name, string value) =>
        _styleAttributes.Add(new KeyValuePair<string, string>(name, value));

    public void ClearAttributes()
    {
        _attributes.Clear();
        _styleAttributes.Clear();
    }

    public void WriteBeginTag(string tagName)
    {
        _writer.Write('<');
        _writer.Write(tagName);
    }

    public void WriteAttribute(string name, string value)
    {
        _writer.Write(' ');
        _writer.Write(name);
        if (value != null)
        {
            _writer.Write("=\"");
            _writer.Write(HttpUtility.HtmlAttributeEncode(value));
            _writer.Write('"');
        }
    }

    public void WriteEndTag(string tagName)
    {
        _writer.Write("</");
        _writer.Write(tagName);
        _writer.Write('>');
    }

    public void RenderBeginTag(string tagName)
    {
        WriteBeginTag(tagName);
        FlushPendingAttributes();
        _writer.Write('>');
        _tags.Push(tagName);
    }

    public void RenderEndTag()
    {
        if (_tags.Count == 0) return;
        WriteEndTag(_tags.Pop());
    }

    /// <summary>Renders an element that has no closing tag (e.g. input, br).</summary>
    public void RenderSelfClosingTag(string tagName)
    {
        WriteBeginTag(tagName);
        FlushPendingAttributes();
        _writer.Write(" />");
    }

    private void FlushPendingAttributes()
    {
        foreach (var attribute in _attributes)
            WriteAttribute(attribute.Key, attribute.Value);

        if (_styleAttributes.Count > 0)
        {
            var style = new StringBuilder();
            foreach (var sa in _styleAttributes)
            {
                if (style.Length > 0) style.Append(';');
                style.Append(sa.Key).Append(':').Append(sa.Value);
            }
            WriteAttribute("style", style.ToString());
        }

        ClearAttributes();
    }
}
