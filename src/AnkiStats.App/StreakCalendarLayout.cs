namespace AnkiStats.App;

// Shared geometry for sizing, drawing, pointer selection, and keyboard scrolling.
internal readonly struct StreakCalendarLayout
{
    public const double Step = 28, Left = 42, Top = 30, SectionGap = 24;
    public const double SectionHeight = Top + 7 * Step;
    public const double SectionStride = SectionHeight + SectionGap;
    private readonly int days, offset;
    public int WeeksPerSection { get; }
    public int Sections { get; }
    public double Width => Left + WeeksPerSection * Step;
    public double Height => Sections == 0 ? 0 : Sections * SectionStride - SectionGap;

    public StreakCalendarLayout(int days, int offset, double availableWidth)
    {
        this.days = days;
        this.offset = offset;
        var weeks = Math.Max(1, (days + offset + 6) / 7);
        WeeksPerSection = double.IsFinite(availableWidth)
            ? (int)Math.Clamp(Math.Floor((availableWidth - Left) / Step), 1, weeks)
            : weeks;
        Sections = days == 0 ? 0 : (weeks + WeeksPerSection - 1) / WeeksPerSection;
    }

    public (double X, double Y) Position(int index)
    {
        var cell = index + offset;
        var week = cell / 7;
        return (Left + week % WeeksPerSection * Step,
            week / WeeksPerSection * SectionStride + Top + cell % 7 * Step);
    }

    public int Hit(double x, double y)
    {
        if (x < Left || x >= Width || y < 0 || y >= Height) return -1;
        var section = (int)(y / SectionStride);
        var rowY = y - section * SectionStride - Top;
        if (rowY < 0 || rowY >= 7 * Step) return -1;
        var week = section * WeeksPerSection + (int)((x - Left) / Step);
        var index = week * 7 + (int)(rowY / Step) - offset;
        return index >= 0 && index < days ? index : -1;
    }
}
