namespace PersonalTradingJournal.Desktop.Views.Dashboard;

/// <summary>Fits dated observations to the viewport while keeping individual chart targets reachable.</summary>
internal sealed class DashboardDateAxis(double viewportWidth, int count)
{
    private const double MinimumSlotWidth = 16;
    private const double DateLabelGap = 6;

    public double Width { get; } = Math.Max(Math.Max(1, viewportWidth), count * MinimumSlotWidth);
    public double SlotWidth => Width / count;
    public double Center(int index) => (index + .5) * SlotWidth;

    public double LabelLeft(int index, double width) =>
        Math.Clamp(Center(index) - width / 2, 0, Math.Max(0, Width - width));

    public IEnumerable<int> LabelIndices(double labelWidth)
    {
        yield return 0;
        if (count == 1) yield break;

        // Reserve the last date before filling the interior. Point and bar targets are
        // independent of tick labels, so every omitted date still has its exact tooltip.
        double nextLeft = LabelLeft(0, labelWidth) + labelWidth + DateLabelGap;
        double lastLeft = LabelLeft(count - 1, labelWidth);
        if (lastLeft < nextLeft) yield break;
        for (int i = 1; i < count - 1; i++)
        {
            double left = LabelLeft(i, labelWidth);
            if (left < nextLeft) continue;
            if (left + labelWidth + DateLabelGap > lastLeft) break;
            yield return i;
            nextLeft = left + labelWidth + DateLabelGap;
        }
        yield return count - 1;
    }
}
