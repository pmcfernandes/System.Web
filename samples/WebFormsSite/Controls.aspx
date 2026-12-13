<%@ Page Language="C#" AutoEventWireup="true" Codebehind="Controls.aspx.cs"
    Inherits="WebFormsSite.ControlsPage" MasterPageFile="~/Site.master" Title="User Controls" %>

<%@ Register TagPrefix="uc" TagName="Counter" Src="~/UserControls/Counter.ascx" %>
<%@ Register TagPrefix="uc" TagName="InfoCard" Src="~/UserControls/InfoCard.ascx" %>
<%@ Register TagPrefix="demo" Namespace="WebFormsSite.Controls" %>

<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">
    <h2>User Controls (.ascx)</h2>
    <p>
        These controls live in <code>UserControls/</code> and are compiled with
        the page. Each instance keeps its own state (naming containers) and can
        raise custom events.
    </p>

    <h3>Two independent counters</h3>
    <uc:Counter ID="CtrA" runat="server" Title="Counter A" Step="2" OnCounterHit="CtrA_Hit" />
    <uc:Counter ID="CtrB" runat="server" Title="Counter B" Step="3" />

    <p><asp:Label ID="Info" runat="server" ForeColor="Blue" /></p>

    <h3>Custom events</h3>
    <uc:InfoCard ID="Card1" runat="server" Heading="Reusable UI"
        Body="User controls compile at runtime together with their codebehind."
        OnCardSelected="Card1_Selected" />
    <uc:InfoCard ID="Card2" runat="server" Heading="Isolated state"
        Body="Every instance has its own view state and event handlers." />

    <h3>Custom composite control (StarRating)</h3>
    <p>
        <code>StarRating</code> derives from <code>CompositeControl</code> and
        is registered by namespace. Click the stars:
        <demo:StarRating ID="Stars" runat="server" MaxStars="5" OnRatingChanged="Stars_RatingChanged" />
    </p>
</asp:Content>
