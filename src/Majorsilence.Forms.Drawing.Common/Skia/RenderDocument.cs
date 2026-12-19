using System;
using System.IO;
using SkiaSharp;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>A PDF written page by page to a stream: what printing produces (#686 stage 3).</summary>
    internal sealed class RenderDocument : IDisposable
    {
        private readonly SKDocument document;

        private RenderDocument (SKDocument document) => this.document = document;

        /// <summary>A PDF document written to <paramref name="stream"/>, which the caller keeps.</summary>
        internal static RenderDocument CreatePdf (Stream stream) => new (SKDocument.CreatePdf (stream));

        /// <summary>Starts a page <paramref name="width"/> by <paramref name="height"/> points; draw on the result until <see cref="EndPage"/>.</summary>
        internal RenderCanvas BeginPage (float width, float height) => new (document.BeginPage (width, height));

        internal void EndPage () => document.EndPage ();

        /// <summary>Finishes the document, writing what is left of it to the stream.</summary>
        internal void Close () => document.Close ();

        public void Dispose () => document.Dispose ();
    }

    /// <summary>Records the draws made on a canvas so they can be played back later, at another scale or on another surface.</summary>
    internal sealed class RenderRecorder : IDisposable
    {
        private readonly SKPictureRecorder recorder = new ();

        /// <summary>Starts recording draws inside a <paramref name="width"/> by <paramref name="height"/> box.</summary>
        internal RenderCanvas BeginRecording (float width, float height) => new (recorder.BeginRecording (new SKRect (0, 0, width, height)));

        /// <summary>Stops recording and returns what was drawn; the caller owns it.</summary>
        internal RenderPicture EndRecording () => new (recorder.EndRecording ());

        public void Dispose () => recorder.Dispose ();
    }

    /// <summary>A recorded sequence of draws (<see cref="RenderRecorder"/>).</summary>
    internal sealed class RenderPicture : IDisposable
    {
        internal RenderPicture (SKPicture picture) => Picture = picture;

        internal SKPicture Picture { get; }

        public void Dispose () => Picture.Dispose ();
    }

    internal sealed partial class RenderCanvas
    {
        /// <summary>Plays <paramref name="picture"/>'s draws back onto this canvas, through its transform and clip.</summary>
        public void DrawPicture (RenderPicture picture) => canvas.DrawPicture (picture.Picture);
    }
}
