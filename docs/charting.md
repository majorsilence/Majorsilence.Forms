# Charts (`Majorsilence.Forms.Charting`)

`Chart` draws column, bar, line, spline, step, pie and doughnut charts. It is a control like any other: dock it, theme it,
and it works on every backend. It is in its own package, `Majorsilence.Forms.Charting`.

```csharp
using Majorsilence.Forms.Charting;

var chart = new Chart { Dock = DockStyle.Fill, Title = "Visitors" };
var series = chart.Series.Add ("2026", ChartSeriesType.Column);
series.Points.Add ("Spring", 120);
series.Points.Add ("Summer", 340);
series.Points.Add ("Autumn", null);   // no value: a gap, not a zero
form.Controls.Add (chart);
```

`samples/Charts` is a complete example. The API is this library's own. It is not `System.Windows.Forms.DataVisualization`.

## Choosing a type

| `ChartSeriesType` | Use it for |
|---|---|
| `Column` | Comparing amounts between a few categories |
| `Bar` | The same, with long category names or many categories |
| `Line`, `Spline` | Change along an ordered axis. A spline never goes above or below the points it joins |
| `StepLine` | A value that holds until it changes, such as a price |
| `Pie`, `Doughnut` | Shares of a whole, with few slices |

Column, line, spline and step series can share a chart. Bar series cannot be mixed with the others, and a pie or doughnut must be the
only visible series. A chart that breaks these rules shows a message saying so in place of the plot, and does not throw.

`Stacking` puts column or bar series that share a category on top of each other: `Stacked` by value, `Percent` as shares of 100%.

## Data binding

`DataSource` takes anything that can be enumerated, a `DataTable` or a `BindingSource`. Each series names the members it reads:

```csharp
chart.DataSource = seasons;
chart.Series.Add (new ChartSeries ("Adults") { CategoryMember = "Name", ValueMember = "Adults" });
chart.Series.Add (new ChartSeries ("Children") { CategoryMember = "Name", ValueMember = "Children" });
```

A source that announces its changes (`BindingList<T>`, `ObservableCollection<T>`, `DataTable`) is followed. For a plain list, call
`DataBind ()` after changing it. A series can have its own `DataSource`.

## Axes, legend and labels

- `CategoryAxis` and `ValueAxis` have `Title`, `LabelFormat`, `Visible` and `ShowGridLines`. Category labels turn when they would overlap;
  `CategoryAxis.LabelAngle` fixes the angle.
- `ValueAxis.Minimum` and `Maximum` fix the range. Otherwise it is chosen from the data. `IncludeZero` is on by default.
- `Legend.Position` is `Bottom`, `Top`, `Left` or `Right`. `Legend.Visible` turns it off.
- `ShowLabels` on a series writes each value beside its point, and `LabelContent` chooses the value, its percentage or its category.

## Clicks, keys and drill-down

`PointClick` gives the series and the point. A bound point's `Tag` is the item it was read from:

```csharp
chart.PointClick += (s, e) => ShowMonths (((Season) e.Point.Tag!).Name);
```

| Key | Does |
|---|---|
| Left, Right | The previous or next category (Up and Down in a bar chart) |
| Up, Down | The same category in another series (Left and Right in a bar chart) |
| Home, End | The first or last category |
| Enter, Space | Raises `PointClick` for the outlined point |
| Escape | Clears the outline |

In a pie, all four arrows go round the slices. Until a point is outlined, Enter and Escape still reach the form's default and cancel
buttons.

## Accessibility

`Title` is the chart's name to a screen reader, unless `AccessibleName` is set. Under the chart there is a group for each series and an
element for each point with its value; a pie's slices are directly under the chart. The same elements are in the
[automation](automation.md) tree, so a UI test can find a point.

## Colours and themes

Without a theme the text and lines come from the chart's `ForeColor` and `BackColor`, and the series colours from one of two sets of
eight: one for light backgrounds and one for dark. Within each, neighbouring colours were checked to be distinguishable with the common
kinds of colour blindness. They repeat after eight, so a chart with more series needs another way to tell them apart.

A [CSS theme](theming.md) can set them all:

```css
Chart { background-color: #ffffff; color: #222222; }
Chart::grid { color: #e4e4e4; }
Chart::series-1 { color: #1f6fd0; }
Chart::focus { color: #000000; }
```

In code, `Chart.Palette` replaces the whole set, `ChartSeries.Color` sets one series and `ChartPoint.Color` one point. Each beats the
ones before it, and all of them beat the theme.

## Saving an image

```csharp
using var file = File.Create ("chart.png");
chart.SavePng (file, new Size (800, 500), scale: 2);   // 1600 × 1000 pixels
```

`ToBitmap` returns the same picture as a `Majorsilence.Forms.Drawing.Bitmap`. Neither needs the chart to be on screen.

## Not there yet

Area, scatter and bubble charts, a second value axis, date and logarithmic axes, zooming and annotations. See
[issue #784](https://github.com/majorsilence/Majorsilence.Forms/issues/784).
