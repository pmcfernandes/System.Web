<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Register.aspx.cs"
    Inherits="WebFormsSite.RegisterPage" MasterPageFile="~/Site.master" Title="Register" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Create user</h2>
    <p>
        The <code>CreateUserWizard</code> stores users through the file-backed
        <code>Membership</code> store (<code>App_Data/users.json</code>). After
        registering you are redirected to the login page.
    </p>

    <asp:CreateUserWizard ID="Wizard" runat="server"
        ContinueDestinationPageUrl="~/Login.aspx" />
</asp:Content>
