namespace WebForms.Compilation;

// ----------------------------------------------------------------------
// Markup AST (produced by AspxParser, consumed by PageGenerator)
// ----------------------------------------------------------------------

internal abstract class MarkupNode { }

internal sealed class LiteralNode : MarkupNode
{
    public LiteralNode(string text) => Text = text;
    public string Text { get; }
}

/// <summary>&lt;% ... %&gt;</summary>
internal sealed class CodeBlockNode : MarkupNode
{
    public CodeBlockNode(string code) => Code = code;
    public string Code { get; }
}

/// <summary>&lt;%= ... %&gt; or &lt;%: ... %&gt;</summary>
internal sealed class ExpressionNode : MarkupNode
{
    public ExpressionNode(string code, bool htmlEncode) { Code = code; HtmlEncode = htmlEncode; }
    public string Code { get; }
    public bool HtmlEncode { get; }
}

/// <summary>&lt;%# ... %&gt; appearing as text content.</summary>
internal sealed class DataBindNode : MarkupNode
{
    public DataBindNode(string code) => Code = code;
    public string Code { get; }
}

internal sealed class AttributeSegment
{
    public string LiteralText { get; set; }
    public string Expression { get; set; }
    public bool IsExpression => Expression != null;
    public bool HtmlEncode { get; set; }
    public bool IsDataBind { get; set; }

    /// <summary>True for &lt;%$ Resources:... %&gt; expressions (evaluated at construct time).</summary>
    public bool IsResourceExpression { get; set; }
}

internal sealed class AttributeValue
{
    public List<AttributeSegment> Segments { get; } = new();

    public bool IsSingleExpression =>
        Segments.Count == 1 && Segments[0].IsExpression;

    public string SingleExpression => Segments[0].Expression;

    public bool HasExpression => Segments.Any(s => s.IsExpression);

    public string LiteralText => string.Concat(Segments.Select(s => s.LiteralText ?? ""));
}

internal sealed class MarkupAttribute
{
    public string Name { get; set; }
    public AttributeValue Value { get; set; }
}

internal sealed class ElementNode : MarkupNode
{
    public string Prefix { get; set; }
    public string Name { get; set; }
    public bool RunAtServer { get; set; }
    public bool SelfClosing { get; set; }
    public List<MarkupAttribute> Attributes { get; } = new();
    public List<MarkupNode> Children { get; } = new();

    /// <summary>Exact source of the open tag (only when it contains no expressions).</summary>
    public string RawOpenTag { get; set; }

    /// <summary>Open tag split into literal/expression segments (dynamic tags).</summary>
    public List<AttributeSegment> OpenTagSegments { get; } = new();

    public string RawCloseTag { get; set; } = "";

    public MarkupAttribute FindAttribute(string name) =>
        Attributes.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
}

internal sealed class DirectiveNode
{
    public string Name { get; set; }
    public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string this[string key] => Attributes.TryGetValue(key, out var value) ? value : null;
}

internal sealed class AspxDocument
{
    public List<DirectiveNode> Directives { get; } = new();
    public List<MarkupNode> Content { get; } = new();
    public List<string> ServerScripts { get; } = new();
    public List<string> Imports { get; } = new();
    public List<RegisterDirective> Registers { get; } = new();

    public DirectiveNode FindDirective(string name) =>
        Directives.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
}

internal sealed class RegisterDirective
{
    public string TagPrefix { get; set; }
    public string TagName { get; set; }
    public string Namespace { get; set; }
    public string Assembly { get; set; }
    public string Src { get; set; }
}

// ----------------------------------------------------------------------
// Parser
// ----------------------------------------------------------------------

internal static class AspxParser
{
    public static AspxDocument Parse(string source)
    {
        var document = new AspxDocument();
        var position = 0;
        ParseChildren(source, ref position, document, expectedCloseTag: null,
            ancestors: new List<string>());
        return document;
    }

    private static void ParseChildren(string source, ref int position, AspxDocument document,
        string expectedCloseTag, List<string> ancestors)
    {
        ParseChildrenCore(source, ref position, document, expectedCloseTag, ancestors, out _);
    }

    private static void ParseChildrenCore(string source, ref int position, AspxDocument document,
        string expectedCloseTag, List<string> ancestors, out bool closedExplicitly)
    {
        closedExplicitly = false;
        var literal = new System.Text.StringBuilder();

        void FlushLiteral()
        {
            if (literal.Length == 0) return;
            document.Content.Add(new LiteralNode(literal.ToString()));
            literal.Clear();
        }

        while (position < source.Length)
        {
            var tagStart = source.IndexOf('<', position);
            if (tagStart < 0)
            {
                literal.Append(source, position, source.Length - position);
                position = source.Length;
                break;
            }

            literal.Append(source, position, tagStart - position);
            position = tagStart;

            if (source.AsSpan(position).StartsWith("<!--", StringComparison.Ordinal))
            {
                var end = source.IndexOf("-->", position, StringComparison.Ordinal);
                end = end < 0 ? source.Length : end + 3;
                literal.Append(source, position, end - position);
                position = end;
                continue;
            }

            if (source.AsSpan(position).StartsWith("<%", StringComparison.Ordinal))
            {
                FlushLiteral();
                ParseCodeConstruct(source, ref position, document);
                continue;
            }

            if (source.AsSpan(position).StartsWith("</", StringComparison.Ordinal))
            {
                var closeEnd = source.IndexOf('>', position);
                closeEnd = closeEnd < 0 ? source.Length : closeEnd + 1;
                var closeTag = source[position..closeEnd].Trim();
                var closeName = closeTag.Length > 2 ? closeTag[2..^1].Trim() : "";

                if (expectedCloseTag != null &&
                    string.Equals(closeName, expectedCloseTag, StringComparison.OrdinalIgnoreCase))
                {
                    position = closeEnd;
                    FlushLiteral();
                    closedExplicitly = true;
                    return;
                }

                // HTML-style recovery: if the close tag matches an ancestor,
                // implicitly close the current element and let the ancestor
                // consume the tag (e.g. <ul> spanning ItemTemplate boundaries).
                if (ancestors.Any(a => string.Equals(a, closeName, StringComparison.OrdinalIgnoreCase)))
                {
                    FlushLiteral();
                    return;
                }

                // Unexpected close tag: keep as literal.
                literal.Append(source, position, closeEnd - position);
                position = closeEnd;
                continue;
            }

            if (position + 1 < source.Length && source[position + 1] == '!')
            {
                var end = source.IndexOf('>', position);
                end = end < 0 ? source.Length : end + 1;
                literal.Append(source, position, end - position);
                position = end;
                continue;
            }

            if (!char.IsLetter(source[position + 1]) && source[position + 1] != '_')
            {
                literal.Append('<');
                position++;
                continue;
            }

            FlushLiteral();
            var element = ParseElement(source, ref position, document, ancestors);
            if (element != null) document.Content.Add(element);
        }

        FlushLiteral();
    }

    private static void ParseCodeConstruct(string source, ref int position, AspxDocument document)
    {
        var end = source.IndexOf("%>", position, StringComparison.Ordinal);
        end = end < 0 ? source.Length : end + 2;
        var raw = source[position..end];
        position = end;

        var body = raw.Length >= 4 ? raw[2..^2] : "";

        if (raw.StartsWith("<%@", StringComparison.Ordinal))
        {
            ParseDirective(body[1..], document);
        }
        else if (raw.StartsWith("<%--", StringComparison.Ordinal))
        {
            // Server comment: ignored.
        }
        else if (raw.StartsWith("<%$", StringComparison.Ordinal))
        {
            // <%$ Resources:Key %> / <%$ Resources:File,Key %>
            document.Content.Add(new ExpressionNode(CompileResourceExpression(body[1..]), htmlEncode: true));
        }
        else if (raw.StartsWith("<%=", StringComparison.Ordinal))
        {
            document.Content.Add(new ExpressionNode(body[1..], htmlEncode: false));
        }
        else if (raw.StartsWith("<%:", StringComparison.Ordinal))
        {
            document.Content.Add(new ExpressionNode(body[1..], htmlEncode: true));
        }
        else if (raw.StartsWith("<%#", StringComparison.Ordinal))
        {
            document.Content.Add(new DataBindNode(body[1..]));
        }
        else
        {
            document.Content.Add(new CodeBlockNode(body));
        }
    }

    private static void ParseDirective(string body, AspxDocument document)
    {
        body = body.Trim();
        var spaceIndex = body.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
        var name = (spaceIndex < 0 ? body : body[..spaceIndex]).Trim();
        var attributeText = spaceIndex < 0 ? "" : body[spaceIndex..];

        var directive = new DirectiveNode { Name = name };
        foreach (var (attributeName, value) in ParseAttributeList(attributeText))
            directive.Attributes[attributeName] = value;

        document.Directives.Add(directive);

        if (string.Equals(name, "Import", StringComparison.OrdinalIgnoreCase))
        {
            var ns = directive["Namespace"];
            if (!string.IsNullOrEmpty(ns)) document.Imports.Add(ns);
        }
        else if (string.Equals(name, "Register", StringComparison.OrdinalIgnoreCase))
        {
            document.Registers.Add(new RegisterDirective
            {
                TagPrefix = directive["TagPrefix"],
                TagName = directive["TagName"],
                Namespace = directive["Namespace"],
                Assembly = directive["Assembly"],
                Src = directive["Src"],
            });
        }
    }

    private static List<(string Name, string Value)> ParseAttributeList(string text)
    {
        var result = new List<(string, string)>();
        var position = 0;

        while (position < text.Length)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
            if (position >= text.Length) break;

            var nameStart = position;
            while (position < text.Length && text[position] != '=' && !char.IsWhiteSpace(text[position])) position++;
            var name = text[nameStart..position];

            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;

            var value = "";
            if (position < text.Length && text[position] == '=')
            {
                position++;
                while (position < text.Length && char.IsWhiteSpace(text[position])) position++;

                if (position < text.Length && (text[position] == '"' || text[position] == '\''))
                {
                    var quote = text[position++];
                    var valueStart = position;
                    while (position < text.Length && text[position] != quote) position++;
                    value = text[valueStart..position];
                    if (position < text.Length) position++;
                }
                else
                {
                    var valueStart = position;
                    while (position < text.Length && !char.IsWhiteSpace(text[position])) position++;
                    value = text[valueStart..position];
                }
            }

            if (name.Length > 0) result.Add((name, value));
        }

        return result;
    }

    private static ElementNode ParseElement(string source, ref int position, AspxDocument document,
        List<string> ancestors)
    {
        var start = position;
        position++; // skip '<'

        var nameStart = position;
        while (position < source.Length &&
               (char.IsLetterOrDigit(source[position]) || source[position] is ':' or '_' or '-'))
            position++;
        var fullName = source[nameStart..position];

        var (prefix, localName) = fullName.Contains(':')
            ? (fullName[..fullName.IndexOf(':')], fullName[(fullName.IndexOf(':') + 1)..])
            : ("", fullName);

        // Parse attributes.
        var attributes = new List<(string Name, AttributeValue Value)>();
        var selfClosing = false;

        while (position < source.Length)
        {
            while (position < source.Length && char.IsWhiteSpace(source[position])) position++;

            if (position < source.Length && source[position] == '>')
            {
                position++;
                break;
            }

            if (position + 1 < source.Length && source[position] == '/' && source[position + 1] == '>')
            {
                selfClosing = true;
                position += 2;
                break;
            }

            var attributeNameStart = position;
            while (position < source.Length &&
                   source[position] != '=' && source[position] != '>' && !char.IsWhiteSpace(source[position]) &&
                   !(source[position] == '/' && position + 1 < source.Length && source[position + 1] == '>'))
                position++;
            var attributeName = source[attributeNameStart..position];

            while (position < source.Length && char.IsWhiteSpace(source[position])) position++;

            AttributeValue attributeValue = null;
            if (position < source.Length && source[position] == '=')
            {
                position++;
                while (position < source.Length && char.IsWhiteSpace(source[position])) position++;

                if (position < source.Length && (source[position] == '"' || source[position] == '\''))
                {
                    var quote = source[position++];
                    var valueStart = position;
                    var valueText = new System.Text.StringBuilder();

                    while (position < source.Length && source[position] != quote)
                    {
                        if (source.AsSpan(position).StartsWith("<%", StringComparison.Ordinal))
                        {
                            valueText.Append(source, valueStart, position - valueStart);
                            var expressionEnd = source.IndexOf("%>", position, StringComparison.Ordinal);
                            expressionEnd = expressionEnd < 0 ? source.Length : expressionEnd + 2;
                            valueText.Append(source, position, expressionEnd - position);
                            position = expressionEnd;
                            valueStart = position;
                            continue;
                        }
                        position++;
                    }

                    valueText.Append(source, valueStart, position - valueStart);
                    if (position < source.Length) position++;
                    attributeValue = ParseAttributeValue(valueText.ToString());
                }
                else
                {
                    var valueStart = position;
                    while (position < source.Length && !char.IsWhiteSpace(source[position]) &&
                           source[position] != '>')
                        position++;
                    attributeValue = ParseAttributeValue(source[valueStart..position]);
                }
            }

            if (attributeName.Length > 0)
                attributes.Add((attributeName, attributeValue ?? new AttributeValue()));
        }

        var openTagEnd = position;
        var rawOpenTag = source[start..openTagEnd];
        var hasDynamicOpenTag = attributes.Any(a => a.Value.HasExpression);

        // Server-side script block: collect the body.
        var runAtServer = attributes.Any(a =>
            string.Equals(a.Name, "runat", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.Value.LiteralText, "server", StringComparison.OrdinalIgnoreCase));
        var isAspTag = string.Equals(prefix, "asp", StringComparison.OrdinalIgnoreCase);

        if (string.Equals(localName, "script", StringComparison.OrdinalIgnoreCase) && runAtServer)
        {
            var closeIndex = source.IndexOf("</script", position, StringComparison.OrdinalIgnoreCase);
            closeIndex = closeIndex < 0 ? source.Length : closeIndex;
            var scriptBody = source[position..closeIndex];
            document.ServerScripts.Add(scriptBody);
            var closeEnd = source.IndexOf('>', closeIndex);
            position = closeEnd < 0 ? source.Length : closeEnd + 1;
            return null;
        }

        var element = new ElementNode
        {
            Prefix = prefix,
            Name = localName,
            RunAtServer = runAtServer || isAspTag,
            SelfClosing = selfClosing,
            RawOpenTag = hasDynamicOpenTag ? null : rawOpenTag,
        };

        foreach (var (attributeName, attributeValue) in attributes)
            element.Attributes.Add(new MarkupAttribute { Name = attributeName, Value = attributeValue });

        if (hasDynamicOpenTag)
            element.OpenTagSegments.AddRange(SplitSegments(rawOpenTag, treatAsDataBind: false));

        if (!selfClosing)
        {
            // Share collection targets with the parent document.
            var childDocument = new AspxDocument();
            ancestors.Add(fullName);
            ParseChildrenCore(source, ref position, childDocument, fullName, ancestors,
                out var closedExplicitly);
            ancestors.RemoveAt(ancestors.Count - 1);
            element.Children.AddRange(childDocument.Content);
            document.ServerScripts.AddRange(childDocument.ServerScripts);
            document.Imports.AddRange(childDocument.Imports);
            document.Registers.AddRange(childDocument.Registers);
            document.Directives.AddRange(childDocument.Directives);

            // An implicitly closed element (HTML error recovery) has no
            // closing tag in the output.
            element.RawCloseTag = closedExplicitly ? "</" + fullName + ">" : "";
        }
        else
        {
            element.RawCloseTag = "";
        }

        return element;
    }

    private static AttributeValue ParseAttributeValue(string text)
    {
        var value = new AttributeValue();
        foreach (var segment in SplitSegments(text, treatAsDataBind: true))
            value.Segments.Add(segment);
        return value;
    }

    /// <summary>
    /// Compiles a &lt;%$ Resources:... %&gt; expression into a C# expression
    /// (local: Resources:Key; global: Resources:File,Key).
    /// </summary>
    internal static string CompileResourceExpression(string body)
    {
        var text = body.Trim();
        var colon = text.IndexOf(':');
        var kind = colon < 0 ? "" : text[..colon].Trim();
        var rest = colon < 0 ? text : text[(colon + 1)..].Trim();

        if (!string.Equals(kind, "Resources", StringComparison.OrdinalIgnoreCase))
            return "global::System.Convert.ToString(\"[unknown expression: " + text.Replace("\"", "\\\"") + "]\")";

        var comma = rest.IndexOf(',');
        return comma < 0
            ? $"this.GetLocalResourceObject({QuoteLiteral(rest.Trim())})"
            : $"this.GetGlobalResourceObject({QuoteLiteral(rest[..comma].Trim())}, {QuoteLiteral(rest[(comma + 1)..].Trim())})";
    }

    private static string QuoteLiteral(string value) =>
        "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>Splits text around &lt;% ... %&gt; constructs.</summary>
    internal static List<AttributeSegment> SplitSegments(string text, bool treatAsDataBind)
    {
        var segments = new List<AttributeSegment>();
        var position = 0;
        var literal = new System.Text.StringBuilder();

        while (position < text.Length)
        {
            var marker = text.IndexOf("<%", position, StringComparison.Ordinal);
            if (marker < 0)
            {
                literal.Append(text, position, text.Length - position);
                position = text.Length;
                break;
            }

            literal.Append(text, position, marker - position);
            var end = text.IndexOf("%>", marker, StringComparison.Ordinal);
            end = end < 0 ? text.Length : end + 2;
            var raw = text[marker..end];
            position = end;

            if (literal.Length > 0)
            {
                segments.Add(new AttributeSegment { LiteralText = literal.ToString() });
                literal.Clear();
            }

            var body = raw.Length >= 4 ? raw[2..^2] : "";
            if (raw.StartsWith("<%#", StringComparison.Ordinal))
                segments.Add(new AttributeSegment { Expression = body[1..], IsDataBind = true });
            else if (raw.StartsWith("<%$", StringComparison.Ordinal))
                segments.Add(new AttributeSegment
                {
                    Expression = CompileResourceExpression(body[1..]),
                    IsResourceExpression = true,
                });
            else if (raw.StartsWith("<%=", StringComparison.Ordinal))
                segments.Add(new AttributeSegment { Expression = body[1..], HtmlEncode = false });
            else if (raw.StartsWith("<%:", StringComparison.Ordinal))
                segments.Add(new AttributeSegment { Expression = body[1..], HtmlEncode = true });
            else
                segments.Add(new AttributeSegment { LiteralText = raw });
        }

        if (literal.Length > 0 || segments.Count == 0)
            segments.Add(new AttributeSegment { LiteralText = literal.ToString() });

        return segments;
    }
}
