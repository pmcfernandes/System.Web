using System;
using System.Collections.Generic;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace WebFormsSite
{
    public class EditProduct
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public decimal Price { get; set; }
    }

    public partial class EditPage : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                // Rows are kept in view state: editing works without rebinding.
                Grid1.DataSource = new List<EditProduct>
                {
                    new EditProduct { Id = 1, Name = "Keyboard", Price = 49.90m },
                    new EditProduct { Id = 2, Name = "Mouse", Price = 25.50m },
                    new EditProduct { Id = 3, Name = "Monitor", Price = 199.00m },
                };
                Grid1.DataBind();
                FV1.DataBind();
            }
        }

        protected void Grid1_Updated(object source, GridViewUpdatedEventArgs e)
        {
            Info.Text = "Updated row " + (e.RowIndex + 1) + " (key " + e.RowIndex + ").";
        }

        protected void Grid1_Deleted(object source, GridViewDeletedEventArgs e)
        {
            Info.Text = "Deleted row " + (e.RowIndex + 1) + ".";
        }

        protected void FV1_Inserted(object source, EventArgs e)
        {
            Info.Text = "Product inserted through the FormView.";
        }
    }
}
