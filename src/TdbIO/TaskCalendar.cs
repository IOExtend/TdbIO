using TdbIO.Internal;

namespace TdbIO;

/// <summary>The saved Tekla Task Manager calendar in a model's nonworkingdays.nwd file.</summary>
public sealed class TaskCalendar
{
    internal TaskCalendar(string version, List<TaskCalendarEvent> events)
    {
        Version = version;
        Events = events.AsReadOnly();
    }

    /// <summary>The saved format version, either 2.0 or 3.0.</summary>
    public string Version { get; }

    /// <summary>The weekly schedule entries and dated exceptions in file order.</summary>
    public IReadOnlyList<TaskCalendarEvent> Events { get; }

    /// <summary>Reads a nonworkingdays.nwd stream at its current position and leaves it open.</summary>
    /// <exception cref="InvalidDataException">The calendar is malformed or uses an unsupported version.</exception>
    public static TaskCalendar Read(Stream stream) => TaskCalendarReader.Read(stream);

    /// <summary>Returns working time between two local wall-clock timestamps according to the saved schedule.</summary>
    /// <param name="start">The local start, with <see cref="DateTimeKind.Unspecified"/> kind.</param>
    /// <param name="end">The local end, with <see cref="DateTimeKind.Unspecified"/> kind.</param>
    /// <param name="modelTimeZone">The model time zone used to convert the saved UTC events of a version 2.0 calendar.</param>
    /// <exception cref="ArgumentException">The input times are not local wall times or a version 2.0 calendar has no time zone.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The end precedes the start.</exception>
    /// <exception cref="InvalidDataException">The applied schedule contains invalid working intervals.</exception>
    public TimeSpan GetWorkingTime(DateTime start, DateTime end, TimeZoneInfo? modelTimeZone = null)
    {
        if (start.Kind != DateTimeKind.Unspecified) throw new ArgumentException("Expected a local wall time.", nameof(start));
        if (end.Kind != DateTimeKind.Unspecified) throw new ArgumentException("Expected a local wall time.", nameof(end));
        if (end < start) throw new ArgumentOutOfRangeException(nameof(end), "The end precedes the start.");
        if (Version == "2.0") ArgumentNullException.ThrowIfNull(modelTimeZone);
        return end == start ? TimeSpan.Zero :
            TaskCalendarWorkingTime.Calculate(Events, start, end, Version == "2.0" ? modelTimeZone : null);
    }
}

/// <summary>A saved weekly schedule entry or dated exception.</summary>
/// <param name="Start">The start in UTC for version 2.0, or local wall time with unspecified kind for version 3.0.</param>
/// <param name="End">The end with the same time convention as <paramref name="Start"/>.</param>
/// <param name="Summary">The saved summary, or null if it is absent.</param>
/// <param name="IsWorkingDay">Whether the entry represents working time.</param>
/// <param name="IsWeeklySchedule">Whether the entry defines the regular schedule for its day of the week.</param>
/// <param name="Recurrence">The saved recurrence rule, if present.</param>
public sealed record TaskCalendarEvent(DateTime Start, DateTime End, string? Summary,
    bool IsWorkingDay, bool IsWeeklySchedule, TaskCalendarRecurrence? Recurrence);

/// <summary>The recurrence frequencies written by Tekla Task Manager.</summary>
public enum TaskCalendarFrequency
{
    /// <summary>Recurrence measured in weeks.</summary>
    Weekly,

    /// <summary>Recurrence measured in years.</summary>
    Yearly,
}

/// <summary>A saved calendar recurrence rule.</summary>
/// <param name="Frequency">The recurrence frequency.</param>
/// <param name="Interval">The saved number of weeks or years between occurrences, if present.</param>
/// <param name="Count">The saved maximum number of occurrences, if present.</param>
/// <param name="Until">The saved recurrence limit, if present, using the event's time convention.</param>
public sealed record TaskCalendarRecurrence(TaskCalendarFrequency Frequency, int? Interval, int? Count, DateTime? Until);
