using System;
using System.Web.Configuration;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class AboutPage : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
        }

        protected void AboutButton_Click(object sender, EventArgs e)
        {
            var master = (SiteMaster)Master;
            var siteName = WebConfigurationManager.AppSettings["SiteName"] ?? "(no SiteName)";
            var connection = WebConfigurationManager.ConnectionStrings["DefaultConnection"];

            Details.Text = "Master page: " + master.GetType().Name
                + " | SiteName: " + siteName
                + " | ConnectionString: " + (connection != null ? connection.Name : "(not set)")
                + " | Session available: " + Session.IsAvailable;
        }
    }
}
