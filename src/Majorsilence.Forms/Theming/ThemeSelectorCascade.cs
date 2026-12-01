using System.Collections.Generic;

namespace Majorsilence.Forms
{
    // The rules of an applied stylesheet chain that a control with classes or an id has to be matched against: every class and id
    // rule, plus the state rules on control types (Button:hover), which can outrank a class rule and so have to take part in the
    // same ordering. Rules on a type alone (Button) are less specific than any class or id rule and stay where they have always
    // been, on the type-level styles underneath. Immutable; a new one is built each time a chain is applied, so a control can tell
    // by reference that what it matched is out of date. See Control.StyleCascade.
    internal sealed class ThemeSelectorCascade
    {
        private readonly HashSet<string> ids = new (StringComparer.Ordinal);

        private ThemeSelectorCascade (ThemeStyleSheet.ControlRule[] rules)
        {
            Rules = rules;

            foreach (var rule in rules)
                if (rule.Model.Id is { } id)
                    ids.Add (id);
        }

        // In cascade order: the chain's sheets base first, each sheet's rules in source order.
        public ThemeStyleSheet.ControlRule[] Rules { get; }

        // Null when the chain has no class or id rule, which is every stylesheet written before they existed.
        public static ThemeSelectorCascade? Build (IReadOnlyList<ThemeStyleSheet> chain)
        {
            var any = false;

            foreach (var sheet in chain)
                foreach (var rule in sheet.AllControlRules)
                    if (rule.HasClassOrId) {
                        any = true;
                        break;
                    }

            if (!any)
                return null;

            var rules = new List<ThemeStyleSheet.ControlRule> ();

            foreach (var sheet in chain)
                foreach (var rule in sheet.AllControlRules)
                    if (rule.HasClassOrId || (rule.Part is null && rule.Model.State != ThemeCssState.Normal))
                        rules.Add (rule);

            return new ThemeSelectorCascade (rules.ToArray ());
        }

        // Whether a control with this name and these classes could match any rule; false is the answer for nearly every control,
        // and is all such a control pays.
        public bool MayMatch (string name, ControlStyleClassCollection? classes)
            => classes is { Count: > 0 } || (name.Length > 0 && ids.Contains (name));
    }
}
