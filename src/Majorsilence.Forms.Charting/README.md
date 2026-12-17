# Majorsilence.Forms.Charting

A `Chart` control for [Majorsilence.Forms](https://www.nuget.org/packages/Majorsilence.Forms): column, bar, line,
area, range, waterfall, dumbbell, bullet, scatter, bubble, pie, doughnut, funnel and pyramid charts, histograms, box plots, heatmaps,
candlesticks, treemaps, gauges, radar and polar charts and sparklines. A `KpiTile`
shows one number and how it has changed. Both draw only through `Majorsilence.Forms.Drawing` and have no third-party charting dependency, so they
work on every backend.

```csharp
using Majorsilence.Forms.Charting;

var chart = new Chart { Dock = DockStyle.Fill, Title = "Visitors" };
var series = chart.Series.Add ("2026", ChartSeriesType.Column);
series.Points.Add ("Spring", 120);
series.Points.Add ("Summer", 340);
series.Points.Add ("Autumn", 210);
form.Controls.Add (chart);
```

Bind to a list, `DataTable` or `BindingSource`, and respond to clicks:

```csharp
chart.DataSource = seasons;
chart.Series.Add (new ChartSeries ("2026") { CategoryMember = "Season", ValueMember = "Visitors" });
chart.PointClick += (s, e) => ShowDetails (e.Point.Tag);   // the bound item
```

- `Stacking` stacks column, bar and area series, by value or as percentages.
- Number, date and logarithmic axes, and as many value axes as there are units.
- `References` on an axis adds lines and bands, such as a target or a normal range.
- `Trend` and `SetError` add trend lines and error bars.
- `CategoryAxis`, `ValueAxis` and `Legend` hold titles, formats, limits, gridlines and position.
- `ShowLabels`, `LabelContent` and `LabelFormat` on a series control its data labels.
- `ZoomMode`, `ShowCrosshair`, `SelectionMode`, `Legend.AllowToggle` and `AnimationDuration` turn on zooming, a crosshair,
  selection, hiding series from the legend and animated changes.
- `Annotations` adds notes with a line to a point or a place on the axes.
- `Points.Limit` keeps the latest points of live data, and lines of 100,000 points draw without losing a peak.
- `SavePng` writes the chart as an image at any size, and `CreatePrintDocument` prints it, previews it or makes a PDF.
- The arrow keys move between points and Enter clicks one. Screen readers are given every point.
- `Chart { … }` and `Chart::series-1 { … }` rules in a CSS theme set its colours.

[Full guide](https://github.com/majorsilence/Majorsilence.Forms/blob/main/docs/charting.md)

A pie, doughnut, funnel, pyramid, treemap or radial gauge must be the only visible series, and horizontal series (bar, range bar, dumbbell, bullet,
linear gauge), heatmaps, radar series and polar series cannot be mixed with the others. The chart
says so in place of the plot when they are.
