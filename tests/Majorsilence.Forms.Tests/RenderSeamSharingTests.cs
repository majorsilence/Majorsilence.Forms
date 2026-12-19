using System.Drawing;
using Majorsilence.Forms.Renderers;
using SkiaSharp;
using Xunit;
using MSGraphics = Majorsilence.Forms.Drawing.Graphics;

namespace Majorsilence.Forms.Tests
{
    // #686 spike: RenderCanvas is a class, so each one is an allocation. A paint makes one, over its canvas, and every
    // Graphics built during that paint draws through it -- the one PaintEventArgs.Graphics gives, the one rebuilt for
    // a DeviceSpace or LogicalSpace scope, and the ones a DataGridView builds for each row and cell event.
    public class RenderSeamSharingTests
    {
        [Fact]
        public void Every_Graphics_of_one_paint_shares_its_render_canvas ()
        {
            using var bitmap = new SKBitmap (40, 40);
            using var canvas = new SKCanvas (bitmap);
            var e = new PaintEventArgs (Majorsilence.Forms.Drawing.Rendering.RenderSurfaceInfo.FromSkia (bitmap.Info), new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas), 1.0);

            var first = e.Graphics;
            MSGraphics rebuilt;
            using (e.DeviceSpace ())
                rebuilt = e.Graphics;

            Assert.NotSame (first, rebuilt);   // the scope does rebuild the Graphics...
            Assert.NotNull (first.Render);
            Assert.Same (first.Render, rebuilt.Render);   // ...but not the seam under it
            Assert.Same (e.Render, first.Render);
        }

        [Fact]
        public void A_PaintEventArgs_built_from_a_Graphics_shares_that_Graphics_render_canvas ()
        {
            using var bitmap = new Majorsilence.Forms.Drawing.Bitmap (20, 20);
            using var g = MSGraphics.FromImage (bitmap);

            var e = new PaintEventArgs (g, new Rectangle (0, 0, 20, 20));

            Assert.Same (g.Render, e.Render);
        }

        [Fact]
        public void DataGridView_row_events_draw_through_the_paint_render_canvas ()
        {
            using var grid = new DataGridView { Width = 200, Height = 120, AllowUserToAddRows = false };
            grid.Columns.Add ("a", "A");
            grid.Rows.Add ("x");
            grid.Rows.Add ("y");

            var seen = new System.Collections.Generic.List<Majorsilence.Forms.Drawing.Rendering.RenderCanvas?> ();
            grid.RowPrePaint += (_, args) => seen.Add (args.Graphics!.Render);
            grid.RowPostPaint += (_, args) => seen.Add (args.Graphics!.Render);

            using var bitmap = new SKBitmap (200, 120);
            using var canvas = new SKCanvas (bitmap);
            var e = new PaintEventArgs (Majorsilence.Forms.Drawing.Rendering.RenderSurfaceInfo.FromSkia (bitmap.Info), new Majorsilence.Forms.Drawing.Rendering.RenderCanvas (canvas), 1.0);
            RenderManager.Render (grid, e);

            Assert.Equal (4, seen.Count);   // pre and post for each of the two rows
            Assert.All (seen, r => Assert.Same (e.Render, r));
        }
    }
}
