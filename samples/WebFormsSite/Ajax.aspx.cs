using System;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace WebFormsSite
{
    public partial class AjaxPage : Page
    {
        private int Count
        {
            get => ViewState["Count"] as int? ?? 0;
            set => ViewState["Count"] = value;
        }

        protected void Inc_Click(object sender, EventArgs e)
        {
            Count++;
            Counter.Text = "Count: " + Count;
        }

        protected void Wizard_Finish(object source, WizardNavigationEventArgs e)
        {
            Info.Text = "Wizard finished for \"" + NameBox.Text + "\".";
        }

        protected override void OnPreRender(EventArgs e)
        {
            base.OnPreRender(e);
            Summary.Text = "Hello, " + (string.IsNullOrWhiteSpace(NameBox.Text) ? "stranger" : NameBox.Text) + "!";
        }
    }
}
