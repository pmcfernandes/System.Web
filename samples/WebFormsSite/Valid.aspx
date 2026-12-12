<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Valid.aspx.cs"
    Inherits="WebFormsSite.ValidPage" MasterPageFile="~/Site.master" Title="Validation" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Validation Controls</h2>

    <asp:ValidationSummary ID="Summary" runat="server" HeaderText="Please fix the following errors:" />

    <div class="field">
        <asp:Label ID="EmailLabel" runat="server" Text="Email:" />
        <asp:TextBox ID="EmailBox" runat="server" />
        <asp:RequiredFieldValidator ID="EmailRequired" runat="server"
            ControlToValidate="EmailBox" ErrorMessage="Email is required."
            Display="Dynamic" Text="*" />
        <asp:RegularExpressionValidator ID="EmailRegex" runat="server"
            ControlToValidate="EmailBox" ErrorMessage="Email is not valid."
            ValidationExpression="^[^@\s]+@[^@\s]+\.[^@\s]+$" Display="Dynamic" Text="*" />
    </div>

    <div class="field">
        <asp:Label ID="AgeLabel" runat="server" Text="Age:" />
        <asp:TextBox ID="AgeBox" runat="server" />
        <asp:RequiredFieldValidator ID="AgeRequired" runat="server"
            ControlToValidate="AgeBox" ErrorMessage="Age is required."
            Display="Dynamic" Text="*" />
        <asp:RangeValidator ID="AgeRange" runat="server"
            ControlToValidate="AgeBox" ErrorMessage="Age must be between 18 and 120."
            MinimumValue="18" MaximumValue="120" Type="Integer" Display="Dynamic" Text="*" />
    </div>

    <div class="field">
        <asp:Label ID="PasswordLabel" runat="server" Text="Password:" />
        <asp:TextBox ID="PasswordBox" runat="server" TextMode="Password" />
        <asp:RequiredFieldValidator ID="PasswordRequired" runat="server"
            ControlToValidate="PasswordBox" ErrorMessage="Password is required."
            Display="Dynamic" Text="*" />
    </div>

    <div class="field">
        <asp:Label ID="ConfirmLabel" runat="server" Text="Confirm:" />
        <asp:TextBox ID="ConfirmBox" runat="server" TextMode="Password" />
        <asp:CompareValidator ID="PasswordCompare" runat="server"
            ControlToValidate="ConfirmBox" ControlToCompare="PasswordBox"
            ErrorMessage="Passwords do not match."
            Display="Dynamic" Text="*" />
    </div>

    <div class="field">
        <asp:Button ID="SubmitButton" runat="server" Text="Submit" OnClick="SubmitButton_Click" />
    </div>

    <p>
        <asp:Label ID="Result" runat="server" ForeColor="Green" />
    </p>
</asp:Content>
