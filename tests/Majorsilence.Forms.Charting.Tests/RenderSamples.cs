using System;
using System.Drawing;
using System.IO;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    // Not a check: set MAJORSILENCE_CHART_RENDER_DIR to a folder to write charts there for a person to look at.
    public class RenderSamples
    {
        [Fact]
        public void Write_charts_to_look_at ()
        {
            var directory = Environment.GetEnvironmentVariable ("MAJORSILENCE_CHART_RENDER_DIR");
            Assert.SkipWhen (string.IsNullOrEmpty (directory), "MAJORSILENCE_CHART_RENDER_DIR is not set.");

            // With what only a chart on a form has: a selection, a crosshair, the keyboard's outline.
            void Show (string name, Action<ChartOnForm> set)
            {
                using var on = new ChartOnForm ();
                set (on);
                using var image = on.Paint ();
                using var file = File.Create (Path.Combine (directory!, name + ".png"));
                image.Save (file, Drawing.Imaging.ImageFormat.Png);
            }

            void Fill (Chart chart, ChartSeriesType first, ChartSeriesType second)
            {
                chart.Title = "Visitors";
                chart.AddSeries ("North gate", first, 120, 98, 143, 170, 210, 260, 310, 295);
                chart.AddSeries ("South gate", second, 80, 110, 90, 130, 180, 170, 240, 260);
                chart.Legend.AllowToggle = true;
            }

            foreach (var type in new[] { ChartSeriesType.Column, ChartSeriesType.Line, ChartSeriesType.Pie }) {
                Show ("selected-" + type.ToString ().ToLowerInvariant (), on => {
                    if (type == ChartSeriesType.Pie)
                        on.Chart.AddSeries ("Share", type, 30, 20, 15, 10);
                    else
                        Fill (on.Chart, type, type);

                    on.Chart.SelectionMode = ChartSelectionMode.Multiple;
                    on.Chart.Series[0].ShowLabels = true;
                    on.Show ();
                    on.Chart.SetSelected (on.Chart.Series[0].Points[1], true);
                    on.Chart.SetSelected (on.Chart.Series[^1].Points[3], true);
                    on.Keys (Keys.Home);
                });
            }

            Show ("crosshair", on => {
                Fill (on.Chart, ChartSeriesType.Column, ChartSeriesType.Line);
                on.Chart.ShowCrosshair = true;
                on.Show ();
                on.MoveTo (new PointF (on.Layout.Markers ()[4].Place + 5, on.Layout.PlotArea.Y + 30));
            });

            Show ("zoomed-and-hidden", on => {
                Fill (on.Chart, ChartSeriesType.Column, ChartSeriesType.Spline);
                on.Chart.AddSeries ("East gate", ChartSeriesType.Line, 20, 40, 60, 80, 100, 120, 140, 160);
                on.Chart.CategoryAxis.Zoom (1.4, 5.2);
                on.Chart.ValueAxis.Zoom (50, 250);
                on.Chart.ZoomMode = ChartZoomMode.Both;
                on.Chart.Series[2].Visible = false;
                on.Show ();
                var plot = on.Layout.PlotArea;
                on.Chart.PressWith (new PointF (plot.X + 150, plot.Y + 60), Keys.Shift);
                on.Chart.MoveWith (new PointF (plot.X + 300, plot.Y + 150), Keys.Shift);
            });

            Show ("halfway", on => {
                Headless.HeadlessRenderer.AnimationClock.Reset ();
                Fill (on.Chart, ChartSeriesType.SplineArea, ChartSeriesType.SplineArea);
                on.Chart.Stacking = ChartStacking.Stacked;
                on.Chart.AnimationDuration = TimeSpan.FromSeconds (1);
                on.Show ();
                Headless.HeadlessRenderer.AnimationClock.Step (1);
                Headless.HeadlessRenderer.AnimationClock.Step (1, TimeSpan.FromMilliseconds (250));
            });

            void Save (string name, Chart chart)
            {
                using var file = File.Create (Path.Combine (directory!, name + ".png"));
                chart.SavePng (file, new Size (480, 320), 2);
            }

            Chart Months (ChartSeriesType first, ChartSeriesType second)
            {
                var chart = new Chart { Title = "Visitors by month" };
                string[] months = ["January", "February", "March", "April", "May", "June", "July", "August"];
                double?[] a = [120, 98, 143, 170, 210, 260, 310, 295], b = [80, 110, 90, 130, 180, 170, 240, 260];
                chart.ValueAxis.Title = "Visitors";
                chart.CategoryAxis.Title = "Month";

                foreach (var (name, type, values) in new[] { ("North gate", first, a), ("South gate", second, b) }) {
                    var series = chart.Series.Add (name, type);

                    for (var i = 0; i < months.Length; i++)
                        series.Points.Add (months[i], values[i]);
                }

                return chart;
            }

            var columns = Months (ChartSeriesType.Column, ChartSeriesType.Column);
            columns.Series[0].ShowLabels = true;
            columns.ValueAxis.ShowStripes = true;
            Save ("columns", columns);

            var stacked = Months (ChartSeriesType.Column, ChartSeriesType.Column);
            stacked.Stacking = ChartStacking.Percent;
            stacked.Series[0].ShowLabels = stacked.Series[1].ShowLabels = true;
            stacked.Legend.Position = ChartLegendPosition.Right;
            Save ("percent", stacked);

            Save ("bars", Months (ChartSeriesType.Bar, ChartSeriesType.Bar));

            var lines = Months (ChartSeriesType.Spline, ChartSeriesType.StepLine);
            lines.Series[0].Points[3].Value = null;
            lines.Series[0].ShowLabels = true;
            lines.BackColor = Color.FromArgb (30, 30, 34);
            lines.ForeColor = Color.Gainsboro;
            Save ("lines-dark", lines);

            foreach (var type in new[] { ChartSeriesType.Pie, ChartSeriesType.Doughnut }) {
                var chart = new Chart { Title = "Tickets by type" };
                var series = chart.Series.Add ("Tickets", type);
                series.ShowLabels = true;
                series.LabelContent = ChartLabelContent.Percent;

                foreach (var (name, value) in new[] { ("Adult", 46), ("Child", 27), ("Senior", 14), ("Group", 10), ("Staff", 3) })
                    series.Points.Add (name, value);

                chart.Legend.Position = type == ChartSeriesType.Pie ? ChartLegendPosition.Right : ChartLegendPosition.Bottom;
                Save (type.ToString ().ToLowerInvariant (), chart);
            }

            Save ("area", Months (ChartSeriesType.SplineArea, ChartSeriesType.Area));

            foreach (var stacking in new[] { ChartStacking.Stacked, ChartStacking.Percent }) {
                var chart = Months (ChartSeriesType.SplineArea, ChartSeriesType.SplineArea);
                chart.Stacking = stacking;
                chart.Series[0].ShowLabels = chart.Series[1].ShowLabels = true;
                var third = chart.Series.Add ("Boat", ChartSeriesType.Area);

                foreach (var point in chart.Series[1].Points)
                    third.Points.Add (point.Category, point.Category == "May" ? null : 60 + point.Value / 4);

                Save ("area-" + stacking.ToString ().ToLowerInvariant (), chart);
            }

            var random = new Random (7);
            var scatter = new Chart { Title = "Height and weight" };
            scatter.CategoryAxis.Title = "Height (cm)";
            scatter.ValueAxis.Title = "Weight (kg)";
            scatter.ValueAxis.IncludeZero = false;
            scatter.CategoryAxis.ShowGridLines = true;

            foreach (var (name, height) in new[] { ("Group A", 165), ("Group B", 178) }) {
                var series = scatter.Series.Add (name, ChartSeriesType.Scatter);

                for (var i = 0; i < 40; i++) {
                    var x = height + (random.NextDouble () + random.NextDouble () - 1) * 22;
                    series.Points.Add (x, x * 0.9 - 88 + random.NextDouble () * 18);
                }
            }

            Save ("scatter", scatter);

            var bubbles = new Chart { Title = "Towns", BackColor = Color.FromArgb (30, 30, 34), ForeColor = Color.Gainsboro };
            var towns = bubbles.Series.Add ("Towns", ChartSeriesType.Bubble);
            towns.Points.Add (12, 40, 900);
            towns.Points.Add (14, 44, 60);
            towns.Points.Add (25, 61, 2500);
            towns.Points.Add (38, 30, 400);
            towns.Points.Add (51, 72, 5200);
            towns.ShowLabels = true;
            Save ("bubble-dark", bubbles);

            var combined = Months (ChartSeriesType.Column, ChartSeriesType.Line);
            combined.Title = "Visitors and average spend";
            combined.Series[1].Name = "Spend";
            combined.Series[1].UseSecondaryAxis = true;
            combined.SecondaryValueAxis.Title = "Spend per visit";
            combined.SecondaryValueAxis.LabelFormat = "$0.00";

            foreach (var point in combined.Series[1].Points)
                point.Value /= 20;

            Save ("combined", combined);

            var growth = new Chart { Title = "Downloads" };
            growth.ValueAxis.Logarithmic = true;
            growth.CategoryAxis.Kind = ChartAxisKind.DateTime;
            var downloads = growth.Series.Add ("Downloads", ChartSeriesType.Line);
            downloads.ShowMarkers = false;

            for (var day = 0; day < 300; day += 3)
                downloads.Points.Add (new DateTime (2026, 1, 20).AddDays (day), 4 * Math.Pow (1.032, day) * (0.8 + random.NextDouble () * 0.4));

            Save ("log-dates", growth);

            var deliveries = new Chart { Title = "Deliveries" };
            deliveries.CategoryAxis.Kind = ChartAxisKind.DateTime;
            var days = deliveries.Series.Add ("Deliveries", ChartSeriesType.Column);

            foreach (var day in new[] { 1, 2, 3, 4, 5, 8, 9, 10, 11, 12 })
                days.Points.Add (new DateTime (2026, 6, day), 20 + day * 3 % 17);

            Save ("date-columns", deliveries);

            var sideways = Months (ChartSeriesType.Bar, ChartSeriesType.Bar);
            sideways.Series[1].UseSecondaryAxis = true;
            sideways.SecondaryValueAxis.Title = "South gate";
            Save ("bars-two-axes", sideways);

            foreach (var (name, type, third) in new[] { ("four-axes", ChartSeriesType.Line, ChartAxisSide.Far), ("four-axes-bars", ChartSeriesType.Bar, ChartAxisSide.Near) }) {
                var weather = new Chart { Title = "Visitors and the weather" };
                weather.ValueAxis.Title = "Visitors";
                weather.SecondaryValueAxis.Title = "Temperature (°C)";
                var rain = weather.MoreValueAxes.Add ("Rain (mm)", third);
                var wind = weather.MoreValueAxes.Add ("Wind (km/h)");
                (string Name, ChartValueAxis Axis, double[] Values)[] measured = [("Visitors", weather.ValueAxis, [1200, 1900, 2600, 2400]), ("Temperature", weather.SecondaryValueAxis, [12, 18, 23, 21]), ("Rain", rain, [80, 62, 41, 55]), ("Wind", wind, [22, 17, 12, 14])];

                foreach (var (what, axis, values) in measured) {
                    var line = weather.Series.Add (what, type);
                    line.ValueAxis = axis;

                    for (var i = 0; i < values.Length; i++)
                        line.Points.Add (new[] { "May", "June", "July", "August" }[i], values[i]);
                }

                Save (name, weather);
            }

            var temperatures = new Chart { Title = "Temperature by month" };
            temperatures.ValueAxis.References.AddBand (18, 24, "Comfortable");
            var range = temperatures.Series.Add ("Range", ChartSeriesType.RangeColumn);
            (string Month, double Low, double High)[] months = [("Jan", -8, 1), ("Feb", -9, 0), ("Mar", -5, 4), ("Apr", 0, 9), ("May", 5, 16), ("Jun", 10, 21), ("Jul", 15, 25), ("Aug", 16, 26), ("Sep", 11, 20)];

            foreach (var (month, low, high) in months)
                range.Points.Add (month, low, high);

            range.ShowLabels = true;
            Save ("range-column", temperatures);
            range.ShowLabels = false;
            range.ChartType = ChartSeriesType.RangeArea;
            Save ("range-area", temperatures);
            range.ChartType = ChartSeriesType.RangeBar;
            Save ("range-bar", temperatures);
            range.ChartType = ChartSeriesType.Dumbbell;
            range.ShowLabels = true;
            (temperatures.BackColor, temperatures.ForeColor) = (Color.FromArgb (30, 30, 34), Color.Gainsboro);
            Save ("dumbbell-dark", temperatures);

            var stock = new Chart { Title = "Books on the shelves" };
            var change = stock.Series.Add ("Books", ChartSeriesType.Waterfall);
            change.ShowLabels = true;
            change.Points.AddTotal ("January", 420);
            change.Points.Add ("Bought", 160);
            change.Points.Add ("Donated", 75);
            change.Points.Add ("Lost", -40);
            change.Points.Add ("Sold", -130);
            change.Points.AddTotal ("June");
            change.Points.Add ("Bought ", 90);
            change.Points.Add ("Withdrawn", -210);
            change.Points.AddTotal ("December");
            stock.ValueAxis.References.AddLine (600, "Shelf space");
            Save ("waterfall", stock);

            var goals = new Chart { Title = "This year against the goal" };
            var bullet = goals.Series.Add ("This year", ChartSeriesType.Bullet);
            bullet.BulletRanges = [50, 75, 100];
            bullet.ShowLabels = true;

            foreach (var (name, value, target) in new[] { ("Visitors", 82, 90), ("Members", 64, 60), ("Events", 38, 70), ("Volunteers", 95, 80) })
                bullet.Points.Add (name, value).Target = target;

            Save ("bullet", goals);
            (goals.BackColor, goals.ForeColor) = (Color.FromArgb (30, 30, 34), Color.Gainsboro);
            Save ("bullet-dark", goals);

            var deadline = Months (ChartSeriesType.Line, ChartSeriesType.Column);
            deadline.ValueAxis.References.AddLine (280, "Full");
            deadline.ValueAxis.References.AddLine (350, "Fire limit").Color = Color.Firebrick;
            deadline.CategoryAxis.References.AddBand (5, 8, "Summer");
            deadline.CategoryAxis.References.AddLine (3, "New gate");
            Save ("references", deadline);

            Chart Alone (string title, ChartSeriesType type, params (string Name, double Value)[] values)
            {
                var chart = new Chart { Title = title };
                var series = chart.Series.Add (title, type);
                series.ShowLabels = true;

                foreach (var (name, value) in values)
                    series.Points.Add (name, value);

                return chart;
            }

            void Dark (Control chart) => (chart.BackColor, chart.ForeColor) = (Color.FromArgb (30, 30, 34), Color.Gainsboro);

            (string, double)[] stages = [("Visited", 5200), ("Signed up", 2100), ("Tried it", 1300), ("Bought", 420), ("Bought again", 35)];
            var funnel = Alone ("From visit to purchase", ChartSeriesType.Funnel, stages);
            Save ("funnel", funnel);
            funnel.Series[0].LabelContent = ChartLabelContent.Percent;
            Dark (funnel);
            Save ("funnel-dark", funnel);
            Save ("pyramid", Alone ("Members by level", ChartSeriesType.Pyramid, ("Gold", 40), ("Silver", 160), ("Bronze", 420), ("Basic", 900)));

            var treemap = Alone ("Disk use (GB)", ChartSeriesType.Treemap, ("Photos", 420), ("Video", 310), ("Music", 120), ("Documents", 64), ("Mail", 40), ("Backups", 210), ("Applications", 90), ("Fonts", 4), ("Logs", 12), ("Cache", 33));
            Save ("treemap", treemap);
            Dark (treemap);
            Save ("treemap-dark", treemap);

            var gauge = Alone ("Tank level", ChartSeriesType.RadialGauge, ("Percent full", 68));
            (gauge.ValueAxis.Minimum, gauge.ValueAxis.Maximum) = (0, 100);
            Save ("gauge", gauge);
            gauge.ValueAxis.References.AddBand (0, 20, "Low").Color = Color.Firebrick;
            gauge.ValueAxis.References.AddBand (20, 80, "Normal").Color = Color.SeaGreen;
            gauge.ValueAxis.References.AddLine (75, "Goal");
            Save ("gauge-zones", gauge);
            Dark (gauge);
            Save ("gauge-dark", gauge);

            var rings = Alone ("Goals reached (%)", ChartSeriesType.RadialGauge, ("Walking", 82), ("Cycling", 55), ("Swimming", 30));
            (rings.ValueAxis.Minimum, rings.ValueAxis.Maximum) = (0, 100);
            Save ("gauge-rings", rings);

            var linear = Alone ("Storage used (%)", ChartSeriesType.LinearGauge, ("Server", 72), ("Laptop", 41), ("Phone", 93));
            (linear.ValueAxis.Minimum, linear.ValueAxis.Maximum) = (0, 100);
            linear.Series[0].Points[0].Target = 80;
            Save ("gauge-linear", linear);

            (string, double)[] languages = [("English", 412), ("French", 230), ("Spanish", 96), ("German", 14), ("Italian", 11), ("Portuguese", 9), ("Dutch", 8), ("Polish", 6), ("Swedish", 5), ("Czech", 4)];
            var crowded = Alone ("First languages", ChartSeriesType.Pie, languages);
            crowded.Series[0].LabelContent = ChartLabelContent.Category;
            crowded.Legend.Visible = false;
            Save ("pie-crowded", crowded);
            crowded.Series[0].ChartType = ChartSeriesType.Doughnut;
            crowded.Series[0].StartAngle = 120;
            Dark (crowded);
            crowded.Annotations.Add (crowded.Series[0].Points[1], "Up by a third");
            Save ("doughnut-crowded-dark", crowded);

            var notes = Months (ChartSeriesType.Column, ChartSeriesType.Line);
            notes.Annotations.Add (notes.Series[0].Points[6], "Busiest month\never");
            notes.Annotations.Add (notes.Series[1].Points[2], "Gate closed for a week");
            notes.Annotations.Add (4.5, 330, "Fair");
            Save ("annotations", notes);

            var sidelong = Months (ChartSeriesType.Bar, ChartSeriesType.Bar);
            sidelong.Annotations.Add (sidelong.Series[0].Points[6], "Busiest month");
            sidelong.Annotations.Add (sidelong.Series[1].Points[0], "First snow").Color = Color.Firebrick;
            Dark (sidelong);
            Save ("annotations-bar-dark", sidelong);

            using (var document = notes.CreatePrintDocument ()) {
                Dark (notes);
                var preview = new Printing.PreviewPrintController ();
                document.PrintToPdf (Path.Combine (directory!, "printed.pdf"));
                document.PrintController = preview;
                document.PrintToPdf (new MemoryStream ());   // goes to the controller; Print could reach a printer
                using var file = File.Create (Path.Combine (directory!, "printed.png"));
                preview.GetPreviewPageInfo ()[0].Image.Save (file, Drawing.Imaging.ImageFormat.Png);
            }

            // Always the same values, and none of them real.
            var noise = new Random (5);
            double Around (double middle, double spread) => middle + spread * (noise.NextDouble () + noise.NextDouble () + noise.NextDouble () - 1.5);

            var waits = new Chart { Title = "Minutes in the queue" };
            waits.Series.Add ("Weekday", ChartSeriesType.Histogram).Points.AddBinsOfWidth (Enumerable.Range (0, 600).Select (_ => Around (12, 8)), 2);
            Save ("histogram", waits);
            waits.Series.Add ("Weekend", ChartSeriesType.Histogram).Points.AddBinsOfWidth (Enumerable.Range (0, 400).Select (_ => Around (18, 10)), 2);
            Dark (waits);
            Save ("histogram-two-dark", waits);

            var spread = new Chart { Title = "Minutes per visit" };
            spread.ValueAxis.IncludeZero = false;

            foreach (var (name, middle) in new[] { ("North gate", 60.0), ("South gate", 75) }) {
                var boxes = spread.Series.Add (name, ChartSeriesType.BoxPlot);

                foreach (var season in new[] { "Spring", "Summer", "Autumn", "Winter" })
                    boxes.Points.AddBox (season, Enumerable.Range (0, 40).Select (i => i == 0 ? middle + 70 : Around (middle, 30)));
            }

            Save ("box-plot", spread);

            var heat = new Chart { Title = "Visitors by hour" };
            heat.Legend.Position = ChartLegendPosition.Right;

            foreach (var (day, busy) in new[] { ("Monday", 20), ("Tuesday", 25), ("Wednesday", 30), ("Thursday", 35), ("Friday", 60), ("Saturday", 95), ("Sunday", 80) }) {
                var row = heat.Series.Add (day, ChartSeriesType.Heatmap);
                row.ShowLabels = true;
                row.LabelFormat = "N0";

                for (var hour = 9; hour < 18; hour++)
                    row.Points.Add ($"{hour}:00", day == "Monday" && hour == 12 ? null : busy * (1 - Math.Abs (hour - 13.5) / 6) + noise.Next (8));
            }

            Save ("heatmap", heat);

            foreach (var row in heat.Series)
                foreach (var point in row.Points)
                    point.Value -= 40;

            heat.ColorScale.Middle = 0;
            heat.Legend.Position = ChartLegendPosition.Bottom;
            heat.Title = "Visitors above and below the usual";
            Dark (heat);
            Save ("heatmap-middle-dark", heat);

            var prices = new Chart { Title = "Price of honey" };
            var jars = prices.Series.Add ("Price", ChartSeriesType.Candlestick);
            jars.Trend = new ChartTrend (ChartTrendType.MovingAverage, "5-day average") { Dashed = false, Color = Color.Gray };
            var last = 42.0;

            for (var day = 0; day < 24; day++) {
                var (open, close) = (last, Around (last + 0.2, 2.5));
                jars.Points.AddPrices (new DateTime (2026, 3, 2).AddDays (day), open, Math.Max (open, close) + noise.NextDouble (), Math.Min (open, close) - noise.NextDouble (), close);
                last = close;
            }

            Save ("candlestick", prices);
            jars.ChartType = ChartSeriesType.Ohlc;
            Dark (prices);
            Save ("ohlc-dark", prices);

            var errors = Months (ChartSeriesType.Column, ChartSeriesType.Line);

            foreach (var series in errors.Series)
                foreach (var point in series.Points)
                    point.SetError (12 + noise.Next (12));

            errors.Series[1].Trend = new ChartTrend (ChartTrendType.Linear, "South gate trend");
            errors.Series[0].ShowLabels = true;
            Save ("error-bars-trend", errors);

            var readership = new Chart { Title = "Readers" };
            var readers = readership.Series.Add ("Readers", ChartSeriesType.Scatter);
            readers.Trend = new ChartTrend (ChartTrendType.Exponential, "Steady readership");

            for (var week = 0; week < 40; week++)
                readers.Points.Add (week, 20 * Math.Exp (week * 0.07) * Around (1, 0.4));

            Save ("trend-exponential", readership);

            Chart Skills (ChartSeriesType type)
            {
                var chart = new Chart { Title = "What visitors rate, out of 10" };
                string[] names = ["Gardens", "Café", "Guided tours", "Parking", "Accessibility", "Shop", "Playground"];
                double?[] spring = [9, 6, 7, 4, 8, 5, 7], autumn = [8, 7, 8, 6, 7, 6, 4];

                foreach (var (name, values) in new[] { ("Spring", spring), ("Autumn", autumn) }) {
                    var series = chart.Series.Add (name, type);

                    for (var i = 0; i < names.Length; i++)
                        series.Points.Add (names[i], values[i]);
                }

                return chart;
            }

            Save ("radar", Skills (ChartSeriesType.Radar));

            var filled = Skills (ChartSeriesType.RadarArea);
            filled.Series[0].ShowLabels = true;
            filled.ValueAxis.Maximum = 10;
            filled.ValueAxis.References.AddLine (7, "Goal");
            filled.Legend.Position = ChartLegendPosition.Right;
            Dark (filled);
            Save ("radar-area-dark", filled);

            var gaps = Skills (ChartSeriesType.Radar);
            gaps.Series[0].Points[0].Value = null;
            gaps.Series[1].Points[3].Value = gaps.Series[1].Points[5].Value = null;
            gaps.ValueAxis.ShowStripes = true;
            gaps.ValueAxis.References.AddBand (6, 8, "Good").Color = Color.SeaGreen;
            gaps.CategoryAxis.References.AddBand (1, 3, "Paid for");
            gaps.Annotations.Add (gaps.Series[1].Points[4], "New ramps");
            Save ("radar-gaps", gaps);

            var signal = new Chart { Title = "Signal by direction (dB)" };
            signal.ValueAxis.Minimum = -30;
            var gain = signal.Series.Add ("Aerial", ChartSeriesType.PolarLine);
            var back = signal.Series.Add ("Reflector", ChartSeriesType.PolarArea);
            gain.ShowMarkers = back.ShowMarkers = false;

            for (var angle = 0; angle <= 360; angle += 5) {
                gain.Points.Add (angle, Math.Max (-30, 20 * Math.Log10 (Math.Abs (Math.Cos (angle * Math.PI / 180 * 1.5)) + 1e-9)));
                back.Points.Add (angle, Math.Max (-30, 20 * Math.Log10 ((0.05 + Math.Max (0, Math.Cos (angle * Math.PI / 180))) / 1.05)));
            }

            Save ("polar", signal);

            var clock = new Chart { Title = "Deliveries round the clock" };
            clock.CategoryAxis.Maximum = 24;
            clock.CategoryAxis.References.AddBand (9, 17, "Open");
            var vans = clock.Series.Add ("Vans", ChartSeriesType.PolarPoint);
            var bikes = clock.Series.Add ("Bicycles", ChartSeriesType.PolarPoint);

            for (var i = 0; i < 30; i++) {
                vans.Points.Add (Around (9, 5), (double?) Math.Abs (Around (12, 8)));
                bikes.Points.Add (Around (17, 5), (double?) Math.Abs (Around (6, 5)));
            }

            Dark (clock);
            Save ("polar-points-dark", clock);

            var level = new Chart { Title = "A hundred thousand readings" };
            level.CategoryAxis.Kind = ChartAxisKind.Number;
            level.ValueAxis.IncludeZero = false;
            var readings = level.Series.Add ("Level", ChartSeriesType.Line);
            readings.Points.AddRange (Enumerable.Range (0, 100000).Select (i => new ChartPoint (i, Math.Sin (i / 9000.0) * 4 + noise.NextDouble () * (i % 20000 < 300 ? 6 : 1.5))));
            Save ("many-line", level);

            var cloud = new Chart { Title = "Fifty thousand measurements" };
            cloud.ValueAxis.IncludeZero = false;

            foreach (var (name, middle) in new[] { ("First", 0.0), ("Second", 2.5) })
                cloud.Series.Add (name, ChartSeriesType.Scatter).Points.AddRange (Enumerable.Range (0, 25000).Select (_ => new ChartPoint (middle + Around (0, 2) + Around (0, 2), middle / 2 + Around (0, 2) + Around (0, 2))));

            Save ("many-scatter", cloud);

            foreach (var dark in new[] { false, true }) {
                using var form = new Form { ClientSize = new Size (650, 280) };
                KpiTile[] tiles = [
                    new () { Title = "Visitors this month", Value = 8420, PreviousValue = 7480, ComparisonText = "since last month", Trend = [5200, 6100, 5900, 7000, 7480, 8420] },
                    new () { Title = "Average wait", Value = 6.5, PreviousValue = 5.2, ValueFormat = "0.0 \"min\"", HigherIsBetter = false, ComparisonText = "since last month", TrendType = ChartSeriesType.Column, Trend = [4, 4.4, 5.1, 4.9, 5.2, 6.5] },
                    new () { Title = "Energy used", Value = 1204, PreviousValue = 1310, HigherIsBetter = false, TrendType = ChartSeriesType.SplineArea, Trend = [1500, 1420, 1390, 1350, 1310, 1204] },
                    new () { Title = "A title that is far too long for the tile it is in", Value = 1234567890.12, PreviousValue = 1234567890 },
                    new () { Title = "Nothing yet" },
                    new () { Title = "Low", Value = 12, PreviousValue = 0, Trend = [1, 2, 3], Height = 80 },
                ];

                for (var i = 0; i < tiles.Length; i++) {
                    tiles[i].Location = new Point (10 + i % 3 * 212, 10 + i / 3 * 132);

                    if (dark)
                        Dark (tiles[i]);
                    else
                        tiles[i].BackColor = Color.White;

                    form.Controls.Add (tiles[i]);
                }

                form.Show ();
                File.WriteAllBytes (Path.Combine (directory!, dark ? "tiles-dark.png" : "tiles.png"), Headless.HeadlessRenderer.CapturePng (form));
            }

            foreach (var type in new[] { ChartSeriesType.Line, ChartSeriesType.Column, ChartSeriesType.SplineArea }) {
                using var spark = new Chart { Sparkline = true, Title = "Not shown" };
                spark.ValueAxis.IncludeZero = type == ChartSeriesType.Column;
                spark.AddSeries ("Visits", type, 120, 98, 143, 130, 160, 152, 181, 170, 190);
                using var file = File.Create (Path.Combine (directory!, "spark-" + type.ToString ().ToLowerInvariant () + ".png"));
                spark.SavePng (file, new Size (160, 36), 3);
            }
        }
    }
}
