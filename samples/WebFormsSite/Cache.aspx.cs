using System;
using System.Web.UI;

namespace WebFormsSite
{
    public partial class CachePage : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            RenderedAt.Text = DateTime.Now.ToString("HH:mm:ss");
        }

        /// <summary>Called on every request by the Substitution control.</summary>
        public static string GetFreshTime() => DateTime.Now.ToString("HH:mm:ss.fff");
    }
}
