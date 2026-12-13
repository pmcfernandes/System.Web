using System;
using System.Web.Security;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class LoginPage : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            if (FormsAuthentication.IsAuthenticated)
                Info.Text = "You are already signed in.";
        }
    }
}
