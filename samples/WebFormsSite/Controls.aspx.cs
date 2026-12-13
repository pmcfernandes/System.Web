using System;
using System.Web.UI;
using WebFormsSite.Controls;
using WebFormsSite.UserControls;

namespace WebFormsSite
{
    public partial class ControlsPage : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
                Info.Text = "Click the + buttons or the card links.";
        }

        protected void CtrA_Hit(object sender, EventArgs e)
        {
            Info.Text = "Counter A was hit! Current count: " + ((Counter)sender).CurrentCount;
        }

        protected void Card1_Selected(object sender, EventArgs e)
        {
            Info.Text = "Card1 was selected at " + DateTime.Now.ToString("HH:mm:ss") + ".";
        }

        protected void Stars_RatingChanged(object sender, EventArgs e)
        {
            Info.Text = "You rated " + ((StarRating)sender).Rating + " stars!";
        }
    }
}
