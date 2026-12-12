<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Default.aspx.cs"
    Inherits="WebFormsSite._Default" MasterPageFile="~/Site.master" Title="Home" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>CodeBehind with ASP.NET Web Forms</h2>
    <p>
        This page is an <code>.aspx</code> file with codebehind in
        <code>Default.aspx.cs</code>, compiled at runtime — just like ASP.NET 4.0.
    </p>

    <p>Server: <%= Server.MachineName %> &mdash; <%= DateTime.Now.ToLongDateString() %></p>

    <div class="field">
        <asp:Label ID="NameLabel" runat="server" Text="Your name:" />
        <asp:TextBox ID="NameBox" runat="server" />
        <asp:Button ID="GreetButton" runat="server" Text="Greet" OnClick="GreetButton_Click"  />
        <asp:Button ID="ClearButton" runat="server" Text="Clear" CausesValidation="false" OnClick="ClearButton_Click" />
    </div>

    <p>
        <asp:Label ID="Greeting" runat="server" ForeColor="Green" />
    </p>

    <div class="field">
        <asp:CheckBox ID="SubscribeBox" runat="server" Text="Subscribe to newsletter" OnCheckedChanged="SubscribeBox_CheckedChanged" />
        <asp:Label ID="SubscribeState" runat="server" />
    </div>

    <p>
        <asp:Label ID="PostBackInfo" runat="server" />
    </p>
</asp:Content>
