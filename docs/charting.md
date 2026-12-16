# Charts (`Majorsilence.Forms.Charting`)

`Chart` draws column, bar, line, area, scatter, bubble, pie and doughnut charts. It is a control like any other: dock it, theme it,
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
| `Area`, `SplineArea` | The same as a line, where the amount matters as well as the change. Best stacked, or alone |
| `Scatter` | How two measurements relate |
| `Bubble` | The same with a third measurement, shown as the area of each circle |
| `Pie`, `Doughnut` | Shares of a whole, with few slices |

Every type except bar, pie and doughnut can share a chart. Bar series cannot be mixed with the others, and a pie or doughnut must be the
only visible series. A chart that breaks these rules shows a message saying so in place of the plot, and does not throw.

`Stacking` puts column, bar or area series that share a category on top of each other: `Stacked` by value, `Percent` as shares of
100%. Columns and areas in one chart are stacked separately, and so are series on different value axes.

## Numbers and dates along the bottom

Give points an X value in place of a category, and a size for a bubble:

```csharp
var towns = chart.Series.Add ("Towns", ChartSeriesType.Bubble);
towns.Points.Add (12.5, 40, 900);   // x, value, size
```

A chart of only scatter and bubble series uses a number or date axis by itself. For lines, areas, columns and bars set
`CategoryAxis.Kind`, and points are then spaced by how far apart they are and not evenly:

```csharp
chart.CategoryAxis.Kind = ChartAxisKind.DateTime;
series.Points.Add (new DateTime (2026, 6, 1), 23);
```

Ticks are on the calendar: the first of a month, or a Monday. `CategoryAxis.Minimum` and `Maximum` fix the range; for dates they take
`DateTime.ToOADate ()`.

## Two value axes, and logarithmic ones

`UseSecondaryAxis` puts a series on `SecondaryValueAxis`, on the other side of the plot, for a second unit:

```csharp
chart.Series.Add (new ChartSeries ("Spend", ChartSeriesType.Line) { UseSecondaryAxis = true });
chart.SecondaryValueAxis.Title = "Dollars per visit";
```

Where two lines on different scales cross means nothing, and readers often think it does. Title both axes, and consider two charts.

`Logarithmic` on either value axis makes equal distances equal ratios, for values that differ by many times. It has no place for zero or
less, so those points are left out, as missing values are. It cannot be combined with `Percent`.

## Data binding

`DataSource` takes anything that can be enumerated, a `DataTable` or a `BindingSource`. Each series names the members it reads:

```csharp
chart.DataSource = seasons;
chart.Series.Add (new ChartSeries ("Adults") { CategoryMember = "Name", ValueMember = "Adults" });
chart.Series.Add (new ChartSeries ("Children") { CategoryMember = "Name", ValueMember = "Children" });
```

A number or a date read by `CategoryMember` is also the point's X value, and `SizeMember` gives a bubble's size.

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

Zooming and panning, a crosshair, selection, animation and annotations. See
[issue #784](https://github.com/majorsilence/Majorsilence.Forms/issues/784).
