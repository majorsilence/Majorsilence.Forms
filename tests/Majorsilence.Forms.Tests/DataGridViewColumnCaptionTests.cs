using System.Data;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // #823: a column generated for a DataColumn is headed by its ColumnName, whatever its Caption, as in WinForms.
    // Upstream's DataGridViewDataConnection.GetCollectionOfBoundDataGridViewColumns takes the property descriptor's
    // DisplayName, and System.Data's DataColumnPropertyDescriptor never passes the Caption on to it.
    public class DataGridViewColumnCaptionTests
    {
        [Fact]
        public void A_DataColumns_Caption_does_not_head_the_column ()
        {
            var table = new DataTable ("TapeData");
            table.Columns.Add (new DataColumn ("AppleSauce", typeof (string)) { Caption = "Zebra" });

            using var grid = new DataGridView { DataSource = table };

            Assert.Equal ("AppleSauce", grid.Columns[0].HeaderText);
        }
    }
}
