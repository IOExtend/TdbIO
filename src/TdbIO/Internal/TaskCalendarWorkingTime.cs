namespace TdbIO.Internal;

internal static class TaskCalendarWorkingTime
{
    private const long Day = TimeSpan.TicksPerDay;
    private static readonly Shift[] DefaultShifts =
        [new(8 * TimeSpan.TicksPerHour, 11 * TimeSpan.TicksPerHour),
            new(23 * TimeSpan.TicksPerHour / 2, 16 * TimeSpan.TicksPerHour)];

    internal static TimeSpan Calculate(IReadOnlyList<TaskCalendarEvent> saved, DateTime start, DateTime end,
        TimeZoneInfo? utcToLocal)
    {
        int first = DateOnly.FromDateTime(start).DayNumber;
        int last = DateOnly.FromDateTime(end.AddTicks(-1)).DayNumber;
        var week = new Dictionary<DayOfWeek, (int Anchor, List<Shift> Shifts)>();
        var dates = new Dictionary<int, List<Shift>>();
        foreach (var item in saved)
        {
            var entry = utcToLocal is null ? item : ToLocal(item, utcToLocal);
            if (entry.End < entry.Start)
                throw new InvalidDataException("A task calendar event ends before it starts in the model time zone.");
            if (entry.IsWeeklySchedule)
                AddWeekly(week, entry);
            else
                AddException(dates, entry, first, last);
        }

        var fallback = week.Values.Select(day => day.Shifts).FirstOrDefault(shifts => shifts.Count > 0);
        foreach (var day in week.Values)
            Validate(day.Shifts);
        foreach (var shifts in dates.Values)
            Validate(shifts);

        long sum = 0;
        for (int day = first; day <= last; day++)
        {
            var weekday = DateOnly.FromDayNumber(day).DayOfWeek;
            IReadOnlyList<Shift> shifts;
            if (dates.TryGetValue(day, out var special))
                shifts = special;
            else if (week.TryGetValue(weekday, out var regular))
                shifts = regular.Shifts;
            else if (week.Count == 0 && weekday is DayOfWeek.Saturday or DayOfWeek.Sunday)
                shifts = [];
            else
                shifts = fallback is null ? DefaultShifts : fallback;

            long offset = day * Day;
            foreach (var shift in shifts)
                sum += Math.Max(0, Math.Min(end.Ticks, offset + shift.End) - Math.Max(start.Ticks, offset + shift.Start));
        }
        return TimeSpan.FromTicks(sum);
    }

    private static TaskCalendarEvent ToLocal(TaskCalendarEvent entry, TimeZoneInfo zone)
    {
        var recurrence = entry.Recurrence;
        return entry with
        {
            Start = TimeZoneInfo.ConvertTimeFromUtc(entry.Start, zone),
            End = TimeZoneInfo.ConvertTimeFromUtc(entry.End, zone),
            Recurrence = recurrence?.Until is DateTime limit
                ? recurrence with { Until = TimeZoneInfo.ConvertTimeFromUtc(limit, zone) }
                : recurrence,
        };
    }

    private static void AddWeekly(Dictionary<DayOfWeek, (int Anchor, List<Shift> Shifts)> week, TaskCalendarEvent entry)
    {
        int first = DateOnly.FromDateTime(entry.Start).DayNumber;
        int last = entry.IsWorkingDay ? first + (entry.End - entry.Start).Days : DateOnly.FromDateTime(entry.End).DayNumber;
        for (int day = first; day <= last && day < first + 7; day++)
        {
            var weekday = DateOnly.FromDayNumber(day).DayOfWeek;
            if (!week.TryGetValue(weekday, out var slot))
                week.Add(weekday, slot = (day, []));
            if (slot.Anchor == day)
                Apply(slot.Shifts, entry);
        }
    }

    private static void AddException(Dictionary<int, List<Shift>> dates, TaskCalendarEvent entry, int first, int last)
    {
        int anchor = DateOnly.FromDateTime(entry.Start).DayNumber;
        int tail = anchor + (entry.End - entry.Start).Days;
        var recurrence = entry.Recurrence;
        if (recurrence is null || (recurrence.Count is null && recurrence.Until is null))
        {
            AddDays(dates, entry, Math.Max(first, anchor), Math.Min(last, tail));
            return;
        }
        if (recurrence.Interval is not int interval) return;

        if (recurrence.Frequency == TaskCalendarFrequency.Weekly)
            AddWeeklyOccurrences(dates, entry, recurrence, interval, anchor, tail, first, last);
        else
            AddYearlyOccurrences(dates, entry, recurrence, interval, anchor, tail, first, last);
    }

    private static void AddWeeklyOccurrences(Dictionary<int, List<Shift>> dates, TaskCalendarEvent entry,
        TaskCalendarRecurrence recurrence, int interval, int anchor, int tail, int first, int last)
    {
        long stride = 7L * interval;
        long earliest = Math.Max(0, first - (long)tail + stride - 1) / stride;
        long latest = Math.Min(LastOccurrence(entry.Start, recurrence), (last - (long)anchor) / stride);
        int uncovered = first;
        for (long i = earliest; i <= latest; i++)
        {
            long offset = stride * i;
            int finalDay = (int)Math.Min(last, tail + offset);
            AddDays(dates, entry, (int)Math.Max(uncovered, anchor + offset), finalDay);
            if (!entry.IsWorkingDay) uncovered = finalDay + 1;
        }
    }

    private static void AddYearlyOccurrences(Dictionary<int, List<Shift>> dates, TaskCalendarEvent entry,
        TaskCalendarRecurrence recurrence, int interval, int anchor, int tail, int first, int last)
    {
        var begin = DateOnly.FromDayNumber(anchor);
        var finish = DateOnly.FromDayNumber(tail);
        var queryStart = DateOnly.FromDayNumber(first);
        var queryEnd = DateOnly.FromDayNumber(last);
        long earliest = Math.Max(0, queryStart.Year - (long)finish.Year + interval - 1) / interval;
        long latest = Math.Min(LastOccurrence(entry.Start, recurrence), (queryEnd.Year - (long)begin.Year) / interval);
        for (long i = earliest; i <= latest; i++)
        {
            int offset = (int)(interval * i);
            // Feb 29 can land on Feb 28. Include both source days when inverting the query window.
            int lower = queryStart.Year <= offset ? anchor : Math.Max(anchor, queryStart.AddYears(-offset).DayNumber - 1);
            int upper = queryEnd.Year <= offset ? tail : Math.Min(tail, queryEnd.AddYears(-offset).DayNumber + 1);
            for (int day = lower; day <= upper; day++)
            {
                var source = DateOnly.FromDayNumber(day);
                if (source.Year + offset > DateOnly.MaxValue.Year) break;
                int projected = source.AddYears(offset).DayNumber;
                if (projected >= first && projected <= last)
                    AddDay(dates, projected, entry);
            }
        }
    }

    private static long LastOccurrence(DateTime start, TaskCalendarRecurrence recurrence)
    {
        if (recurrence.Count is int count) return count - 1L;
        if (recurrence.Until is not DateTime until || until <= start) return 0;
        // Tekla tests the unscaled week/year against UNTIL and applies INTERVAL to the resulting occurrence date.
        if (recurrence.Frequency == TaskCalendarFrequency.Weekly)
            return (until.Ticks - start.Ticks - 1) / (7 * Day);
        int years = until.Year - start.Year;
        return start.AddYears(years) < until ? years : Math.Max(0, years - 1);
    }

    private static void AddDays(Dictionary<int, List<Shift>> dates, TaskCalendarEvent entry, int first, int last)
    {
        for (int day = first; day <= last; day++)
            AddDay(dates, day, entry);
    }

    private static void AddDay(Dictionary<int, List<Shift>> dates, int day, TaskCalendarEvent entry)
    {
        if (!dates.TryGetValue(day, out var shifts))
            dates.Add(day, shifts = []);
        Apply(shifts, entry);
    }

    private static void Apply(List<Shift> shifts, TaskCalendarEvent entry)
    {
        if (entry.IsWorkingDay)
        {
            long start = entry.Start.TimeOfDay.Ticks;
            shifts.Add(new(start, start + (entry.End - entry.Start).Ticks));
        }
        else
        {
            shifts.Clear();
        }
    }

    private static void Validate(List<Shift> shifts)
    {
        long previous = 0;
        foreach (var shift in shifts)
        {
            if (shift.Start < previous || shift.End <= shift.Start || shift.End > Day)
                throw new InvalidDataException("Task calendar shifts overlap, cross midnight, or have invalid duration or order.");
            previous = shift.End;
        }
    }

    private readonly record struct Shift(long Start, long End);
}
