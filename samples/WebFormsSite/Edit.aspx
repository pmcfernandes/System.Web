<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Edit.aspx.cs"
    Inherits="WebFormsSite.EditPage" MasterPageFile="~/Site.master" Title="Editing" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Data editing</h2>

    <h3>GridView with edit/update/delete</h3>
    <p>
        Click <b>edit</b> to change a row (bound fields become text boxes),
        <b>delete</b> to remove it. The row keys come from <code>DataKeyNames</code>.
    </p>
    <asp:GridView ID="Grid1" runat="server" AutoGenerateColumns="false" DataKeyNames="Id"
        AutoGenerateEditButton="true" OnRowUpdated="Grid1_Updated" OnRowDeleted="Grid1_Deleted">
        <Columns>
            <asp:BoundField HeaderText="Name" DataField="Name" />
            <asp:BoundField HeaderText="Price" DataField="Price" DataFormatString="{0:C}" />
        </Columns>
    </asp:GridView>

    <h3>FormView with insert</h3>
    <p>The <code>Bind("...")</code> expressions provide two-way binding for the insert form.</p>
    <asp:FormView ID="FV1" runat="server" DataKeyNames="Id" DefaultMode="Insert"
        OnItemInserted="FV1_Inserted">
        <InsertItemTemplate>
            <div class="field">
                Name: <asp:TextBox ID="NewName" runat="server" Text='<%# Bind("Name") %>' />
                Price: <asp:TextBox ID="NewPrice" runat="server" Text='<%# Bind("Price") %>' />
                <asp:LinkButton ID="Insert" runat="server" Text="add product" CommandName="Insert" />
            </div>
        </InsertItemTemplate>
        <ItemTemplate>
            <asp:Label ID="CurrentName" runat="server" Text='<%# Eval("Name") %>' />
            <asp:LinkButton ID="NewLink" runat="server" Text="add another" CommandName="New" />
        </ItemTemplate>
    </asp:FormView>

    <p><asp:Label ID="Info" runat="server" ForeColor="Green" /></p>
</asp:Content>
