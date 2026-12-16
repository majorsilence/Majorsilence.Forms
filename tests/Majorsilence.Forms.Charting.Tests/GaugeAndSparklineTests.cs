using System;
using System.Drawing;
using System.Linq;
using Majorsilence.Forms.Charting.Layout;
using Xunit;

namespace Majorsilence.Forms.Charting.Tests
{
    public class GaugeAndSparklineTests
    {
        private static Chart Gauge (params double?[] values)
        {
            var chart = Charts.With (ChartSeriesType.RadialGauge, values);
            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 100);
            return chart;
        }

        // ── Radial ─────────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void An_arc_is_filled_as_far_as_its_value ()
        {
            var layout = Gauge (25, 100, 0, 250).Arrange ();
            var arcs = layout.Slices ();
            var parts = layout.Gauge!;

            Assert.Equal ([parts.Sweep / 4, parts.Sweep, 0, parts.Sweep], arcs.Select (a => a.SweepAngle), (a, b) => Math.Abs (a - b) < 0.01f);
            Assert.All (arcs, a => Assert.Equal (parts.Start, a.StartAngle, 0.01f));

            for (var i = 1; i < arcs.Length; i++)
                Assert.True (arcs[i].OuterRadius < arcs[i - 1].InnerRadius);
        }

        [Fact]
        public void A_negative_value_goes_back_from_zero ()
        {
            var chart = Gauge (-50);
            chart.ValueAxis.Minimum = -100;
            var layout = chart.Arrange ();
            var arc = layout.Slices ().Single ();

            Assert.Equal (layout.Gauge!.Start + layout.Gauge.Sweep / 4, arc.StartAngle, 0.01f);
            Assert.Equal (layout.Gauge.Sweep / 4, arc.SweepAngle, 0.01f);
        }

        [Fact]
        public void The_unfilled_part_of_an_arc_can_be_pointed_at_too ()
        {
            var layout = Gauge (10).Arrange ();
            var arc = layout.Slices ().Single ();
            var middle = (arc.InnerRadius + arc.OuterRadius) / 2;

            Assert.Same (arc, layout.HitTest (new Point ((int) arc.Center.X, (int) (arc.Center.Y - middle))));
            Assert.Null (layout.HitTest (new Point ((int) arc.Center.X, (int) (arc.Center.Y + middle))));
            Assert.Null (layout.HitTest (Point.Round (arc.Center)));
        }

        [Fact]
        public void One_value_is_written_in_the_middle_and_several_are_in_the_legend ()
        {
            var one = Gauge (68).Arrange ();
            Assert.Equal (["68", "A"], one.CenterTexts.Select (t => t.Text));
            Assert.Empty (one.Legend);

            var two = Gauge (68, 20).Arrange ();
            Assert.Empty (two.CenterTexts);
            Assert.Equal (["A", "B"], two.Legend.Select (e => e.Text));
            Assert.Equal (2, two.Marks.Select (m => m.Color).Distinct ().Count ());
        }

        [Theory]
        [InlineData (400, 300)]
        [InlineData (200, 400)]
        [InlineData (600, 160)]
        public void All_of_a_gauge_is_inside_the_chart (int width, int height)
        {
            var chart = Gauge (68);
            chart.Title = "Heading";
            var layout = chart.Arrange (width, height);
            var (center, radius) = (layout.Gauge!.Center, layout.Gauge.Radius);

            Assert.True (center.X - radius >= 0 && center.X + radius <= width && center.Y - radius >= layout.Title!.Location.Y);
            Assert.Equal (["0", "20", "40", "60", "80", "100"], layout.ValueLabels.Select (l => l.Text));

            Assert.All (layout.ValueLabels, l => {
                Assert.InRange (l.Location.X, l.Size.Width / 2, width - l.Size.Width / 2);
                Assert.InRange (l.Location.Y, l.Size.Height / 2, height - l.Size.Height / 2);
                Assert.True (MarkerMark.Distance (l.Location, center) > radius);
            });
        }

        [Fact]
        public void Bands_and_lines_are_arcs_and_are_named_in_the_legend ()
        {
            var chart = Gauge (68);
            chart.ValueAxis.References.AddBand (0, 25, "Low").Color = Color.Firebrick;
            chart.ValueAxis.References.AddBand (90, 300, "High");
            chart.ValueAxis.References.AddLine (50, "Goal");
            chart.ValueAxis.References.AddLine (150, "Out of reach");
            var layout = chart.Arrange ();
            var (start, sweep) = (layout.Gauge!.Start, layout.Gauge.Sweep);

            Assert.Equal ([(start, sweep * 0.25f), (start + sweep * 0.9f, sweep * 0.1f), (start + sweep / 2, 0)], layout.References.Select (r => r.Arc!.Value),
                (a, b) => Math.Abs (a.Item1 - b.Item1) < 0.01f && Math.Abs (a.Item2 - b.Item2) < 0.01f);
            Assert.Equal (["Low", "High", "Goal"], layout.Legend.Select (e => e.Text));
            Assert.Equal (Color.Firebrick.ToArgb (), layout.Legend[0].Color!.Value.ToArgb ());
            Assert.True (layout.Slices ()[0].OuterRadius < layout.Gauge.Radius - layout.Gauge.ZoneWidth);

            chart.Size = new Size (400, 300);
            var names = Enumerable.Range (0, chart.AccessibilityObject.GetChildCount ()).Select (i => chart.AccessibilityObject.GetChild (i)!)
                .Where (c => c.Role == AccessibleRole.StaticText).Select (c => c.Name);
            Assert.Equal (["Low: 0 – 25", "High: 90 – 300", "Goal: 50"], names);
        }

        [Fact]
        public void Bands_lines_and_the_unfilled_arc_are_painted ()
        {
            using var chart = Gauge (10);
            chart.BackColor = Color.White;
            chart.Size = new Size (400, 300);
            chart.ValueAxis.References.AddBand (40, 60).Color = Color.FromArgb (1, 200, 3);
            var line = chart.ValueAxis.References.AddLine (75);
            (line.Color, line.LineWidth) = (Color.FromArgb (200, 1, 3), 4);
            using var bitmap = chart.ToBitmap (chart.Size);
            var layout = chart.CurrentLayout ();
            var (gauge, arc) = (layout.Gauge!, layout.Slices ()[0]);

            Color At (float part, float radius)
            {
                var (sin, cos) = MathF.SinCos ((gauge.Start + part * gauge.Sweep) * MathF.PI / 180);
                return bitmap.GetPixel ((int) (gauge.Center.X + radius * cos), (int) (gauge.Center.Y + radius * sin));
            }

            var middle = (arc.InnerRadius + arc.OuterRadius) / 2;
            Assert.Equal (Color.FromArgb (1, 200, 3), At (0.5f, gauge.Radius - gauge.ZoneWidth / 2));
            Assert.Equal (Color.FromArgb (200, 1, 3), At (0.75f, middle));
            Assert.Equal (arc.Color.ToArgb (), At (0.05f, middle).ToArgb ());
            Assert.NotEqual (Color.White.ToArgb (), At (0.4f, middle).ToArgb ());
            Assert.NotEqual (arc.Color.ToArgb (), At (0.4f, middle).ToArgb ());
            Assert.Equal (Color.White.ToArgb (), At (0.9f, gauge.Radius - gauge.ZoneWidth / 2).ToArgb ());
        }

        [Fact]
        public void A_gauge_refuses_a_logarithmic_axis ()
        {
            var chart = Gauge (10);
            chart.ValueAxis.Logarithmic = true;
            Assert.Contains ("logarithmic", chart.Arrange ().Message, StringComparison.Ordinal);
        }

        // ── Linear ─────────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_linear_gauge_has_a_track_as_long_as_the_axis_and_can_have_a_target ()
        {
            var chart = Charts.With (ChartSeriesType.LinearGauge, 25, 50);
            chart.ValueAxis.Maximum = 100;
            chart.Series[0].Points[0].Target = 80;
            chart.Series[0].BulletRanges = [10, 20];   // for bullets
            var layout = chart.Arrange ();
            var bars = layout.Bars ();
            var track = Assert.Single (bars[0].Bullet!.Ranges);

            Assert.Equal ((layout.PlotArea.Left, layout.PlotArea.Right), (track.Left, track.Right));
            Assert.Equal (bars[0].Bounds.Height, track.Height, 0.05f);
            Assert.Equal (track.Width / 4, bars[0].Bounds.Width, 0.05f);
            Assert.Equal (layout.PlotArea.Left + track.Width * 0.8f, bars[0].Bullet!.Target!.Value.X + bars[0].Bullet!.Target!.Value.Width / 2, 0.05f);
            Assert.Null (bars[1].Bullet!.Target);
            Assert.Contains ("80", Chart.ToolTipText (bars[0]), StringComparison.Ordinal);

            chart.ValueAxis.Maximum = null;
            chart.Series[0].BulletRanges = [5000];
            Assert.True (chart.Arrange ().Scale!.Maximum <= 100);
        }

        // ── Sparklines ─────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_sparkline_has_only_the_data_and_uses_all_of_its_height ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 103, 117, 111);
            chart.Title = "Heading";
            chart.ValueAxis.IncludeZero = false;
            chart.ValueAxis.Title = "Up";
            chart.CategoryAxis.Title = "Along";
            chart.ValueAxis.References.AddLine (110, "Goal");
            chart.Sparkline = true;
            chart.AddSeries ("Second", ChartSeriesType.Line, 104, 105, 106);
            var layout = chart.Arrange (120, 30);

            Assert.Null (layout.Title);
            Assert.Empty (layout.ValueLabels);
            Assert.Empty (layout.CategoryLabels);
            Assert.Empty (layout.Legend);
            Assert.Null (Assert.Single (layout.References).Label);
            Assert.Equal ((103, 117), (layout.Scale!.Minimum, layout.Scale.Maximum));
            Assert.True (layout.PlotArea.Height >= 20 && layout.PlotArea.Width >= 110, layout.PlotArea.ToString ());
            Assert.Equal (layout.PlotArea.Top, layout.Markers ()[1].Center.Y, 0.05f);
        }

        [Fact]
        public void A_sparkline_marks_the_latest_value_only ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 1, 3, 2, null);
            Assert.Equal ([true, true, true], chart.Arrange ().Markers ().Select (m => m.Visible));

            chart.Sparkline = true;
            Assert.Equal ([false, false, true], chart.Arrange ().Markers ().Select (m => m.Visible));

            chart.Series[0].ShowMarkers = false;
            Assert.DoesNotContain (chart.Arrange ().Markers (), m => m.Visible);
        }

        [Fact]
        public void Equal_values_and_fixed_limits_still_work_in_a_sparkline ()
        {
            var chart = Charts.With (ChartSeriesType.Line, 5, 5);
            chart.ValueAxis.IncludeZero = false;
            chart.Sparkline = true;
            var plot = chart.Arrange (120, 30).PlotArea;
            Assert.All (chart.Arrange (120, 30).Markers (), m => Assert.InRange (m.Center.Y, plot.Top + plot.Height / 4, plot.Bottom - plot.Height / 4));

            (chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 10);
            chart.Series[0].Points[0].Value = 6;
            Assert.Equal ((0, 10), (chart.Arrange ().Scale!.Minimum, chart.Arrange ().Scale!.Maximum));
        }
    }
}
