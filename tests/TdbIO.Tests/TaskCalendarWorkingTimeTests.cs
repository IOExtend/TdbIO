using Xunit;

namespace TdbIO.Tests;

public sealed class TaskCalendarWorkingTimeTests
{
    private static readonly DateTime Monday = new(2041, 3, 4);

    [Fact]
    public void ClipsSplitShiftsAtBothEndsAndUsesTheDefaultWeekWhenMissing()
    {
        var calendar = new TaskCalendar("3.0", []);
        Assert.Equal(TimeSpan.FromHours(0.75), calendar.GetWorkingTime(
            Monday.AddHours(10.5), Monday.AddHours(11.75)));
        Assert.Equal(TimeSpan.FromHours(37.5), calendar.GetWorkingTime(Monday, Monday.AddDays(7)));
        Assert.Equal(TimeSpan.Zero, calendar.GetWorkingTime(Monday, Monday));
    }

    [Fact]
    public void ReplacesTheWeekWithDateExceptionsAndAppliesThemInFileOrder()
    {
        var week = new[] { Shift(Monday, 8, 11, true), Shift(Monday, 11.5, 16, true) };
        var adjustments = new[]
        {
            Shift(Monday, 13, 14),
            Shift(Monday, 15, 16),
            Shift(Monday, 15, 15.25) with { IsWorkingDay = false },
            Shift(Monday, 14, 14.75),
        };
        var normal = new TaskCalendar("3.0", [.. week]);
        Assert.Equal(TimeSpan.FromHours(7.5), normal.GetWorkingTime(Monday, Monday.AddDays(1)));
        Assert.Equal(TimeSpan.FromHours(2), new TaskCalendar("3.0", [.. week, .. adjustments[..2]])
            .GetWorkingTime(Monday, Monday.AddDays(1)));
        Assert.Equal(TimeSpan.Zero, new TaskCalendar("3.0", [.. week, .. adjustments[..3]])
            .GetWorkingTime(Monday, Monday.AddDays(1)));
        Assert.Equal(TimeSpan.FromHours(0.75), new TaskCalendar("3.0", [.. week, .. adjustments])
            .GetWorkingTime(Monday, Monday.AddDays(1)));
    }

    [Fact]
    public void AppliesCountAndTheUnscaledUntilLimitOverTheRequestedRange()
    {
        var exception = Shift(Monday, 12, 14);
        var count = new TaskCalendar("3.0",
            [exception with { Recurrence = new(TaskCalendarFrequency.Weekly, 2, 3, null) }]);
        Assert.Equal(TimeSpan.FromHours(2), HoursOn(count, Monday.AddDays(28)));
        Assert.Equal(TimeSpan.FromHours(7.5), HoursOn(count, Monday.AddDays(42)));

        var limit = new TaskCalendar("3.0",
            [exception with { Recurrence = new(TaskCalendarFrequency.Weekly, 2, null, Monday.AddDays(16)) }]);
        Assert.Equal(TimeSpan.FromHours(7.5), HoursOn(limit, Monday.AddDays(7)));
        Assert.Equal(TimeSpan.FromHours(2), HoursOn(limit, Monday.AddDays(14)));
        Assert.Equal(TimeSpan.FromHours(2), HoursOn(limit, Monday.AddDays(28)));
        Assert.Equal(TimeSpan.FromHours(7.5), HoursOn(limit, Monday.AddDays(42)));
    }

    [Fact]
    public void MapsLeapDayExceptionsAndClosesEveryCoveredDay()
    {
        DateTime leapDay = new(2024, 2, 29);
        var holiday = Shift(leapDay, 0, 23) with
        {
            IsWorkingDay = false,
            End = leapDay.AddDays(1).AddHours(23),
            Recurrence = new(TaskCalendarFrequency.Yearly, 1, 2, null),
        };
        var saturday = Shift(new(2025, 3, 1), 8, 10, true);
        var calendar = new TaskCalendar("3.0", [saturday, holiday]);

        Assert.Equal(TimeSpan.FromHours(2), HoursOn(new TaskCalendar("3.0", [saturday]), new(2025, 3, 1)));
        Assert.Equal(TimeSpan.Zero, calendar.GetWorkingTime(new(2025, 2, 28), new(2025, 3, 2)));
        Assert.Equal(TimeSpan.FromHours(2), HoursOn(calendar, new(2026, 2, 27)));
    }

    [Fact]
    public void MatchesTeklaForABoundedRuleWithoutIntervalAndAShortOvernightClosure()
    {
        var noInterval = Shift(Monday, 13, 15) with
        {
            Recurrence = new(TaskCalendarFrequency.Weekly, null, 2, null),
        };
        var closure = Shift(Monday, 15, 16) with { IsWorkingDay = false, End = Monday.AddDays(1).AddHours(8) };
        Assert.Equal(TimeSpan.FromHours(7.5), HoursOn(new TaskCalendar("3.0", [noInterval]), Monday));
        var adjusted = new TaskCalendar("3.0", [closure]);
        Assert.Equal(TimeSpan.Zero, HoursOn(adjusted, Monday));
        Assert.Equal(TimeSpan.FromHours(7.5), HoursOn(adjusted, Monday.AddDays(1)));
    }

    [Fact]
    public void ConvertsLegacyEventsWithAnExplicitModelTimeZone()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test");
        var legacy = new TaskCalendar("2.0", [Shift(DateTime.SpecifyKind(Monday, DateTimeKind.Utc), 6, 9, true)]);

        Assert.Equal(TimeSpan.FromHours(1), legacy.GetWorkingTime(Monday.AddHours(7), Monday.AddHours(9), zone));
        Assert.Throws<ArgumentNullException>(() => legacy.GetWorkingTime(Monday, Monday.AddDays(1)));
        Assert.Throws<ArgumentException>(() =>
            legacy.GetWorkingTime(DateTime.SpecifyKind(Monday, DateTimeKind.Utc), Monday.AddDays(1), zone));
    }

    [Fact]
    public void BoundsLargeRecurrencesToTheQueryAndRejectsOverlaps()
    {
        var exception = Shift(Monday, 12, 14);
        var calendar = new TaskCalendar("3.0",
            [exception with { Recurrence = new(TaskCalendarFrequency.Weekly, int.MaxValue, int.MaxValue, null) }]);
        Assert.Equal(TimeSpan.FromHours(2), HoursOn(calendar, Monday));
        Assert.Equal(TimeSpan.FromHours(7.5), HoursOn(calendar, new DateTime(9999, 12, 27)));

        var invalid = new TaskCalendar("3.0", [Shift(Monday, 8, 12, true), Shift(Monday, 11, 17, true)]);
        Assert.Throws<InvalidDataException>(() => HoursOn(invalid, Monday));
    }

    private static TaskCalendarEvent Shift(DateTime date, double start, double end, bool weekly = false) =>
        new(date.AddHours(start), date.AddHours(end), null, true, weekly, null);

    private static TimeSpan HoursOn(TaskCalendar calendar, DateTime date) =>
        calendar.GetWorkingTime(date, date.AddDays(1));
}
