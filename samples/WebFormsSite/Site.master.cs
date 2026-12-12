using System;
using System.Web.Configuration;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class SiteMaster : MasterPage
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            SiteTitle.Text = WebConfigurationManager.AppSettings["SiteName"] ?? "WebForms Sample";

            var count = Application["RequestCount"] as int? ?? 0;
            count++;
            Application["RequestCount"] = count;
            RequestCount.Text = "Requests: " + count;
        }
    }
}
