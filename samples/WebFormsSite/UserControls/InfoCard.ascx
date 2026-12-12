<%@ Control Language="C#" AutoEventWireup="true" Codebehind="InfoCard.ascx.cs"
    Inherits="WebFormsSite.UserControls.InfoCard" %>
<div class="infocard" style="border:1px solid #ccc;padding:10px;margin:8px 0;">
    <h4 style="margin:0 0 6px 0;"><asp:Label ID="HeadingLabel" runat="server" /></h4>
    <p style="margin:0 0 6px 0;"><asp:Label ID="BodyLabel" runat="server" /></p>
    <asp:LinkButton ID="SelectLink" runat="server" Text="select" OnClick="SelectLink_Click" />
    <asp:Label ID="StateLabel" runat="server" ForeColor="Green" />
</div>
