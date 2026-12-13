<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Theme.aspx.cs"
    Inherits="WebFormsSite.ThemePage" MasterPageFile="~/Site.master" Title="Theme" Theme="Blue" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Themes and skins</h2>
    <p>
        This page sets <code>Theme="Blue"</code>. The skins in
        <code>App_Theme/Blue/Blue.skin</code> override the markup colors below
        (the label and button were declared <span style="color:#c0392b;">red</span>
        in the markup but render navy/pale blue).
    </p>

    <p><asp:Label ID="ThemedLabel" runat="server" Text="This label is themed navy." ForeColor="Red" /></p>

    <div class="field">
        <asp:Button ID="ThemedButton" runat="server" Text="Themed button" ForeColor="Red"
            OnClick="ThemedButton_Click" />
    </div>

    <p><asp:Label ID="Info" runat="server" /></p>
</asp:Content>
