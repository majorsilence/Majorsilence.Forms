using System;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // A browser hands the clipboard over only asynchronously: the synchronous read came back empty there, GetTextAsync wrapped
    // that same read, and pasting into a text box did nothing. The headless backend stands in for one.
    public sealed class AsyncClipboardTests : IDisposable
    {
        private readonly HeadlessPlatformBackend backend = (HeadlessPlatformBackend)Platform.Backend;
        private readonly TaskCompletionSource answer = new ();
        private readonly IDisposable context = HeadlessRenderer.UseSynchronizationContext ();

        public AsyncClipboardTests () => Clipboard.SetText ("copied");

        public void Dispose ()
        {
            backend.DefersClipboardReads = null;
            Clipboard.Clear ();
            context.Dispose ();
        }

        private static void Pump (Func<bool> until) => HeadlessRenderer.PumpUntil (until, TimeSpan.FromSeconds (10));

        [Fact]
        public async Task GetTextAsync_reads_the_text_where_the_synchronous_read_already_can ()
            => Assert.Equal ("copied", await Clipboard.GetTextAsync ());

        [Fact]
        public async Task GetTextAsync_waits_for_a_clipboard_that_answers_later ()
        {
            backend.DefersClipboardReads = answer.Task;

            var read = Clipboard.GetTextAsync ();

            Assert.Equal (string.Empty, Clipboard.GetText ());
            Assert.False (read.IsCompleted);
            answer.SetResult ();
            Pump (() => read.IsCompleted);
            Assert.Equal ("copied", await read);
        }

        [Theory]
        [InlineData (typeof (TextBox))]
        [InlineData (typeof (RichTextBox))]
        public void Paste_replaces_the_selection_once_the_text_arrives (Type type)
        {
            backend.DefersClipboardReads = answer.Task;
            using var box = (TextBoxBase)Activator.CreateInstance (type)!;
            box.Text = "a-b";
            box.SelectionStart = 1;
            box.SelectionLength = 1;

            box.Paste ();

            Assert.Equal ("a-b", box.Text);
            answer.SetResult ();
            Pump (() => box.Text != "a-b");
            Assert.Equal ("acopiedb", box.Text);
        }

        [Theory]
        [InlineData (typeof (TextBox))]
        [InlineData (typeof (RichTextBox))]
        public void Paste_is_immediate_where_the_clipboard_can_be_read_synchronously (Type type)
        {
            using var box = (TextBoxBase)Activator.CreateInstance (type)!;

            box.Paste ();

            Assert.Equal ("copied", box.Text);
        }

        [Fact]
        public void Paste_leaves_a_text_box_alone_that_became_read_only_meanwhile ()
        {
            backend.DefersClipboardReads = answer.Task;
            using var changed = new TextBox { Text = "a" };
            using var other = new TextBox ();

            changed.Paste ();
            other.Paste ();
            changed.ReadOnly = true;
            answer.SetResult ();

            Pump (() => other.Text == "copied");     // asked after the first, so the first has been answered too
            Assert.Equal ("a", changed.Text);
        }

        [Fact]
        public void CanPaste_is_true_when_there_is_no_telling ()
        {
            using var box = new RichTextBox ();
            Clipboard.Clear ();
            Assert.False (box.CanPaste (new DataFormats.Format (DataFormats.Text.Name, 1)));

            backend.DefersClipboardReads = answer.Task;

            Assert.True (box.CanPaste (new DataFormats.Format (DataFormats.Text.Name, 1)));
        }
    }
}
