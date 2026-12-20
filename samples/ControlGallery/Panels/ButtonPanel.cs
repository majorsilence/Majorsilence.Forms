using Majorsilence.Forms;
using Majorsilence.Forms.Renderers;

namespace ControlGallery.Panels
{
    public class ButtonPanel : Panel
    {
        public ButtonPanel ()
        {
            var b = Controls.Add (new Button {
                Text = "OK",
                Left = 100,
                Top = 100,
                Width = 100,
                Height = 30
            });

            b.Click += (o, e) => b.Text = "Clicked";

            var b2 = new Button {
                Text = "OK",
                Left = 225,
                Top = 100
            };

            b2.Style.BackgroundColor = System.Drawing.Color.White;
            b2.Style.ForegroundColor = Theme.AccentColor2;
            b2.Style.Border.Width = 3;
            b2.Style.Border.Color = System.Drawing.Color.Red;

            Controls.Add (b2);

            var b3 = new Button {
                Text = "OK",
                Left = 350,
                Top = 100
            };

            b3.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b3.Style.Border.Color = System.Drawing.Color.FromArgb (204, 206, 208);
            b3.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b3.Style.Border.Radius = 3;
            b3.Style.Border.Width = 1;

            b3.StyleHover.BackgroundColor = System.Drawing.Color.FromArgb (230, 235, 241);
            b3.StyleHover.Border.Color = System.Drawing.Color.FromArgb (165, 168, 172);
            b3.StyleHover.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b3.StyleHover.Border.Radius = 3;

            Controls.Add (b3);

            var b4 = new Button {
                Text = "OK",
                Left = 475,
                Top = 100
            };

            b4.Style.BackgroundColor = System.Drawing.Color.FromArgb (40, 167, 69);
            b4.Style.Border.Color = System.Drawing.Color.FromArgb (46, 172, 77);
            b4.Style.ForegroundColor = System.Drawing.Color.FromArgb (255, 255, 255);
            b4.Style.Border.Radius = 3;
            b4.Style.Border.Width = 1;

            b4.StyleHover.BackgroundColor = System.Drawing.Color.FromArgb (38, 159, 66);
            b4.StyleHover.Border.Color = System.Drawing.Color.FromArgb (36, 115, 58);
            b4.StyleHover.ForegroundColor = System.Drawing.Color.FromArgb (255, 255, 255);
            b4.StyleHover.Border.Radius = 3;

            Controls.Add (b4);

            var b5 = new Button {
                Text = "OK",
                Left = 100,
                Top = 200
            };

            b5.Style.Border.Width = 1;
            b5.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b5.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b5.TextAlign = ContentAlignment.MiddleLeft;
            b5.Padding = new Padding (15, 0, 0, 0);

            Controls.Add (b5);

            var b6 = new Button {
                Text = "OK",
                Left = 225,
                Top = 200
            };

            b6.Style.Border.Width = 2;
            b6.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b6.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b6.TextAlign = ContentAlignment.TopLeft;

            Controls.Add (b6);

            var b7 = new Button {
                Text = "OK",
                Left = 350,
                Top = 200
            };

            b7.Style.Border.Width = 3;
            b7.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b7.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b7.TextAlign = ContentAlignment.TopRight;

            Controls.Add (b7);

            var b8 = new Button {
                Text = "OK",
                Left = 475,
                Top = 200
            };

            b8.Style.Border.Width = 4;
            b8.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b8.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b8.TextAlign = ContentAlignment.BottomLeft;

            Controls.Add (b8);

            var b9 = new Button {
                Text = "OK",
                Left = 600,
                Top = 200
            };

            b9.Style.Border.Width = 5;
            b9.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b9.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b9.TextAlign = ContentAlignment.BottomRight;

            Controls.Add (b9);

            var b10 = new Button {
                Text = "OK",
                Left = 725,
                Top = 200
            };

            b10.Style.Border.Width = 6;
            b10.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b10.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);
            b10.TextAlign = ContentAlignment.BottomCenter;

            Controls.Add (b10);

            var b11 = new Button {
                Text = "OK",
                Left = 100,
                Top = 300
            };

            b11.Style.Border.Top.Width = 0;

            b11.Style.Border.Left.Width = 2;
            b11.Style.Border.Left.Color = System.Drawing.Color.Green;
            b11.Style.Border.Right.Width = 3;
            b11.Style.Border.Right.Color = System.Drawing.Color.Orange;
            b11.Style.Border.Bottom.Width = 3;
            b11.Style.Border.Bottom.Color = System.Drawing.Color.Black;

            b11.Style.BackgroundColor = System.Drawing.Color.FromArgb (243, 246, 248);
            b11.Style.ForegroundColor = System.Drawing.Color.FromArgb (36, 41, 46);

            Controls.Add (b11);

            Controls.Add (new Button { Text = "Disabled", Left = 225, Top = 300, Enabled = false });
            Controls.Add (new MyButton { Text = "MyButton", Left = 225, Top = 335 });
            Controls.Add (new MyCustomRenderedButton { Text = "MyCustomButton", Left = 225, Top = 370 });

            RenderManager.SetRenderer<MyCustomRenderedButton> (new MyCustomRenderer ());

            Controls.Add (new Button { Text = "Text that is too long to fit in the button", Left = 350, Top = 300, AutoEllipsis = true });
        }
    }

    public class MyButton : Button { }
    public class MyCustomRenderedButton : Button { }
    public class MyCustomRenderer : Renderer<MyCustomRenderedButton>
    {
        protected override void Render (MyCustomRenderedButton control, PaintEventArgs e)
        {
            // A renderer paints in device pixels, hence the scaled size and radius. Graphics follows SmoothingMode,
            // which defaults to aliased edges as in System.Drawing, so ask for the soft edge explicitly.
            var radius = e.LogicalToDeviceUnits (10);
            e.Graphics.SmoothingMode = Majorsilence.Forms.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var red = new Majorsilence.Forms.Drawing.SolidBrush (System.Drawing.Color.Red);
            e.Graphics.FillEllipse (red, control.ScaledWidth / 2 - radius, control.ScaledHeight / 2 - radius, radius * 2, radius * 2);
        }
    }
}
