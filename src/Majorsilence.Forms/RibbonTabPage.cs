using System.Drawing;

namespace Majorsilence.Forms
{
    /// <summary>
    /// Represents a RibbonTabPage used in a Ribbon control.
    /// </summary>
    public class RibbonTabPage
    {
        /// <summary>
        /// Initializes a new instance of the RibbonTabPage class.
        /// </summary>
        internal RibbonTabPage (string text, Ribbon owner)
        {
            Groups = new RibbonItemGroupCollection (this);
            TabStripItem = new TabStripItem (text);
            Owner = owner;
        }

        // This is the bounds for the tab page.
        internal Rectangle Bounds { get; private set; }

        /// <summary>
        /// Gets the collection of ribbon item groups contained by this tab page.
        /// </summary>
        public RibbonItemGroupCollection Groups { get; }

        // True when any group on this page has a caption. Every group then leaves room for one, so
        // the items of a captioned group and an uncaptioned one beside it still line up.
        internal bool HasGroupCaptions => Groups.Any (g => !string.IsNullOrWhiteSpace (g.Text));

        // The width of the overflow button at the right-hand end of a page whose groups do not all
        // fit, in logical units.
        internal const int OverflowButtonWidth = 20;

        // True when some of this page's groups did not fit at the last layout.
        internal bool HasOverflow { get; private set; }

        // Lays out each group. The groups that do not fit in the page's width are left out, from the
        // right-hand end, and marked overflowed; the ribbon then offers their commands from a menu.
        internal void LayoutItems ()
        {
            var groups = Groups.ToList ();
            var widths = groups.Select (g => g.GetPreferredSize (Size.Empty).Width).ToList ();
            var available = Bounds.Width;
            var shown = groups.Count;

            if (widths.Sum () > available) {
                // Room for the button comes out of what the groups have.
                available = Math.Max (available - OverflowButtonWidth, 0);

                var used = 0;

                for (shown = 0; shown < groups.Count && used + widths[shown] <= available; shown++)
                    used += widths[shown];
            }

            for (var i = 0; i < groups.Count; i++)
                groups[i].IsOverflowed = i >= shown;

            HasOverflow = shown < groups.Count;

            StackLayoutEngine.HorizontalExpand.Layout (
                new Rectangle (Bounds.Left, Bounds.Top, available, Bounds.Height),
                groups.Take (shown).Cast<ILayoutable> ());
        }

        // The ribbon that contains this page.
        internal Ribbon Owner { get; set; }

        /// <summary>
        /// Gets a value indicating this RibbonTabPage is currently selected. 
        /// </summary>
        public bool Selected { get; internal set; }

        /// <summary>
        /// Sets the bounding box of the tab page. This is internal API and should not be called.
        /// </summary>
        public void SetBounds (int x, int y, int width, int height)
        {
            Bounds = new Rectangle (x, y, width, height);
        }

        // The TabStripItem that accompanies this RibbonTabPage.
        internal TabStripItem TabStripItem { get; }

        /// <summary>
        /// Get or sets the text of this RibbonTabPage's tab.
        /// </summary>
        public string Text {
            get => TabStripItem.Text;
            set => TabStripItem.Text = value;
        }
    }
}
