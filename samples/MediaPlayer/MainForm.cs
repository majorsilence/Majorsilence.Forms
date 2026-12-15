using System;
using System.Drawing;
using Majorsilence.Forms;
using Majorsilence.Forms.Media;

namespace MediaPlayerSample
{
    internal sealed class MainForm : Form
    {
        private readonly Label status;

        public MainForm (string? file)
        {
            Text = "Media player";
            Size = new Size (640, 400);

            // The control brings the transport bar; the form only adds what picks the file.
            Player = new MediaPlayerControl { Dock = DockStyle.Fill, AutoPlay = true };
            var open = new Button { Text = "Open…", Dock = DockStyle.Top, Height = 32 };
            status = new Label { Dock = DockStyle.Bottom, Height = 24 };

            Controls.Add (Player);
            Controls.Add (open);
            Controls.Add (status);

            open.Click += (_, _) => Open ();
            Player.StateChanged += (_, _) => status.Text = $"{Player.State} {Player.ErrorMessage}";

            if (file is not null)
                Player.Load (file);
        }

        public MediaPlayerControl Player { get; }

        private async void Open ()
        {
            var dialog = new OpenFileDialog { Title = "Open a video or sound" };
            dialog.AddFilter ("All Files", "*.*");

            if (await dialog.ShowDialogAsync (this) == DialogResult.OK && dialog.FileNames.Length > 0)
                Player.Load (dialog.FileNames[0]);
        }
    }
}
