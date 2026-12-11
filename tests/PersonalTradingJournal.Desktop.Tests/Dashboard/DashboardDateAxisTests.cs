using PersonalTradingJournal.Desktop.Views.Dashboard;

namespace PersonalTradingJournal.Desktop.Tests.Dashboard;

public sealed class DashboardDateAxisTests
{
    [Theory]
    [InlineData(370, 21, 370)]  // A trading month and its cumulative origin fit in a chart card.
    [InlineData(680, 21, 680)]
    [InlineData(280, 100, 1600)] // Longer periods retain one individually reachable target per date.
    public void FittedPlotKeepsAllPointsAndSamplesLegibleDates(double viewport, int count, double expectedWidth)
    {
        var dates = new DashboardDateAxis(viewport, count);
        Assert.Equal(expectedWidth, dates.Width);
        Assert.InRange(dates.SlotWidth, 16, double.MaxValue);
        Assert.Equal(dates.SlotWidth / 2, dates.Center(0));
        Assert.Equal(expectedWidth - dates.SlotWidth / 2, dates.Center(count - 1), 8);

        const double labelWidth = 65;
        int[] ticks = dates.LabelIndices(labelWidth).ToArray();
        Assert.InRange(ticks.Length, 2, count - 1);
        Assert.Equal(0, ticks[0]);
        Assert.Equal(count - 1, ticks[^1]);
        double end = -1;
        foreach (int i in ticks)
        {
            double left = dates.LabelLeft(i, labelWidth);
            Assert.True(left > end);
            end = left + labelWidth;
            Assert.InRange(end, 0, expectedWidth);
        }
    }

    [Fact]
    public void SparseDaysAllHaveDateTicksAndSingleDayOccursOnlyOnce()
    {
        Assert.Equal(new[] { 0, 1, 2, 3 }, new DashboardDateAxis(400, 4).LabelIndices(65));
        Assert.Equal(new[] { 0 }, new DashboardDateAxis(300, 1).LabelIndices(65));
    }
}
