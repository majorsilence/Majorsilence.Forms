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
        /// <summary>The point's share: of the whole pie, or of its category across the column, bar or stacked area series.</summary>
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
