using System;
using System.Linq;
using SkiaSharp;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Class and id selectors in theme CSS (docs/theming-selectors-plan.md): what parses, what the model reports, which controls a rule
    // matches, which rule wins, and that a stylesheet without them behaves as it always has. Every assertion reads resolved style
    // values, never pixels.
    [Collection ("Headless")]
    public class ThemeCssClassAndIdSelectorTests : IDisposable
    {
        private static readonly SKColor Red = new (255, 0, 0);
        private static readonly SKColor Green = new (0, 128, 0);
        private static readonly SKColor Blue = new (0, 0, 255);
        private static readonly SKColor Navy = new (0, 0, 128);

        public ThemeCssClassAndIdSelectorTests () => Theme.SetBuiltInTheme (BuiltInTheme.Light);

        public void Dispose ()
        {
            GC.SuppressFinalize (this);
            Theme.SetBuiltInTheme (BuiltInTheme.Light);
        }

        private static ThemeStyleSheet ParseClean (string css)
        {
            var sheet = ThemeStyleSheet.Parse (css);
            Assert.False (sheet.HasErrors, string.Join ("\n", sheet.Diagnostics));
            return sheet;
        }

        private static string ErrorsOf (string css)
            => string.Join ("\n", ThemeStyleSheet.Parse (css).Diagnostics.Where (d => d.Severity == ThemeCssSeverity.Error).Select (d => d.Message));

        private static void Hover (Control control) => control.RaiseMouseEnter (new MouseEventArgs (MouseButtons.None, 0, 5, 5, System.Drawing.Point.Empty));

        private static SKColor Background (Control control) => control.CurrentStyle.GetBackgroundColor ().ToSKColor ();

        // ---- parsing and the model ------------------------------------------------------------------

        [Fact]
        public void A_compound_selector_reports_its_type_classes_id_and_state ()
        {
            var sheet = ParseClean ("Button.primary.large#saveButton:hover { color: red; }");

            var rule = Assert.Single (sheet.Rules);
            Assert.Equal ("Button", rule.Selector.Name);
            Assert.True (rule.HasTypeSelector);
            Assert.Equal (new[] { "primary", "large" }, rule.Classes);
            Assert.Equal ("saveButton", rule.Id);
            Assert.Equal (ThemeCssState.Hover, rule.State);
            Assert.True (rule.HasClassOrId);
            Assert.StartsWith ("Button.primary.large#saveButton:hover {", rule.ToString ());
        }

        [Fact]
        public void A_selector_without_a_type_targets_any_control ()
        {
            var sheet = ParseClean (".danger { color: red; } #saveButton { color: red; } .danger:active { color: red; }");

            Assert.Equal (3, sheet.RuleCount);
            Assert.All (sheet.Rules, rule => {
                Assert.False (rule.HasTypeSelector);
                Assert.Same (ThemeCssReference.AnyControl, rule.Selector);
            });
            Assert.Equal (new[] { "danger" }, sheet.Rules[0].Classes);
            Assert.Null (sheet.Rules[0].Id);
            Assert.Empty (sheet.Rules[1].Classes);
            Assert.Equal ("saveButton", sheet.Rules[1].Id);
            Assert.Equal (ThemeCssState.Active, sheet.Rules[2].State);
            Assert.DoesNotContain (ThemeCssReference.AnyControl, ThemeCssReference.Selectors);
        }

        [Fact]
        public void Each_selector_of_a_comma_list_keeps_its_own_classes ()
        {
            var sheet = ParseClean ("Button.primary, .danger, Label { color: red; }");

            Assert.Equal (3, sheet.Rules.Count);
            Assert.Equal (new[] { "primary" }, sheet.Rules[0].Classes);
            Assert.Equal (new[] { "danger" }, sheet.Rules[1].Classes);
            Assert.False (sheet.Rules[2].HasClassOrId);
        }

        [Theory]
        [InlineData ("Button", 0, 0, 1)]
        [InlineData ("Button:hover", 0, 1, 1)]
        [InlineData (".primary", 0, 1, 0)]
        [InlineData (".primary:hover", 0, 2, 0)]
        [InlineData ("Button.primary", 0, 1, 1)]
        [InlineData ("Button.primary.large:hover", 0, 3, 1)]
        [InlineData ("#saveButton", 1, 0, 0)]
        [InlineData ("Button.primary#saveButton", 1, 1, 1)]
        [InlineData ("DataGridView::header", 0, 0, 1)]
        public void Specificity_counts_ids_then_classes_and_pseudo_classes_then_types (string selector, int ids, int classes, int types)
        {
            var rule = Assert.Single (ParseClean (selector + " { color: red; }").Rules);

            Assert.Equal (new ThemeCssSpecificity (ids, classes, types), rule.Specificity);
        }

        [Fact]
        public void Specificity_orders_as_css_does ()
        {
            var type = new ThemeCssSpecificity (0, 0, 1);
            var cls = new ThemeCssSpecificity (0, 1, 0);
            var typeHover = new ThemeCssSpecificity (0, 1, 1);
            var manyClasses = new ThemeCssSpecificity (0, 9, 1);
            var id = new ThemeCssSpecificity (1, 0, 0);

            Assert.True (type < cls);
            Assert.True (cls < typeHover);
            Assert.True (typeHover < manyClasses);
            Assert.True (manyClasses < id);
            Assert.Equal ("(0,1,1)", typeHover.ToString ());
            Assert.Equal (typeHover, new ThemeCssSpecificity (0, 1, 1));
        }

        [Theory]
        [InlineData ("Panel .primary { color: red; }", "descendant and combinator selectors are not supported")]
        [InlineData (".toolbar Button { color: red; }", "descendant and combinator selectors are not supported")]
        [InlineData (".toolbar > Button { color: red; }", "descendant and combinator selectors are not supported")]
        [InlineData ("Button #save { color: red; }", "descendant and combinator selectors are not supported")]
        [InlineData ("Button. { color: red; }", "expected a class name after '.'")]
        [InlineData ("Button#a#b { color: red; }", "names two ids")]
        [InlineData ("Button:hover.primary { color: red; }", "put classes and ids before the pseudo-class")]
        [InlineData ("Button.primary:hover:active { color: red; }", "names one pseudo-class")]
        [InlineData ("DataGridView.dense::header { color: red; }", "a part cannot be combined with a class or an id yet")]
        [InlineData ("Buton.primary { color: red; }", "Unknown selector 'Buton'. Did you mean 'Button'?")]
        [InlineData ("Form.dialog { color: red; }", "Form is not a control")]
        [InlineData ("TextBox.wide:hover { color: red; }", "'TextBox:hover' is not supported")]
        [InlineData (".primary:checked { color: red; }", "the pseudo-classes are ':hover', ':active', ':disabled', ':focus' and ':focus-visible'")]
        [InlineData (".primary { colour: red; }", "Unknown property 'colour'")]
        [InlineData (".primary[data-x] { color: red; }", "attribute selectors are not supported")]
        public void What_is_outside_the_subset_is_an_error_that_says_so (string css, string expected)
        {
            var sheet = ThemeStyleSheet.Parse (css);

            Assert.Contains (expected, ErrorsOf (css));
            Assert.DoesNotContain (sheet.Rules, r => r.HasClassOrId && r.Declarations.Any (d => d.Property == "color"));
        }

        [Fact]
        public void A_class_can_be_put_on_every_selector_that_names_a_control ()
        {
            // The other selectors (windows, drop-downs, strips painted by their owner) say so instead of never matching.
            var refused = new System.Collections.Generic.List<string> ();

            foreach (var selector in ThemeCssReference.Selectors) {
                var errors = ErrorsOf ($"{selector.Name}.x {{ color: red; }}");
                if (errors.Length == 0)
                    continue;

                Assert.Contains ("is not a control", errors);
                refused.Add (selector.Name);
            }

            Assert.Contains ("Form", refused);
            Assert.DoesNotContain ("Button", refused);
            Assert.DoesNotContain ("DataGridView", refused);
            Assert.DoesNotContain ("TextBox", refused);
            Assert.DoesNotContain ("Panel", refused);
            Assert.True (refused.Count < ThemeCssReference.Selectors.Count / 2, string.Join (", ", refused));
        }

        // ---- the control API ------------------------------------------------------------------------

        [Fact]
        public void StyleClasses_is_a_set_and_CssClass_is_the_same_set_as_a_string ()
        {
            using var button = new Button ();

            Assert.Equal (string.Empty, button.CssClass);
            Assert.True (button.StyleClasses.Add ("primary"));
            Assert.False (button.StyleClasses.Add ("primary"));
            Assert.True (button.StyleClasses.Toggle ("large"));
            Assert.Equal ("primary large", button.CssClass);
            Assert.False (button.StyleClasses.Toggle ("primary"));
            Assert.False (button.StyleClasses.Contains ("primary"));
            Assert.False (button.StyleClasses.Contains ("Large"));   // case-sensitive, as in CSS

            button.CssClass = "  danger   wide danger ";
            Assert.Equal (new[] { "danger", "wide" }, button.StyleClasses.ToArray ());
            Assert.Equal ("danger wide", button.CssClass);

            button.StyleClasses.Toggle ("wide", present: false);
            Assert.True (button.StyleClasses.Remove ("danger"));
            Assert.False (button.StyleClasses.Remove ("danger"));
            Assert.Empty (button.StyleClasses);

            Assert.Throws<ArgumentException> (() => button.StyleClasses.Add ("two words"));
            Assert.Throws<ArgumentException> (() => button.StyleClasses.Add (""));
        }

        // ---- matching ---------------------------------------------------------------------------------

        [Fact]
        public void A_class_rule_styles_only_the_controls_that_carry_the_class ()
        {
            using var primary = new Button { CssClass = "primary" };
            using var plain = new Button ();
            using var label = new Label { CssClass = "primary" };
            var before = Background (plain);

            Theme.LoadFromCss ("Button.primary { background-color: blue; }");

            Assert.Equal (Blue, Background (primary));
            Assert.Equal (before, Background (plain));
            Assert.Same (plain.Style, plain.CurrentStyle);
            // the type must match as well: a Label is not a Button
            Assert.Same (label.Style, label.CurrentStyle);
            // and the type-level style is not touched, which is what keeps every other button as it was
            Assert.Null (Button.DefaultStyle.StyleSheetRules);
        }

        [Fact]
        public void A_class_rule_without_a_type_reaches_any_control ()
        {
            using var button = new Button { CssClass = "danger" };
            using var label = new Label { CssClass = "danger other" };

            Theme.LoadFromCss (".danger { color: red; }");

            Assert.Equal (Red, button.CurrentStyle.GetForegroundColor ().ToSKColor ());
            Assert.Equal (Red, label.CurrentStyle.GetForegroundColor ().ToSKColor ());
        }

        [Fact]
        public void A_rule_naming_two_classes_needs_both ()
        {
            using var both = new Button { CssClass = "primary large" };
            using var one = new Button { CssClass = "primary" };

            Theme.LoadFromCss (".primary.large { background-color: blue; }");

            Assert.Equal (Blue, Background (both));
            Assert.Same (one.Style, one.CurrentStyle);
        }

        [Fact]
        public void A_typed_class_rule_reaches_types_the_type_rule_styles ()
        {
            // CheckedListBox has no selector of its own; ListBox's rule styles it, so ListBox.x matches it too.
            using var derived = new CheckedListBox { CssClass = "x" };

            Theme.LoadFromCss ("ListBox.x { background-color: blue; }");

            Assert.Equal (Blue, Background (derived));
        }

        [Fact]
        public void An_id_rule_matches_the_control_name ()
        {
            using var save = new Button { Name = "btnSave" };
            using var cancel = new Button { Name = "btnCancel" };
            using var differentCase = new Button { Name = "btnsave" };

            Theme.LoadFromCss ("#btnSave { background-color: blue; }");

            Assert.Equal (Blue, Background (save));
            Assert.Same (cancel.Style, cancel.CurrentStyle);
            Assert.Same (differentCase.Style, differentCase.CurrentStyle);

            // a rename is followed the next time the style is read
            cancel.Name = "btnSave";
            save.Name = "btnOther";
            Assert.Equal (Blue, Background (cancel));
            Assert.Same (save.Style, save.CurrentStyle);
        }

        [Fact]
        public void Changing_the_classes_restyles_the_control ()
        {
            using var button = new Button ();
            Theme.LoadFromCss (".primary { background-color: blue; } .danger { background-color: red; }");
            var plain = Background (button);

            button.StyleClasses.Add ("primary");
            Assert.Equal (Blue, Background (button));

            button.StyleClasses.Toggle ("primary");
            button.StyleClasses.Add ("danger");
            Assert.Equal (Red, Background (button));

            button.CssClass = "";
            Assert.Equal (plain, Background (button));
            Assert.Same (button.Style, button.CurrentStyle);
        }

        [Fact]
        public void A_state_rule_applies_only_in_its_state_and_the_base_rule_still_holds_there ()
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (".primary { background-color: blue; color: red; } .primary:hover { background-color: navy; }");

            Assert.Equal (Blue, Background (button));

            Hover (button);
            Assert.Equal (Navy, Background (button));
            // what :hover does not set comes from the base class rule, not from the type's hover style
            Assert.Equal (Red, button.CurrentStyle.GetForegroundColor ().ToSKColor ());

            button.RaiseMouseLeave (EventArgs.Empty);
            Assert.Equal (Blue, Background (button));
        }

        [Fact]
        public void What_a_class_rule_does_not_set_reads_through_to_the_type_rule ()
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss ("Button { border-radius: 7px; color: red; } .primary { background-color: blue; }");

            Assert.Equal (Blue, Background (button));
            Assert.Equal (7, button.CurrentStyle.Border.GetTopLeftRadius ());
            Assert.Equal (Red, button.CurrentStyle.GetForegroundColor ().ToSKColor ());
        }

        // ---- specificity and cascade order ------------------------------------------------------------

        [Theory]
        [InlineData ("Button { background-color: red; } .primary { background-color: blue; }")]
        [InlineData (".primary { background-color: blue; } Button { background-color: red; }")]
        public void A_class_rule_beats_a_type_rule_in_either_order (string css)
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (css);

            Assert.Equal (Blue, Background (button));
        }

        [Theory]
        [InlineData ("Button:hover { background-color: red; } .primary { background-color: blue; }")]
        [InlineData (".primary { background-color: blue; } Button:hover { background-color: red; }")]
        public void A_type_state_rule_beats_a_bare_class_rule_while_in_the_state (string css)
        {
            // (0,1,1) against (0,1,0), exactly as in a browser.
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (css);

            Assert.Equal (Blue, Background (button));
            Hover (button);
            Assert.Equal (Red, Background (button));
        }

        [Theory]
        [InlineData (".primary:hover { background-color: blue; } Button:hover { background-color: red; }")]
        [InlineData ("Button:hover { background-color: red; } .primary:hover { background-color: blue; }")]
        public void A_class_state_rule_beats_a_type_state_rule (string css)
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (css);

            Hover (button);
            Assert.Equal (Blue, Background (button));
        }

        [Theory]
        [InlineData ("#btnSave { background-color: green; } Button.primary.large:hover { background-color: red; } .primary { background-color: blue; }")]
        [InlineData (".primary { background-color: blue; } Button.primary.large:hover { background-color: red; } #btnSave { background-color: green; }")]
        public void An_id_rule_beats_any_number_of_classes (string css)
        {
            using var button = new Button { Name = "btnSave", CssClass = "primary large" };
            Theme.LoadFromCss (css);

            Assert.Equal (Green, Background (button));
            Hover (button);
            Assert.Equal (Green, Background (button));
        }

        [Fact]
        public void More_classes_beat_fewer_and_equal_specificity_goes_to_the_later_rule ()
        {
            using var button = new Button { CssClass = "primary large" };

            Theme.LoadFromCss (".primary.large { background-color: green; } .primary { background-color: blue; } .large { background-color: red; }");
            Assert.Equal (Green, Background (button));

            Theme.LoadFromCss (".primary { background-color: blue; } .large { background-color: red; }");
            Assert.Equal (Red, Background (button));

            Theme.LoadFromCss (".large { background-color: red; } .primary { background-color: blue; }");
            Assert.Equal (Blue, Background (button));
        }

        [Fact]
        public void A_value_set_on_the_control_itself_beats_every_rule_whenever_it_is_set ()
        {
            using var button = new Button { Name = "btnSave", CssClass = "primary" };
            Theme.LoadFromCss ("#btnSave { background-color: blue; color: red; }");
            Assert.Equal (Blue, Background (button));

            button.Style.BackgroundPaintColor = Green.ToDrawingColor ();
            Assert.Equal (Green, Background (button));
            Assert.Equal (Red, button.CurrentStyle.GetForegroundColor ().ToSKColor ());

            button.Style.BackgroundColor = null;
            Assert.Equal (Blue, Background (button));
        }

        // ---- the rest of the theme still works with them ------------------------------------------------

        [Fact]
        public void A_rule_variable_is_scoped_to_its_selector_and_a_state_rule_can_override_it ()
        {
            using var primary = new Button { CssClass = "primary" };
            using var danger = new Button { CssClass = "danger" };
            Theme.LoadFromCss (@"
                .primary { --bg: blue; background-color: var(--bg); }
                .primary:hover { --bg: navy; }
                .danger { --bg: red; background-color: var(--bg); }");

            Assert.Equal (Blue, Background (primary));
            Assert.Equal (Red, Background (danger));

            Hover (primary);
            Assert.Equal (Navy, Background (primary));
        }

        [Fact]
        public void A_token_a_class_rule_reads_stays_live ()
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (":root { --accent-color: blue; } .primary { background-color: var(--accent-color); }");
            Assert.Equal (Blue, Background (button));

            Theme.AccentColor = Red.ToDrawingColor ();
            Assert.Equal (Red, Background (button));
        }

        [Fact]
        public void Applying_another_sheet_or_a_built_in_theme_removes_the_class_rules ()
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (".primary { background-color: blue; }");
            Assert.Equal (Blue, Background (button));

            Theme.LoadFromCss ("Label { color: red; }");
            Assert.Same (button.Style, button.CurrentStyle);

            Theme.LoadFromCss (".primary { background-color: blue; }");
            Assert.Equal (Blue, Background (button));

            Theme.SetBuiltInTheme (BuiltInTheme.Light);
            Assert.Same (button.Style, button.CurrentStyle);
        }

        [Fact]
        public void A_scope_with_its_own_sheet_uses_its_own_class_rules ()
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (".primary { background-color: blue; }");

            var scope = new ThemeScope ();
            scope.LoadFromCss (".primary { background-color: red; }");

            Assert.Equal (Blue, Background (button));
            using (scope.Enter ())
                Assert.Equal (Red, Background (button));
            Assert.Equal (Blue, Background (button));
        }

        [Fact]
        public void A_media_query_switches_class_rules_with_the_colour_scheme ()
        {
            using var button = new Button { CssClass = "primary" };
            var scheme = Theme.ColorScheme;

            try {
                Theme.ColorScheme = ThemeColorScheme.Light;
                Theme.LoadFromCss (".primary { background-color: blue; } @media (prefers-color-scheme: dark) { .primary { background-color: navy; } }");
                Assert.Equal (Blue, Background (button));

                Theme.ColorScheme = ThemeColorScheme.Dark;
                Assert.Equal (Navy, Background (button));
            } finally {
                Theme.ColorScheme = scheme;
            }
        }

        [Fact]
        public void A_class_rule_can_carry_a_transition ()
        {
            using var button = new Button { CssClass = "primary" };
            Theme.LoadFromCss (".primary { transition: background-color 150ms; }");

            Assert.True (button.CurrentStyle.GetTransition ()!.TryGetTiming ("background-color", out var duration, out _, out _));
            Assert.Equal (TimeSpan.FromMilliseconds (150), duration);
        }

        // ---- no regression ------------------------------------------------------------------------------

        private const string TypeOnlySheet = @"
            :root { --accent-color: #1e90ff; }
            Button { background-color: #102030; border-radius: 4px; color: white; }
            Button:hover { background-color: var(--accent-color); }
            Button:disabled { color: gray; }
            TextBox:focus { border-color: var(--accent-color); }
            DataGridView::header { background-color: #222222; }
            Label, GroupBox { color: #334455; }";

        [Fact]
        public void A_sheet_without_classes_or_ids_parses_to_the_same_rules_all_on_type_level_styles ()
        {
            var sheet = ParseClean (TypeOnlySheet);

            Assert.Equal (7, sheet.RuleCount);
            Assert.Equal (sheet.Rules.Count, sheet.ControlRules.Count);
            Assert.Same (sheet.AllControlRules, sheet.ControlRules);
            Assert.All (sheet.Rules, rule => {
                Assert.False (rule.HasClassOrId);
                Assert.True (rule.HasTypeSelector);
                Assert.Empty (rule.Classes);
                Assert.Null (rule.Id);
            });
            Assert.Equal (new[] { "Button", "Button", "Button", "TextBox", "DataGridView", "Label", "GroupBox" }, sheet.Rules.Select (r => r.Selector.Name));
            Assert.StartsWith ("Button:hover {", sheet.Rules[1].ToString ());
            Assert.StartsWith ("DataGridView::header {", sheet.Rules[4].ToString ());
        }

        [Fact]
        public void A_sheet_without_classes_or_ids_builds_nothing_per_control ()
        {
            using var named = new Button { Name = "btnSave", CssClass = "primary" };
            using var plain = new Button ();

            Theme.LoadFromCss (TypeOnlySheet);

            Assert.Null (Theme.SelectorCascade);
            // the controls read the very styles they always have, classes and name or not
            Assert.Same (named.Style, named.CurrentStyle);
            Assert.Same (plain.Style, plain.CurrentStyle);
            Assert.Equal (new SKColor (0x10, 0x20, 0x30), Background (named));
            Assert.Equal (4, named.CurrentStyle.Border.GetTopLeftRadius ());

            Hover (named);
            Assert.Same (named.StyleHover, named.CurrentStyle);
            Assert.Equal (new SKColor (0x1e, 0x90, 0xff), Background (named));
        }

        [Fact]
        public void Class_rules_in_a_sheet_leave_its_type_rules_and_unclassed_controls_as_they_were ()
        {
            using var plain = new Button ();
            using var named = new Button { Name = "btnOther" };

            Theme.LoadFromCss (TypeOnlySheet);
            var background = Background (plain);
            var radius = plain.CurrentStyle.Border.GetTopLeftRadius ();
            var foreground = plain.CurrentStyle.GetForegroundColor ();
            var labelColor = Label.DefaultStyle.GetForegroundColor ();

            Theme.LoadFromCss (TypeOnlySheet + " .primary { background-color: red; } #btnSave { color: red; } Button.primary:hover { background-color: green; }");

            Assert.Same (plain.Style, plain.CurrentStyle);
            Assert.Same (named.Style, named.CurrentStyle);
            Assert.Equal (background, Background (plain));
            Assert.Equal (radius, plain.CurrentStyle.Border.GetTopLeftRadius ());
            Assert.Equal (foreground, plain.CurrentStyle.GetForegroundColor ());
            Assert.Equal (labelColor, Label.DefaultStyle.GetForegroundColor ());

            Hover (plain);
            Assert.Same (plain.StyleHover, plain.CurrentStyle);
            Assert.Equal (new SKColor (0x1e, 0x90, 0xff), Background (plain));
        }

        [Fact]
        public void A_classed_control_keeps_its_types_built_in_hover_look_when_only_a_type_rule_sets_the_property ()
        {
            // The class rule sets something else, so the hover look must be what an unclassed button shows.
            using var classed = new Button { CssClass = "wide" };
            using var plain = new Button ();
            Theme.LoadFromCss ("Button { background-color: #102030; } .wide { border-radius: 9px; }");

            Hover (classed);
            Hover (plain);

            Assert.Equal (Background (plain), Background (classed));
            Assert.Equal (9, classed.CurrentStyle.Border.GetTopLeftRadius ());
        }
    }
}
