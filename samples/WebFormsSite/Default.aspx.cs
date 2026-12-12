using System;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class _Default : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                Greeting.Text = "";
                SubscribeState.Text = "Not subscribed yet.";
            }

            PostBackInfo.Text = IsPostBack
                ? "This is a POST-BACK (view state and events working)."
                : "This is the first page load.";
        }

        protected void GreetButton_Click(object sender, EventArgs e)
        {
            var name = string.IsNullOrWhiteSpace(NameBox.Text) ? "visitor" : NameBox.Text.Trim();
            Greeting.Text = "Hello, " + name + "! Welcome to WebForms.";
        }

        protected void ClearButton_Click(object sender, EventArgs e)
        {
            NameBox.Text = "";
            Greeting.Text = "";
        }

        protected void SubscribeBox_CheckedChanged(object sender, EventArgs e)
        {
            SubscribeState.Text = SubscribeBox.Checked
                ? "Subscription registered!"
                : "Subscription cancelled.";
        }
    }
}
