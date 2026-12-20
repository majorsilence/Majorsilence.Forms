using System.Drawing;
using System.Numerics;
using Majorsilence.Forms.Drawing.Drawing2D;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    // Save/restore, the transform and the clip, in BCL and Drawing.Common types, for Graphics (#686 stage 3).
    internal sealed partial class RenderCanvas
    {
        public void Restore () => canvas.Restore ();

        public int SaveCount => canvas.SaveCount;

        public void RotateDegrees (float degrees) => canvas.RotateDegrees (degrees);

        public void RotateDegrees (float degrees, float px, float py) => canvas.RotateDegrees (degrees, px, py);

        public void Concat (in Matrix3x2 matrix)
        {
            var m = matrix.ToSkia ();
            canvas.Concat (in m);
        }

        /// <summary>The whole canvas transform, device origin included.</summary>
        public Matrix3x2 TotalMatrix => canvas.TotalMatrix.ToMatrix3x2 ();

        public void SetMatrix (in Matrix3x2 matrix) => canvas.SetMatrix (matrix.ToSkia ());

        /// <summary>
        /// The transform applied since <paramref name="baseline"/>: GDI+'s world transform, which leaves out the device
        /// origin the canvas already carried. False when the baseline cannot be inverted.
        /// </summary>
        // Composed in Skia's own arithmetic, so the values a caller reads back are the ones it always got.
        public bool TryGetTransformSince (in Matrix3x2 baseline, out Matrix3x2 world)
        {
            if (!baseline.ToSkia ().TryInvert (out var inverse)) {
                world = Matrix3x2.Identity;
                return false;
            }

            world = inverse.PreConcat (canvas.TotalMatrix).ToMatrix3x2 ();
            return true;
        }

        /// <summary>Replaces the transform with <paramref name="world"/> on top of <paramref name="baseline"/>.</summary>
        public void SetTransformSince (in Matrix3x2 baseline, in Matrix3x2 world)
            => canvas.SetMatrix (baseline.ToSkia ().PreConcat (world.ToSkia ()));

        /// <summary>Maps <paramref name="points"/> through the transform, or back through its inverse.</summary>
        public void TransformPoints (PointF[] points, bool toDevice)
        {
            var matrix = canvas.TotalMatrix;
            if (!toDevice && !matrix.TryInvert (out matrix))
                return;

            for (var i = 0; i < points.Length; i++) {
                var mapped = SkiaCalls.MapPoint (matrix, new SKPoint (points[i].X, points[i].Y));
                points[i] = new PointF (mapped.X, mapped.Y);
            }
        }

        /// <summary>Whether the transform is only a scale and a translation, and so keeps a pixel grid.</summary>
        public bool IsScaleTranslate (out float scaleX, out float scaleY)
        {
            var m = canvas.TotalMatrix;
            scaleX = m.ScaleX;
            scaleY = m.ScaleY;
            return m.SkewX == 0 && m.SkewY == 0 && m.ScaleX != 0 && m.ScaleY != 0;
        }

        /// <summary>The clip in local coordinates, outset by a pixel for antialiasing as Skia reports it.</summary>
        public RectangleF LocalClipBounds => canvas.LocalClipBounds.ToRectangleF ();

        /// <summary>The clip in device pixels: exact, but blind to the transform.</summary>
        public Rectangle DeviceClipBounds => canvas.DeviceClipBounds.ToRectangle ();

        /// <summary>
        /// The exact device clip mapped back through the current matrix and rounded: in logical units under a logical
        /// matrix, device pixels under a device one. The device clip itself when the matrix has no inverse.
        /// </summary>
        /// <remarks><c>LocalClipBounds</c> is outset by a pixel for antialiasing, which made a rectangle one unit too big.</remarks>
        public Rectangle DeviceClipInLocalUnits ()
        {
            var device = canvas.DeviceClipBounds;

            if (!canvas.TotalMatrix.TryInvert (out var inverse))
                return new Rectangle (device.Left, device.Top, device.Width, device.Height);

            var local = inverse.MapRect (new SKRect (device.Left, device.Top, device.Right, device.Bottom));
            return Rectangle.Round (new RectangleF (local.Left, local.Top, local.Width, local.Height));
        }

        public bool HasIdentityTransform => canvas.TotalMatrix.IsIdentity;

        /// <summary>Clips to <paramref name="path"/> itself, curves and its own fill mode included (GFX-24).</summary>
        public void ClipPath (GraphicsPath path, bool antialias)
        {
            // Not disposed: ToSKPath hands back the GraphicsPath's own SKPath rather than a copy.
            var skPath = path.ToSKPath ();
            skPath.FillType = path.FillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd;
            canvas.ClipPath (skPath, SKClipOperation.Intersect, antialias);
        }

        /// <summary>Applies <paramref name="region"/> to the clip under <paramref name="op"/>.</summary>
        /// <remarks>
        /// GFX-44: by the region's float shape, not its integer scanlines, so a fractional region masks exactly the pixels
        /// its edges cover; and without antialiasing, as a GDI+ region clip has hard edges. <c>ClipPath</c> also goes
        /// through the current transform as GDI+'s world-coordinate region does, where <c>ClipRegion</c> took device
        /// pixels. Empty and infinite are spelled out: Skia does not treat an empty path as "clip everything".
        /// </remarks>
        public void ClipRegion (Region region, RenderClipOp op)
        {
            if (region.IsInfinite ()) {
                if (op == RenderClipOp.Difference)
                    canvas.ClipRect (SKRect.Empty);
                return;
            }

            if (region.IsEmpty ()) {
                if (op == RenderClipOp.Intersect)
                    canvas.ClipRect (SKRect.Empty);
                return;
            }

            canvas.ClipPath (region.GetSKPath (), op.ToSkia (), antialias: false);
        }

        public void Flush () => canvas.Flush ();
    }
}
