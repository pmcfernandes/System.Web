using System;
using System.Web.UI;

namespace WebFormsSite.UserControls
{
    /// <summary>
    /// Reusable counter with custom properties (Title, Step), its own view
    /// state and a custom event (CounterHit).
    /// </summary>
    public partial class Counter : UserControl
    {
        public string Title { get; set; } = "Counter";
        public int Step { get; set; } = 1;

        /// <summary>Raised every time the counter is incremented.</summary>
        public event EventHandler CounterHit;

        public int CurrentCount
        {
            get => ViewState["Count"] as int? ?? 0;
            set => ViewState["Count"] = value;
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            TitleLabel.Text = Title ?? "Counter";
            RenderCount();
        }

        protected void Inc_Click(object sender, EventArgs e)
        {
            CurrentCount += Step;
            RenderCount();
            CounterHit?.Invoke(this, EventArgs.Empty);
        }

        protected void Reset_Click(object sender, EventArgs e)
        {
            CurrentCount = 0;
            RenderCount();
        }

        private void RenderCount() => CountLabel.Text = (Title ?? "Counter") + ": " + CurrentCount;
    }
}
