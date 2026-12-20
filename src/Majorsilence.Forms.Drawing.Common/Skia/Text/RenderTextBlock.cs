using System.Collections.Generic;
using System.Drawing;
using Topten.RichTextKit;

namespace Majorsilence.Forms.Drawing.Rendering
{
    /// <summary>How a laid-out paragraph's lines align: the text engine's own alignment (#686 stage 4).</summary>
    internal enum RenderTextAlignment
    {
        /// <summary>By the paragraph's reading order: left for left to right, right for right to left.</summary>
        Auto,
        /// <summary>Lines start at the left edge.</summary>
        Left,
        /// <summary>Lines are centred.</summary>
        Center,
        /// <summary>Lines end at the right edge.</summary>
        Right,
    }

    /// <summary>A paragraph's reading order (#686 stage 4).</summary>
    internal enum RenderTextDirection
    {
        /// <summary>Left to right.</summary>
        LTR,
        /// <summary>Right to left.</summary>
        RTL,
        /// <summary>From the first strong character.</summary>
        Auto,
    }

    /// <summary>
    /// A laid-out paragraph: the handle the core holds where it held the text engine's block (#686 stage 4).
    /// </summary>
    /// <remarks>
    /// A class, so a cached layout keeps one identity (callers compare and cache blocks by reference) and a null
    /// still means "none". <see cref="TextLayoutEngine"/>'s cache holds these, not the engine's blocks, so drawing a
    /// cached layout allocates nothing new.
    /// </remarks>
    internal sealed class RenderTextBlock
    {
        internal RenderTextBlock (TextBlock block) => SkiaBlock = block;

        internal TextBlock SkiaBlock { get; }

        /// <summary>The width of the widest line, in pixels.</summary>
        public float MeasuredWidth => SkiaBlock.MeasuredWidth;

        /// <summary>The height of all the lines, in pixels.</summary>
        public float MeasuredHeight => SkiaBlock.MeasuredHeight;

        /// <summary>The caret at a code point index.</summary>
        public RenderCaret GetCaretInfo (int codePoint) => new (SkiaBlock.GetCaretInfo (new CaretPosition (codePoint)));

        /// <summary>The caret at a caret position, which may sit at the end of a line rather than the start of the next.</summary>
        public RenderCaret GetCaretInfo (int codePoint, bool altPosition) => new (SkiaBlock.GetCaretInfo (new CaretPosition (codePoint, altPosition)));

        /// <summary>What lies at (<paramref name="x"/>, <paramref name="y"/>), relative to the block.</summary>
        public RenderHitTest HitTest (float x, float y) => new (SkiaBlock.HitTest (x, y));

        /// <summary>The code point indices a caret can stop at, in order; the last is the end of the text.</summary>
        public IReadOnlyList<int> CaretIndicies => SkiaBlock.CaretIndicies;

        /// <summary>The number of laid-out lines.</summary>
        public int LineCount => SkiaBlock.Lines.Count;

        /// <summary>The code point index a line starts at.</summary>
        public int LineStart (int line) => SkiaBlock.Lines[line].Start;

        /// <summary>The number of code points in a line.</summary>
        public int LineLength (int line) => SkiaBlock.Lines[line].Length;

        /// <summary>The last caret index of <paramref name="text"/> laid out in a default style: the end of the text.</summary>
        public static int MaxCaretIndex (string text)
        {
            var tb = new TextBlock ();

            tb.AddText (text, new Style ());

            return tb.CaretIndicies[tb.CaretIndicies.Count - 1];
        }
    }

    /// <summary>A styled run of a <see cref="TextLayoutEngine.LayOutRuns"/> paragraph: the core's <c>TextSpanStyle</c> (#686 stage 4).</summary>
    internal readonly record struct RenderTextRun (int Start, int Length, Color Color, bool Bold, bool Underline, bool Italic, Color BackColor, int CharOffset);

    /// <summary>A caret in a <see cref="RenderTextBlock"/> (#686 stage 4).</summary>
    internal readonly struct RenderCaret
    {
        private readonly CaretInfo info;

        internal RenderCaret (CaretInfo info) => this.info = info;

        /// <summary>The caret's code point index.</summary>
        public int CodePointIndex => info.CodePointIndex;

        /// <summary>The index of the line the caret is on.</summary>
        public int LineIndex => info.LineIndex;

        /// <summary>The caret's X, in pixels from the block's left.</summary>
        public float CaretXCoord => info.CaretXCoord;

        /// <summary>The vertical middle of the caret's line, as the engine computes it.</summary>
        public float CaretMidY => info.CaretRectangle.MidY;

        /// <summary>
        /// This caret moved <paramref name="dy"/> pixels down and on by <paramref name="codePoints"/> and <paramref name="lines"/>:
        /// a caret of one piece of a longer text, in the whole text's coordinates.
        /// </summary>
        public RenderCaret Shifted (float dy, int codePoints, int lines)
        {
            var moved = info;
            var rect = moved.CaretRectangle;

            rect.Offset (0, dy);
            moved.CaretRectangle = rect;
            moved.CodePointIndex += codePoints;
            moved.LineIndex += lines;

            return new RenderCaret (moved);
        }

        /// <summary>The caret drawn as a thin rectangle the height of its line.</summary>
        public RectangleF CaretRectangle
        {
            get {
                var r = info.CaretRectangle;
                return new RectangleF (r.Left, r.Top, r.Width, r.Height);
            }
        }
    }

    /// <summary>What a point in a <see cref="RenderTextBlock"/> is over (#686 stage 4).</summary>
    internal readonly struct RenderHitTest
    {
        private readonly HitTestResult result;

        internal RenderHitTest (HitTestResult result) => this.result = result;

        /// <summary>The code point nearest the point, for placing a caret.</summary>
        public int ClosestCodePointIndex => result.ClosestCodePointIndex;

        /// <summary>The code point under the point, or -1.</summary>
        public int OverCodePointIndex => result.OverCodePointIndex;

        /// <summary>The line nearest the point.</summary>
        public int ClosestLine => result.ClosestLine;

        /// <summary>The line under the point, or -1.</summary>
        public int OverLine => result.OverLine;
    }
}
