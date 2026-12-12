using System;
using System.Web.UI;

namespace WebFormsSite.UserControls
{
    /// <summary>
    /// Display card with custom properties (Heading, Body) and a custom event
    /// (CardSelected) that the hosting page can subscribe to.
    /// </summary>
    public partial class InfoCard : UserControl
    {
        public string Heading { get; set; }
        public string Body { get; set; }

        /// <summary>Raised when the user clicks the select link.</summary>
        public event EventHandler CardSelected;

        protected void Page_Load(object sender, EventArgs e)
        {
            HeadingLabel.Text = Heading ?? "";
            BodyLabel.Text = Body ?? "";
        }

        protected void SelectLink_Click(object sender, EventArgs e)
        {
            StateLabel.Text = "selected!";
            CardSelected?.Invoke(this, EventArgs.Empty);
        }
    }
}
