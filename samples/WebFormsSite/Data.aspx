<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Data.aspx.cs"
    Inherits="WebFormsSite.DataPage" MasterPageFile="~/Site.master" Title="Data" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Data Binding</h2>

    <h3>Repeater with &lt;%# Eval %&gt;</h3>
    <asp:Repeater ID="ProductRepeater" runat="server" OnItemCommand="ProductRepeater_ItemCommand">
        <HeaderTemplate>
            <ul>
        </HeaderTemplate>
        <ItemTemplate>
            <li>
                <strong><%# Eval("Name") %></strong>
                &mdash; <%# Eval("Price", "{0:C}") %>
                <%# (bool)Eval("Featured") ? " ★" : "" %>
                <asp:LinkButton ID="SelectProduct" runat="server" Text="select"
                    CommandName="select" CommandArgument='<%# Eval("Name") %>' />
            </li>
        </ItemTemplate>
        <FooterTemplate>
            </ul>
        </FooterTemplate>
    </asp:Repeater>

    <p><asp:Label ID="SelectionInfo" runat="server" ForeColor="Blue" /></p>

    <h3>GridView with defined columns</h3>
    <asp:GridView ID="ProductGrid" runat="server" AutoGenerateColumns="false"
        OnRowCommand="ProductGrid_RowCommand">
        <Columns>
            <asp:BoundField HeaderText="Name" DataField="Name" />
            <asp:BoundField HeaderText="Price" DataField="Price" DataFormatString="{0:C}" />
            <asp:TemplateField HeaderText="Featured">
                <ItemTemplate>
                    <%# (bool)Eval("Featured") ? "yes" : "no" %>
                </ItemTemplate>
            </asp:TemplateField>
            <asp:ButtonField Text="View" CommandName="view" />
        </Columns>
    </asp:GridView>

    <h3>DataList</h3>
    <asp:DataList ID="ProductList" runat="server" RepeatColumns="3"
        OnItemCommand="ProductList_ItemCommand" CellPadding="6">
        <ItemTemplate>
            <div style="border:1px solid #ccc;padding:8px;">
                <%# Eval("Name") %><br />
                <asp:LinkButton ID="Pick" runat="server" Text="pick" CommandName="select" />
            </div>
        </ItemTemplate>
    </asp:DataList>
</asp:Content>
