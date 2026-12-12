using System;
using System.Collections.Generic;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace WebFormsSite
{
    public class Product
    {
        public string Name { get; set; }
        public decimal Price { get; set; }
        public bool Featured { get; set; }
    }

    public partial class DataPage : Page
    {
        public List<Product> Products => new List<Product>
        {
            new Product { Name = "Keyboard", Price = 49.90m, Featured = true },
            new Product { Name = "Mouse", Price = 25.50m, Featured = false },
            new Product { Name = "Monitor", Price = 199.00m, Featured = true },
            new Product { Name = "Webcam", Price = 79.90m, Featured = false },
        };

        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                // Data is kept in view state: on post-back the rows are
                // rebuilt without another DataBind.
                ProductRepeater.DataSource = Products;
                ProductRepeater.DataBind();

                ProductGrid.DataSource = Products;
                ProductGrid.DataBind();

                ProductList.DataSource = Products;
                ProductList.DataBind();
            }
        }

        protected void ProductRepeater_ItemCommand(object source, RepeaterCommandEventArgs e)
        {
            if (e.CommandName == "select")
                SelectionInfo.Text = "Repeater: you selected \"" + e.CommandArgument + "\".";
        }

        protected void ProductGrid_RowCommand(object source, GridViewCommandEventArgs e)
        {
            if (e.CommandName == "view" && e.Row != null)
                SelectionInfo.Text = "GridView: you clicked row " + (e.Row.RowIndex + 1) + ".";
        }

        protected void ProductList_ItemCommand(object source, DataListCommandEventArgs e)
        {
            if (e.CommandName == "select")
                SelectionInfo.Text = "DataList: you selected item " + (e.Item.ItemIndex + 1) + ".";
        }
    }
}
