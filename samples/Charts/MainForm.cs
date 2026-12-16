using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms;
using Majorsilence.Forms.Charting;

namespace ChartsSample
{
    internal sealed record Month (string Name, string Season, int Adults, int Children);

    internal sealed record Season (string Name, int Adults, int Children);

    internal sealed class MainForm : Form
    {
        private static readonly Month[] months = [
            new ("March", "Spring", 1200, 640), new ("April", "Spring", 1450, 910), new ("May", "Spring", 1830, 1020),
            new ("June", "Summer", 2400, 1650), new ("July", "Summer", 3100, 2700), new ("August", "Summer", 2950, 2480),
            new ("September", "Autumn", 1900, 870), new ("October", "Autumn", 1500, 1130), new ("November", "Autumn", 820, 390),
            new ("December", "Winter", 1100, 980), new ("January", "Winter", 600, 310), new ("February", "Winter", 720, 450),
        ];

        private readonly Chart drill_down = new () { Dock = DockStyle.Fill };
        private readonly Button back = new () { Text = "All seasons", Dock = DockStyle.Bottom, Height = 32 };

        public MainForm ()
        {
            Text = "Charts";
            Size = new Size (960, 680);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };

            for (var i = 0; i < 2; i++) {
                grid.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
                grid.RowStyles.Add (new RowStyle (SizeType.Percent, 50));
            }

            var panel = new Panel { Dock = DockStyle.Fill };
            panel.Controls.Add (drill_down);
            panel.Controls.Add (back);

            grid.Controls.Add (panel, 0, 0);
            grid.Controls.Add (Lines (), 1, 0);
            grid.Controls.Add (Shares (), 0, 1);
            grid.Controls.Add (Stacked (), 1, 1);
            Controls.Add (grid);

            drill_down.PointClick += (_, e) => {
                if (e.Point.Tag is Season season)
                    ShowMonths (season.Name);
            };
            back.Click += (_, _) => ShowSeasons ();
            ShowSeasons ();
        }

        // ── Drill-down: the clicked point carries the object it was read from ────────────────────

        private void ShowSeasons ()
        {
            Show (Seasons (), "Visitors by season (click one for its months)");
            back.Enabled = false;
        }

        private void ShowMonths (string season)
        {
            Show (months.Where (m => m.Season == season).ToList (), $"Visitors in {season.ToLowerInvariant ()}");
            back.Enabled = true;
        }

        private void Show (object data, string title)
        {
            if (drill_down.Series.Count == 0)
                AddSeries (drill_down, ChartSeriesType.Column);

            drill_down.Title = title;
            drill_down.DataSource = data;
        }

        // ── The other three ──────────────────────────────────────────────────────────────────────

        private static Chart Lines ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Visitors by month", DataSource = months };
            chart.ValueAxis.LabelFormat = "N0";
            AddSeries (chart, ChartSeriesType.Spline);
            return chart;
        }

        private static Chart Shares ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Adults by season", DataSource = Seasons () };
            chart.Legend.Position = ChartLegendPosition.Right;
            chart.Series.Add (new ChartSeries ("Adults", ChartSeriesType.Doughnut) {
                CategoryMember = nameof (Season.Name), ValueMember = nameof (Season.Adults),
                ShowLabels = true, LabelContent = ChartLabelContent.Percent,
            });
            return chart;
        }

        private static Chart Stacked ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Adults and children", DataSource = Seasons (), Stacking = ChartStacking.Percent };
            AddSeries (chart, ChartSeriesType.Bar);
            return chart;
        }

        private static void AddSeries (Chart chart, ChartSeriesType type)
        {
            foreach (var member in new[] { nameof (Season.Adults), nameof (Season.Children) })
                chart.Series.Add (new ChartSeries (member, type) { CategoryMember = nameof (Season.Name), ValueMember = member });
        }

        private static List<Season> Seasons ()
            => months.GroupBy (m => m.Season).Select (g => new Season (g.Key, g.Sum (m => m.Adults), g.Sum (m => m.Children))).ToList ();
    }
}
