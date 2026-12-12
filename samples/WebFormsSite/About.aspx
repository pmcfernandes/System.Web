<%@ Page Language="C#" AutoEventWireup="true" Codebehind="About.aspx.cs"
    Inherits="WebFormsSite.AboutPage" MasterPageFile="~/Site.master" Title="About" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>About this framework</h2>
    <p>
        This application runs on a C# framework for .NET that recreates the
        <strong>ASP.NET Web Forms 4.0</strong> programming model:
    </p>
    <ul>
        <li><code>.aspx</code> pages with <code>.aspx.cs</code> codebehind compiled at runtime (Roslyn);</li>
        <li><code>Page</code> lifecycle (Init → Load → PostBack → PreRender → Render);</li>
        <li>Server controls with <code>runat="server"</code>, view state and post-backs;</li>
        <li>Master pages, validation controls and data binding.</li>
    </ul>

    <p>
        <asp:Button ID="AboutButton" runat="server" Text="Show details" OnClick="AboutButton_Click" />
    </p>

    <p><asp:Label ID="Details" runat="server" /></p>
</asp:Content>
