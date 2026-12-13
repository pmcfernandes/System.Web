using System;
using System.Collections.Generic;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace WebFormsSite.Controls
{
    /// <summary>
    /// Example custom composite control: a clickable star rating built from
    /// LinkButtons in <c>CreateChildControls</c>. Used by Controls.aspx with
    /// &lt;%@ Register TagPrefix="demo" Namespace="WebFormsSite.Controls" %&gt;.
    /// </summary>
    public class StarRating : CompositeControl
    {
        public int MaxStars
        {
            get => ViewState["MaxStars"] is int i ? i : 5;
            set => ViewState["MaxStars"] = value;
        }

        public int Rating
        {
            get => ViewState["Rating"] is int i ? i : 0;
            set => ViewState["Rating"] = value;
        }

        /// <summary>Raised when the user picks a rating.</summary>
        public event EventHandler RatingChanged;

        protected override void CreateChildControls()
        {
            Controls.Clear();
            for (var i = 1; i <= MaxStars; i++)
            {
                var star = new LinkButton
                {
                    ID = "Star" + i,
                    Text = i <= Rating ? "★" : "☆",
                    CommandArgument = i.ToString(),
                    CausesValidation = false,
                };
                star.Command += Star_Command;
                Controls.Add(star);
            }
        }

        private void Star_Command(object sender, CommandEventArgs e)
        {
            Rating = int.Parse(Convert.ToString(e.CommandArgument));

            EnsureChildControls();
            var index = 1;
            foreach (var child in Controls)
                if (child is LinkButton star) star.Text = index++ <= Rating ? "★" : "☆";

            RatingChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void Render(HtmlTextWriter writer)
        {
            EnsureChildControls();
            writer.AddAttribute("class", "star-rating");
            writer.AddAttribute("title", "rating: " + Rating);
            writer.RenderBeginTag("span");
            RenderChildren(writer);
            writer.RenderEndTag();
        }
    }
}
