using System;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class ValidPage : Page
    {
        protected void SubmitButton_Click(object sender, EventArgs e)
        {
            // Page.Validate() runs automatically before the event.
            if (Page.IsValid)
            {
                Result.Text = "Valid registration for " + EmailBox.Text + " (age " + AgeBox.Text + ").";
            }
            else
            {
                Result.Text = "";
            }
        }
    }
}
