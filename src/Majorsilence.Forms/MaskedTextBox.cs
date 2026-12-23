namespace Majorsilence.Forms
{
    /// <summary>
    /// A TextBox that restricts user input to a mask.
    /// </summary>
    /// <remarks>
    /// The mask is enforced as of W5.13 (finding TXT-03, P0). Before that it was stored and read by
    /// nothing: <c>Text</c> was whatever had been typed, <c>MaskCompleted</c> and <c>MaskFull</c> were
    /// <c>=> true</c> unconditionally, and no prompt characters were shown -- so a phone/SSN/date field
    /// accepted anything, <c>if (!mtb.MaskCompleted) { error }</c> never fired, and the text an app
    /// parsed no longer contained the literal separators it expected.
    /// <para>
    /// The engine is the BCL's own <see cref="System.ComponentModel.MaskedTextProvider"/>, which is
    /// cross-platform and is what upstream uses too, so nothing here reimplements mask semantics. This
    /// class owns one live provider and keeps the document showing
    /// <c>provider.ToDisplayString ()</c>; an empty <see cref="Mask"/> means no provider and plain
    /// <see cref="TextBox"/> behaviour, as upstream's null-mask path does.
    /// </para>
    /// </remarks>
    public partial class MaskedTextBox : TextBox
    {
        // HidePromptOnLeave: the prompt characters show while the box has focus and vanish when it
        // loses it, as upstream does; the mask itself is untouched (W6.2 sweep).
        // What the box is showing right now (Text strips prompts per TextMaskFormat).
        internal string DisplayText => base.Text;

        /// <inheritdoc/>
        protected override void OnLostFocus (EventArgs e)
        {
            base.OnLostFocus (e);

            if (HidePromptOnLeave && provider is not null)
                base.Text = provider.ToString (false, true);
        }

        /// <inheritdoc/>
        protected override void OnGotFocus (EventArgs e)
        {
            base.OnGotFocus (e);

            if (HidePromptOnLeave && provider is not null)
                base.Text = provider.ToDisplayString ();
        }

        private string _mask = string.Empty;
        private System.ComponentModel.MaskedTextProvider? provider;

        /// <summary>Gets or sets the type used to validate the committed text.</summary>
        /// <remarks>Its public <c>Parse</c> methods are what the text is converted with (TXT-33), which is
        /// why the trimmer is told to keep them.</remarks>
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers (System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicMethods)]
        public System.Type? ValidatingType { get; set; }

        /// <summary>Gets or sets the input mask string.</summary>
        public string Mask {
            get => _mask;
            set {
                var mask = value ?? string.Empty;

                if (string.Equals (_mask, mask, StringComparison.Ordinal))
                    return;

                // The text already in the box is carried into the new mask where it fits, which is what
                // upstream does -- a designer sets Text before Mask as often as after.
                var current = provider is null ? base.Text : provider.ToString (false, false);

                _mask = mask;
                provider = CreateProvider (current);

                ApplyProviderToDocument ();
                OnMaskChanged (EventArgs.Empty);
            }
        }

        private System.ComponentModel.MaskedTextProvider? CreateProvider (string? seed)
        {
            if (string.IsNullOrEmpty (_mask))
                return null;

            // AsciiOnly is a constructor argument on the provider, not a settable property.
            // AsciiOnly is a constructor argument on the provider, not a settable property.
            var created = new System.ComponentModel.MaskedTextProvider (
                _mask, Culture ?? System.Globalization.CultureInfo.CurrentCulture, AsciiOnly) {
                PromptChar = PromptChar,
                ResetOnPrompt = ResetOnPrompt,
                ResetOnSpace = ResetOnSpace,
                SkipLiterals = SkipLiterals,
            };

            if (!string.IsNullOrEmpty (seed))
                created.Set (seed);

            return created;
        }

        /// <summary>
        /// Puts a whole string through the mask, honouring <see cref="RejectInputOnFirstFailure"/>
        /// (W6 mechanisms).
        /// </summary>
        /// <remarks>
        /// On (upstream's behaviour when it is set) the first character the mask refuses ends the
        /// input and everything after it is dropped. Off -- the default -- a refused character is
        /// skipped and the rest still goes in, which is what makes pasting "(555) 123-4567" into a
        /// digits-only mask fill it rather than stop at the bracket. Either way the first refusal is
        /// announced through <c>MaskInputRejected</c>, as it was before.
        /// </remarks>
        private void SetMultiCharacterInput (string value)
        {
            if (provider is null)
                return;

            // Set reports the first offending position rather than throwing, which is what
            // MaskInputRejected exists to carry.
            if (provider.Set (value, out var position, out var hint)) {
                _ = position;
                return;
            }

            if (position >= 0)
                OnMaskInputRejected (new MaskInputRejectedEventArgs (position, Translate (hint)));

            if (RejectInputOnFirstFailure) {
                // Everything up to the refusal, and nothing after it.
                if (position > 0)
                    provider.Set (value.Substring (0, position), out _, out _);

                return;
            }

            // Character by character, skipping the ones the mask will not take.
            provider.Clear ();

            foreach (var c in value)
                provider.Add (c, out _, out _);
        }

        // Pushes what the provider holds into the document, and keeps the caret at the next edit
        // position -- the caret matters as much as the text, because a mask moves it over literals.
        private void ApplyProviderToDocument (int? caret = null)
        {
            if (provider is null)
                return;

            // Straight to the base: typed input arrives through InsertTypedCharacter rather than
            // through a document-changed callback, so there is no echo to guard against here.
            base.Text = provider.ToDisplayString ();

            var position = caret ?? provider.LastAssignedPosition + 1;

            // A caret, not a selection start: SelectionStart keeps the selection's length (TXT-21).
            Select (Math.Max (0, Math.Min (position, base.Text.Length)), 0);
        }

        /// <summary>Gets or sets the character used to prompt for required input.</summary>
        public char PromptChar {
            get => prompt_char;
            set {
                if (prompt_char == value)
                    return;

                prompt_char = value;

                if (provider is not null) {
                    provider.PromptChar = value;
                    ApplyProviderToDocument ();
                }
            }
        }

        private char prompt_char = '_';

        /// <summary>Gets or sets whether the system password character is used.</summary>
        /// <remarks>Forwards to <see cref="TextBox"/>, which actually masks the display. It used to be a
        /// <c>new bool</c> shadow storing a flag nothing read, so a PIN or account-number box with this
        /// set showed its contents in clear text (TXT-18).</remarks>
        public new bool UseSystemPasswordChar {
            get => base.UseSystemPasswordChar;
            set => base.UseSystemPasswordChar = value;
        }

        /// <summary>Gets or sets whether the prompt characters are removed when focus leaves. Stub in Majorsilence.Forms.</summary>
        public bool HidePromptOnLeave { get; set; }

        /// <summary>Gets whether every required mask position has been filled.</summary>
        /// <remarks>From the provider. It was <c>=> true</c>, so mask validation always passed and the
        /// documented <c>if (!MaskCompleted)</c> guard was dead code (TXT-03).</remarks>
        public bool MaskCompleted => provider?.MaskCompleted ?? true;

        /// <summary>Gets whether every editable mask position has been filled.</summary>
        /// <inheritdoc cref="MaskCompleted" path="/remarks"/>
        public bool MaskFull => provider?.MaskFull ?? true;

        /// <summary>Gets or sets which parts of the mask are placed on the clipboard by cut and copy.</summary>
        /// <remarks>
        /// WinForms types this as <see cref="MaskFormat"/>; it was a <c>bool</c> here, which meant the
        /// property existed under the right name with a type nothing could assign to it. Stored: the mask
        /// is not enforced, so there is no literal-versus-input distinction to act on.
        /// </remarks>
        /// <summary>Gets or sets which parts of the mask Copy and Cut put on the clipboard.</summary>
        /// <remarks>Read as of W6 mechanisms: the selection is taken from the provider under this
        /// format rather than from the displayed string, so copying out of a masked field can leave
        /// its literals and prompts behind, as upstream's does.</remarks>
        public MaskFormat CutCopyMaskFormat { get; set; } = MaskFormat.IncludeLiterals;

        /// <inheritdoc/>
        /// <remarks>The clipboard text is shaped by <see cref="CutCopyMaskFormat"/> (W6 mechanisms).</remarks>
        public override void Copy ()
        {
            // TXT-08: upstream's WmCopy -- "cannot copy password to clipboard".
            if (PasswordProtect)
                return;

            if (ClipboardSelection () is { Length: > 0 } text)
                Clipboard.SetText (text);
        }

        /// <inheritdoc/>
        /// <remarks>See <see cref="Copy"/>; the characters removed are the selected ones either way.</remarks>
        public override void Cut ()
        {
            // With no mask upstream hands WM_CUT straight to the edit control, which is TextBox's Cut.
            if (provider is null) {
                base.Cut ();
                return;
            }

            // TXT-08: WM_CUT only clears what WmCopy managed to copy, so a password box keeps its text.
            if (PasswordProtect || ReadOnly)
                return;

            if (ClipboardSelection () is not { Length: > 0 } text)
                return;

            Clipboard.SetText (text);
            SelectedText = string.Empty;
        }

        // The selection as CutCopyMaskFormat asks for it: the provider's string under that format,
        // clipped to the selected range. With no mask there is nothing to reformat.
        private string? ClipboardSelection ()
        {
            if (provider is null)
                return SelectedText;

            var formatted = provider.ToString (
                includePrompt: CutCopyMaskFormat is MaskFormat.IncludePrompt or MaskFormat.IncludePromptAndLiterals,
                includeLiterals: CutCopyMaskFormat is MaskFormat.IncludeLiterals or MaskFormat.IncludePromptAndLiterals);

            // The selection is measured against what is on screen; the formatted string can be
            // shorter, so the range is clamped to it rather than assumed to line up.
            var start = Math.Min (SelectionStart, formatted.Length);
            var length = Math.Min (SelectionLength, formatted.Length - start);

            return length <= 0 ? string.Empty : formatted.Substring (start, length);
        }

        /// <summary>Gets or sets the culture used for separator characters.</summary>
        public System.Globalization.CultureInfo? Culture {
            get => culture;
            set {
                culture = value;
                RebuildProvider ();
            }
        }

        private System.Globalization.CultureInfo? culture;

        // The provider takes its culture and its ASCII-only rule as constructor arguments, so changing
        // either means a new provider seeded from what the current one holds.
        private void RebuildProvider ()
        {
            if (provider is null)
                return;

            provider = CreateProvider (provider.ToString (false, false));
            ApplyProviderToDocument ();
        }

        /// <summary>Gets a mask provider describing this box's mask.</summary>
        /// <remarks>
        /// A real <see cref="System.ComponentModel.MaskedTextProvider"/> -- the type is in the BCL and is
        /// cross-platform, so there is no reason to stand in for it. It returned the box's own <c>Text</c>
        /// as a string before, which is the wrong type and the wrong value: callers use this to ask the
        /// mask questions (<c>ToDisplayString</c>, <c>MaskCompleted</c>, edit positions), not to read the
        /// text back.
        ///
        /// Built on demand from <see cref="Mask"/> and seeded with the current text, and null when no mask
        /// is set -- matching WinForms, where a maskless box has no provider. This does not make the box
        /// enforce its mask; it makes the description of the mask available and correct.
        /// </remarks>
        public System.ComponentModel.MaskedTextProvider? MaskedTextProvider
            // A clone, not the live one: handing out the instance this box types into would let a
            // caller desynchronise the document from the provider behind its back. Upstream clones too.
            => provider is null ? null : (System.ComponentModel.MaskedTextProvider)provider.Clone ();

        /// <summary>Gets or sets which parts of the mask <see cref="Text"/> includes.</summary>
        public MaskFormat TextMaskFormat {
            get => text_mask_format;
            set {
                text_mask_format = value;

                // Text is computed from this, so its value changes even though nothing was typed.
                if (provider is not null)
                    OnTextChanged (EventArgs.Empty);
            }
        }

        private MaskFormat text_mask_format = MaskFormat.IncludeLiterals;

        /// <summary>Gets or sets whether only ASCII characters are accepted.</summary>
        public bool AsciiOnly {
            get => ascii_only;
            set {
                ascii_only = value;
                RebuildProvider ();
            }
        }

        private bool ascii_only;

        /// <summary>Gets or sets whether a beep occurs when invalid input is detected. Stub in Majorsilence.Forms.</summary>
        public bool BeepOnError { get; set; }

        /// <summary>
        /// Gets or sets the text in the box, formatted per <see cref="TextMaskFormat"/>.
        /// </summary>
        /// <remarks>
        /// With a mask, this is the provider's view rather than the raw document: the default
        /// <see cref="MaskFormat.IncludeLiterals"/> is what an app parses (<c>"(555) 123-4567"</c>),
        /// where the unmasked box returned whatever had been typed. Assigning runs the value through
        /// the provider, so a value that does not fit the mask is rejected rather than stored.
        /// </remarks>
        public override string Text {
            get {
                if (provider is null)
                    return base.Text;

                return provider.ToString (
                    includePrompt: text_mask_format is MaskFormat.IncludePrompt or MaskFormat.IncludePromptAndLiterals,
                    includeLiterals: text_mask_format is MaskFormat.IncludeLiterals or MaskFormat.IncludePromptAndLiterals);
            }
            set {
                if (provider is null) {
                    base.Text = value;
                    return;
                }

                provider.Clear ();

                if (!string.IsNullOrEmpty (value))
                    SetMultiCharacterInput (value);

                ApplyProviderToDocument (caret: 0);
                OnTextChanged (EventArgs.Empty);
            }
        }

        /// <summary>
        /// What the field shows: the provider's display string, prompts and literals included.
        /// </summary>
        /// <remarks>
        /// The document is this control's display buffer, and <see cref="Text"/> deliberately reports
        /// something else (the provider's value under <see cref="TextMaskFormat"/>), so the two are not
        /// interchangeable — no prompt characters appearing at all is what made a masked box look like
        /// a plain <see cref="TextBox"/>. This is the string the renderer draws.
        /// </remarks>
        public string DisplayedMaskText => base.Text;

        /// <inheritdoc/>
        protected override bool InsertTypedCharacter (KeyPressEventArgs e)
        {
            if (provider is null)
                return base.InsertTypedCharacter (e);

            var position = SelectionStart;

            // Replace, not InsertAt: a mask has fixed positions, so typing overwrites the character at
            // the caret rather than pushing the rest of the field along.
            if (provider.Replace (e.KeyChar, position, out var resultPosition, out var hint)) {
                ApplyProviderToDocument (caret: resultPosition + 1);
                OnTextChanged (EventArgs.Empty);

                return true;
            }

            // Every rejected character is reported, which is the whole point of the event: a
            // "digits only" field can flash a hint instead of silently swallowing the keystroke.
            OnMaskInputRejected (new MaskInputRejectedEventArgs (position, Translate (hint)));

            return false;
        }

        // Pasted text goes through the mask as typed text does, or the box would show it while Text still reported what the
        // provider held. A character the mask refuses is announced, and ends the paste under RejectInputOnFirstFailure or is
        // skipped otherwise.
        private protected override void InsertPastedText (string? text)
        {
            if (provider is null) {
                base.InsertPastedText (text);
                return;
            }

            if (ReadOnly || string.IsNullOrEmpty (text))
                return;

            var start = SelectionStart;
            var pasted = (System.ComponentModel.MaskedTextProvider)provider.Clone ();

            // The selection is replaced: its characters go back to their prompts, since a mask's length is fixed.
            for (var i = start; i < Math.Min (start + SelectionLength, pasted.Length); i++) {
                if (pasted.IsEditPosition (i))
                    pasted.Replace (pasted.PromptChar, i, out _, out _);
            }

            var position = start;

            foreach (var c in text!) {
                if (pasted.Replace (c, position, out var result_position, out var hint)) {
                    position = result_position + 1;
                    continue;
                }

                OnMaskInputRejected (new MaskInputRejectedEventArgs (position, Translate (hint)));

                if (RejectInputOnFirstFailure || position >= pasted.Length)
                    break;
            }

            // Nothing fitted: what was selected stays.
            if (position == start)
                return;

            provider = pasted;
            ApplyProviderToDocument (caret: position);
            OnTextChanged (EventArgs.Empty);
        }

        /// <inheritdoc/>
        protected override bool DeleteAtCaret (bool forward, bool wholeWord)
        {
            if (provider is null)
                return base.DeleteAtCaret (forward, wholeWord);

            var position = forward ? SelectionStart : SelectionStart - 1;

            if (position < 0 || position >= provider.Length)
                return false;

            // Clearing a position, not removing it: the mask's literals and length are fixed, so
            // Backspace blanks the character back to its prompt rather than shortening the field.
            if (!provider.Replace (provider.PromptChar, position, out _, out var hint)) {
                OnMaskInputRejected (new MaskInputRejectedEventArgs (position, Translate (hint)));
                return false;
            }

            ApplyProviderToDocument (caret: position);
            OnTextChanged (EventArgs.Empty);

            return true;
        }

        /// <inheritdoc/>
        /// <remarks>Runs the type validation upstream runs here, so the documented way to validate a
        /// masked box -- <see cref="TypeValidationCompleted"/> -- actually fires, and a handler can
        /// cancel the focus change (TXT-19).</remarks>
        protected override void OnValidating (System.ComponentModel.CancelEventArgs e)
        {
            // Upstream's order: the type validation first, then the Validating event, so a Validating
            // handler sees whether the value parsed (MaskedTextBox.OnValidating).
            PerformTypeValidation (e);

            base.OnValidating (e);
        }

        // Upstream's PerformTypeValidation (MaskedTextBox.cs), shared by OnValidating and ValidateText:
        // an incomplete mask is reported without parsing, and otherwise the text without its prompts is
        // parsed the way Formatter.ParseObject parses a string (TXT-33).
        internal object? PerformTypeValidation (System.ComponentModel.CancelEventArgs? e)
        {
            if (ValidatingType is not { } type)
                return null;

            object? value = null;
            string? message = null;

            if (provider is not null && !provider.MaskCompleted) {
                message = "Mask input is not complete.";
            } else {
                // The prompts are left out, so "12_" never reaches a parser; literals follow TextMaskFormat.
                var text = provider is null ? base.Text
                         : provider.ToString (false, text_mask_format is MaskFormat.IncludeLiterals or MaskFormat.IncludePromptAndLiterals);

                try {
                    value = ParseValue (text, type, FormatProvider);
                } catch (Exception ex) when (ex is not (OutOfMemoryException or StackOverflowException)) {
                    var cause = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
                    message = $"{cause.GetType ()}: {cause.Message}";
                }
            }

            var args = new TypeValidationEventArgs (type, message is null, value, message ?? "Type validation succeeded.");

            OnTypeValidationCompleted (args);

            // Upstream assigns rather than ORs, so a handler that clears Cancel lets the focus go.
            if (e is not null)
                e.Cancel = args.Cancel;

            return value;
        }

        // Formatter.ParseObject's order for a string source: the type's own Parse -- (string, NumberStyles,
        // IFormatProvider), then (string, IFormatProvider), then (string) -- and IConvertible after that.
        // Convert.ChangeType alone, which this used to be, cannot produce a Guid, a TimeSpan or any type
        // that is not IConvertible. Upstream also tries the type's TypeConverter between the two; that
        // needs every member of the type kept by the trimmer, so it is not done here.
        private static object? ParseValue (string text,
            [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers (System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicMethods)] Type type,
            IFormatProvider? formatProvider)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;

            if (type.GetMethod ("Parse", flags, null, [typeof (string), typeof (System.Globalization.NumberStyles), typeof (IFormatProvider)], null) is { } with_styles)
                return with_styles.Invoke (null, [text, System.Globalization.NumberStyles.Any, formatProvider]);

            if (type.GetMethod ("Parse", flags, null, [typeof (string), typeof (IFormatProvider)], null) is { } with_provider)
                return with_provider.Invoke (null, [text, formatProvider]);

            if (type.GetMethod ("Parse", flags, null, [typeof (string)], null) is { } plain)
                return plain.Invoke (null, [text]);

            if (type == typeof (string))
                return text;

            return Convert.ChangeType (text, type, formatProvider ?? System.Globalization.CultureInfo.CurrentCulture);
        }

        // The provider's hints and this layer's enum carry the same numbers where they overlap; anything
        // unrecognised becomes Unknown rather than a cast to an undefined value.
        private static MaskedTextResultHint Translate (System.ComponentModel.MaskedTextResultHint hint)
            => EnumCompat.IsDefined ((MaskedTextResultHint)(int)hint)
                ? (MaskedTextResultHint)(int)hint
                : MaskedTextResultHint.Unknown;

        /// <summary>Raised when user input is rejected by the mask.</summary>
        public event MaskInputRejectedEventHandler? MaskInputRejected;

        /// <summary>Raises the <see cref="MaskInputRejected"/> event.</summary>
        protected virtual void OnMaskInputRejected (MaskInputRejectedEventArgs e) => MaskInputRejected?.Invoke (this, e);

        /// <summary>Raised when type validation completes.</summary>
        public event TypeValidationEventHandler? TypeValidationCompleted;

        /// <summary>Raises the <see cref="TypeValidationCompleted"/> event.</summary>
        protected virtual void OnTypeValidationCompleted (TypeValidationEventArgs e) => TypeValidationCompleted?.Invoke (this, e);
    }

    /// <summary>Specifies how literal characters in the mask are included in the text.</summary>
    public enum MaskFormat
    {
        /// <summary>Only the raw input characters.</summary>
        ExcludePromptAndLiterals = 0,
        /// <summary>Include literal characters but not the prompt character.</summary>
        IncludeLiterals = 2,
        /// <summary>Include prompt characters but not literal characters.</summary>
        IncludePrompt = 1,
        /// <summary>Include both prompt and literal characters.</summary>
        IncludePromptAndLiterals = 3,
    }

    /// <summary>Provides data for the MaskInputRejected event.</summary>
    public class MaskInputRejectedEventArgs : EventArgs
    {
        /// <summary>Initializes a new instance of MaskInputRejectedEventArgs.</summary>
        public MaskInputRejectedEventArgs (int position, MaskedTextResultHint rejectionHint)
        {
            Position = position;
            RejectionHint = rejectionHint;
        }

        /// <summary>Gets the position of the rejected input.</summary>
        public int Position { get; }

        /// <summary>Gets the hint describing why the input was rejected.</summary>
        public MaskedTextResultHint RejectionHint { get; }
    }

    /// <summary>Provides data for the TypeValidationCompleted event.</summary>
    public class TypeValidationEventArgs : EventArgs
    {
        /// <summary>Initializes a new instance of TypeValidationEventArgs.</summary>
        public TypeValidationEventArgs (Type? validatingType, bool isValidInput, object? returnValue, string message)
        {
            ValidatingType = validatingType;
            IsValidInput = isValidInput;
            ReturnValue = returnValue;
            Message = message;
        }

        /// <summary>Gets the type that was validated.</summary>
        public Type? ValidatingType { get; }

        /// <summary>Gets whether the text was valid for the type.</summary>
        public bool IsValidInput { get; }

        /// <summary>Gets or sets whether this event should be cancelled.</summary>
        public bool Cancel { get; set; }

        /// <summary>Gets the validated value, or null if validation failed.</summary>
        public object? ReturnValue { get; }

        /// <summary>Gets a message describing the validation result.</summary>
        public string Message { get; }
    }

    /// <summary>Provides hints about why masked text input was rejected.</summary>
    public enum MaskedTextResultHint
    {
        /// <summary>Operation succeeded.</summary>
        Success = 1,
        /// <summary>Side effect — a prompt character was moved.</summary>
        SideEffectNoCharacterAdded = -1,
        /// <summary>No character was shifted.</summary>
        NoCharacterShifted = -2,
        /// <summary>Unknown.</summary>
        Unknown = -256,
        /// <summary>Character is not an ASCII character and AsciiOnly is true.</summary>
        AsciiCharacterExpected = -55,
        /// <summary>Character does not match the mask.</summary>
        DigitExpected = -57,
        /// <summary>Letter expected but not provided.</summary>
        LetterExpected = -56,
        /// <summary>Alphanumeric character expected.</summary>
        AlphanumericCharacterExpected = -54,
        /// <summary>Sign expected.</summary>
        SignedDigitExpected = -53,
        /// <summary>Position is not editable.</summary>
        UnavailableEditPosition = -52,
        /// <summary>The input falls outside the valid input range.</summary>
        PositionOutOfRange = -51,
    }
}
