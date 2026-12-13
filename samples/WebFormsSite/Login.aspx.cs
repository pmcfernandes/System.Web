using System;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace WebFormsSite
{
    public partial class LoginPage : Page
    {
        protected void LoginControl_Authenticate(object source, AuthenticateEventArgs e)
        {
            // Real applications check a membership store here.
            e.Authenticated = e.UserName == "demo" && e.Password == "demo";
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            if (System.Web.Security.FormsAuthentication.IsAuthenticated)
                Info.Text = "You are already signed in.";
        }
    }
}
