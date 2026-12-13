using System;
using System.Web;
using System.Web.Security;

namespace WebFormsSite
{
    public partial class Global : HttpApplication
    {
        protected void Application_Start(object sender, EventArgs e)
        {
            // Seed the demo user used by the Login page.
            if (!Membership.UserExists("demo"))
                Membership.CreateUser("demo", "demo", "demo@example.com");
        }
    }
}
