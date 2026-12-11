using System;
using System.IO;
using System.Runtime.CompilerServices;
using LibVLCSharp.Shared;

namespace Majorsilence.Forms.Media
{
    /// <summary>Plays media with LibVLC.</summary>
    /// <remarks>
    /// The application supplies LibVLC: reference the <c>LibVLCSharp</c> package, and either a
    /// <c>VideoLAN.LibVLC.*</c> package for the native libraries or an installed copy. When either is missing,
    /// <see cref="IsAvailable"/> is false and <see cref="UnavailableReason"/> says why; nothing throws.
    /// </remarks>
    public sealed class LibVlcEngine : IMediaEngine
    {
        private readonly string? directory;
        private readonly string[] options;
        private readonly object gate = new ();
        // object, not LibVLC: a method that reads a field of a missing assembly's type fails before its own try starts.
        private object? libvlc;
        private string? unavailable;
        private bool disposed;

        /// <summary>Initializes an engine that looks for LibVLC where LibVLCSharp does by default.</summary>
        public LibVlcEngine () : this (null) { }

        /// <summary>Initializes an engine.</summary>
        /// <param name="libVlcDirectory">The folder holding the native libvlc, such as an installed VLC; null for the default search.</param>
        /// <param name="options">Command line options passed to LibVLC.</param>
        public LibVlcEngine (string? libVlcDirectory, params string[] options)
        {
            directory = string.IsNullOrEmpty (libVlcDirectory) ? null : libVlcDirectory;
            this.options = options ?? [];
        }

        /// <summary>Gets or sets the widest frame to decode to; larger video is scaled down by LibVLC.</summary>
        public int MaximumFrameWidth { get; set; } = 1920;

        /// <summary>Gets or sets the tallest frame to decode to.</summary>
        public int MaximumFrameHeight { get; set; } = 1080;

        /// <inheritdoc/>
        public bool IsAvailable => TryStart ();

        /// <inheritdoc/>
        public string? UnavailableReason => TryStart () ? null : unavailable;

        /// <inheritdoc/>
        public IMediaPlayback Open (Uri source)
        {
            ArgumentNullException.ThrowIfNull (source);

            if (!TryStart ())
                return new FailedPlayback (unavailable);

            try {
                return CreatePlayback (source);
            } catch (Exception ex) {
                return new FailedPlayback (ex.Message);
            }
        }

        /// <summary>Releases LibVLC. Dispose the playbacks opened by this engine first.</summary>
        public void Dispose ()
        {
            lock (gate) {
                if (disposed)
                    return;

                disposed = true;

                if (libvlc is not null)
                    Release ();
            }
        }

        private bool TryStart ()
        {
            lock (gate) {
                if (disposed) {
                    unavailable = "The engine has been disposed.";
                    return false;
                }

                if (libvlc is not null)
                    return true;

                if (unavailable is not null)
                    return false;

                try {
                    Start ();
                    return true;
                } catch (FileNotFoundException ex) when (ex.FileName?.StartsWith ("LibVLCSharp", StringComparison.Ordinal) == true) {
                    unavailable = "The LibVLCSharp assembly is missing. Add the LibVLCSharp package to your application.";
                } catch (Exception ex) {
                    unavailable = $"LibVLC could not be loaded: {ex.Message}";
                }

                return false;
            }
        }

        // NoInlining throughout: a method that names a LibVLCSharp type fails when it is compiled if the assembly is
        // absent, so each one has to be a call that a catch surrounds.
        [MethodImpl (MethodImplOptions.NoInlining)]
        private void Start ()
        {
            if (directory is null)
                Core.Initialize ();
            else
                Core.Initialize (directory);

            libvlc = new LibVLC (options);
        }

        [MethodImpl (MethodImplOptions.NoInlining)]
        // The interface on purpose: returning LibVlcPlayback would make Open load a type that needs LibVLCSharp.
        [System.Diagnostics.CodeAnalysis.SuppressMessage ("Performance", "CA1859", Justification = "Keeps LibVLCSharp types out of the caller.")]
        private IMediaPlayback CreatePlayback (Uri source) => new LibVlcPlayback ((LibVLC) libvlc!, source, MaximumFrameWidth, MaximumFrameHeight);

        [MethodImpl (MethodImplOptions.NoInlining)]
        private void Release ()
        {
            ((LibVLC) libvlc!).Dispose ();
            libvlc = null;
        }

        // What Open returns when there is nothing to play with.
        private sealed class FailedPlayback (string? reason) : IMediaPlayback
        {
            public MediaState State => MediaState.Error;
            public string? ErrorMessage => reason;
            public TimeSpan Position { get => TimeSpan.Zero; set { } }
            public TimeSpan? Duration => null;
            public float Volume { get; set; } = 1f;
            public bool Muted { get; set; }
            public IVideoSink? VideoSink { set { } }
            public event EventHandler? StateChanged { add { } remove { } }
            public void Play () { }
            public void Pause () { }
            public void Stop () { }
            public void Dispose () { }
        }
    }
}
