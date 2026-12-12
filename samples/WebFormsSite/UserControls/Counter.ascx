<%@ Control Language="C#" AutoEventWireup="true" Codebehind="Counter.ascx.cs"
    Inherits="WebFormsSite.UserControls.Counter" %>
<div class="counter">
    <asp:Label ID="TitleLabel" runat="server" />
    <asp:Button ID="Inc" runat="server" Text="+" OnClick="Inc_Click" />
    <asp:Button ID="Reset" runat="server" Text="reset" OnClick="Reset_Click" />
    <asp:Label ID="CountLabel" runat="server" ForeColor="Blue" />
</div>
