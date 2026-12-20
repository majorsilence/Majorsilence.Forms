using Majorsilence.Forms;
using SkiaSharp;

namespace ControlGallery.Panels
{
    public class TextBoxPanel : Panel
    {
        public TextBoxPanel ()
        {
            Controls.Add (new TextBox { Text = "Option 1", Left = 10, Top = 10, Width = 150, Placeholder = "Type Here" });
            Controls.Add (new TextBox { Left = 10, Top = 50, Width = 150, Placeholder = "Type Here" });
            Controls.Add (new TextBox { Left = 10, Top = 90, Width = 150, Text = "Read Only", ReadOnly = true });
            Controls.Add (new TextBox { Left = 10, Top = 130, Width = 300, Height = 56, Text = "Not\nMultiline" }).Style.Border.Radius = 3;

            var multi = Controls.Add (new TextBox { Left = 10, Top = 200, Width = 300, Height = 100, Text = "The quick brown fox\njumped over the lazy\ndogs.", Multiline = true });
            multi.Style.FontSize = 16;

            Controls.Add (new TextBox { Left = 10, Top = 315, Width = 150, Text = "Disabled", Enabled = false });
            Controls.Add (new TextBox { Left = 10, Top = 355, Width = 150, Placeholder = "Password", PasswordCharacter = (char)0x25CF });

            var padded = Controls.Add (new TextBox { Text = "With Padding", Left = 200, Top = 10, Width = 150, Padding = new Padding (5) });
            padded.Style.ForegroundColor = System.Drawing.Color.Red;

            Controls.Add (new Adorner { Left = 304, Top = 196, Width = 10, Height = 10 });
        }

        public class Adorner : Control
        {
            public Adorner ()
            {
                SetControlBehavior (ControlBehaviors.Transparent);
                SetControlBehavior (ControlBehaviors.Selectable, false);
            }

            protected override void OnPaint (PaintEventArgs e)
            {
                using var red = new SolidBrush (System.Drawing.Color.Red);
                e.Graphics.SmoothingMode = Majorsilence.Forms.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.FillEllipse (red, 0, 0, Width, Height);
            }
        }
    }
}
