using AnkiStats.App;
using static AnkiStats.App.StreakCalendarLayout;

internal static class StreakCalendarLayoutChecks
{
    public static void Run(Action<bool, string> check)
    {
        var start = new DateOnly(2024, 10, 20);
        var end = new DateOnly(2026, 12, 16);
        var days = end.DayNumber - start.DayNumber + 1;
        var layout = new StreakCalendarLayout(days, 0, Left + 110 * Step);
        var saturday = new DateOnly(2026, 11, 28).DayNumber - start.DayNumber;
        var sunday = saturday + 1;
        check(layout.WeeksPerSection == 110 && layout.Sections == 2 &&
            layout.Position(saturday) == (Left + 109 * Step, Top + 6 * Step) &&
            layout.Position(sunday) == (Left, SectionStride + Top),
            "calendar wraps November 29 below November 28 at the next Sunday");
        check(layout.Height == 2 * SectionHeight + SectionGap,
            "wrapped calendar reserves both complete weekday sections and their gap");
        check(layout.Hit(Left + 2, SectionStride + Top + 2) == sunday,
            "pointer selection in the second section returns its own Sunday");
        check(layout.Hit(Left - 1, Top) == -1 && layout.Hit(Left, Top - 1) == -1 &&
            layout.Hit(Left, SectionHeight) == -1 && layout.Hit(Left, SectionStride + 2) == -1 &&
            layout.Hit(layout.Width, Top) == -1 && layout.Hit(Left, layout.Height) == -1,
            "weekday labels, month headers, section gaps and outer edges are not days");

        var partial = new StreakCalendarLayout(9, 3, Left + 2 * Step);
        check(partial.Sections == 1 && partial.Hit(Left, Top) == -1 &&
            partial.Hit(Left + Step, Top + 5 * Step) == -1 &&
            partial.Position(0) == (Left, Top + 3 * Step),
            "partial first and last weeks preserve weekday alignment and ignore empty dates");
        check(new StreakCalendarLayout(14, 0, Left + 2 * Step).Sections == 1 &&
            new StreakCalendarLayout(15, 0, Left + 2 * Step).Sections == 2 &&
            new StreakCalendarLayout(15, 0, Left + 3 * Step).Sections == 1 &&
            new StreakCalendarLayout(15, 0, Left + 3 * Step - 0.1).Sections == 2,
            "exact-fit weeks stay together and resizing reflows at a whole-week boundary");
        var empty = new StreakCalendarLayout(0, 0, 1000);
        check(empty.Sections == 0 && empty.Height == 0 && empty.Hit(Left, Top) == -1,
            "empty calendars have no selectable section");

        // Decades of history, every starting weekday, narrow and wide windows.
        foreach (var offset in Enumerable.Range(0, 7))
        foreach (var width in new[] { Left + Step, 150, 1000, 3122, double.PositiveInfinity })
        {
            var history = new StreakCalendarLayout(25568, offset, width);
            var valid = true;
            for (var i = 0; i < 25568; i++)
            {
                var (x, y) = history.Position(i);
                valid &= history.Hit(x + 2, y + 2) == i && x + Step <= history.Width &&
                    y + Step <= history.Height && (y % SectionStride - Top) / Step == (i + offset) % 7;
            }
            check(valid, $"every day remains visible and selectable after reflow: offset {offset}, width {width}");
        }
    }
}
