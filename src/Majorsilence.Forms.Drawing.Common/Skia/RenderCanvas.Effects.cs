using System.Drawing;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    // The CSS effects Theming.WinForms draws into bitmaps for real System.Windows.Forms controls (#686 stage 5): its
    // EffectRenderer's Skia calls, moved here unchanged. Blurs follow CSS, a blur radius of B being a Gaussian with a
    // standard deviation of B / 2; every edge is antialiased, as it was.
    internal sealed partial class RenderCanvas
    {
        /// <summary>Clips to (or, with <see cref="RenderClipOp.Difference"/>, out of) a rounded box, antialiased.</summary>
        public void ClipRoundRectangle (float left, float top, float right, float bottom, RenderCornerRadii radii, RenderClipOp op)
        {
            using var box = Box (new SKRect (left, top, right, bottom), radii);
            canvas.ClipRoundRect (box, op.ToSkia (), true);
        }

        /// <summary>Fills a rounded box, blurred by the CSS blur radius <paramref name="blur"/> (0 for a hard edge).</summary>
        public void FillRoundRectangleBlurred (Color color, float left, float top, float right, float bottom, RenderCornerRadii radii, int blur)
        {
            using var box = Box (new SKRect (left, top, right, bottom), radii);
            using var filter = Blur (blur);
            using var paint = new SKPaint { Color = SystemColorPalette.ToSKColor (color), IsAntialias = true, MaskFilter = filter };
            canvas.DrawRoundRect (box, paint);
        }

        /// <summary>
        /// Fills the frame between the outer edges and a rounded hole, blurred by the CSS blur radius <paramref name="blur"/>:
        /// the caster of an inset shadow.
        /// </summary>
        public void FillFrameBlurred (Color color, RectangleF outer, float holeLeft, float holeTop, float holeRight, float holeBottom,
            RenderCornerRadii holeRadii, int blur)
        {
            using var path = new SKPath { FillType = SKPathFillType.EvenOdd };
            path.AddRect (new SKRect (outer.Left, outer.Top, outer.Right, outer.Bottom));
            using (var hole = Box (new SKRect (holeLeft, holeTop, holeRight, holeBottom), holeRadii))
                path.AddRoundRect (hole);

            using var filter = Blur (blur);
            using var paint = new SKPaint { Color = SystemColorPalette.ToSKColor (color), IsAntialias = true, MaskFilter = filter };
            canvas.DrawPath (path, paint);
        }

        private static SKRoundRect Box (SKRect rect, RenderCornerRadii radii)
        {
            var box = new SKRoundRect ();
            box.SetRectRadii (rect, new[] {
                new SKPoint (radii.TopLeft, radii.TopLeft), new SKPoint (radii.TopRight, radii.TopRight),
                new SKPoint (radii.BottomRight, radii.BottomRight), new SKPoint (radii.BottomLeft, radii.BottomLeft) });
            return box;
        }

        private static SKMaskFilter? Blur (int blur) => blur > 0 ? SKMaskFilter.CreateBlur (SKBlurStyle.Normal, blur / 2f) : null;
    }
}
