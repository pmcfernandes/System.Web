<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Ajax.aspx.cs"
    Inherits="WebFormsSite.AjaxPage" MasterPageFile="~/Site.master" Title="AJAX" Trace="true" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>UpdatePanel (AJAX) and Wizard</h2>

    <asp:ScriptManager ID="ScriptManager1" runat="server" />

    <h3>Partial-page updates</h3>
    <p>
        The button posts back asynchronously: only the panel content is
        re-rendered (no full page reload). The trace report at the bottom of the
        page comes from <code>Trace="true"</code> in the page directive.
    </p>
    <asp:UpdatePanel ID="CounterPanel" runat="server">
        <ContentTemplate>
            <asp:Label ID="Counter" runat="server" Text="Count: 0" ForeColor="Blue" />
            <asp:Button ID="Inc" runat="server" Text="+" OnClick="Inc_Click" />
        </ContentTemplate>
    </asp:UpdatePanel>

    <h3>Wizard</h3>
    <asp:Wizard ID="SignupWizard" runat="server" OnFinishButtonClick="Wizard_Finish">
        <asp:WizardStep ID="Step1" runat="server" Title="Your name">
            <div class="field">
                Name: <asp:TextBox ID="NameBox" runat="server" />
            </div>
        </asp:WizardStep>
        <asp:WizardStep ID="Step2" runat="server" Title="Confirm">
            <asp:Label ID="Summary" runat="server" />
        </asp:WizardStep>
    </asp:Wizard>

    <p><asp:Label ID="Info" runat="server" ForeColor="Green" /></p>
</asp:Content>
