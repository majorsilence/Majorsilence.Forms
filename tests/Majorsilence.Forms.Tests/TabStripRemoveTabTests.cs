using System.Drawing;
using Majorsilence.Forms.Headless;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    /// <summary>
    /// Removing a tab must leave the selection on the tab it was on. The collection only corrected
    /// the selected index when the selected tab itself was removed, so removing an earlier tab left
    /// the index pointing one tab too far: the wrong tab became selected without any event, and when
    /// the selected tab was the last one <see cref="TabStrip.SelectedTab"/> threw.
    /// </summary>
    public class TabStripRemoveTabTests
    {
        private static TabStrip Build (int count, int selected)
        {
            var strip = new TabStrip ();

            for (var i = 0; i < count; i++)
                strip.Tabs.Add ("Tab " + i);

            strip.SelectedIndex = selected;

            return strip;
        }

        [Fact]
        public void Removing_a_tab_before_the_selected_one_keeps_the_selected_tab ()
        {
            var strip = Build (4, 2);
            var selected = strip.SelectedTab;
            var changes = 0;
            strip.SelectedTabChanged += (_, _) => changes++;

            strip.Tabs.RemoveAt (0);

            Assert.Same (selected, strip.SelectedTab);
            Assert.Equal (1, strip.SelectedIndex);
            Assert.Equal (0, changes);
        }

        [Fact]
        public void Removing_a_tab_before_the_selected_last_tab_does_not_leave_the_index_out_of_range ()
        {
            var strip = Build (3, 2);
            var selected = strip.SelectedTab;

            strip.Tabs.RemoveAt (0);

            Assert.Equal (1, strip.SelectedIndex);
            Assert.Same (selected, strip.SelectedTab);
        }

        [Fact]
        public void Removing_a_tab_after_the_selected_one_changes_nothing ()
        {
            var strip = Build (4, 1);
            var selected = strip.SelectedTab;

            strip.Tabs.RemoveAt (3);

            Assert.Equal (1, strip.SelectedIndex);
            Assert.Same (selected, strip.SelectedTab);
        }

        [Fact]
        public void Removing_the_only_tab_leaves_nothing_selected ()
        {
            var strip = Build (1, 0);

            strip.Tabs.RemoveAt (0);

            Assert.Equal (-1, strip.SelectedIndex);
            Assert.Null (strip.SelectedTab);
        }

        [Fact]
        public void Clearing_the_tabs_leaves_nothing_selected ()
        {
            var strip = Build (3, 1);

            strip.Tabs.Clear ();

            Assert.Equal (-1, strip.SelectedIndex);
            Assert.Null (strip.SelectedTab);

            // And the strip is usable again afterwards: the first tab added is selected.
            var first = strip.Tabs.Add ("Again");

            Assert.Same (first, strip.SelectedTab);
        }

        [Fact]
        public void A_tab_control_keeps_its_page_when_an_earlier_page_is_removed ()
        {
            var form = new Form { Size = new Size (400, 300) };
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var first = new TabPage { Text = "First" };
            var second = new TabPage { Text = "Second" };
            var third = new TabPage { Text = "Third" };
            tabs.TabPages.Add (first);
            tabs.TabPages.Add (second);
            tabs.TabPages.Add (third);
            form.Controls.Add (tabs);
            form.CreateControl ();
            HeadlessRenderer.CapturePng (form, 400, 300);

            tabs.SelectedTab = third;
            tabs.TabPages.Remove (first);

            Assert.Same (third, tabs.SelectedTab);
            Assert.Equal (1, tabs.SelectedIndex);
            Assert.True (third.Visible, "the selected page should still be the one shown");
        }
    }
}
