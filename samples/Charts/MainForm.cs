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

        private readonly Chart drill_down = new () { Dock = DockStyle.Fill, AnimationDuration = TimeSpan.FromMilliseconds (300) };
        private readonly Button back = new () { Text = "All seasons", Dock = DockStyle.Bottom, Height = 32 };

        private readonly TabControl tabs = new () { Dock = DockStyle.Fill };

        private readonly Majorsilence.Forms.Timer timer = new () { Interval = 1000 };

        internal void ShowPage (int index) => tabs.SelectedIndex = index;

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

            var more = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };

            for (var i = 0; i < 2; i++) {
                more.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
                more.RowStyles.Add (new RowStyle (SizeType.Percent, 50));
            }

            more.Controls.Add (Areas (), 0, 0);
            more.Controls.Add (TwoAxes (), 1, 0);
            more.Controls.Add (Bubbles (), 0, 1);
            more.Controls.Add (Growth (), 1, 1);

            var ranges = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };

            for (var i = 0; i < 2; i++) {
                ranges.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
                ranges.RowStyles.Add (new RowStyle (SizeType.Percent, 50));
            }

            ranges.Controls.Add (Temperatures (), 0, 0);
            ranges.Controls.Add (Members (), 1, 0);
            ranges.Controls.Add (Waits (), 0, 1);
            ranges.Controls.Add (Goals (), 1, 1);

            var tiles = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
            var column = 0;
            tiles.RowStyles.Add (new RowStyle (SizeType.Percent, 100));

            foreach (var tile in Tiles ()) {
                tiles.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 25));
                tiles.Controls.Add (tile, column++, 0);
            }

            var parts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            parts.RowStyles.Add (new RowStyle (SizeType.Absolute, 140));

            for (var i = 0; i < 2; i++) {
                parts.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
                parts.RowStyles.Add (new RowStyle (SizeType.Percent, 50));
            }

            parts.Controls.Add (tiles, 0, 0);
            parts.SetColumnSpan (tiles, 2);
            parts.Controls.Add (Stages (), 0, 1);
            parts.Controls.Add (Space (), 1, 1);
            parts.Controls.Add (Tank (), 0, 2);
            parts.Controls.Add (Places (), 1, 2);

            var spread = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };

            for (var i = 0; i < 2; i++) {
                spread.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
                spread.RowStyles.Add (new RowStyle (SizeType.Percent, 50));
            }

            spread.Controls.Add (VisitLengths (), 0, 0);
            spread.Controls.Add (LengthsBySeason (), 1, 0);
            spread.Controls.Add (Hours (), 0, 1);
            spread.Controls.Add (Honey (), 1, 1);

            tabs.TabPages.Add (new TabPage ("Categories"));
            tabs.TabPages.Add (new TabPage ("Numbers and dates"));
            tabs.TabPages.Add (new TabPage ("Ranges and targets"));
            tabs.TabPages.Add (new TabPage ("Parts, gauges and tiles"));
            tabs.TabPages.Add (new TabPage ("Spread and prices"));
            tabs.TabPages.Add (new TabPage ("Notes and printing"));
            tabs.TabPages.Add (new TabPage ("Round, many and live"));
            tabs.TabPages[0].Controls.Add (grid);
            tabs.TabPages[1].Controls.Add (more);
            tabs.TabPages[2].Controls.Add (ranges);
            tabs.TabPages[3].Controls.Add (parts);
            tabs.TabPages[4].Controls.Add (spread);
            tabs.TabPages[5].Controls.Add (NotesPage ());
            tabs.TabPages[6].Controls.Add (LastPage ());
            tabs.SelectedIndexChanged += (_, _) => timer.Enabled = tabs.SelectedIndex == 6;
            Controls.Add (tabs);

            drill_down.PointClick += (_, e) => {
                if (e.Point.Tag is Season season)
                    ShowMonths (season.Name);
            };
            back.Click += (_, _) => ShowSeasons ();
            ShowSeasons ();
        }

        protected override void Dispose (bool disposing)
        {
            if (disposing)
                timer.Dispose ();

            base.Dispose (disposing);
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
            chart.ShowCrosshair = true;
            AddSeries (chart, ChartSeriesType.Spline);
            return chart;
        }

        private static Chart Shares ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Adults by season (click to select)", DataSource = Seasons (), SelectionMode = ChartSelectionMode.Multiple };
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

        // ── Second page ──────────────────────────────────────────────────────────────────────────

        private static Chart Areas ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Visitors (click a name to hide it)", DataSource = months, Stacking = ChartStacking.Stacked };
            chart.Legend.AllowToggle = true;
            chart.AnimationDuration = TimeSpan.FromMilliseconds (300);
            AddSeries (chart, ChartSeriesType.SplineArea);
            return chart;
        }

        private static Chart TwoAxes ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Visitors and rainfall" };
            var visitors = chart.Series.Add ("Adults", ChartSeriesType.Column);
            var rain = chart.Series.Add ("Rain", ChartSeriesType.Line);
            int[] millimetres = [88, 71, 62, 58, 64, 79, 92, 110, 121, 117, 109, 94];

            for (var i = 0; i < months.Length; i++) {
                visitors.Points.Add (months[i].Name, months[i].Adults);
                rain.Points.Add (months[i].Name, millimetres[i]);
            }

            rain.UseSecondaryAxis = true;
            chart.ValueAxis.Title = "Visitors";
            chart.SecondaryValueAxis.Title = "Rain (mm)";
            return chart;
        }

        private static Chart Bubbles ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Distance, spend and visits" };
            var towns = chart.Series.Add ("Towns", ChartSeriesType.Bubble);
            chart.CategoryAxis.Title = "Distance (km)";
            chart.ValueAxis.Title = "Spend per visit";

            foreach (var (distance, spend, visits) in new[] { (4, 11, 5200), (12, 14, 2900), (19, 22, 1400), (33, 19, 2100), (48, 31, 600), (61, 38, 900) })
                towns.Points.Add (distance, spend, visits);

            return chart;
        }

        private static Chart Growth ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Newsletter readers (logarithmic; turn the wheel to zoom)", ZoomMode = ChartZoomMode.Category };
            chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
            chart.ValueAxis.Logarithmic = true;
            var readers = chart.Series.Add ("Readers", ChartSeriesType.Line);
            readers.ShowMarkers = false;

            for (var week = 0; week < 60; week++)
                readers.Points.Add (new DateTime (2025, 3, 3).AddDays (7 * week), Math.Round (5 * Math.Pow (1.13, week) * (1 + 0.15 * Math.Sin (week))));

            return chart;
        }

        // ── Third page ───────────────────────────────────────────────────────────────────────────

        private static Chart Temperatures ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Temperature, lowest to highest" };
            var range = chart.Series.Add ("Temperature (°C)", ChartSeriesType.RangeArea);
            (double Low, double High)[] values = [(-5, 4), (0, 9), (5, 16), (10, 21), (15, 25), (16, 26), (11, 20), (5, 13), (0, 7), (-5, 2), (-9, 0), (-8, 1)];

            for (var i = 0; i < months.Length; i++)
                range.Points.Add (months[i].Name, values[i].Low, values[i].High);

            chart.ValueAxis.References.AddBand (18, 24, "Comfortable");
            return chart;
        }

        private static Chart Members ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Members through the year" };
            var change = chart.Series.Add ("Members", ChartSeriesType.Waterfall);
            change.ShowLabels = true;
            change.Points.AddTotal ("March", 420);
            change.Points.Add ("Joined", 160);
            change.Points.Add ("Returned", 75);
            change.Points.Add ("Moved", -40);
            change.Points.Add ("Lapsed", -130);
            change.Points.AddTotal ("February");
            chart.Legend.Visible = false;
            return chart;
        }

        private static Chart Waits ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Minutes in the queue, before and after the new gate" };
            var waits = chart.Series.Add ("Minutes", ChartSeriesType.Dumbbell);
            waits.ShowLabels = true;
            waits.Points.Add ("Weekday morning", 9, 4);
            waits.Points.Add ("Weekday afternoon", 14, 8);
            waits.Points.Add ("Saturday", 31, 12);
            waits.Points.Add ("Sunday", 22, 11);
            chart.ValueAxis.References.AddLine (10, "Goal");
            chart.Legend.Visible = false;
            return chart;
        }

        private static Chart Goals ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "This year against the goal (%)" };
            var bullet = chart.Series.Add ("This year", ChartSeriesType.Bullet);
            bullet.BulletRanges = [50, 75, 100];
            bullet.TargetName = "Goal";

            foreach (var (name, value, goal) in new[] { ("Visitors", 82, 90), ("Members", 64, 60), ("Events", 38, 70), ("Volunteers", 95, 80) })
                bullet.Points.Add (name, value).Target = goal;

            return chart;
        }

        // ── Fourth page ──────────────────────────────────────────────────────────────────────────

        private static KpiTile[] Tiles () => [
            new () { Dock = DockStyle.Fill, Title = "Visitors in August", Value = 5430, PreviousValue = 5800, ComparisonText = "since July", Trend = [1840, 2360, 2850, 4050, 5800, 5430] },
            new () { Dock = DockStyle.Fill, Title = "Spend per visit", Value = 14.25, PreviousValue = 12.5, ValueFormat = "C2", ComparisonText = "since July", TrendType = ChartSeriesType.Column, Trend = [11, 11.8, 12.1, 11.5, 12.5, 14.25] },
            new () { Dock = DockStyle.Fill, Title = "Minutes in the queue", Value = 9, PreviousValue = 14, HigherIsBetter = false, ComparisonText = "since July", TrendType = ChartSeriesType.SplineArea, Trend = [12, 13, 15, 16, 14, 9] },
            new () { Dock = DockStyle.Fill, Title = "Lost property", Value = 31, PreviousValue = 24, HigherIsBetter = false, ComparisonText = "since July", Trend = [8, 12, 11, 19, 24, 31] },
        ];

        private static Chart Parts (string title, ChartSeriesType type, params (string Name, double Value)[] values)
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = title, AnimationDuration = TimeSpan.FromMilliseconds (300) };
            var series = chart.Series.Add (title, type);
            series.ShowLabels = true;

            foreach (var (name, value) in values)
                series.Points.Add (name, value);

            return chart;
        }

        private static Chart Stages ()
        {
            var chart = Parts ("From newsletter to visit", ChartSeriesType.Funnel, ("Sent", 5200), ("Opened", 2900), ("Followed a link", 1300), ("Booked", 620), ("Visited", 540));
            chart.Legend.Position = ChartLegendPosition.Right;
            return chart;
        }

        private static Chart Space ()
            => Parts ("Area of the garden (m²)", ChartSeriesType.Treemap, ("Meadow", 4200), ("Woodland", 3100), ("Orchard", 1200), ("Pond", 900), ("Car park", 2100), ("Roses", 640), ("Herbs", 330), ("Glasshouse", 400), ("Café", 120));

        private static Chart Tank ()
        {
            var chart = Parts ("Rainwater tank", ChartSeriesType.RadialGauge, ("Percent full", 68));
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 100);
            chart.ValueAxis.References.AddBand (0, 20, "Refill").Color = Color.Firebrick;
            chart.ValueAxis.References.AddLine (80, "Overflow");
            chart.Legend.Position = ChartLegendPosition.Right;
            return chart;
        }

        private static Chart Places ()
        {
            var chart = Parts ("Places taken (%)", ChartSeriesType.LinearGauge, ("Guided tour", 72), ("Workshop", 41), ("Evening walk", 93));
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 100);
            chart.Legend.Visible = false;
            return chart;
        }

        // ── Fifth page ───────────────────────────────────────────────────────────────────────────

        // Made up, and the same every time.
        private static List<double> Minutes (int seed, int count, double middle, double spread)
        {
            var random = new Random (seed);
            return Enumerable.Range (0, count).Select (_ => middle + spread * (random.NextDouble () + random.NextDouble () + random.NextDouble () - 1.5)).ToList ();
        }

        private static Chart VisitLengths ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "How long visits last" };
            chart.CategoryAxis.Title = "Minutes";
            chart.ValueAxis.Title = "Visits";
            chart.Series.Add ("Weekday", ChartSeriesType.Histogram).Points.AddBinsOfWidth (Minutes (1, 600, 70, 50), 10);
            chart.Series.Add ("Weekend", ChartSeriesType.Histogram).Points.AddBinsOfWidth (Minutes (2, 450, 105, 60), 10);
            return chart;
        }

        private static Chart LengthsBySeason ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Minutes per visit by season" };
            var boxes = chart.Series.Add ("Minutes", ChartSeriesType.BoxPlot);

            foreach (var (season, middle) in new[] { ("Spring", 80), ("Summer", 110), ("Autumn", 75), ("Winter", 45) })
                boxes.Points.AddBox (season, Minutes (middle, 60, middle, middle * 0.5).Append (middle + 95));

            chart.Legend.Visible = false;
            return chart;
        }

        private static Chart Hours ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Visitors by day and hour" };
            chart.Legend.Position = ChartLegendPosition.Right;

            foreach (var (day, busy) in new[] { ("Monday", 20), ("Tuesday", 25), ("Wednesday", 40), ("Thursday", 35), ("Friday", 60), ("Saturday", 95), ("Sunday", 80) }) {
                var row = chart.Series.Add (day, ChartSeriesType.Heatmap);

                for (var hour = 9; hour < 18; hour++)
                    row.Points.Add ($"{hour}:00", Math.Round (busy * (1 - Math.Abs (hour - 13.5) / 6)));
            }

            return chart;
        }

        private static Chart Honey ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Price of honey" };
            chart.CategoryAxis.LabelFormat = "MMM d";
            var price = chart.Series.Add ("Price", ChartSeriesType.Candlestick);
            price.Trend = new ChartTrend (ChartTrendType.MovingAverage, "5-day average");
            var open = 42.0;

            foreach (var (day, close) in Minutes (4, 24, 0, 2.5).Select ((change, i) => (i, 42 + i * 0.25 + change))) {
                price.Points.AddPrices (new DateTime (2026, 3, 2).AddDays (day), open, Math.Max (open, close) + 0.6, Math.Min (open, close) - 0.5, close);
                open = close;
            }

            return chart;
        }

        // ── Notes, crowded labels and printing ───────────────────────────────────────────────────

        private TableLayoutPanel NotesPage ()
        {
            var noted = Noted ();
            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            page.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
            page.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
            page.RowStyles.Add (new RowStyle (SizeType.Percent, 100));
            page.RowStyles.Add (new RowStyle (SizeType.Absolute, 40));

            var preview = new Button { Text = "Print preview…", Dock = DockStyle.Fill };
            preview.Click += (_, _) => {
                using var document = noted.CreatePrintDocument ();
                using var dialog = new PrintPreviewDialog { Document = document };
                dialog.ShowDialog (this);
            };

            var save = new Button { Text = "Save as PDF…", Dock = DockStyle.Fill };
            save.Click += (_, _) => {
                using var dialog = new SaveFileDialog { FileName = "chart.pdf", Filter = "PDF files|*.pdf" };

                if (dialog.ShowDialog (this) != DialogResult.OK)
                    return;

                using var document = noted.CreatePrintDocument ();
                document.PrintToPdf (dialog.FileName);
            };

            page.Controls.Add (noted, 0, 0);
            page.Controls.Add (Languages (), 1, 0);
            page.Controls.Add (preview, 0, 1);
            page.Controls.Add (save, 1, 1);
            return page;
        }

        private static Chart Noted ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Adults by month, with notes" };
            chart.ValueAxis.LabelFormat = "N0";
            var series = chart.Series.Add ("Adults", ChartSeriesType.Line);

            foreach (var month in months)
                series.Points.Add (month.Name[..3], month.Adults);

            chart.Annotations.Add (series.Points[4], "Busiest month");
            chart.Annotations.Add (series.Points[8], "North gate closed\nfor repairs");
            chart.Annotations.Add (9.5, 2200, "Lights festival");   // a place on the axes: above December
            return chart;
        }

        private static Chart Languages ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Audio guides by language" };
            chart.Legend.Visible = false;
            var series = chart.Series.Add ("Guides", ChartSeriesType.Pie);
            (series.ShowLabels, series.LabelContent) = (true, ChartLabelContent.Category);

            foreach (var (name, count) in new[] { ("English", 412), ("French", 230), ("Spanish", 96), ("German", 14), ("Italian", 11), ("Portuguese", 9), ("Dutch", 8), ("Polish", 6), ("Swedish", 5), ("Czech", 4) })
                series.Points.Add (name, count);

            return chart;
        }

        // ── Radar and polar charts, very many points, and data that keeps coming ─────────────────

        private TableLayoutPanel LastPage ()
        {
            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };

            for (var i = 0; i < 2; i++) {
                page.ColumnStyles.Add (new ColumnStyle (SizeType.Percent, 50));
                page.RowStyles.Add (new RowStyle (SizeType.Percent, 50));
            }

            page.Controls.Add (Ratings (), 0, 0);
            page.Controls.Add (Arrivals (), 1, 0);
            page.Controls.Add (Sensor (), 0, 1);
            page.Controls.Add (AtTheGate (), 1, 1);
            return page;
        }

        private static Chart Ratings ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "What visitors rate, out of 10" };
            chart.ValueAxis.Maximum = 10;
            var names = new[] { "Gardens", "Café", "Guided tours", "Parking", "Accessibility", "Shop" };

            foreach (var (season, ratings) in new[] { ("Spring", new[] { 9.0, 6, 7, 4, 8, 5 }), ("Autumn", [8, 7, 8, 6, 7, 6]) }) {
                var series = chart.Series.Add (season, ChartSeriesType.RadarArea);

                for (var i = 0; i < names.Length; i++)
                    series.Points.Add (names[i], ratings[i]);
            }

            return chart;
        }

        private static Chart Arrivals ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "Deliveries round the clock, by weight (kg)" };
            chart.CategoryAxis.Maximum = 24;   // one time round is a day
            chart.CategoryAxis.References.AddBand (9, 17, "Open");

            foreach (var (name, seed, hour) in new[] { ("Vans", 5, 7.0), ("Bicycles", 6, 15.0) }) {
                var series = chart.Series.Add (name, ChartSeriesType.PolarPoint);

                foreach (var (at, weight) in Minutes (seed, 30, hour, 2).Zip (Minutes (seed + 10, 30, 12, 4)))
                    series.Points.Add (at, Math.Abs (weight));
            }

            return chart;
        }

        private static Chart Sensor ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "100,000 readings (scroll to zoom)", ZoomMode = ChartZoomMode.Category };
            chart.Legend.Visible = false;
            chart.CategoryAxis.Kind = ChartAxisKind.Number;
            var random = new Random (11);
            chart.Series.Add ("Level", ChartSeriesType.Line).Points.AddRange (
                Enumerable.Range (0, 100_000).Select (i => new ChartPoint (i, Math.Sin (i / 9000.0) * 4 + random.NextDouble () + (i % 23_000 == 400 ? 5 : 0))));
            return chart;
        }

        private Chart AtTheGate ()
        {
            var chart = new Chart { Dock = DockStyle.Fill, Title = "People at the gate, now" };
            chart.Legend.Visible = false;
            chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
            chart.CategoryAxis.LabelFormat = "T";
            var series = chart.Series.Add ("People", ChartSeriesType.Area);
            series.ShowMarkers = false;
            series.Points.Limit = 60;   // the last minute
            var random = new Random (12);
            var people = 30.0;

            void Next (DateTime at)
            {
                people = Math.Clamp (people + random.Next (-4, 5), 0, 80);
                series.Points.Add (at, people);
            }

            for (var i = 60; i > 0; i--)
                Next (DateTime.Now.AddSeconds (-i));

            timer.Tick += (_, _) => Next (DateTime.Now);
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
