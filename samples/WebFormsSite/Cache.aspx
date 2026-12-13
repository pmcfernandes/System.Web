<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Cache.aspx.cs"
    Inherits="WebFormsSite.CachePage" MasterPageFile="~/Site.master" Title="Cache" %>
<%@ OutputCache Duration="30" VaryByParam="none" Dependency="web.config" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>Output cache and Substitution</h2>
    <p>
        The page output is cached for 30 seconds (invalidated if
        <code>web.config</code> changes). The timestamp below is frozen while
        the cache is fresh — reload to see it.
    </p>
    <p>Page rendered at: <asp:Label ID="RenderedAt" runat="server" ForeColor="Blue" /></p>

    <p>
        Substitution (always fresh, even in cached pages):
        <asp:Substitution ID="Fresh" runat="server" MethodName="GetFreshTime" />
    </p>
</asp:Content>
