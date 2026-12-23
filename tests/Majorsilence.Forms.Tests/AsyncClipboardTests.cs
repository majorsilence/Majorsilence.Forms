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

        // What "the text or the selection has changed" may mean by the time the clipboard answers.
        public static TheoryData<string> Changes => new () { "selection", "text" };

        [Theory]
        [MemberData (nameof (Changes))]
        public void Paste_does_not_replace_what_it_was_not_asked_for (string change)
        {
            backend.DefersClipboardReads = answer.Task;
            using var box = new TextBox { Text = "one two" };
            using var other = new TextBox ();
            box.Select (0, 3);
            box.Paste ();
            other.Paste ();

            if (change == "selection")
                box.Select (4, 3);
            else
                box.Text = "another record";
            var expected = box.Text;
            answer.SetResult ();

            Pump (() => other.Text == "copied");     // asked after the first, so the first has been answered too
            Assert.Equal (expected, box.Text);
        }

        [Fact]
        public void Pasting_twice_before_the_text_arrives_pastes_twice ()
        {
            backend.DefersClipboardReads = answer.Task;
            using var box = new TextBox { Text = "[]" };
            box.Select (1, 0);

            box.Paste ();
            box.Paste ();
            answer.SetResult ();

            Pump (() => box.Text != "[]");
            Assert.Equal ("[copiedcopied]", box.Text);
        }

        [Fact]
        public void A_paste_somewhere_else_takes_the_place_of_the_one_still_waiting ()
        {
            backend.DefersClipboardReads = answer.Task;
            using var box = new TextBox { Text = "ab" };
            box.Select (0, 0);
            box.Paste ();
            box.Select (2, 0);
            box.Paste ();
            answer.SetResult ();

            Pump (() => box.Text != "ab");
            Assert.Equal ("abcopied", box.Text);

            // and the next one is not taken for a repeat of either
            box.Paste ();
            Pump (() => box.Text != "abcopied");
            Assert.Equal ("abcopiedcopied", box.Text);
        }

        [Theory]
        [InlineData (true)]
        [InlineData (false)]
        public void Paste_into_a_masked_box_shows_what_Text_reports (bool deferred)
        {
            Clipboard.SetText ("12");
            if (deferred)
                backend.DefersClipboardReads = answer.Task;
            using var box = new MaskedTextBox { Mask = "00", Text = "34" };
            box.SelectAll ();

            box.Paste ();
            answer.SetResult ();

            Pump (() => box.DisplayedMaskText != "34");
            Assert.Equal ("12", box.DisplayedMaskText);
            Assert.Equal ("12", box.Text);
        }

        [Fact]
        public void Paste_into_a_masked_box_fits_the_text_to_the_mask ()
        {
            using var box = new MaskedTextBox { Mask = "(000) 000-0000" };
            box.Select (0, 0);
            Clipboard.SetText ("(555) 123-4567");
            box.Paste ();
            Assert.Equal ("(555) 123-4567", box.Text);

            // digits alone skip the literals, and only what is selected is replaced
            box.Select (6, 8);
            Clipboard.SetText ("98x7");
            var rejected = 0;
            box.MaskInputRejected += (_, _) => rejected++;
            box.Paste ();
            Assert.Equal ("(555) 987-____", box.DisplayedMaskText);
            Assert.Equal (1, rejected);

            box.Select (1, 3);
            Clipboard.SetText ("no");
            box.Paste ();
            Assert.Equal ("(555) 987-____", box.DisplayedMaskText);

            box.ReadOnly = true;
            Clipboard.SetText ("111");
            box.Paste ();
            Assert.Equal ("(555) 987-____", box.DisplayedMaskText);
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
