using System;
using System.IO;

namespace Majorsilence.Forms.Media
{
    // What lets AudioPlayer play on a desktop: each track is a playback of its own.
    internal sealed class MediaAudioTracks (IMediaEngine engine) : IAudioTrackFactory
    {
        public bool IsAvailable => engine.IsAvailable;

        public IAudioTrack? PlayTrack (string path, bool loop, float volume, AudioUsage usage) =>
            engine.IsAvailable ? new Track (engine, Path.GetFullPath (path), loop, volume) : null;

        // Playbacks belong to the UI thread and AudioPlayer may be called from any, so everything is posted.
        private sealed class Track : IAudioTrack
        {
            private IMediaPlayback? playback;
            private bool stopped;

            public Track (IMediaEngine engine, string path, bool loop, float volume)
            {
                Application.RunOnUIThread (() => {
                    if (stopped)
                        return;

                    playback = engine.Open (new Uri (path));

                    // AudioPlayer's volume multiplies the signal, as it does on Android and iOS.
                    playback.Volume = MathF.Cbrt (volume);
                    playback.StateChanged += (_, _) => {
                        if (stopped || playback is null)
                            return;

                        if (playback.State == MediaState.Ended) {
                            if (loop)
                                playback.Play ();
                            else
                                Completed?.Invoke (this, EventArgs.Empty);
                        } else if (playback.State == MediaState.Error) {
                            Release ();
                        }
                    };

                    playback.Play ();
                });
            }

            public event EventHandler? Completed;

            public void Dispose () => Application.RunOnUIThread (() => {
                stopped = true;
                Release ();
            });

            private void Release ()
            {
                playback?.Dispose ();
                playback = null;
            }
        }
    }
}
