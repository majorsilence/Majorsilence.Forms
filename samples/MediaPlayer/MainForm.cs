using System;
using System.Drawing;
using Majorsilence.Forms;
using Majorsilence.Forms.Media;

namespace MediaPlayerSample
{
    internal sealed class MainForm : Form
    {
        private readonly Label status;
        private int left = 8;

        public MainForm (string? file)
        {
            Text = "Media player";
            Size = new Size (640, 400);

            View = new VideoView { Dock = DockStyle.Fill, AutoPlay = true };
            var bar = new Panel { Dock = DockStyle.Bottom, Height = 44 };
            status = new Label { Dock = DockStyle.Bottom, Height = 24 };

            Controls.Add (View);
            Controls.Add (bar);
            Controls.Add (status);

            AddButton (bar, "Open", Open);
            AddButton (bar, "Play", () => View.Play ());
            AddButton (bar, "Pause", () => View.Pause ());
            AddButton (bar, "Stop", () => View.Stop ());

            var volume = new TrackBar { Left = left, Top = 4, Width = 140, Height = 36, Maximum = 100, Value = 100 };
            volume.ValueChanged += (_, _) => SetVolume (volume.Value);
            bar.Controls.Add (volume);

            View.StateChanged += (_, _) => status.Text = $"{View.State} {View.ErrorMessage}";

            if (file is not null)
                View.Load (file);
        }

        public VideoView View { get; }

        private void AddButton (Panel bar, string text, Action action)
        {
            var button = new Button { Text = text, Left = left, Top = 6, Width = 72, Height = 32 };
            button.Click += (_, _) => action ();
            bar.Controls.Add (button);
            left += 80;
        }

        private void SetVolume (int percent)
        {
            if (View.Playback is { } playback)
                playback.Volume = percent / 100f;
        }

        private async void Open ()
        {
            var dialog = new OpenFileDialog { Title = "Open a video or sound" };
            dialog.AddFilter ("All Files", "*.*");

            if (await dialog.ShowDialogAsync (this) == DialogResult.OK && dialog.FileNames.Length > 0)
                View.Load (dialog.FileNames[0]);
        }
    }
}
