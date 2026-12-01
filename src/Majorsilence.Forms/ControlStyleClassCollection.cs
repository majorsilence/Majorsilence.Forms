using System.Collections;
using System.Collections.Generic;

namespace Majorsilence.Forms
{
    /// <summary>
    /// The style classes of a control (<see cref="Control.StyleClasses"/>): the names a CSS theme's class selectors match, as in
    /// <c>Button.primary { ... }</c> or <c>.danger { ... }</c>. A set -- a name is in it once -- that keeps the order names were
    /// added in. Names are case-sensitive, as CSS class names are, and cannot be empty or contain white space. Changing the set
    /// restyles the control.
    /// </summary>
    public sealed class ControlStyleClassCollection : IReadOnlyCollection<string>
    {
        private readonly Control owner;
        private readonly List<string> names = new (2);

        internal ControlStyleClassCollection (Control owner) => this.owner = owner;

        // Moves on with every change, so the control can tell its class rules need matching again.
        internal int Version { get; private set; }

        /// <summary>How many classes the control has.</summary>
        public int Count => names.Count;

        /// <summary>Whether the control has the class <paramref name="name"/>.</summary>
        public bool Contains (string name)
        {
            // An index loop: this runs for every class rule when a control's style is matched.
            for (var i = 0; i < names.Count; i++)
                if (string.Equals (names[i], name, StringComparison.Ordinal))
                    return true;

            return false;
        }

        /// <summary>Adds a class. Returns false when the control already has it.</summary>
        /// <exception cref="ArgumentException"><paramref name="name"/> is empty or contains white space.</exception>
        public bool Add (string name)
        {
            Validate (name);

            if (Contains (name))
                return false;

            names.Add (name);
            Changed ();
            return true;
        }

        /// <summary>Removes a class. Returns false when the control did not have it.</summary>
        public bool Remove (string name)
        {
            if (name is null || !names.Remove (name))
                return false;

            Changed ();
            return true;
        }

        /// <summary>Adds the class when the control does not have it and removes it when it does. Returns whether the control has it afterwards.</summary>
        /// <exception cref="ArgumentException"><paramref name="name"/> is empty or contains white space.</exception>
        public bool Toggle (string name)
        {
            if (Remove (name))
                return false;

            Add (name);
            return true;
        }

        /// <summary>Adds or removes the class so that the control has it exactly when <paramref name="present"/> is true.</summary>
        /// <exception cref="ArgumentException"><paramref name="name"/> is empty or contains white space.</exception>
        public void Toggle (string name, bool present)
        {
            if (present)
                Add (name);
            else
                Remove (name);
        }

        /// <summary>Removes every class.</summary>
        public void Clear ()
        {
            if (names.Count == 0)
                return;

            names.Clear ();
            Changed ();
        }

        // Replaces the set with the white-space separated names in `value`: Control.CssClass.
        internal void SetFromString (string? value)
        {
            var parts = (value ?? string.Empty).Split ((char[]?) null, StringSplitOptions.RemoveEmptyEntries);
            var replacement = new List<string> (parts.Length);

            foreach (var part in parts)
                if (!replacement.Contains (part))
                    replacement.Add (part);

            if (replacement.Count == names.Count) {
                var same = true;
                for (var i = 0; i < names.Count && same; i++)
                    same = string.Equals (names[i], replacement[i], StringComparison.Ordinal);
                if (same)
                    return;
            }

            names.Clear ();
            names.AddRange (replacement);
            Changed ();
        }

        private static void Validate (string name)
        {
            Guard.ThrowIfNull (name);

            if (name.Length == 0)
                throw new ArgumentException ("A style class name cannot be empty.", nameof (name));

            foreach (var c in name)
                if (char.IsWhiteSpace (c))
                    throw new ArgumentException ($"'{name}' is not one style class name: names cannot contain white space. Add each class separately, or set Control.CssClass.", nameof (name));
        }

        private void Changed ()
        {
            Version++;
            owner.OnStyleClassesChanged ();
        }

        /// <summary>Enumerates the classes in the order they were added.</summary>
        public List<string>.Enumerator GetEnumerator () => names.GetEnumerator ();

        IEnumerator<string> IEnumerable<string>.GetEnumerator () => names.GetEnumerator ();

        IEnumerator IEnumerable.GetEnumerator () => names.GetEnumerator ();

        /// <summary>The classes separated by spaces, as <see cref="Control.CssClass"/> reports them.</summary>
        public override string ToString () => string.Join (" ", names);
    }
}
