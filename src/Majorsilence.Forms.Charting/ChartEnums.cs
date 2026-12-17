namespace Majorsilence.Forms.Charting
{
    /// <summary>How a series is drawn.</summary>
    public enum ChartSeriesType
    {
        /// <summary>Vertical bars.</summary>
        Column,
        /// <summary>Horizontal bars. Horizontal types cannot share a chart with the others.</summary>
        Bar,
        /// <summary>Straight lines between points.</summary>
        Line,
        /// <summary>A smooth line through the points that never goes above or below neighbouring values.</summary>
        Spline,
        /// <summary>A line that holds each value until the next point.</summary>
        StepLine,
        /// <summary>A circle divided in proportion to the values. Must be the only series.</summary>
        Pie,
        /// <summary>A pie with a hole. Must be the only series.</summary>
        Doughnut,
        /// <summary>Straight lines with the space down to zero filled.</summary>
        Area,
        /// <summary>A smooth line, as for <see cref="Spline"/>, with the space down to zero filled.</summary>
        SplineArea,
        /// <summary>A marker at each point, placed by its <see cref="ChartPoint.X"/> and value.</summary>
        Scatter,
        /// <summary>A circle at each point, whose area is in proportion to its <see cref="ChartPoint.Size"/>.</summary>
        Bubble,
        /// <summary>Vertical bars from <see cref="ChartPoint.Low"/> to the value.</summary>
        RangeColumn,
        /// <summary>Horizontal bars from <see cref="ChartPoint.Low"/> to the value.</summary>
        RangeBar,
        /// <summary>The space between a line through each <see cref="ChartPoint.Low"/> and one through the values.</summary>
        RangeArea,
        /// <summary>Vertical bars that each start where the one before ended, to show how changes add up.
        /// A point with <see cref="ChartPoint.IsTotal"/> set stands on zero.</summary>
        Waterfall,
        /// <summary>Two dots joined by a horizontal line: a ring at <see cref="ChartPoint.Low"/> and a filled one at the value.</summary>
        Dumbbell,
        /// <summary>A thin horizontal bar with a line across it at <see cref="ChartPoint.Target"/>, over shaded ranges.</summary>
        Bullet,
        /// <summary>Stages one under the other, each as wide as its value, to show how many are left at each. Must be the only series.</summary>
        Funnel,
        /// <summary>A triangle cut into layers whose areas are in proportion to the values, the first at the top. Must be the only series.</summary>
        Pyramid,
        /// <summary>A rectangle divided into smaller ones whose areas are in proportion to the values, the largest first. Must be the only series.</summary>
        Treemap,
        /// <summary>An arc filled as far as the value, on the scale of <see cref="Chart.ValueAxis"/>. Several points are arcs inside each other. Must be the only series.</summary>
        RadialGauge,
        /// <summary>A horizontal bar on a track as long as the axis.</summary>
        LinearGauge,
        /// <summary>Touching vertical bars, each from its <see cref="ChartPoint.X"/> to its <see cref="ChartPoint.XEnd"/> on a number or date axis,
        /// to show how often values occur. <see cref="ChartPointCollection.AddBins"/> counts them.</summary>
        Histogram,
        /// <summary>For each category a box around the middle half of its values, a line at their median, and whiskers to the rest.
        /// <see cref="ChartPointCollection.AddBox"/> works them out.</summary>
        BoxPlot,
        /// <summary>A row of cells, one for each category, coloured by value on <see cref="Chart.ColorScale"/>. Every series is a row, the first at the top. Cannot share a chart with other types.</summary>
        Heatmap,
        /// <summary>Prices: a line from <see cref="ChartPoint.Low"/> to <see cref="ChartPoint.High"/>, and a box from <see cref="ChartPoint.Open"/> to the value, which is the
        /// close. The box is hollow when the price rose and filled when it fell.</summary>
        Candlestick,
        /// <summary>The same prices as a line, with a tick on the left at the open and one on the right at the close.</summary>
        Ohlc,
        /// <summary>A closed line round a centre, with a spoke for each category. The distance from the centre is the value. Cannot share a chart with types that are not radar.</summary>
        Radar,
        /// <summary>The same as <see cref="Radar"/> with the space inside the line filled.</summary>
        RadarArea,
        /// <summary>Straight lines between points placed by an angle, their <see cref="ChartPoint.X"/> in degrees clockwise from the top, and their distance from the centre, the value.
        /// They are joined in the order they are in. Cannot share a chart with types that are not polar.</summary>
        PolarLine,
        /// <summary>The same as <see cref="PolarLine"/> with the space between the line and the centre filled.</summary>
        PolarArea,
        /// <summary>A marker at each angle and distance.</summary>
        PolarPoint,
    }

    /// <summary>Which side of the plot a value axis is on.</summary>
    public enum ChartAxisSide
    {
        /// <summary>The side of <see cref="Chart.ValueAxis"/>: on the left, or below bars.</summary>
        Near,
        /// <summary>The side of <see cref="Chart.SecondaryValueAxis"/>: on the right, or above bars.</summary>
        Far,
    }

    /// <summary>How a <see cref="ChartTrend"/> follows its series.</summary>
    public enum ChartTrendType
    {
        /// <summary>The straight line that fits the values best, by least squares.</summary>
        Linear,
        /// <summary>The curve of steady growth that fits best. It leaves out values of zero and less.</summary>
        Exponential,
        /// <summary>At each point the mean of it and the ones before it, <see cref="ChartTrend.Period"/> in all. It starts where there are that many.</summary>
        MovingAverage,
    }

    /// <summary>What the axis along the bottom measures.</summary>
    public enum ChartAxisKind
    {
        /// <summary>A number or date axis for a chart of only scatter and bubble series whose points have X values, and otherwise categories.</summary>
        Auto,
        /// <summary>Names, evenly spaced in the order they first appear.</summary>
        Category,
        /// <summary>Numbers, placed by <see cref="ChartPoint.X"/>.</summary>
        Number,
        /// <summary>Dates and times, placed by <see cref="ChartPoint.XDate"/>.</summary>
        DateTime,
    }

    /// <summary>How column, bar and area series that share a category are arranged. Range, waterfall, dumbbell and bullet series are not stacked.</summary>
    public enum ChartStacking
    {
        /// <summary>Columns and bars side by side; areas over each other, each from zero.</summary>
        None,
        /// <summary>On top of each other. Negative values stack below zero.</summary>
        Stacked,
        /// <summary>On top of each other, each as a share of the category's total.</summary>
        Percent,
    }

    /// <summary>What a data label says.</summary>
    public enum ChartLabelContent
    {
        /// <summary>The point's value.</summary>
        Value,
        /// <summary>The point's share: of the whole pie, pyramid or treemap, of the first stage of a funnel, or of its category across the column, bar or stacked area series.</summary>
        Percent,
        /// <summary>The point's category.</summary>
        Category,
    }

    /// <summary>The side of the chart the legend is on.</summary>
    public enum ChartLegendPosition
    {
        /// <summary>Below the plot.</summary>
        Bottom,
        /// <summary>Above the plot.</summary>
        Top,
        /// <summary>Left of the plot.</summary>
        Left,
        /// <summary>Right of the plot.</summary>
        Right,
    }

    /// <summary>Which axes the mouse, touch and keyboard can zoom.</summary>
    public enum ChartZoomMode
    {
        /// <summary>None.</summary>
        None,
        /// <summary>The category, number or date axis.</summary>
        Category,
        /// <summary>The value axes, both together when there are two.</summary>
        Value,
        /// <summary>All of them.</summary>
        Both,
    }

    /// <summary>How many data points the user can select.</summary>
    public enum ChartSelectionMode
    {
        /// <summary>None.</summary>
        None,
        /// <summary>One at a time.</summary>
        One,
        /// <summary>Any number: Ctrl and a click adds or removes one.</summary>
        Multiple,
    }
}
