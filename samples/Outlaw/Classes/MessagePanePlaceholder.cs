using Majorsilence.Forms;

namespace Outlaw
{
    internal sealed class MessagePanePlaceholder : Panel
    {
        private readonly Bitmap image = ImageLoader.Get ("email.png");
        private Font? font;

        protected override void OnPaint (PaintEventArgs e)
        {
            base.OnPaint (e);

            var image_bounds = ClientRectangle.CenterSquare (50);
            image_bounds.Y -= 40;

            e.Graphics.DrawImage (image, image_bounds);

            font ??= new Font (Font.FontFamily, 18, FontStyle.Regular, GraphicsUnit.Pixel);
            TextRenderer.DrawText (e.Graphics, "Select an item to read", font, ClientRectangle, CustomTheme.GrayFont,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}
