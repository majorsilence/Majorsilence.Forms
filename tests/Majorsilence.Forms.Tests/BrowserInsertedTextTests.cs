using Xunit;

namespace Majorsilence.Forms.Tests
{
    public class BrowserInsertedTextTests
    {
        [Theory]
        [InlineData ("a")]
        [InlineData (".")]
        [InlineData (" ")]
        [InlineData ("é")]
        public void AnOrdinaryKeyPress_IsLeftToAvalonia (string key)
        {
            var text = new BrowserInsertedText ();

            text.KeyDown (key);

            Assert.Null (text.BeforeInput ("insertText", key, isComposing: false));
        }

        [Theory]
        [InlineData ("Unidentified")]
        [InlineData ("Process")]
        [InlineData ("Shift")]
        public void TextTheKeyDidNotName_IsForwarded (string key)
        {
            var text = new BrowserInsertedText ();

            text.KeyDown (key);

            Assert.Equal ("7", text.BeforeInput ("insertText", "7", isComposing: false));
        }

        [Fact]
        public void TextWithNoKeyAtAll_IsForwarded ()
        {
            // An emoji picker or dictation: no keydown, and often more than one character.
            var text = new BrowserInsertedText ();

            Assert.Equal ("hello there", text.BeforeInput ("insertText", "hello there", isComposing: false));
            Assert.Equal ("\U0001F600", text.BeforeInput ("insertText", "\U0001F600", isComposing: false));
        }

        [Fact]
        public void TheSecondLetterTyped_IsAlsoLeftAlone_AndAnInsertionAfterItIsNot ()
        {
            var text = new BrowserInsertedText ();

            text.KeyDown ("a");
            Assert.Null (text.BeforeInput ("insertText", "a", isComposing: false));
            text.KeyDown ("a");
            Assert.Null (text.BeforeInput ("insertText", "a", isComposing: false));
            // The same character again, this time from nowhere near the keyboard.
            Assert.Equal ("a", text.BeforeInput ("insertText", "a", isComposing: false));
        }

        [Fact]
        public void APressThatInsertedNothing_DoesNotHideTheNextInsertion ()
        {
            var text = new BrowserInsertedText ();

            text.KeyDown (".");   // Ctrl+. : a shortcut, no beforeinput
            text.KeyUp ();

            Assert.Equal (".", text.BeforeInput ("insertText", ".", isComposing: false));
        }

        [Fact]
        public void HeldText_IsDeliveredOnceTheInsertionHappens ()
        {
            var text = new BrowserInsertedText ();

            text.BeforeInput ("insertText", "\U0001F600", isComposing: false);

            Assert.Equal ("\U0001F600", text.Input ());
            Assert.Null (text.Input ());   // one insertion, one delivery
        }

        [Fact]
        public void AnInputWithNothingHeld_DeliversNothing ()
        {
            var text = new BrowserInsertedText ();

            text.KeyDown ("a");
            text.BeforeInput ("insertText", "a", isComposing: false);   // Avalonia delivered it from the keydown

            Assert.Null (text.Input ());
        }

        [Fact]
        public void TextFromACancelledInsertion_IsNeverDelivered_AfterAKeyPress ()
        {
            // The page cancels the beforeinput, so no input follows it. The next insertion comes from a key press, which
            // Avalonia delivers itself: its input must not carry the refused text.
            var text = new BrowserInsertedText ();

            text.BeforeInput ("insertText", "refused", isComposing: false);
            text.KeyDown ("b");
            text.BeforeInput ("insertText", "b", isComposing: false);

            Assert.Null (text.Input ());
        }

        [Fact]
        public void TextFromACancelledInsertion_IsNeverDelivered_AfterAnotherInsertion ()
        {
            var text = new BrowserInsertedText ();

            text.BeforeInput ("insertText", "refused", isComposing: false);
            text.BeforeInput ("insertText", "accepted", isComposing: false);

            Assert.Equal ("accepted", text.Input ());
        }

        [Fact]
        public void TextFromACancelledInsertion_IsNeverDelivered_AfterADeletion ()
        {
            var text = new BrowserInsertedText ();

            text.BeforeInput ("insertText", "refused", isComposing: false);
            text.BeforeInput ("deleteContentBackward", null, isComposing: false);

            Assert.Null (text.Input ());
        }

        [Theory]
        [InlineData ("insertCompositionText", "arc", true)]   // compositionend delivers it
        [InlineData ("insertText", "arch", true)]
        [InlineData ("insertFromComposition", "arch", false)] // Safari's commit
        [InlineData ("insertFromPaste", "pasted", false)]     // the clipboard path has it
        [InlineData ("insertReplacementText", "fixed", false)]
        [InlineData ("insertLineBreak", null, false)]
        [InlineData ("deleteContentBackward", null, false)]
        [InlineData ("insertText", "", false)]
        [InlineData ("insertText", null, false)]
        [InlineData (null, "x", false)]
        public void EverythingElse_IsNotForwarded (string? inputType, string? data, bool isComposing)
        {
            var text = new BrowserInsertedText ();

            Assert.Null (text.BeforeInput (inputType, data, isComposing));
        }
    }
}
