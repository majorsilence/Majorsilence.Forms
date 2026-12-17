# Charts (`Majorsilence.Forms.Charting`)

`Chart` draws column, bar, line, area, range, waterfall, dumbbell, bullet, scatter, bubble, pie and doughnut charts, histograms, box plots, heatmaps, candlesticks, radar and polar charts and more. It is a control like any other: dock it, theme it,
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
| `RangeColumn`, `RangeBar`, `RangeArea` | From a lowest to a highest value, such as temperatures or opening hours |
| `Waterfall` | How increases and decreases turn one total into another |
| `Dumbbell` | Two values of each category, such as before and after |
| `Bullet` | A value against a target |
| `Pie`, `Doughnut` | Shares of a whole, with few slices |
| `Funnel` | How many are left at each stage of a process |
| `Pyramid` | Shares of a whole that are levels, the first at the top |
| `Treemap` | Shares of a whole with too many parts for a pie |
| `RadialGauge`, `LinearGauge` | One value, or a few, on a scale with a known end |
| `Histogram` | How often values occur, from many measurements of one thing |
| `BoxPlot` | How the spread of values differs between categories |
| `Heatmap` | A value for every pair of two sets of categories, such as days and hours |
| `Candlestick`, `Ohlc` | The first, highest, lowest and last price of each period |
| `Radar`, `RadarArea` | How a few things compare on several measures with the same scale |
| `PolarLine`, `PolarArea`, `PolarPoint` | Values by angle: a direction, or a time of day |

Bars, range bars, dumbbells, bullets and linear gauges are horizontal. They can share a chart with each other but not with the other types.
A pie, doughnut, funnel, pyramid, treemap or radial gauge must be the only visible series. The rest can all share one. Heatmap series can only share a chart with each other, and so can radar series, and polar series. A chart that breaks these rules shows a message saying so in place of the plot, and does not throw.

`Stacking` puts column, bar or area series that share a category on top of each other: `Stacked` by value, `Percent` as shares of
100%. Columns and areas in one chart are stacked separately, and so are series on different value axes.

## Ranges, waterfalls and bullets

A range has a `Low` as well as a `Value`:

```csharp
var range = chart.Series.Add ("Temperature", ChartSeriesType.RangeColumn);
range.Points.Add ("January", -8, 1);   // category, low, high
```

A point without both is left out. `RangeArea` fills the space between the two lines. A `Dumbbell` has a ring at `Low` and a filled dot at
`Value`, and either can be the larger.

Each bar of a `Waterfall` starts where the one before ended. A total stands on zero:

```csharp
var members = chart.Series.Add ("Members", ChartSeriesType.Waterfall);
members.Points.AddTotal ("March", 420);   // the running total becomes 420
members.Points.Add ("Joined", 160);
members.Points.Add ("Left", -130);
members.Points.AddTotal ("June");         // the sum so far: 450
```

Increases have the series' colour, and `DecreaseColor` and `TotalColor` set the other two. Labels and tooltips give changes a sign, so
which way they go does not depend on colour.

A `Bullet` is a bar with a `Target`. `BulletRanges` shades the space behind it, for poor, fair and good for example:

```csharp
var goals = chart.Series.Add ("This year", ChartSeriesType.Bullet);
goals.BulletRanges = [50, 75, 100];       // where each range ends
goals.Points.Add ("Visitors", 82).Target = 90;
```

A point can have its own `BulletRanges`. `TargetName` is what tooltips and screen readers call the target.

None of these is stacked, whatever `Stacking` is.

## Funnels, pyramids and treemaps

These take points with a category and a value, as a pie does:

```csharp
var stages = chart.Series.Add ("Orders", ChartSeriesType.Funnel);
stages.ShowLabels = true;
stages.Points.Add ("Visited", 5200);
stages.Points.Add ("Signed up", 2100);
stages.Points.Add ("Bought", 420);
```

The width of a funnel's stage is its value, and its percentage is of the first stage. In a pyramid and a treemap the area is the value and the
percentage is of the whole. A treemap puts the largest first, has one colour unless its points have their own, and writes each category in its
rectangle where there is room; `ShowLabels` adds the values. The tooltip has both for the ones that are too small.

## Gauges

```csharp
var tank = chart.Series.Add ("Tank", ChartSeriesType.RadialGauge);
tank.Points.Add ("Percent full", 68);
(chart.ValueAxis.Minimum, chart.ValueAxis.Maximum) = (0, 100);
chart.ValueAxis.References.AddBand (0, 20, "Low").Color = Color.Firebrick;
chart.ValueAxis.References.AddLine (75, "Goal");
```

Set the `Maximum` of the axis, or the gauge ends at a round number above the value. One value is written in the middle. Several are arcs inside
each other and are named in the legend, as are the bands and lines of the axis. `ValueAxis.Visible = false` takes the scale away.

A `LinearGauge` is a bar on a track as long as the axis, one for each point, and can have a `Target` as a bullet can.

## Sparklines and tiles

`Sparkline = true` leaves out everything but the data, for a chart the size of a word:

```csharp
var chart = new Chart { Sparkline = true, Size = new Size (120, 28) };
chart.ValueAxis.IncludeZero = false;   // for a line, so that small changes show
```

The values fill the height, and a line has one marker, at its latest value. Tooltips, the keyboard and screen readers work as usual.

A `KpiTile` is a control of its own, with one number, how it has changed, and optionally a sparkline:

```csharp
form.Controls.Add (new KpiTile {
    Title = "Average wait", Value = 6.5, ValueFormat = "0.0 \"min\"",
    PreviousValue = 5.2, ComparisonText = "since last month",
    HigherIsBetter = false,
    Trend = [4, 4.4, 5.1, 4.9, 5.2, 6.5],
});
```

The change is a percentage of `PreviousValue`, or an amount if that is zero. The arrow is green for a change for the better and red for the
worse, which `HigherIsBetter` decides. A number too long for the tile is made smaller, and a trend that does not fit is left out.

## Histograms and box plots

`AddBins` counts values into bins of equal width with round edges:

```csharp
chart.Series.Add ("Weekday", ChartSeriesType.Histogram).Points.AddBins (minutes);
```

It chooses how many bins from how spread out the values are. `AddBins (minutes, 20)` asks for about 20. A value on an edge is in the bin that
starts there, and the highest is in the last bin. The axis is a number axis.

Two histograms in one chart show through each other. Give them bins of the same width, or their heights do not compare:

```csharp
weekday.Points.AddBinsOfWidth (weekdayMinutes, 10);
weekend.Points.AddBinsOfWidth (weekendMinutes, 10);
```

For bins that are
counted elsewhere, or are dates, add points with an `X`, an `XEnd` and a `Value`.

`AddBox` works out a box from values:

```csharp
var visits = chart.Series.Add ("Minutes", ChartSeriesType.BoxPlot);
visits.Points.AddBox ("Spring", springMinutes);
visits.Points.AddBox ("Summer", summerMinutes);
```

The box is the middle half of the values with a line at the median. Quartiles are interpolated as `QUARTILE.INC` in a spreadsheet does. Each
whisker goes to the furthest value within one and a half times the height of the box, and values beyond are drawn as rings. If the numbers are
already known, set `ChartPoint.Box` to a `ChartBox`.

## Heatmaps

Each series is a row, the first at the top, and each category is a column:

```csharp
foreach (var day in days) {
    var row = chart.Series.Add (day.Name, ChartSeriesType.Heatmap);

    foreach (var hour in day.Hours)
        row.Points.Add (hour.Name, hour.Visitors);
}
```

A missing value is an empty place. In the place of the legend is a strip that says what the colours mean. `ColorScale` sets the colours and
the values at their ends. For values that go both ways from something, set its `Middle`:

```csharp
chart.ColorScale.Middle = 0;   // one colour above zero, another below
```

## Prices

```csharp
var price = chart.Series.Add ("Price", ChartSeriesType.Candlestick);
price.Points.AddPrices (new DateTime (2026, 3, 2), open: 42, high: 43.5, low: 41.6, close: 42.8);
```

A candle is hollow when the price rose and filled when it fell, so which way it went does not depend on colour. `DecreaseColor` sets the
colour of those that fell. `Ohlc` shows the same four numbers as a line with a tick on each side. Dates are next to each other, without gaps
for days that have no prices, unless `CategoryAxis.Kind` is `DateTime`. The value axis does not start at zero for prices.

## Error bars and trends

`SetError` gives a point an error bar, and `ErrorBelow` and `ErrorAbove` one that is not the same both ways:

```csharp
series.Points.Add ("Spring", 120).SetError (14);   // 106 to 134
```

`Trend` draws a line through a series: `Linear`, `Exponential`, or a `MovingAverage` over its `Period`:

```csharp
series.Trend = new ChartTrend (ChartTrendType.MovingAverage, "5-day average") { Period = 5 };
```

With a name it is in the legend. On a category axis the categories count as evenly spaced, and missing values are left out. An exponential
trend also leaves out zero and less. Column, bar, line, spline, step, area and scatter series have both, bubbles, candlesticks and OHLC only
trends, and stacked series neither.

## Radar and polar charts

A radar has a spoke for each category, clockwise from the top, and the value is how far out a point is:

```csharp
var spring = chart.Series.Add ("Spring", ChartSeriesType.RadarArea);
spring.Points.Add ("Gardens", 9);
spring.Points.Add ("Café", 6);
spring.Points.Add ("Parking", 4);
chart.ValueAxis.Maximum = 10;
```

The line closes unless a value is missing. The shape depends on the order of the categories, so compare distances from the centre and not areas.

A polar chart takes an angle in place of a category. Angles are in degrees, clockwise from the top:

```csharp
var signal = chart.Series.Add ("Signal", ChartSeriesType.PolarLine);
signal.Points.Add (0, 12);    // angle, value
signal.Points.Add (45, 9);
```

Points are joined in the order they were added, and the line does not close by itself: for that, add the first point again at the end. An area
that is not closed is filled to the centre. `CategoryAxis.Minimum` and `Maximum` are one time round, so `Maximum = 24` makes a clock.

In both, the filled types start at zero. The others do too unless `ValueAxis.IncludeZero` is off. There is one value axis, its reference
lines and bands are rings, and those of the category axis are spokes and slices. Their names are in the legend. Axis titles are not shown, and
these charts do not zoom.

## Reference lines and bands

`References` on any axis marks values on it:

```csharp
chart.ValueAxis.References.AddLine (500, "Goal");
chart.ValueAxis.References.AddBand (18, 24, "Comfortable");
chart.CategoryAxis.References.AddLine (new DateTime (2026, 8, 1), "Deadline");
```

The axis is made long enough to show a line, but not a band, and neither moves a fixed `Minimum` or `Maximum`. On a category axis the first
category is from 0 to 1, so 0.5 is its middle. Lines are in front of the data and bands behind it. `Color` sets the colour of one, and
`Chart::reference` in a theme that of all of them. Screen readers are given each one that has a `Text`.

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

## More value axes, and logarithmic ones

`UseSecondaryAxis` puts a series on `SecondaryValueAxis`, on the other side of the plot, for a second unit:

```csharp
chart.Series.Add (new ChartSeries ("Spend", ChartSeriesType.Line) { UseSecondaryAxis = true });
chart.SecondaryValueAxis.Title = "Dollars per visit";
```

For a third unit and more, add axes to `MoreValueAxes` and name one as the `ValueAxis` of a series:

```csharp
var rain = chart.MoreValueAxes.Add ("Rain (mm)");                       // on the right, or above bars
var wind = chart.MoreValueAxes.Add ("Wind (km/h)", ChartAxisSide.Near);  // on the left, or below them
chart.Series.Add (new ChartSeries ("Rain", ChartSeriesType.Line) { ValueAxis = rain });
```

Each goes outside those already on its side, and is shown while a visible series is on it. It has the settings of any value axis, with its gridlines off.
`ValueAxis` on an annotation works in the same way. Each axis takes room from the plot and is one more scale to read, so three or four measures are often clearer as
charts above each other.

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

A number or a date read by `CategoryMember` is also the point's X value. `SizeMember` gives a bubble's size, `LowMember` the low end of a
range, `TargetMember` a bullet's target, and `TotalMember`, true or false, the totals of a waterfall. `OpenMember`, `HighMember` and `LowMember` give the
prices of a candlestick, whose close is `ValueMember`, and `ErrorMember` an error bar the same length both ways.

A source that announces its changes (`BindingList<T>`, `ObservableCollection<T>`, `DataTable`) is followed. For a plain list, call
`DataBind ()` after changing it. A series can have its own `DataSource`.

When an item is added to or removed from such a list, only that item is read. Other changes read the whole list again.

## Data that keeps coming

Add points as they arrive, and set `Limit` to keep only the latest:

```csharp
series.Points.Limit = 600;
timer.Tick += (s, e) => series.Points.Add (DateTime.Now, sensor.Read ());
```

The chart draws once for any number of changes. `Points.AddRange` adds many at once, which is faster than one at a time. A tooltip stays open
and shows the new values. Like any control, a chart can only be changed on the UI thread: from another, use `BeginInvoke`.

`Limit` is for points added in code. On a bound series, take items out of the list instead: once it is longer than the `Limit`, every change reads all of it again.

## Very many points

A line or area of a hundred thousand points is quick enough to zoom and to update. Where several points fall in the same column of pixels,
only the first, last, highest and lowest are drawn, so no peak is lost. Zooming in shows the rest. Columns thinner than a pixel and scatter markers that others
cover are left out in the same way. Nothing has to be turned on, and every point still has its tooltip and can be reached by the keyboard and screen readers.

- Markers on a line are hidden while they are less than about 4 units apart, whatever `ShowMarkers` is, and come back when there is room.
- A chart of more than 5,000 points is not animated.
- Set `CategoryAxis.Kind` to `Number` or `DateTime` for long series. Thousands of category names cost memory and only a few fit.

## Annotations

`Annotations` puts notes on the chart, each with a line to what it is about:

```csharp
chart.Annotations.Add (series.Points[6], "Busiest month");
chart.Annotations.Add (4.5, 330, "Fair");                          // the middle of the fifth category, at 330
chart.Annotations.Add (new DateTime (2026, 8, 1), 330, "Fair");    // on a date axis
```

A note about a point works on every type of chart and moves with the point. It is hidden while the point is: when its series is hidden, or
it is zoomed out of view. On a bound chart it stays with the same item when the data is read again. A note about a place needs axes, which
are made long enough to show it unless they have a fixed limit.

A note goes where it covers the least. `Offset` puts it somewhere else, measured from what it is about to the middle of the text. `Color`
sets the border and line of one note, and `Chart::annotation` in a theme the text and background of all. Screen readers are given each note
and what it is about.

## Axes, legend and labels

- `CategoryAxis` and `ValueAxis` have `Title`, `LabelFormat`, `Visible` and `ShowGridLines`. Category labels turn when they would overlap;
  `CategoryAxis.LabelAngle` fixes the angle.
- `ValueAxis.Minimum` and `Maximum` fix the range. Otherwise it is chosen from the data. `IncludeZero` is on by default.
- `Legend.Position` is `Bottom`, `Top`, `Left` or `Right`. `Legend.Visible` turns it off. `Legend.AllowToggle` makes each name a switch
  that hides or shows its series.
- `ShowLabels` on a series writes each value beside its point, and `LabelContent` chooses the value, its percentage or its category.
  The label of a pie slice that is too small for it goes beside the pie. Where those would overlap they move apart, with a line from each to
  its slice. If there is not enough room for all, the smallest slices have none.

## Zooming

`ZoomMode` lets the user zoom the `Category` axis, the `Value` axes or `Both`. It is `None` until you set it.

| To | Mouse or touch | Keyboard |
|---|---|---|
| Zoom in or out | Wheel, or pinch | `+`, `-` |
| Zoom to a rectangle | Drag with Shift held | |
| Move | Drag | Ctrl and an arrow key |
| Show everything | Double-click away from the data | `0` |

A chart in a scrolling panel keeps the wheel while it can zoom, and gives it back once everything is shown.

Code can zoom whatever `ZoomMode` is:

```csharp
chart.CategoryAxis.Zoom (2, 5);        // the third to the fifth category
chart.ValueAxis.Zoom (100, 200);
chart.ResetZoom ();
```

On a number or date axis the limits are X values. `ViewMinimum` and `ViewMaximum` say what is shown, and `ZoomChanged` is raised when it
changes. `Minimum` and `Maximum` are something else: the ends of the axis, which zooming does not go past. The view stays when the data
changes, so call `ResetZoom` when showing something different, in a drill-down for example.

## Crosshair

With `ShowCrosshair` a line follows the pointer, or the arrow keys, from category to category, and one tooltip gives the value of every
series there. In a scatter or bubble chart it crosses at the nearest point, and in a radar or polar chart it is a spoke.

## Selection

`SelectionMode` is `None`, `One` or `Multiple`. A click or Enter selects a point and fades the others. In `Multiple`, Ctrl and a click, or
Ctrl+Space, adds or removes one. A click on nothing clears the selection.

```csharp
chart.SelectionMode = ChartSelectionMode.Multiple;
chart.SelectionChanged += (s, e) => Show (chart.SelectedPoints.Select (p => (Season) p.Tag!));
```

`SetSelected` and `ClearSelection` do it from code. When a bound chart reads its source again, a point stays selected if its item is still
there.

## Animation

`AnimationDuration` makes a change to the data move to its new place in place of jumping:

```csharp
chart.AnimationDuration = TimeSpan.FromMilliseconds (300);
```

It does nothing on a system set to reduce motion, or for a chart of more than 5,000 points. Clicks, keys and screen readers use the new data from the start. Zooming and resizing are
not animated.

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
| 1 to 9 | Hides or shows a series, with `Legend.AllowToggle` |

In a pie, all four arrows go round the slices. In a radar or polar chart Left and Right go round, and Up and Down change series. Until a point is outlined, Enter and Escape still reach the form's default and cancel
buttons.

## Accessibility

`Title` is the chart's name to a screen reader, unless `AccessibleName` is set. Under the chart there is a group for each series and an
element for each point with its value; the slices of a pie, and the parts of the other types that have a chart to themselves, are directly under the chart. With `Legend.AllowToggle` there is a check box for each
name in the legend, and trends, and reference lines and bands that have a text, are there too. The same elements are in the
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

A tile is styled by `KpiTile`, with the parts `title`, `value`, `good` and `bad`. Its sparkline has the colour of `Chart::series-1`.

In code, `Chart.Palette` replaces the whole set, `ChartSeries.Color` sets one series and `ChartPoint.Color` one point. Each beats the
ones before it, and all of them beat the theme.

## Saving an image

```csharp
using var file = File.Create ("chart.png");
chart.SavePng (file, new Size (800, 500), scale: 2);   // 1600 × 1000 pixels
```

The picture is zoomed as the chart is, and leaves out the selection and the crosshair. `ToBitmap` returns the same picture as a `Majorsilence.Forms.Drawing.Bitmap`. Neither needs the chart to be on screen.

## Printing

```csharp
using var document = chart.CreatePrintDocument ();
document.PrintToPdf ("chart.pdf");                                  // or document.Print ()

using var preview = new PrintPreviewDialog { Document = document };
preview.ShowDialog (this);
```

The document has one page, landscape for a wide chart, with the chart as large as the margins allow in the proportions it has on the form.
`document.DefaultPageSettings` changes the paper, margins and direction. To put a chart on a page with other things, call `DrawForPrint`
in a `PrintPage` handler:

```csharp
report.PrintPage += (s, e) => chart.DrawForPrint (e.Graphics, new RectangleF (100, 300, 650, 350));   // hundredths of an inch
```

Both leave out the background, and print a dark chart in the colours of a light one. Series colours set in code are kept. `Draw` is the same for
other drawings, with the colours the chart has on the form.
