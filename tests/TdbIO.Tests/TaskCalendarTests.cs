using System.Text;
using Xunit;

namespace TdbIO.Tests;

public sealed class TaskCalendarTests
{
    [Fact]
    public void PreservesWeeklyShiftsAndDatedExceptionsInFileOrder()
    {
        using var input = Input("""
            // Optional comment
            BEGIN:VEVENT
            DTSTART:20410304T073000
            DTEND:20410304T114500
            RRULE:FREQ=WEEKLY;INTERVAL=1;UNTIL=20410304T114500
            SUMMARY:Рабочая смена: A=1
            ISWORKINGDAY=True
            ISDAYOFWEEKSCHEDULE=True
            END:VEVENT

            BEGIN:VEVENT
            DTSTART:20410304T123000
            DTEND:20410304T170000
            RRULE:FREQ=WEEKLY;INTERVAL=1;UNTIL=20410304T170000
            ISWORKINGDAY=True
            ISDAYOFWEEKSCHEDULE=True
            END:VEVENT

            BEGIN:VEVENT
            DTSTART:20410311T000000
            DTEND:20410312T235959
            RRULE:FREQ=YEARLY;INTERVAL=2;COUNT=5
            SUMMARY:
            ISWORKINGDAY=False
            END:VEVENT

            BEGIN:VEVENT
            DTSTART:20410308T140000
            DTEND:20410308T160000
            ISWORKINGDAY=True
            END:VEVENT
            """, prefix: "\uFEFF");

        var result = TaskCalendar.Read(input);

        Assert.True(input.CanRead);
        Assert.Equal("3.0", result.Version);
        Assert.Collection(result.Events,
            first =>
            {
                Assert.Equal(new DateTime(2041, 3, 4, 7, 30, 0), first.Start);
                Assert.Equal(new DateTime(2041, 3, 4, 11, 45, 0), first.End);
                Assert.Equal(DateTimeKind.Unspecified, first.Start.Kind);
                Assert.Equal("Рабочая смена: A=1", first.Summary);
                Assert.True(first.IsWorkingDay);
                Assert.True(first.IsWeeklySchedule);
                Assert.Equal(new TaskCalendarRecurrence(TaskCalendarFrequency.Weekly, 1, null, first.End), first.Recurrence);
                Assert.Equal(DateTimeKind.Unspecified, first.Recurrence!.Until!.Value.Kind);
            },
            second =>
            {
                Assert.Equal(new DateTime(2041, 3, 4, 12, 30, 0), second.Start);
                Assert.True(second.IsWeeklySchedule);
            },
            holiday =>
            {
                Assert.Equal(new DateTime(2041, 3, 12, 23, 59, 59), holiday.End);
                Assert.Equal(string.Empty, holiday.Summary);
                Assert.False(holiday.IsWorkingDay);
                Assert.False(holiday.IsWeeklySchedule);
                Assert.Equal(new TaskCalendarRecurrence(TaskCalendarFrequency.Yearly, 2, 5, null), holiday.Recurrence);
            },
            exception =>
            {
                Assert.Null(exception.Recurrence);
                Assert.Null(exception.Summary);
                Assert.True(exception.IsWorkingDay);
                Assert.False(exception.IsWeeklySchedule);
            });
    }

    [Fact]
    public void RetainsUtcForTheOlderFormat()
    {
        using var input = Input("""
            BEGIN:VEVENT
            DTSTART:20261101T013000Z
            DTEND:20261101T024500
            RRULE:FREQ=WEEKLY;UNTIL=20261201T024500Z
            END:VEVENT
            """, "2.0");

        var result = TaskCalendar.Read(input);

        Assert.Equal("2.0", result.Version);
        var item = Assert.Single(result.Events);
        Assert.Equal(new DateTime(2026, 11, 1, 1, 30, 0, DateTimeKind.Utc), item.Start);
        Assert.Equal(DateTimeKind.Utc, item.Start.Kind);
        Assert.Equal(DateTimeKind.Utc, item.End.Kind);
        Assert.False(item.IsWorkingDay);
        var rule = Assert.IsType<TaskCalendarRecurrence>(item.Recurrence);
        Assert.Null(rule.Interval);
        Assert.Equal(DateTimeKind.Utc, rule.Until!.Value.Kind);
    }

    [Theory]
    [InlineData("4.0", "")]
    [InlineData("3.0", "END:VEVENT")]
    [InlineData("3.0", "BEGIN:VEVENT\nDTSTART:20261210T120000\nDTEND:20261210T140000")]
    [InlineData("3.0", "BEGIN:VEVENT\nDTSTART:20261212T120000\nDTEND:20261210T140000\nEND:VEVENT")]
    [InlineData("3.0", "BEGIN:VEVENT\nDTSTART:20261212T120000Z\nDTEND:20261212T140000\nEND:VEVENT")]
    [InlineData("3.0", "BEGIN:VEVENT\nDTEND:20261212T140000\nEND:VEVENT")]
    [InlineData("3.0", "END:VCALENDAR")]
    public void RejectsMalformedCalendarStructureOrDates(string version, string events)
    {
        using var input = Input(events, version);
        Assert.Throws<InvalidDataException>(() => TaskCalendar.Read(input));
    }

    [Theory]
    [InlineData("RRULE:FREQ=DAILY")]
    [InlineData("RRULE:FREQ=WEEKLY;INTERVAL=0")]
    [InlineData("RRULE:FREQ=YEARLY;COUNT=1;UNTIL=20420102T140000")]
    [InlineData("RRULE:FREQ=WEEKLY;INTERVAL=1;INTERVAL=2")]
    [InlineData("ISWORKINGDAY=Unknown")]
    [InlineData("ISWORKINGDAY:True")]
    [InlineData("ISDAYOFWEEKSCHEDULE:True")]
    [InlineData("RRULE=FREQ=WEEKLY")]
    [InlineData("DTEND:20420102T130000")]
    public void RejectsMalformedOrConflictingEventProperties(string property)
    {
        using var input = Input($"BEGIN:VEVENT\nDTSTART:20420102T090000\nDTEND:20420102T140000\n{property}\nEND:VEVENT");
        Assert.Throws<InvalidDataException>(() => TaskCalendar.Read(input));
    }

    [Fact]
    public void RejectsInvalidUtf8AndLeavesTheStreamOpen()
    {
        using var input = new MemoryStream([0xC3, 0x28]);
        Assert.Throws<InvalidDataException>(() => TaskCalendar.Read(input));
        Assert.True(input.CanRead);
    }

    private static MemoryStream Input(string events, string version = "3.0", string prefix = "") =>
        new(Encoding.UTF8.GetBytes($"{prefix}BEGIN:VCALENDAR\r\nVERSION:{version}\r\n{events}\r\nEND:VCALENDAR\r\n"));
}
