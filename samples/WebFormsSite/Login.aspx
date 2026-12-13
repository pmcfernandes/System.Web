<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Login.aspx.cs"
    Inherits="WebFormsSite.LoginPage" MasterPageFile="~/Site.master" Title="Login" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Forms authentication</h2>
    <p>
        The <code>Login</code> control has no <code>OnAuthenticate</code>
        handler: it validates against the <code>Membership</code> store directly.
        The seeded user is <b>demo / demo</b> (create more on the
        <a href="Register.aspx">Register</a> page). The header shows
        <code>LoginName</code> and a logout link (<code>LoginStatus</code>) once
        signed in.
    </p>

    <asp:Login ID="LoginControl" runat="server" DestinationPageUrl="~/Default.aspx" />

    <p><asp:Label ID="Info" runat="server" ForeColor="Green" /></p>
</asp:Content>
