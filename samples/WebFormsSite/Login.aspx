<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Login.aspx.cs"
    Inherits="WebFormsSite.LoginPage" MasterPageFile="~/Site.master" Title="Login" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Forms authentication</h2>
    <p>
        The <code>Login</code> control raises <code>OnAuthenticate</code> in the
        codebehind. Use <b>demo / demo</b> to sign in; the header then shows
        <code>LoginName</code> and a logout link (<code>LoginStatus</code>).
    </p>

    <asp:Login ID="LoginControl" runat="server" OnAuthenticate="LoginControl_Authenticate"
        DestinationPageUrl="~/Default.aspx" />

    <p><asp:Label ID="Info" runat="server" ForeColor="Green" /></p>
</asp:Content>
