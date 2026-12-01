using System.Collections.Generic;
using System.ComponentModel;
using Majorsilence.Forms.Layout;

namespace Majorsilence.Forms
{
    // Class and id selectors in theme CSS (Button.primary, .danger, #saveButton).
    //
    // A rule on a control type sets a type-level style every instance reads through to. That cannot say "this button, not that one",
    // so a control that a class or id rule matches reads its style through one more ControlStyle, built for it and for the state it
    // is in: chained to the state style CurrentStyle would otherwise hand out, with the matching rules' declarations applied in
    // specificity order (ties: the rule on the nearer type-level style, then the later rule), then the values the application set
    // on the control's own styles copied on top, since an explicit per-control value outranks every rule. Whatever no rule sets
    // reads through to the state style, so everything else about the control is what it was.
    //
    // The style is built when first needed and again when something it was built from changes -- the applied stylesheet, the theme's
    // tokens, the control's classes, its Name, its own styles -- which is noticed where the style is read, as transitions are: no
    // registry of live controls. A control with no classes whose Name no rule mentions pays one hash lookup, and an application whose
    // stylesheets have no class or id selectors pays one static read.
    public partial class Control
    {
        private static readonly int s_styleCascadeProperty = PropertyStore.CreateKey ();

        private sealed class CascadeEntry
        {
            public ControlStyle State = null!;          // the state style this is the cascade for
            public ThemeScope? Scope;                   // and the scope it was read under
            public ControlStyle? Style;                 // the style built, or null when no class or id rule matches
            public ThemeSelectorCascade? Cascade;
            public int Stamp;
            public int ClassVersion;
            public string Name = string.Empty;
            public ControlStyle[] InstanceStyles = Array.Empty<ControlStyle> ();   // the control's own styles in the state style's chain, nearest first
            public int InstanceVersion;
        }

        private sealed class StyleCascadeState
        {
            public ControlStyleClassCollection? Classes;
            public readonly List<CascadeEntry> Entries = new (2);
        }

        private struct CascadeMatch
        {
            public ThemeStyleSheet.ControlRule Rule;
            public ThemeCssSpecificity Specificity;
            public int Depth;
            public int Order;
        }

        /// <summary>
        /// The control's style classes: the names a CSS theme's class selectors match (<c>Button.primary { ... }</c>,
        /// <c>.danger:hover { ... }</c>). Adding, removing or toggling a class restyles the control. <see cref="CssClass"/> is the same
        /// set as one space-separated string.
        /// </summary>
        /// <remarks>An id selector (<c>#saveButton</c>) needs nothing set here: it matches <see cref="Name"/>.</remarks>
        [Browsable (false)]
        [DesignerSerializationVisibility (DesignerSerializationVisibility.Hidden)]
        public ControlStyleClassCollection StyleClasses {
            get {
                var cascade = GetStyleCascadeState (create: true)!;
                return cascade.Classes ??= new ControlStyleClassCollection (this);
            }
        }

        /// <summary>
        /// The control's style classes as one string, separated by spaces (<c>"primary large"</c>) -- the form a designer or a property
        /// grid edits. Empty when the control has none. Setting it replaces <see cref="StyleClasses"/>.
        /// </summary>
        [DefaultValue ("")]
        public string CssClass {
            get => GetStyleCascadeState (create: false)?.Classes is { Count: > 0 } classes ? classes.ToString () : string.Empty;
            set {
                if (string.IsNullOrWhiteSpace (value) && GetStyleCascadeState (create: false)?.Classes is null)
                    return;

                StyleClasses.SetFromString (value);
            }
        }

        private StyleCascadeState? GetStyleCascadeState (bool create)
        {
            if (Properties.GetObject (s_styleCascadeProperty) is StyleCascadeState state)
                return state;

            if (!create)
                return null;

            state = new StyleCascadeState ();
            Properties.SetObject (s_styleCascadeProperty, state);
            return state;
        }

        internal void OnStyleClassesChanged ()
        {
            if (Created)
                Invalidate ();
        }

        // The state style behind a style CurrentStyle handed out: through a transition's in-between style, then through the style
        // built for class and id rules.
        private ControlStyle StateStyleOf (ControlStyle style)
        {
            var target = TransitionTargetOf (style);

            if (Theme.SelectorRulesInUse && Properties.GetObject (s_styleCascadeProperty) is StyleCascadeState state)
                foreach (var entry in state.Entries)
                    if (ReferenceEquals (entry.Style, target))
                        return entry.State;

            return target;
        }

        // The style to read for the state style `state`: the one built from the class and id rules that match this control, or
        // `state` itself when none do.
        private ControlStyle ApplyStyleCascade (ControlStyle state)
        {
            if (!Theme.SelectorRulesInUse)
                return state;

            var scope = ThemeScope.Current;
            var cascade = scope is null ? Theme.SelectorCascade : scope.SelectorCascade;

            if (cascade is null)
                return state;

            var cascadeState = Properties.GetObject (s_styleCascadeProperty) as StyleCascadeState;
            var classes = cascadeState?.Classes;
            var name = Name;

            if (!cascade.MayMatch (name, classes))
                return state;

            cascadeState ??= GetStyleCascadeState (create: true)!;

            CascadeEntry? entry = null;

            foreach (var candidate in cascadeState.Entries)
                if (ReferenceEquals (candidate.State, state) && ReferenceEquals (candidate.Scope, scope)) {
                    entry = candidate;
                    break;
                }

            if (entry is null) {
                entry = new CascadeEntry { State = state, Scope = scope, InstanceStyles = InstanceStylesIn (state) };
                cascadeState.Entries.Add (entry);
            }

            var instanceVersion = 0;
            foreach (var own in entry.InstanceStyles)
                instanceVersion += own.EditVersion;

            var classVersion = classes?.Version ?? 0;

            if (ReferenceEquals (entry.Cascade, cascade) && entry.Stamp == Theme.CascadeStamp && entry.ClassVersion == classVersion
                && entry.InstanceVersion == instanceVersion && string.Equals (entry.Name, name, StringComparison.Ordinal))
                return entry.Style ?? state;

            var previous = entry.Style;

            entry.Cascade = cascade;
            entry.Stamp = Theme.CascadeStamp;
            entry.ClassVersion = classVersion;
            entry.InstanceVersion = instanceVersion;
            entry.Name = name;
            entry.Style = BuildCascadeStyle (cascade, state, entry.InstanceStyles, name, classes);

            // The in-between style a transition made for the style just replaced is no use to the new one. A loop, not RemoveAll
            // with a lambda: a lambda capturing a local of this method would allocate its closure on every call, which is every
            // read of CurrentStyle by every control.
            if (previous is not null && Properties.GetObject (s_styleTransitionProperty) is StyleTransitionState transition)
                for (var i = transition.Blends.Count - 1; i >= 0; i--)
                    if (ReferenceEquals (transition.Blends[i].Key, previous))
                        transition.Blends.RemoveAt (i);

            return entry.Style ?? state;
        }

        // The control's own styles among `state` and its ancestors, nearest first.
        private ControlStyle[] InstanceStylesIn (ControlStyle state)
        {
            var found = new List<ControlStyle> (3);

            for (var style = state; style is not null; style = style._parent)
                if (ReferenceEquals (style, Style) || ReferenceEquals (style, StyleHover) || ReferenceEquals (style, StyleActive)
                    || ReferenceEquals (style, StyleDisabled) || ReferenceEquals (style, StyleFocus) || ReferenceEquals (style, StyleFocusVisible))
                    found.Add (style);

            return found.ToArray ();
        }

        private static int DepthIn (ControlStyle chain, ControlStyle target)
        {
            var depth = 0;

            for (var style = chain; style is not null; style = style._parent, depth++)
                if (ReferenceEquals (style, target))
                    return depth;

            return -1;
        }

        private ControlStyle? BuildCascadeStyle (ThemeSelectorCascade cascade, ControlStyle state, ControlStyle[] instanceStyles, string name, ControlStyleClassCollection? classes)
        {
            var current = ReferenceEquals (state, Style) ? ThemeCssState.Normal
                : ReferenceEquals (state, StyleDisabled) ? ThemeCssState.Disabled
                : ReferenceEquals (state, StyleHover) ? ThemeCssState.Hover
                : ReferenceEquals (state, StyleActive) ? ThemeCssState.Active
                : ReferenceEquals (state, StyleFocusVisible) ? ThemeCssState.FocusVisible
                : ReferenceEquals (state, StyleFocus) ? ThemeCssState.Focus
                : ThemeCssState.Normal;

            List<CascadeMatch>? matches = null;
            var matched = false;
            var rules = cascade.Rules;

            for (var i = 0; i < rules.Length; i++) {
                var rule = rules[i];
                var model = rule.Model;
                var ruleState = model.State;

                // :focus-visible is a kind of :focus, so a :focus rule holds there too.
                if (ruleState != ThemeCssState.Normal && ruleState != current && !(ruleState == ThemeCssState.Focus && current == ThemeCssState.FocusVisible))
                    continue;

                var depth = 0;

                if (!rule.HasClassOrId) {
                    // A state rule on a control type matches where it already applies: where its type-level style is in the chain.
                    depth = DepthIn (state, rule.GetTargetStyle ());
                    if (depth < 0)
                        continue;
                } else {
                    if (model.Id is { } id && !string.Equals (id, name, StringComparison.Ordinal))
                        continue;

                    var hasAll = true;
                    for (var c = 0; c < model.Classes.Count && hasAll; c++)
                        hasAll = classes is not null && classes.Contains (model.Classes[c]);
                    if (!hasAll)
                        continue;

                    if (model.HasTypeSelector) {
                        // 'Button.primary' matches the controls 'Button' styles: those whose style chain runs through its style.
                        var typeStyle = rule.Selector.GetStyle ();
                        depth = DepthIn (state, rule.GetTargetStyle ());
                        if (depth < 0)
                            depth = DepthIn (state, typeStyle);
                        if (depth < 0) {
                            if (DepthIn (Style, typeStyle) < 0)
                                continue;
                            depth = int.MaxValue;
                        }
                    }

                    matched = true;
                }

                (matches ??= new List<CascadeMatch> ()).Add (new CascadeMatch { Rule = rule, Specificity = model.Specificity, Depth = depth, Order = i });
            }

            if (!matched)
                return null;

            // Least important first, so the most important is applied last and wins.
            matches!.Sort (static (a, b) => {
                var bySpecificity = a.Specificity.CompareTo (b.Specificity);
                if (bySpecificity != 0)
                    return bySpecificity;
                if (a.Depth != b.Depth)
                    return b.Depth.CompareTo (a.Depth);
                return a.Order.CompareTo (b.Order);
            });

            var style = new ControlStyle (state);

            foreach (var match in matches)
                match.Rule.Apply (style);

            for (var i = instanceStyles.Length - 1; i >= 0; i--)
                instanceStyles[i].CopyOwnValuesTo (style);

            return style;
        }
    }
}
