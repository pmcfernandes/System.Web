using System;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class ThemePage : Page
    {
        protected void ThemedButton_Click(object sender, EventArgs e)
        {
            Info.Text = "The themed button was clicked at " + DateTime.Now.ToString("HH:mm:ss") + ".";
        }
    }
}
