using System.Drawing;
using Majorsilence.Forms;

namespace Outlaw
{
    public partial class MainForm : Form
    {
        public MainForm ()
        {
            InitializeComponent ();

            PopulateEmailList ();
            email_list.DrawNode += EmailListDrawNode;

            email_list.Style.SelectedItemBackgroundColor = Theme.ControlMidHighColor;

        }

        // TreeView.DrawNode carries WinForms' DrawTreeNodeEventArgs, and this draws on its Graphics the way a WinForms
        // owner-draw handler would. Bounds are device pixels on this surface, hence LogicalToDeviceUnits throughout.
        private void EmailListDrawNode (object? sender, DrawTreeNodeEventArgs e)
        {
            var item = (EmailListItem)e.Node;
            var g = e.Graphics;

            if (item.Unread) {
                var bounds = new Rectangle (item.Bounds.Left, item.Bounds.Top + e.LogicalToDeviceUnits (1), e.LogicalToDeviceUnits (3), item.Bounds.Height - e.LogicalToDeviceUnits (2));
                using var accent = new SolidBrush (Theme.AccentColor2);
                g.FillRectangle (accent, bounds);
            }

            var line1_bounds = new Rectangle (item.Bounds.Left + e.LogicalToDeviceUnits (12), item.Bounds.Top + e.LogicalToDeviceUnits (3), item.Bounds.Width - e.LogicalToDeviceUnits (80), e.LogicalToDeviceUnits (23));
            var line2_bounds = new Rectangle (item.Bounds.Left + e.LogicalToDeviceUnits (12), line1_bounds.Bottom - e.LogicalToDeviceUnits (3), item.Bounds.Width - e.LogicalToDeviceUnits (16), e.LogicalToDeviceUnits (20));
            var line3_bounds = new Rectangle (item.Bounds.Left + e.LogicalToDeviceUnits (12), line2_bounds.Bottom - e.LogicalToDeviceUnits (3), item.Bounds.Width - e.LogicalToDeviceUnits (16), e.LogicalToDeviceUnits (20));
            var date_bounds = new Rectangle (item.Bounds.Width - e.LogicalToDeviceUnits (80), item.Bounds.Top + e.LogicalToDeviceUnits (3), e.LogicalToDeviceUnits (74), e.LogicalToDeviceUnits (23));

            const TextFormatFlags left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            const TextFormatFlags right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

            TextRenderer.DrawText (g, item.Text, FontOfSize (e.LogicalToDeviceUnits (16)), line1_bounds, Theme.ForegroundColor, left);
            TextRenderer.DrawText (g, item.Subject, FontOfSize (e.LogicalToDeviceUnits (12)), line2_bounds, CustomTheme.LighterGrayFont, left);
            TextRenderer.DrawText (g, item.Body, FontOfSize (e.LogicalToDeviceUnits (12)), line3_bounds, CustomTheme.LighterGrayFont, left);
            TextRenderer.DrawText (g, FormatDateTime (item.ReceiveDate), FontOfSize (e.LogicalToDeviceUnits (11)), date_bounds, CustomTheme.LighterGrayFont, right);

            using var divider = new Pen (Theme.ControlMidColor, e.LogicalToDeviceUnits (1));
            g.DrawLine (divider, item.Bounds.Left, item.Bounds.Bottom - e.LogicalToDeviceUnits (1), item.Bounds.Right, item.Bounds.Bottom - e.LogicalToDeviceUnits (1));
        }

        // One font per pixel size, in the list's own family, rather than one per node per paint.
        private readonly Dictionary<int, Font> fonts = [];

        private Font FontOfSize (int pixels)
        {
            if (!fonts.TryGetValue (pixels, out var font))
                fonts[pixels] = font = new Font (email_list.Font.FontFamily, pixels, FontStyle.Regular, GraphicsUnit.Pixel);
            return font;
        }

        private static string FormatDateTime (DateTime date)
        {
            if (date.ToShortDateString () == DateTime.Now.ToShortDateString ())
                return date.ToShortTimeString ();

            return date.ToString ("ddd M/d");
        }

        private void PopulateEmailList ()
        {
            email_list.Items.Add (new EmailListItem ("Megan Smith", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime (), true));
            email_list.Items.Add (new EmailListItem ("Greg Simon", "Dinner on Friday", "Are you available for dinner on Friday? Ashley said she is available.", GetNextDateTime (), true));
            email_list.Items.Add (new EmailListItem ("Victor Craig", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Beverly Williams", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime (), true));
            email_list.Items.Add (new EmailListItem ("Morgan Graves", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Megan Smith", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("noreply@marketing.example.com", "Dinner on Friday", "Are you available for dinner on Friday? Ashley said she is available.", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Victor Craig", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Beverly Williams", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Morgan Graves", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Megan Smith", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Greg Simon", "Dinner on Friday", "Are you available for dinner on Friday? Ashley said she is available.", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Victor Craig", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Beverly Williams", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Morgan Graves", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Megan Smith", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Greg Simon", "Dinner on Friday", "Are you available for dinner on Friday? Ashley said she is available.", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Victor Craig", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Beverly Williams", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Morgan Graves", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Megan Smith", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Greg Simon", "Dinner on Friday", "Are you available for dinner on Friday? Ashley said she is available.", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Victor Craig", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Beverly Williams", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
            email_list.Items.Add (new EmailListItem ("Morgan Graves", "New mockups", "Hey I got those new mockups you requested!", GetNextDateTime ()));
        }

        private DateTime GetNextDateTime ()
        {
            hours += Random.Shared.Next (1, 6);

            return DateTime.Now.Subtract (new TimeSpan (hours, Random.Shared.Next (1, 59), Random.Shared.Next (1, 59)));
        }

        private int hours;
    }
}
