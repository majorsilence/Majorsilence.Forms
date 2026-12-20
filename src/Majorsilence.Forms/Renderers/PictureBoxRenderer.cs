using System.Drawing;

namespace Majorsilence.Forms.Renderers
{
    /// <summary>
    /// Represents a class that can render a PictureBox.
    /// </summary>
    public class PictureBoxRenderer : Renderer<PictureBox>
    {
        /// <inheritdoc/>
        protected override void Render (PictureBox control, PaintEventArgs e)
        {
            if (control.DisplayImage != null) {
                var client = control.PaddedClientRectangle;

                // The image's pixels are logical units, as AutoSize sizes the box from them; the client
                // rectangle here is in device pixels. Drawn at its pixel size, an image filled half an
                // AutoSize box on a Retina display (#735).
                var natural = control.LogicalToDeviceUnits (new Size (control.DisplayImage.Width, control.DisplayImage.Height));

                switch (control.SizeMode) {
                    // AutoSize draws the image at its natural size, exactly as Normal does -- the
                    // difference between them is that AutoSize also resizes the control to match (see
                    // PictureBox.UpdateSize), not how the image is painted. Commented out, this arm fell
                    // through a switch with no default and the image was never drawn at all: a docking
                    // library's drop guides are AutoSize picture boxes, so all that appeared where the
                    // guides should be was the bare background of the window carrying them.
                    case PictureBoxSizeMode.AutoSize:
                    case PictureBoxSizeMode.Normal:
                        // Anchored at the padded client origin, inside border and padding (upstream
                        // PictureBox.ImageRectangleFromSizeMode starts from the deflated client
                        // rectangle for every mode). Drawn at 0,0 the image overlapped both (SMP-25).
                        e.Render.DrawBitmap (control.DisplayImage, new Rectangle (client.X, client.Y, natural.Width, natural.Height), !control.Enabled);
                        break;
                    case PictureBoxSizeMode.StretchImage:
                        e.Render.DrawBitmap (control.DisplayImage, client, !control.Enabled);
                        break;
                    // CenterImage and Zoom centre within the PADDED client rectangle, so its origin is
                    // part of the position; measuring from 0 instead pushed a padded image up and to the
                    // left by the padding.
                    case PictureBoxSizeMode.CenterImage:
                        e.Render.DrawBitmap (control.DisplayImage, new Rectangle (client.X + (client.Width / 2) - (natural.Width / 2), client.Y + (client.Height / 2) - (natural.Height / 2), natural.Width, natural.Height), !control.Enabled);
                        break;
                    case PictureBoxSizeMode.Zoom:
                        Size image_size;

                        if (((float)control.DisplayImage.Width / control.DisplayImage.Height) >= ((float)client.Width / client.Height))
                            image_size = new Size (client.Width, (control.DisplayImage.Height * client.Width) / control.DisplayImage.Width);
                        else
                            image_size = new Size ((control.DisplayImage.Width * client.Height) / control.DisplayImage.Height, client.Height);

                        e.Render.DrawBitmap (control.DisplayImage, new Rectangle (client.X + (client.Width / 2) - (image_size.Width / 2), client.Y + (client.Height / 2) - (image_size.Height / 2), image_size.Width, image_size.Height), !control.Enabled);
                        break;
                }
            } else if (control.IsErrored) {
                var client = control.PaddedClientRectangle;

                e.Render.DrawLine (client.Left, client.Top, client.Right, client.Bottom, Theme.WarningHighlightColor, control.LogicalToDeviceUnits (2));
                e.Render.DrawLine (client.Left, client.Bottom, client.Right, client.Top, Theme.WarningHighlightColor, control.LogicalToDeviceUnits (2));
            }
        }
    }
}
