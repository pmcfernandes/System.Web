using System.Web.UI;
using System.Web.UI.WebControls;
using WebForms.Compilation;
using Xunit;

namespace WebForms.Core.Tests;

public class ParserTests
{
    [Fact]
    public void Parses_directives()
    {
        var doc = AspxParser.Parse(
            "<%@ Page Language=\"C#\" Inherits=\"MyApp.TestPage\" Codebehind=\"Test.aspx.cs\" %>\n<html></html>");

        var directive = doc.FindDirective("Page");
        Assert.NotNull(directive);
        Assert.Equal("C#", directive["Language"]);
        Assert.Equal("MyApp.TestPage", directive["Inherits"]);
        Assert.Equal("Test.aspx.cs", directive["Codebehind"]);
    }

    [Fact]
    public void Parses_server_controls_and_literals()
    {
        var doc = AspxParser.Parse(
            "<form runat=\"server\">\n  <asp:Label ID=\"Label1\" runat=\"server\" Text=\"Hi\" />\n</form>");

        Assert.Single(doc.Content);
        var form = Assert.IsType<ElementNode>(doc.Content[0]);
        Assert.True(form.RunAtServer);
        Assert.Equal("form", form.Name);

        var label = Assert.IsType<ElementNode>(form.Children[1]);
        Assert.True(label.RunAtServer);
        Assert.Equal("Label", label.Name);
        Assert.Equal("Label1", label.FindAttribute("id").Value.LiteralText);
    }

    [Fact]
    public void Parses_code_blocks_and_expressions()
    {
        var doc = AspxParser.Parse("a<% if (x) { %>b<% } %><%= y %><%# z %><%: w %>");

        Assert.IsType<LiteralNode>(doc.Content[0]);
        Assert.IsType<CodeBlockNode>(doc.Content[1]);
        Assert.IsType<LiteralNode>(doc.Content[2]);
        Assert.IsType<CodeBlockNode>(doc.Content[3]);
        Assert.IsType<ExpressionNode>(doc.Content[4]);
        Assert.IsType<DataBindNode>(doc.Content[5]);
        Assert.IsType<ExpressionNode>(doc.Content[6]);
    }

    [Fact]
    public void Parses_attribute_expressions()
    {
        var doc = AspxParser.Parse("<asp:Label runat=\"server\" Text='<%# Eval(\"Name\") %>' />");

        var label = Assert.IsType<ElementNode>(doc.Content[0]);
        var text = label.FindAttribute("text");
        Assert.NotNull(text);
        Assert.True(text.Value.IsSingleExpression);
        Assert.Equal(" Eval(\"Name\") ", text.Value.SingleExpression);
    }

    [Fact]
    public void Preserves_non_server_markup()
    {
        var doc = AspxParser.Parse("<div class=\"x\">hi</div>");
        var element = Assert.IsType<ElementNode>(doc.Content[0]);
        Assert.False(element.RunAtServer);
        Assert.Equal("<div class=\"x\">", element.RawOpenTag);
        Assert.Equal("</div>", element.RawCloseTag);
    }

    [Fact]
    public void Parses_server_script_blocks()
    {
        var doc = AspxParser.Parse(
            "<html><script runat=\"server\">void Foo() { }</script><body>x</body></html>");

        Assert.Single(doc.ServerScripts);
        Assert.Contains("void Foo()", doc.ServerScripts[0]);
    }

    [Fact]
    public void Parses_imports_and_registers()
    {
        var doc = AspxParser.Parse(
            "<%@ Import Namespace=\"System.Collections.Generic\" %>" +
            "<%@ Register TagPrefix=\"uc\" Namespace=\"MyApp.Controls\" %>");

        Assert.Contains("System.Collections.Generic", doc.Imports);
        Assert.Single(doc.Registers);
        Assert.Equal("uc", doc.Registers[0].TagPrefix);
    }
}

public class DataBinderTests
{
    private sealed class Customer
    {
        public string Name { get; set; } = "Ana";
        public Address Address { get; set; } = new();
    }

    private sealed class Address
    {
        public string City { get; set; } = "Lisboa";
    }

    [Fact]
    public void Eval_reads_simple_property()
    {
        Assert.Equal("Ana", DataBinder.Eval(new Customer(), "Name"));
    }

    [Fact]
    public void Eval_reads_dotted_path()
    {
        Assert.Equal("Lisboa", DataBinder.Eval(new Customer(), "Address.City"));
    }

    [Fact]
    public void Eval_supports_format_strings()
    {
        Assert.Equal(string.Format("EUR {0:0.00}", 12.5), DataBinder.Eval(12.5, "", "EUR {0:0.00}"));
    }

    [Fact]
    public void Eval_reads_dictionaries()
    {
        var data = new Dictionary<string, object> { ["Key"] = 42 };
        Assert.Equal(42, DataBinder.Eval(data, "Key"));
    }
}

public class ControlInfrastructureTests
{
    [Theory]
    [InlineData("1", typeof(int))]
    [InlineData("true", typeof(bool))]
    [InlineData("MultiLine", typeof(TextBoxMode))]
    [InlineData("#ff0000", typeof(Color))]
    public void PropertySetter_converts_types(string value, Type targetType)
    {
        var converted = ControlPropertySetter.ConvertValue(value, targetType, "Test");
        Assert.NotNull(converted);
        Assert.IsAssignableFrom(targetType, converted);
    }

    [Fact]
    public void UniqueID_is_hierarchically_qualified()
    {
        var page = new TestPage();
        var panel = new Panel { ID = "Panel1" };
        var label = new Label { ID = "Label1" };
        page.Controls.Add(panel);
        panel.Controls.Add(label);

        Assert.Equal("Panel1$Label1", label.UniqueID);
        Assert.Equal("Panel1_Label1", label.ClientID);
    }

    [Fact]
    public void ViewState_serializer_roundtrips_values()
    {
        var values = new Dictionary<string, object>
        {
            ["text"] = "olá",
            ["number"] = 42,
            ["flag"] = true,
            ["color"] = Color.Red,
            ["mode"] = TextBoxMode.MultiLine,
            ["list"] = new List<object> { 1, "dois" },
        };

        var encoded = ViewStateSerializer.Encode(values);
        var decoded = (Dictionary<string, object>)ViewStateSerializer.Decode(
            System.Text.Json.Nodes.JsonNode.Parse(encoded.ToJsonString()));

        Assert.Equal("olá", decoded["text"]);
        Assert.Equal(42, decoded["number"]);
        Assert.Equal(true, decoded["flag"]);
        Assert.Equal(Color.Red, decoded["color"]);
        Assert.Equal(TextBoxMode.MultiLine, decoded["mode"]);
        Assert.Equal(2, ((List<object>)decoded["list"]).Count);
    }

    private sealed class TestPage : Page
    {
    }
}
